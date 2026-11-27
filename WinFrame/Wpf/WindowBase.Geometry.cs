using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using WinFrame.Interop;
using WinFrame.Native;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    /// <summary>
    /// 几何与定位的单一分片：屏幕矩形读取（窗口/客户区，客户区含 RTL 归一）、
    /// 按「即将生效位置」取目标显示器、启动居中（CenterScreen/CenterOwner）。
    /// 三者同属「窗口在哪、多大」的语义（原为 Geometry / TargetMonitor /
    /// StartupPositioning 三个分片）。
    ///
    /// 客户区矩形必须按两极取小/取大：FlowDirection=RightToLeft 时 WPF 给
    /// HWND 置 WS_EX_LAYOUTRTL，客户区坐标原点跑到**右上角**，
    /// ClientToScreen(0,0) 给的是右缘、ClientToScreen(W,H) 给的是左缘——直接
    /// 当成 left/top 与 right/bottom 会得到倒装矩形（实测
    /// inner=[651,160 169,476]），所有「点在矩形内」的判断随之落空。
    /// </summary>
    public abstract partial class WindowBase
    {
        // ── 屏幕矩形 ──

        /// <summary>窗口矩形（屏幕物理像素）。</summary>
        private protected bool TryGetWindowScreenRect(out RECT bounds)
        {
            bounds = default(RECT);
            return _hwnd != 0 && NativeMethods.GetWindowRect(_hwnd, out bounds);
        }

        /// <summary>
        /// 客户区矩形（屏幕物理像素，RTL 归一）。比窗口矩形少一圈隐形
        /// resize 边框（自绘 chrome 窗口）或原生标题栏+边框（SystemWindow）。
        /// </summary>
        private protected bool TryGetClientScreenRect(out RECT bounds)
        {
            bounds = default(RECT);
            if (_hwnd == 0 || !NativeMethods.GetClientRect(_hwnd, out RECT inner))
                return false;

            var corner0 = new POINT { X = inner.left, Y = inner.top };
            var corner1 = new POINT { X = inner.right, Y = inner.bottom };
            NativeMethods.ClientToScreen(_hwnd, ref corner0);
            NativeMethods.ClientToScreen(_hwnd, ref corner1);
            bounds = new RECT
            {
                left = Math.Min(corner0.X, corner1.X),
                top = Math.Min(corner0.Y, corner1.Y),
                right = Math.Max(corner0.X, corner1.X),
                bottom = Math.Max(corner0.Y, corner1.Y),
            };
            return true;
        }

        // ── 目标显示器 ──
        // WM_GETMINMAXINFO / WM_NCCALCSIZE 都在窗口移动**之前**到达，此刻按
        // 窗口句柄取显示器（MonitorFromWindow）拿到的还是旧屏：跨屏最大化时
        // 最大化矩形与客户区便按旧屏工作区算，窗口落不回目标屏（实测
        // Win+Shift 跨屏后客户区仍是原屏尺寸）。基座在 WM_WINDOWPOSCHANGING
        // 记下目标矩形，子类几何计算改按它取显示器即可。

        private WINDOWPOS _pendingWindowPos;
        private bool _hasPendingWindowPos;

        /// <summary>
        /// WM_WINDOWPOSCHANGING 的可改写钩子（lParam=`WINDOWPOS*`）：子类在此
        /// 修正「即将生效」的目标矩形。默认不改。
        /// </summary>
        private protected virtual void OnWindowPosChanging(nint lParam)
        {
        }

        // WndProc 的 WM_WINDOWPOSCHANGING 分支调用
        private void RecordPendingWindowPos(nint lParam)
        {
            _pendingWindowPos = (WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(WINDOWPOS));
            _hasPendingWindowPos = true;
        }

        /// <summary>
        /// 窗口「即将生效」位置所在显示器的显示器矩形与工作区。给
        /// WM_GETMINMAXINFO / WM_NCCALCSIZE 这类**先于移动**到达的消息用。
        /// </summary>
        private protected bool TryGetTargetMonitorBounds(out RECT monitorBounds, out RECT workArea)
        {
            monitorBounds = default(RECT);
            workArea = default(RECT);
            if (_hwnd == 0)
                return false;
            return MonitorArea.TryGetBoundsAtRect(GetTargetWindowRect(), out monitorBounds, out workArea);
        }

        // 目标矩形：WINDOWPOS 的 x/y 受 SWP_NOMOVE、cx/cy 受 SWP_NOSIZE
        // 约束，置位的分量无意义，按窗口当前值补
        private RECT GetTargetWindowRect()
        {
            NativeMethods.GetWindowRect(_hwnd, out RECT current);
            if (!_hasPendingWindowPos)
                return current;

            uint flags = _pendingWindowPos.flags;
            int left = (flags & SWP_NOMOVE) == 0 ? _pendingWindowPos.x : current.left;
            int top = (flags & SWP_NOMOVE) == 0 ? _pendingWindowPos.y : current.top;
            int width = (flags & SWP_NOSIZE) == 0
                ? _pendingWindowPos.cx
                : current.right - current.left;
            int height = (flags & SWP_NOSIZE) == 0
                ? _pendingWindowPos.cy
                : current.bottom - current.top;

            return new RECT { left = left, top = top, right = left + width, bottom = top + height };
        }

        // ── 启动定位（CenterScreen / CenterOwner）──
        // WPF 在首个 DWM 帧前按系统度量居中（混 DPI 下缩放基准错误，
        // 见 dotnet/wpf#4127）；HWND 就绪后按目标显示器物理像素修正一次，
        // Loaded 再终修一次。边界：最大化/全屏几何时不修正——最大化摆位归
        // 系统（WS_MAXIMIZE），全屏还原矩形归 FullScreen 分片；首修在
        // EnterFullScreen 之前执行，退出全屏落回居中位。

        private void BeginStartupPositionCorrection()
        {
            if (WindowStartupLocation == WindowStartupLocation.Manual)
            {
                return;
            }

            ApplyStartupPosition(true);
            Loaded += OnStartupPositionLoaded;
        }

        private void OnStartupPositionLoaded(object sender, RoutedEventArgs e)
        {
            ApplyStartupPosition(false);
            EndStartupPositionCorrection();
        }

        private void EndStartupPositionCorrection()
        {
            Loaded -= OnStartupPositionLoaded;
        }

        /// <summary>
        /// 重新应用启动定位（CenterScreen/CenterOwner）：窗口尺寸在加载后
        /// 又被改写时（SizeToContent 的 NC 修正会改窗口高度）需要重新居中
        /// ——WPF 的启动定位只在显示时算一次，尺寸变了位置不会跟着走。
        /// Manual 不介入；最大化/全屏由 <see cref="ApplyStartupPosition"/>
        /// 自身早退。
        /// </summary>
        private protected void ReapplyStartupPosition()
        {
            if (WindowStartupLocation == WindowStartupLocation.Manual)
                return;
            ApplyStartupPosition(false);
        }

        private void ApplyStartupPosition(bool synchronizeDpi)
        {
            // 最大化/全屏几何不归居中管：挪动会破坏其摆放/还原矩形
            if (WindowState != WindowState.Normal || _isFullScreenApplied)
            {
                return;
            }

            if (!NativeMethods.GetWindowRect(_hwnd, out RECT windowBounds)
                || !TryGetCenteringGeometry(out RECT container, out RECT workArea))
            {
                return;
            }

            int width = windowBounds.right - windowBounds.left;
            int height = windowBounds.bottom - windowBounds.top;
            // 居中参照容器，再夹回工作区（CenterScreen 时二者同矩形，夹取为 no-op）
            int x = ConstrainCoordinate(
                CenterCoordinate(container.left, container.right, width),
                workArea.left, workArea.right, width);
            int y = ConstrainCoordinate(
                CenterCoordinate(container.top, container.bottom, height),
                workArea.top, workArea.bottom, height);
            SetStartupPosition(windowBounds, x, y, synchronizeDpi);
        }

        // 定居中参照与夹取边界：
        // CenterOwner 且 owner 普通态 → 参照 owner 矩形，边界为其显示器工作区；
        // CenterOwner 但 owner 最小化/最大化 → 退化为屏幕居中（以 owner 所在显示器为基准）；
        // CenterScreen → owner 存在时以 owner 所在显示器为基准，否则按光标所在显示器。
        private bool TryGetCenteringGeometry(out RECT container, out RECT workArea)
        {
            container = default;
            workArea = default;
            var owner = new WindowInteropHelper(this).Owner;

            if (WindowStartupLocation == WindowStartupLocation.CenterOwner)
            {
                if (owner == IntPtr.Zero)
                    return false;

                if (!MonitorArea.TryGetWorkArea(owner, out workArea))
                    return false;

                if (Owner != null && Owner.WindowState == WindowState.Normal)
                    return NativeMethods.GetWindowRect(owner, out container);

                container = workArea;
                return true;
            }

            if (owner != IntPtr.Zero)
            {
                if (!MonitorArea.TryGetWorkArea(owner, out workArea))
                    return false;
            }
            else if (NativeMethods.GetCursorPos(out POINT cursor))
            {
                if (!MonitorArea.TryGetWorkAreaAtPoint(cursor, out workArea))
                    return false;
            }
            else
            {
                return false;
            }

            container = workArea;
            return true;
        }

        private void SetStartupPosition(RECT windowBounds, int x, int y, bool synchronizeDpi)
        {
            if (windowBounds.left == x && windowBounds.top == y)
                return;

            var flags = NativeConstants.SWP_NOZORDER | NativeConstants.SWP_NOACTIVATE;

            if (!synchronizeDpi)
            {
                NativeMethods.SetWindowPos(_hwnd, 0, x, y, 0, 0, flags | NativeConstants.SWP_NOSIZE);
                return;
            }

            int width = windowBounds.right - windowBounds.left;
            int height = windowBounds.bottom - windowBounds.top;

            // 混 DPI 微移：第一记物理像素偏移逼 WPF 采用目标显示器 DPI，
            // 第二记才写精确矩形（dotnet/wpf#4127 绕行）
            NativeMethods.SetWindowPos(_hwnd, 0, x + 1, y, Math.Max(1, width - 1), height, flags);
            NativeMethods.SetWindowPos(_hwnd, 0, x, y, width, height, flags);
        }

        private static int CenterCoordinate(int start, int end, int length)
        {
            return (int)Math.Round(
                start + (end - start - length) / 2.0,
                MidpointRounding.AwayFromZero);
        }

        private static int ConstrainCoordinate(int coordinate, int start, int end, int length)
        {
            return Math.Max(start, Math.Min(coordinate, end - length));
        }
    }
}
