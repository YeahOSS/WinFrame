using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using WinFrame.Interop;
using WinFrame.Native;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace WinFrame
{
    /// <summary>
    /// Shell 拖放落点：目标窗口接收拖放时显示 Shell 拖放图像与描述
    /// （IDropTargetHelper）。观察者式——挂预览事件但不标 Handled、
    /// 不改 Effects，应用自己的拖放处理照常。ShowDragImage=false 时
    /// 完全不调用 helper（图像与描述都不显示）。描述仅在文案/图标变化
    /// 时写入（跨进程 SetData 有开销）。
    /// <see cref="WindowBase"/> 已内置本能力（<c>ShowShellDragImage</c> +
    /// <c>DropDescriptionRequested</c>，见 ShellDrop 分片）；本类供
    /// 非 WindowBase 宿主手动挂接。构造**不设置 AllowDrop**——接收与否
    /// 由调用方按 WPF 习惯决定，未接收拖放时本类无任何 helper 调用。
    /// 事件处理全程兜底捕获异常：本类运行在 OLE 拖放的 COM 边界内，
    /// 异常穿出去会直接终止进程（拖放能力失败绝不能影响拖放本身）。
    /// </summary>
    public sealed class ShellDropTarget : IDisposable
    {
        private readonly Window _target;
        private readonly ShellDropTargetHelper _helper;
        private ComDataObject _data;
        private bool _active;
        private int _lastImageType = int.MinValue;
        private string _lastMessage;
        private string _lastInsert;
        private bool _disposed;

        /// <summary>
        /// 挂接目标窗口：订阅预览拖放事件（**不设置 AllowDrop**——窗口
        /// 接收拖放时事件才会到来）。helper 组件不可用时
        /// IsSupported = false，拖放本身不受影响。
        /// </summary>
        public ShellDropTarget(Window target)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));

            _target = target;
            _helper = ShellDropTargetHelper.TryCreate();
            _target.PreviewDragEnter += OnDragEnter;
            _target.PreviewDragOver += OnDragOver;
            _target.PreviewDragLeave += OnDragLeave;
            _target.PreviewDrop += OnDrop;
            _target.Closed += OnClosed;
        }

        /// <summary>IDropTargetHelper 是否可用（不可用时无图像/描述，拖放照常）。</summary>
        public bool IsSupported => _helper != null;

        /// <summary>false 时完全不调用 helper：不显示图像与描述（默认 true）。</summary>
        public bool ShowDragImage { get; set; } = true;

        /// <summary>
        /// 拖放经过目标时触发：订阅者设置 Message / Insert 自定义描述；
        /// 未订阅时不写描述（沿用系统默认）。
        /// </summary>
        public event EventHandler<ShellDropDescriptionEventArgs> DropDescriptionRequested;

        /// <summary>
        /// 按系统拖放惯例从修饰键推导目标效果：Ctrl+Shift / Alt = 快捷
        /// 方式（Link）、Ctrl = 复制、Shift = 移动；无修饰键时按源端
        /// 允许效果取默认（Copy &gt; Move &gt; Link）。结果与
        /// allowedEffects 求交：不被允许时返回 None（显示禁止放下）。
        /// 调用方在 PreviewDragEnter/Over 设置 e.Effects；请在构造
        /// ShellDropTarget 之前挂接，保证描述图标读到同一份效果。
        /// </summary>
        public static DragDropEffects GetKeyStateEffect(
            DragDropKeyStates keyStates, DragDropEffects allowedEffects)
        {
            bool control = (keyStates & DragDropKeyStates.ControlKey) != 0;
            bool shift = (keyStates & DragDropKeyStates.ShiftKey) != 0;
            bool alt = (keyStates & DragDropKeyStates.AltKey) != 0;

            if (control && shift) return DragDropEffects.Link & allowedEffects;
            if (control) return DragDropEffects.Copy & allowedEffects;
            if (shift) return DragDropEffects.Move & allowedEffects;
            if (alt) return DragDropEffects.Link & allowedEffects;

            if ((allowedEffects & DragDropEffects.Copy) != 0)
                return DragDropEffects.Copy;
            if ((allowedEffects & DragDropEffects.Move) != 0)
                return DragDropEffects.Move;
            if ((allowedEffects & DragDropEffects.Link) != 0)
                return DragDropEffects.Link;
            return DragDropEffects.None;
        }

        /// <summary>
        /// 把描述写进源数据对象（任意来源的数据对象；非 COM 视图返回
        /// false）。message 是**高亮**渲染的格式串：%1 处由 insert 替换
        /// （替换进去的那段为普通字体），如「复制到 %1」+「WinFrame」
        /// → 「<高亮>复制到</高亮> WinFrame」；effect 为 None 时写入无效
        /// 图标（清除描述）。
        /// </summary>
        public static bool SetDropDescription(IDataObject data,
            DragDropEffects effect, string message, string insert)
        {
            ComDataObject com = data as ComDataObject;
            if (com == null) return false;
            int dropEffect = ToDropEffect(effect);
            return ShellDropDescription.TryWrite(com,
                ShellDragDrop.ResolveDropImageType(dropEffect), message, insert);
        }

        /// <summary>清除描述（恢复系统默认）。</summary>
        public static void ClearDropDescription(IDataObject data)
        {
            ComDataObject com = data as ComDataObject;
            if (com == null) return;
            ShellDropDescription.TryWrite(com,
                NativeConstants.DROPIMAGE_INVALID, null, null);
        }

        /// <summary>
        /// 事件参数里的「接收元素」：从命中元素向上取第一个**本地声明**
        /// AllowDrop 的元素——拖放落在接收区内子元素（如 Border 里的
        /// TextBlock）上时，事件源是那个子元素（AllowDrop 是继承属性，
        /// 子元素读到的也是 true），语义上的接收者仍是接收区本身。
        /// 找不到退回命中元素本身。
        /// </summary>
        internal static DependencyObject ResolveDropTarget(DependencyObject source)
        {
            DependencyObject current = source;
            while (current != null)
            {
                if (current is UIElement element
                    && element.ReadLocalValue(UIElement.AllowDropProperty) is bool local
                    && local)
                    return current;
                // 非 Visual（ContentElement 等）没有视觉父，停止上溯
                if (!(current is Visual)) break;
                current = VisualTreeHelper.GetParent(current);
            }
            return source;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _target.PreviewDragEnter -= OnDragEnter;
            _target.PreviewDragOver -= OnDragOver;
            _target.PreviewDragLeave -= OnDragLeave;
            _target.PreviewDrop -= OnDrop;
            _target.Closed -= OnClosed;
            EndSession();
        }

        // WPF DragDropEffects 与 OLE DROPEFFECT 数值一致（Copy=1/
        // Move=2/Link=4）；Scroll 位剔除后归并为 helper 要的单值
        private static int ToDropEffect(DragDropEffects effects)
        {
            return ShellDragDrop.NormalizeDropEffect(
                (int)(effects & ~DragDropEffects.Scroll));
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            try
            {
                if (_disposed || !ShowDragImage || _helper == null) return;
                // 局部拖放：窗口内 AllowDrop 元素之间切换会再次引发
                // DragEnter，此处保持既有会话（拖放窗口不重建、描述不重写）
                if (_active) return;

                ComDataObject data = e.Data as ComDataObject;
                if (data == null) return;
                _data = data;

                POINT point;
                if (!NativeMethods.GetCursorPos(out point)) return;

                _lastImageType = int.MinValue;
                _lastMessage = null;
                _lastInsert = null;
                _active = _helper.DragEnter(
                    new WindowInteropHelper(_target).Handle,
                    _data, point.X, point.Y, ToDropEffect(e.Effects));
            }
            catch (Exception)
            {
            }
        }

        private void OnDragOver(object sender, DragEventArgs e)
        {
            try
            {
                if (_disposed || !_active || _helper == null) return;

                POINT point;
                if (!NativeMethods.GetCursorPos(out point)) return;

                int effect = ToDropEffect(e.Effects);
                UpdateDescription(e, effect);
                _helper.DragOver(point.X, point.Y, effect);
            }
            catch (Exception)
            {
            }
        }

        private void OnDragLeave(object sender, DragEventArgs e)
        {
            try
            {
                if (_disposed) return;

                // 局部拖放：窗口内切换接收区时也会引发 DragLeave——此时
                // 光标仍落在某个 AllowDrop 元素上、左键仍按住（拖动进行中），
                // 保持会话（DragEnter 不重建、描述不重写）。
                // 其余一律结束会话：离开窗口、移到不接收的区域，或禁止
                // 放下/取消（OLE 不发 Drop 直接发 DragLeave，左键已抬起）
                // ——保持会话会让拖放窗口残留或停在原地不跟随光标
                if (_active && _helper != null
                    && ShouldKeepDragLeaveSession(
                        GetCursorZone(new WindowInteropHelper(_target).Handle),
                        e.KeyStates))
                    return;
                EndSession();
            }
            catch (Exception)
            {
            }
        }

        /// <summary>
        /// DragLeave 是否保持拖放会话（局部拖放：窗口内接收区之间切换）。
        /// 判据：光标仍在接收区（AllowDrop 元素）**且左键仍按住**——
        /// 窗口内切换的 DragLeave 来自 WPF 的 OleDragOver，键态是 OLE 的
        /// 真实键态（拖动中含 LeftMouseButton）；禁止放下/取消时 OLE 不发
        /// Drop 而直接调 OleDragLeave，WPF 固定传 0 键态（左键已抬起），
        /// 必须结束会话，否则拖放窗口残留（对照实测 Win10/Win11 均如此，
        /// 与系统版本无关）。不在接收区一律结束：那里没有拖放事件驱动
        /// 拖放窗口，保持会话会让图像停在原地不跟随光标。
        /// </summary>
        internal static bool ShouldKeepDragLeaveSession(
            CursorZone zone, DragDropKeyStates keyStates)
        {
            return zone == CursorZone.DropTarget
                && (keyStates & DragDropKeyStates.LeftMouseButton) != 0;
        }

        private void OnDrop(object sender, DragEventArgs e)
        {
            try
            {
                if (_disposed || !_active || _helper == null) return;

                POINT point;
                if (NativeMethods.GetCursorPos(out point))
                {
                    int effect = ToDropEffect(e.Effects);
                    UpdateDescription(e, effect);
                    // 先结束悬停态再 Drop：helper 的 Drop 之后不应再收到
                    // DragLeave（与系统目标端的调用顺序一致）
                    _helper.DragLeave();
                    _helper.Drop(_data, point.X, point.Y, effect);
                }
                _active = false;
                _data = null;
            }
            catch (Exception)
            {
            }
        }

        private void OnClosed(object sender, EventArgs e)
        {
            try
            {
                Dispose();
            }
            catch (Exception)
            {
            }
        }

        private void UpdateDescription(DragEventArgs e, int dropEffect)
        {
            EventHandler<ShellDropDescriptionEventArgs> handler =
                DropDescriptionRequested;
            if (handler == null || _data == null) return;

            var args = new ShellDropDescriptionEventArgs(e.Data, e.Effects,
                ResolveDropTarget(e.OriginalSource as DependencyObject));
            handler(this, args);

            int imageType = ShellDragDrop.ResolveDropImageType(dropEffect);
            if (imageType == _lastImageType
                && string.Equals(args.Message, _lastMessage)
                && string.Equals(args.Insert, _lastInsert))
                return;

            _lastImageType = imageType;
            _lastMessage = args.Message;
            _lastInsert = args.Insert;
            ShellDropDescription.TryWrite(_data, imageType,
                args.Message, args.Insert);
        }

        private void EndSession()
        {
            if (_active && _helper != null) _helper.DragLeave();
            _active = false;
            _data = null;
        }

        // 光标相对目标窗口的位置：一次取点即判（拖放会话的保持/结束都
        // 只问这一件事）
        internal enum CursorZone
        {
            /// <summary>不在目标窗口之上（含被其它窗口覆盖）</summary>
            Outside,
            /// <summary>在目标窗口内，但不在接收区（AllowDrop 元素）上</summary>
            Inside,
            /// <summary>在目标窗口内的接收区上</summary>
            DropTarget,
        }

        /// <summary>
        /// 取光标相对 hwnd 的位置（静态方法：判定只依赖窗口句柄与光标）。
        /// 用 WindowFromPoint 而不是窗口矩形——光标被其它窗口覆盖时同样
        /// 判为已离开。
        /// </summary>
        internal static CursorZone GetCursorZone(nint hwnd)
        {
            if (hwnd == 0) return CursorZone.Outside;

            POINT point;
            if (!NativeMethods.GetCursorPos(out point)) return CursorZone.Outside;

            nint under = NativeMethods.WindowFromPoint(point);
            if (under == 0) return CursorZone.Outside;
            if (NativeMethods.GetAncestor(under, NativeConstants.GA_ROOT) != hwnd)
                return CursorZone.Outside;

            return IsOverDropTarget(under, point)
                ? CursorZone.DropTarget
                : CursorZone.Inside;
        }

        // 该窗口下、该屏幕点是否落在接收区上：这里按 WPF 的判定语义用
        // 继承的 AllowDrop（接收区内的子元素同样算命中，与 WPF 找目标的
        // 方式一致）；与 ResolveDropTarget 用本地值的用途不同
        private static bool IsOverDropTarget(nint hwnd, POINT point)
        {
            HwndSource source = HwndSource.FromHwnd(hwnd);
            if (source == null || !(source.RootVisual is Visual root)) return false;

            Point client = root.PointFromScreen(new Point(point.X, point.Y));
            HitTestResult hit = VisualTreeHelper.HitTest(root, client);
            DependencyObject current = hit == null ? null : hit.VisualHit;
            while (current != null)
            {
                if (current is UIElement element && element.AllowDrop) return true;
                if (!(current is Visual)) return false;
                current = VisualTreeHelper.GetParent(current);
            }
            return false;
        }
    }
}
