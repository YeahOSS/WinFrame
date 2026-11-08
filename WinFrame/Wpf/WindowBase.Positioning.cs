using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using WinFrame.Interop;

namespace WinFrame
{
    // 启动定位修正：WPF 在首个 DWM 帧前按系统度量居中（混 DPI 下缩放基准错误，
    // 见 dotnet/wpf#4127）；HWND 就绪后按目标显示器物理像素修正一次，Loaded 再终修一次。
    // 边界：最大化/全屏几何时不修正——最大化摆位归系统（WS_MAXIMIZE），全屏还原
    // 矩形归 FullScreen 分片；首修在 EnterFullScreen 之前执行，退出全屏落回居中位。
    public abstract partial class WindowBase
    {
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

                if (!TryGetMonitorWorkArea(
                        NativeMethods.MonitorFromWindow(owner, NativeConstants.MONITOR_DEFAULTTONEAREST),
                        out workArea))
                {
                    return false;
                }

                if (Owner != null && Owner.WindowState == WindowState.Normal)
                    return NativeMethods.GetWindowRect(owner, out container);

                container = workArea;
                return true;
            }

            nint screenMonitor;
            if (owner != IntPtr.Zero)
            {
                screenMonitor = NativeMethods.MonitorFromWindow(
                    owner, NativeConstants.MONITOR_DEFAULTTONEAREST);
            }
            else if (NativeMethods.GetCursorPos(out POINT cursor))
            {
                screenMonitor = NativeMethods.MonitorFromPoint(
                    cursor, NativeConstants.MONITOR_DEFAULTTONEAREST);
            }
            else
            {
                return false;
            }

            if (!TryGetMonitorWorkArea(screenMonitor, out workArea))
                return false;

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

        private static bool TryGetMonitorWorkArea(nint monitor, out RECT workArea)
        {
            workArea = default;
            if (monitor == 0)
                return false;

            var monitorInfo = new MONITORINFO
            {
                cbSize = (uint)Marshal.SizeOf(typeof(MONITORINFO)),
            };
            if (!NativeMethods.GetMonitorInfo(monitor, ref monitorInfo))
                return false;

            workArea = monitorInfo.rcWork;
            return true;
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
