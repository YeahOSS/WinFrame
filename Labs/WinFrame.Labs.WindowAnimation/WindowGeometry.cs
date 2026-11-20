using System;
using System.Runtime.InteropServices;

namespace WinFrame.Labs.WindowAnimation
{
    /// <summary>
    /// 窗口几何查询。几何过渡的起止矩形一律取自系统——这些量由系统按当前
    /// 显示器与窗口状态定义，自己推算会在细节上对不齐。
    /// </summary>
    internal static class WindowGeometry
    {
        internal static bool TryGetWindowBounds(nint hwnd, out NativeApi.RECT bounds)
            => NativeApi.GetWindowRect(hwnd, out bounds);

        /// <summary>
        /// 最小化过渡的目标矩形：任务栏上、与窗口位置对应的那一小块。
        ///
        /// 任务栏**按钮**矩形没有公开 API（Win11 任务栏重写后按钮连 HWND 都没有），
        /// 故按任务栏几何近似——落在任务栏方向上对应位置，不保证精确压在按钮上。
        /// </summary>
        internal static bool TryGetMinimizeTarget(nint hwnd, int buttonSize, out NativeApi.RECT target)
        {
            target = default;

            NativeApi.RECT window;
            if (!NativeApi.GetWindowRect(hwnd, out window))
                return false;

            nint monitor = NativeApi.MonitorFromWindow(hwnd, NativeApi.MONITOR_DEFAULTTONEAREST);
            if (monitor == 0)
                return false;

            var mi = new NativeApi.MONITORINFO
            {
                cbSize = (uint)Marshal.SizeOf(typeof(NativeApi.MONITORINFO)),
            };
            if (!NativeApi.GetMonitorInfo(monitor, ref mi))
                return false;

            NativeApi.RECT taskbar;
            if (!TryGetTaskbarBounds(mi, out taskbar))
                return false;

            bool horizontal = taskbar.right - taskbar.left >= taskbar.bottom - taskbar.top;
            int half = buttonSize / 2;
            int cx;
            int cy;

            if (horizontal)
            {
                cx = Clamp((window.left + window.right) / 2, taskbar.left + half, taskbar.right - half);
                cy = taskbar.top <= mi.rcMonitor.top ? taskbar.bottom - half : taskbar.top + half;
            }
            else
            {
                cy = Clamp((window.top + window.bottom) / 2, taskbar.top + half, taskbar.bottom - half);
                cx = taskbar.left <= mi.rcMonitor.left ? taskbar.right - half : taskbar.left + half;
            }

            target = new NativeApi.RECT
            {
                left = cx - half,
                top = cy - half,
                right = cx + half,
                bottom = cy + half,
            };
            return true;
        }

        // 指定显示器上的任务栏：主屏 Shell_TrayWnd、副屏 Shell_SecondaryTrayWnd
        //（副屏可能有多个，按所在显示器匹配）
        private static bool TryGetTaskbarBounds(NativeApi.MONITORINFO monitor, out NativeApi.RECT bounds)
        {
            bounds = default;

            nint tray = NativeApi.FindWindow("Shell_TrayWnd", null);
            if (tray != 0 && NativeApi.GetWindowRect(tray, out bounds) && IsOnMonitor(bounds, monitor))
                return true;

            nint secondary = 0;
            while ((secondary = NativeApi.FindWindowEx(0, secondary, "Shell_SecondaryTrayWnd", null)) != 0)
            {
                NativeApi.RECT candidate;
                if (NativeApi.GetWindowRect(secondary, out candidate) && IsOnMonitor(candidate, monitor))
                {
                    bounds = candidate;
                    return true;
                }
            }

            return false;
        }

        private static bool IsOnMonitor(NativeApi.RECT rect, NativeApi.MONITORINFO monitor)
        {
            int cx = (rect.left + rect.right) / 2;
            int cy = (rect.top + rect.bottom) / 2;

            return cx >= monitor.rcMonitor.left && cx < monitor.rcMonitor.right &&
                   cy >= monitor.rcMonitor.top && cy < monitor.rcMonitor.bottom;
        }

        private static int Clamp(int value, int min, int max)
            => value < min ? min : (value > max ? max : value);
    }
}