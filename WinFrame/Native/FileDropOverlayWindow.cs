using System;
using System.Runtime.InteropServices;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>热区覆盖窗收到文件拖放的处理器：坐标为发送方主窗客户区物理像素。</summary>
    internal delegate void FileDropOverlayDropHandler(string[] files, int clientX, int clientY);

    /// <summary>
    /// 文件拖放热区覆盖窗：独立顶层无边框窗口，不注册 OLE 目标、只
    /// DragAcceptFiles。主窗保留 OLE 目标（控件级拖放可用）时，热区另开
    /// 此窗才能由 OLE 默认目标投递 WM_DROPFILES——OLE 注册位按命中窗口
    /// 及其祖先/owner 链判定：子 HWND 与原生 owner 都指向主窗的 OLE
    /// 目标，必须独立顶层且不设原生 owner（实测 Win11 26100，设 owner
    /// 时 Explorer 拖放被主窗目标接管、收不到 WM_DROPFILES）。
    /// 外观上 layered alpha=1 视觉不可见；WndProc 对 WM_NCHITTEST 返回
    /// HTTRANSPARENT：普通点击穿透到同线程主窗控件与激活都落到主窗
    /// （不设 NOACTIVATE——实测置 NOACTIVATE 会阻止穿透点击激活主窗）；
    /// 拖动命中不走 hit-test，仍落本窗（实测 Win11 26100）。
    /// </summary>
    internal sealed class FileDropOverlayWindow : IDisposable
    {
        private const string WindowClassName = "WinFrame.FileDropOverlay";
        // 视觉不可见但保持可命中：alpha=0 会被 WindowFromPoint 穿透（实测）
        private const byte InvisibleAlpha = 1;

        private static readonly object ClassLock = new object();
        private static bool _classRegistered;
        // 类窗口过程只存原生函数指针，委托必须保活
        private static readonly WindowProcDelegate WndProcDelegate = WndProc;

        private nint _hwnd;
        private nint _ownerHwnd;
        private GCHandle _selfHandle;
        private bool _allowElevated = true;
        private bool _elevatedAllowed;
        private bool _visible;
        private int _x;
        private int _y;
        private int _width;
        private int _height;

        private FileDropOverlayWindow()
        {
        }

        internal nint Handle => _hwnd;

        /// <summary>
        /// 提权进程是否放行本覆盖窗的三条拖放消息（WM_DROPFILES /
        /// WM_COPYGLOBALDATA / WM_COPYDATA），默认 true。仅提权进程生效；
        /// 放行只针对覆盖窗，不碰主窗。
        /// </summary>
        internal bool AllowElevatedFileDrop
        {
            get => _allowElevated;
            set
            {
                _allowElevated = value;
                ApplyElevatedFilter();
            }
        }

        /// <summary>收到 WM_DROPFILES 时触发（HDROP 已释放；坐标为发送方主窗客户区物理像素）。</summary>
        internal event FileDropOverlayDropHandler Drop;

        /// <summary>
        /// 以 ownerHwnd 为 owner 创建覆盖窗（隐藏）；失败返回 null（调用方
        /// 静默降级）。窗口类在进程内首次调用时注册。
        /// </summary>
        internal static FileDropOverlayWindow TryCreate(nint ownerHwnd)
        {
            if (ownerHwnd == 0 || !EnsureWindowClass()) return null;

            uint exStyle = unchecked((uint)(
                NativeConstants.WS_EX_LAYERED
                | NativeConstants.WS_EX_TOOLWINDOW));
            // 不传 ownerHwnd 作原生 owner：OLE 命中查找沿 GetParent/owner 链
            // 找到带 OLE 目标的主窗， Explorer 拖放会被主窗目标接管、收不到
            // WM_DROPFILES（实测 Win11 26100；设 owner 时 OLE 落在主窗上）。
            // 层级改由 SetBounds/BringAbove 手动插到主窗紧邻上方
            nint hwnd = NativeMethods.CreateWindowEx(
                exStyle, WindowClassName, null, unchecked((uint)NativeConstants.WS_POPUP),
                0, 0, 0, 0, 0, 0, NativeMethods.GetModuleHandle(null), 0);
            if (hwnd == 0) return null;

            var window = new FileDropOverlayWindow
            {
                _hwnd = hwnd,
                _ownerHwnd = ownerHwnd,
            };
            window._selfHandle = GCHandle.Alloc(window);
            NativeMethods.SetWindowLongPtr(
                hwnd, NativeConstants.GWLP_USERDATA, GCHandle.ToIntPtr(window._selfHandle));
            NativeMethods.SetLayeredWindowAttributes(
                hwnd, 0, InvisibleAlpha, NativeConstants.LWA_ALPHA);
            // 置 WS_EX_ACCEPTFILES：默认拖放目标据此在 drop 时投递 WM_DROPFILES
            Win32FileDrop.AcceptFiles(hwnd, true);
            window.ApplyElevatedFilter();
            return window;
        }

        /// <summary>移到屏幕物理像素矩形并显示（隐藏时首次调用即显示）；矩形不变时跳过。</summary>
        internal void SetBounds(int x, int y, int width, int height)
        {
            if (_hwnd == 0 || width <= 0 || height <= 0)
            {
                Hide();
                return;
            }
            if (_visible && x == _x && y == _y && width == _width && height == _height)
                return;
            // 插到主窗紧邻上方（无原生 owner，层级靠 SetWindowPos 维护）
            if (!NativeMethods.SetWindowPos(_hwnd, GetInsertAfterAboveOwner(), x, y, width, height,
                    NativeConstants.SWP_NOACTIVATE
                    | NativeConstants.SWP_SHOWWINDOW))
                return;
            _x = x;
            _y = y;
            _width = width;
            _height = height;
            _visible = true;
        }

        /// <summary>
        /// 重新插到主窗紧邻上方（主窗激活后 z 序置顶会盖住独立覆盖窗；
        /// WPF 层在主窗 Activated 时调用）。不可见/未创建时无操作。
        /// </summary>
        internal void BringAbove()
        {
            if (_hwnd == 0 || !_visible) return;
            NativeMethods.SetWindowPos(_hwnd, GetInsertAfterAboveOwner(), 0, 0, 0, 0,
                NativeConstants.SWP_NOMOVE
                | NativeConstants.SWP_NOSIZE
                | NativeConstants.SWP_NOACTIVATE);
        }

        // SetWindowPos 的 hWndInsertAfter 把窗口插在指定窗口之后（z 序下方）：
        // 要放到主窗上方，须插到主窗的上一个 z 序邻居之后（无邻居=HWND_TOP 0）。
        // 主窗在 topmost 带且无邻居时改用 HWND_TOPMOST（否则会掉出 topmost 带）
        private nint GetInsertAfterAboveOwner()
        {
            nint aboveOwner = NativeMethods.GetWindow(_ownerHwnd, NativeConstants.GW_HWNDPREV);
            // 覆盖窗已紧邻主窗上方时，主窗的上方邻居就是覆盖窗自己
            //（隐藏也不移出 z 序链）；传自身给 SetWindowPos 会失败，继续往上取
            int guard = 0;
            while (aboveOwner == _hwnd && guard++ < 64)
                aboveOwner = NativeMethods.GetWindow(aboveOwner, NativeConstants.GW_HWNDPREV);
            if (aboveOwner == 0)
            {
                nint exStyle = NativeMethods.GetWindowLongPtr(_ownerHwnd, NativeConstants.GWL_EXSTYLE);
                if ((exStyle & NativeConstants.WS_EX_TOPMOST) != 0)
                    return NativeConstants.HWND_TOPMOST;
            }
            return aboveOwner;
        }

        /// <summary>隐藏（不销毁；窗口隐藏后不再收到拖放，源端命中落到下层窗口）。</summary>
        internal void Hide()
        {
            if (_hwnd == 0 || !_visible) return;
            NativeMethods.SetWindowPos(_hwnd, 0, 0, 0, 0, 0,
                NativeConstants.SWP_NOMOVE
                | NativeConstants.SWP_NOSIZE
                | NativeConstants.SWP_NOZORDER
                | NativeConstants.SWP_NOACTIVATE
                | NativeConstants.SWP_HIDEWINDOW);
            _visible = false;
        }

        public void Dispose()
        {
            if (_hwnd == 0) return;
            nint hwnd = _hwnd;
            _hwnd = 0;
            Drop = null;
            Win32FileDrop.AcceptFiles(hwnd, false);
            NativeMethods.SetWindowLongPtr(hwnd, NativeConstants.GWLP_USERDATA, 0);
            NativeMethods.DestroyWindow(hwnd);
            if (_selfHandle.IsAllocated)
                _selfHandle.Free();
        }

        private void ApplyElevatedFilter()
        {
            bool shouldAllow = _allowElevated && ProcessElevation.IsElevated;
            if (shouldAllow)
            {
                if (_elevatedAllowed || _hwnd == 0) return;
                if (WindowMessageFilter.AllowAll(_hwnd, Win32FileDrop.ElevatedMessages))
                    _elevatedAllowed = true;
                return;
            }
            if (!_elevatedAllowed) return;
            WindowMessageFilter.RevokeAll(_hwnd, Win32FileDrop.ElevatedMessages);
            _elevatedAllowed = false;
        }

        private nint HandleDropFiles(nint hdrop)
        {
            int count = Win32FileDrop.GetFileCount(hdrop);
            var files = count > 0 ? new string[count] : new string[0];
            for (int i = 0; i < count; i++)
                files[i] = Win32FileDrop.GetFile(hdrop, i) ?? string.Empty;

            // pt 是覆盖窗客户区物理像素。HTTRANSPARENT 下 DragQueryPoint 的
            // fNC 实测返回 FALSE（不可靠），落点区域由热区矩形本身决定，
            // 忽略返回值直接按客户区坐标处理
            Win32FileDrop.QueryPoint(hdrop, out POINT point);
            Win32FileDrop.Finish(hdrop);

            // 覆盖窗客户区 → 屏幕 → 主窗客户区（与 WindowBase Win32 路径
            // 的落点口径一致：主窗客户区物理像素，WPF 层再转 DIP）
            if (NativeMethods.ClientToScreen(_hwnd, ref point)
                && NativeMethods.ScreenToClient(_ownerHwnd, ref point))
            {
                Drop?.Invoke(files, point.X, point.Y);
            }
            return 0;
        }

        private static FileDropOverlayWindow FromHandle(nint hwnd)
        {
            nint userData = NativeMethods.GetWindowLongPtr(hwnd, NativeConstants.GWLP_USERDATA);
            if (userData == 0) return null;
            return GCHandle.FromIntPtr(userData).Target as FileDropOverlayWindow;
        }

        private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
        {
            switch (msg)
            {
                case NativeConstants.WM_NCHITTEST:
                    // 普通点击/鼠标消息穿透到同线程下层主窗（覆盖窗不承载交互）
                    return (nint)NativeConstants.HTTRANSPARENT;

                case NativeConstants.WM_ERASEBKGND:
                    return 1;

                case NativeConstants.WM_DROPFILES:
                    FileDropOverlayWindow instance = FromHandle(hwnd);
                    if (instance != null)
                        return instance.HandleDropFiles(wParam);
                    // 实例已释放的异常路径：HDROP 仍须释放一次
                    Win32FileDrop.Finish(wParam);
                    return 0;
            }
            return NativeMethods.DefWindowProc(hwnd, msg, wParam, lParam);
        }

        private static bool EnsureWindowClass()
        {
            if (_classRegistered) return true;
            lock (ClassLock)
            {
                if (_classRegistered) return true;
                var windowClass = new WNDCLASSEX
                {
                    cbSize = (uint)Marshal.SizeOf(typeof(WNDCLASSEX)),
                    lpfnWndProc = Marshal.GetFunctionPointerForDelegate(WndProcDelegate),
                    hInstance = NativeMethods.GetModuleHandle(null),
                    lpszClassName = WindowClassName,
                };
                if (NativeMethods.RegisterClassEx(ref windowClass) == 0)
                    return false;
                _classRegistered = true;
                return true;
            }
        }
    }
}
