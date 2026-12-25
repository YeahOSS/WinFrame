using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using WinFrame.Interop;
using WinFrame.Native;

namespace WinFrame
{
    /// <summary>
    /// Win32 文件拖放热区：主窗保持默认 Ole（控件级拖放照常），为窗口内
    /// 指定元素矩形另开独立顶层覆盖窗（无 OLE 目标 → 默认目标投递
    /// WM_DROPFILES，提权下可按开关放行三消息）。与 FileDropMode 无关：
    /// 不改主窗的 OLE 目标、不触发 WindowBase.FileDrop，也不受主窗
    /// AllowElevatedFileDrop 影响（放行只针对覆盖窗）。
    /// 覆盖窗视觉不可见，WM_NCHITTEST 返回 HTTRANSPARENT 使普通点击穿透
    /// 到主窗控件；拖动命中不走 hit-test，落点仍由覆盖窗接收。
    /// 限制：矩形热区（默认目标在 hover 阶段无法拒绝，热区必须是完整
    /// 矩形）；覆盖窗必须与主窗同 UI 线程（HTTRANSPARENT 穿透仅对同线程
    /// 下层窗口有效）；元素被父级裁剪的部分仍按外接矩形生效；多个热区
    /// 不要重叠；不支持无文件系统路径的 Shell 虚拟项（WM_DROPFILES 只有
    /// HDROP）。主窗自身为 FileDropMode.Win32 时整窗已收文件，热区多余。
    /// </summary>
    public sealed class FileDropZone : IDisposable
    {
        private readonly WindowBase _window;
        private readonly FrameworkElement _target;
        private FileDropOverlayWindow _overlay;
        private HwndSource _source;
        private HwndSourceHook _windowHook;
        private bool _disposed;
        private bool _enabled = true;
        private bool _allowElevated = true;

        /// <summary>整个窗口客户区作为热区（等价于以 window 为 target）。</summary>
        public FileDropZone(WindowBase window) : this(window, window)
        {
        }

        /// <summary>
        /// 以 window 内元素 target 的布局矩形为热区。target 须与 window
        /// 同 UI 线程、属同一视觉树；窗口关闭时自动销毁覆盖窗，也可显式
        /// <see cref="Dispose"/>。
        /// </summary>
        public FileDropZone(WindowBase window, FrameworkElement target)
        {
            if (window == null) throw new ArgumentNullException(nameof(window));
            if (target == null) throw new ArgumentNullException(nameof(target));

            _window = window;
            _target = target;

            window.Loaded += OnWindowLoaded;
            window.Closed += OnWindowClosed;
            window.Activated += OnWindowActivated;
            window.LocationChanged += OnWindowLocationChanged;
            window.SizeChanged += OnWindowSizeChanged;
            window.StateChanged += OnWindowStateChanged;
            window.IsVisibleChanged += OnWindowIsVisibleChanged;
            window.LayoutUpdated += OnLayoutUpdated;
            target.IsVisibleChanged += OnTargetIsVisibleChanged;

            // 构造时窗口已就绪（Show 之后）直接建覆盖窗；否则等 Loaded
            if (_window.Handle != 0)
                Initialize();
        }

        /// <summary>热区目标元素（布局矩形即热区）。</summary>
        public FrameworkElement Target => _target;

        /// <summary>
        /// 是否启用，默认 true。置 false 隐藏覆盖窗——热区位置让位给主窗
        /// 原有路径（主窗是 Ole 时由它的 OLE 目标按命中结果决定）。
        /// </summary>
        public bool IsEnabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value) return;
                _enabled = value;
                UpdateOverlay();
            }
        }

        /// <summary>
        /// 提权进程是否放行覆盖窗的三条拖放消息，默认 true。仅提权进程
        /// 生效；非提权进程不做任何放行。与主窗的 AllowElevatedFileDrop
        /// 相互独立。
        /// </summary>
        public bool AllowElevatedFileDrop
        {
            get => _allowElevated;
            set
            {
                _allowElevated = value;
                if (_overlay != null)
                    _overlay.AllowElevatedFileDrop = value;
            }
        }

        /// <summary>
        /// 文件落入热区时触发（HDROP 释放后触发）。Position 为主窗客户区
        /// 坐标系 DIP（覆盖窗落点先换算回主窗客户区物理像素再转 DIP），
        /// IsClientArea 恒 true（热区裁剪在主窗客户区内）。
        /// </summary>
        public event EventHandler<FileDropEventArgs> Drop;

        /// <summary>覆盖窗 HWND（测试用；覆盖窗未建立时为 0）。</summary>
        internal nint OverlayHandle => _overlay != null ? _overlay.Handle : 0;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Unhook();
            ReleaseOverlay();
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            Initialize();
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            if (_disposed) return;
            _disposed = true;
            Unhook();
            ReleaseOverlay();
        }

        // 主窗激活时 z 序置顶会盖住独立覆盖窗（无原生 owner）：重新插到主窗上方
        private void OnWindowActivated(object sender, EventArgs e)
        {
            if (_overlay != null)
                _overlay.BringAbove();
        }

        private void OnWindowLocationChanged(object sender, EventArgs e)
        {
            UpdateOverlay();
        }

        private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateOverlay();
        }

        private void OnWindowStateChanged(object sender, EventArgs e)
        {
            UpdateOverlay();
        }

        private void OnWindowIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            UpdateOverlay();
        }

        private void OnLayoutUpdated(object sender, EventArgs e)
        {
            UpdateOverlay();
        }

        private void OnTargetIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            UpdateOverlay();
        }

        private void Initialize()
        {
            if (_disposed || _overlay != null || _window.Handle == 0) return;
            FileDropOverlayWindow overlay = FileDropOverlayWindow.TryCreate(_window.Handle);
            if (overlay == null) return;
            overlay.AllowElevatedFileDrop = _allowElevated;
            overlay.Drop += OnOverlayDrop;
            _overlay = overlay;
            AttachWindowHook();
            UpdateOverlay();
        }

        // 主窗的 Win32 可见性/最小化变化必须复查覆盖窗：owned 窗口被 owner
        // 最小化隐藏、随 owner 还原时 WPF 的 IsVisible/WindowState 不变，
        // 也没有对应 CLR 事件——只靠 WPF 事件会让覆盖窗停在隐藏状态
        //（主窗最小化后从任务栏还原，热区不恢复）
        private void AttachWindowHook()
        {
            if (_windowHook != null || _window.Handle == 0) return;
            HwndSource source = HwndSource.FromHwnd(_window.Handle);
            if (source == null) return;
            _windowHook = OnWindowMessage;
            source.AddHook(_windowHook);
            _source = source;
        }

        private void DetachWindowHook()
        {
            if (_source == null || _windowHook == null) return;
            try
            {
                _source.RemoveHook(_windowHook);
            }
            catch (InvalidOperationException)
            {
                // 窗口关闭时 HwndSource 已 Dispose：钩子随源销毁，无需摘除
            }
            _source = null;
            _windowHook = null;
        }

        private nint OnWindowMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
        {
            switch ((uint)msg)
            {
                case NativeConstants.WM_SHOWWINDOW:
                case NativeConstants.WM_WINDOWPOSCHANGED:
                case NativeConstants.WM_SIZE:
                case NativeConstants.WM_ACTIVATE:
                    UpdateOverlay();
                    // 位置/尺寸/显示变化的同一时刻重插层级：主窗置顶/还原
                    // 的 z 序调整可能先于 Activated 事件，只靠 Activated
                    // 会把覆盖窗留在被主窗遮挡的下方（热区失效）
                    _overlay?.BringAbove();
                    break;
            }
            return 0;
        }

        private void OnOverlayDrop(string[] files, int clientX, int clientY)
        {
            Point position = DeviceToDip(clientX, clientY);
            Drop?.Invoke(this, new FileDropEventArgs(files, position, true));
        }

        // 主窗客户区物理像素 → DIP（与 WindowBase.DeviceToDip 同口径）
        private Point DeviceToDip(int x, int y)
        {
            PresentationSource source = PresentationSource.FromVisual(_window);
            if (source != null && source.CompositionTarget != null)
                return source.CompositionTarget.TransformFromDevice.Transform(new Point(x, y));
            return new Point(x, y);
        }

        private void UpdateOverlay()
        {
            if (_disposed || _overlay == null) return;
            if (!_enabled)
            {
                _overlay.Hide();
                return;
            }
            int x, y, width, height;
            if (TryGetScreenBounds(out x, out y, out width, out height))
                _overlay.SetBounds(x, y, width, height);
            else
                _overlay.Hide();
        }

        // 元素布局矩形 → 主窗客户区物理像素 → 屏幕物理像素；裁剪到主窗
        // 客户区。任何一环不可用（未加载/不可见/最小化/无句柄）返回 false
        private bool TryGetScreenBounds(out int x, out int y, out int width, out int height)
        {
            x = y = width = height = 0;
            // 窗口可见性以 Win32 为准：owned 窗口随 owner 最小化被系统隐藏、
            // 随还原重新显示时，WPF 的 IsVisible/WindowState 可能滞后或不
            // 更新（实测 WindowState 会停在 Minimized），只信 WPF 会让覆盖
            // 窗不恢复
            if (_window.Handle == 0
                || !NativeMethods.IsWindowVisible(_window.Handle)
                || NativeMethods.IsIconic(_window.Handle))
                return false;
            if (!_target.IsVisible || _target.ActualWidth <= 0 || _target.ActualHeight <= 0)
                return false;

            PresentationSource source = PresentationSource.FromVisual(_window);
            if (source == null || source.CompositionTarget == null)
                return false;

            Rect bounds;
            try
            {
                if (ReferenceEquals(_target, _window))
                {
                    bounds = new Rect(0, 0, _window.ActualWidth, _window.ActualHeight);
                }
                else
                {
                    GeneralTransform transform = _target.TransformToAncestor(_window);
                    bounds = transform.TransformBounds(
                        new Rect(0, 0, _target.ActualWidth, _target.ActualHeight));
                }
            }
            catch (InvalidOperationException)
            {
                // target 尚未接入 window 的视觉树
                return false;
            }
            if (bounds.Width <= 0 || bounds.Height <= 0)
                return false;

            POINT origin = new POINT();
            RECT client;
            if (!NativeMethods.ClientToScreen(_window.Handle, ref origin)
                || !NativeMethods.GetClientRect(_window.Handle, out client))
                return false;

            Matrix toDevice = source.CompositionTarget.TransformToDevice;
            int left = (int)Math.Round(bounds.Left * toDevice.M11);
            int top = (int)Math.Round(bounds.Top * toDevice.M22);
            int right = (int)Math.Round(bounds.Right * toDevice.M11);
            int bottom = (int)Math.Round(bounds.Bottom * toDevice.M22);
            if (left < 0) left = 0;
            if (top < 0) top = 0;
            if (right > client.right) right = client.right;
            if (bottom > client.bottom) bottom = client.bottom;
            if (right <= left || bottom <= top)
                return false;

            x = origin.X + left;
            y = origin.Y + top;
            width = right - left;
            height = bottom - top;
            return true;
        }

        private void ReleaseOverlay()
        {
            if (_overlay == null) return;
            _overlay.Drop -= OnOverlayDrop;
            _overlay.Dispose();
            _overlay = null;
        }

        private void Unhook()
        {
            DetachWindowHook();
            _window.Loaded -= OnWindowLoaded;
            _window.Closed -= OnWindowClosed;
            _window.Activated -= OnWindowActivated;
            _window.LocationChanged -= OnWindowLocationChanged;
            _window.SizeChanged -= OnWindowSizeChanged;
            _window.StateChanged -= OnWindowStateChanged;
            _window.IsVisibleChanged -= OnWindowIsVisibleChanged;
            _window.LayoutUpdated -= OnLayoutUpdated;
            _target.IsVisibleChanged -= OnTargetIsVisibleChanged;
        }
    }
}
