using System.Runtime.InteropServices;
using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame.Native
{
    /// <summary>
    /// 显示器度量读取：窗口/屏幕点 → 显示器矩形与工作区（屏幕坐标、
    /// 物理像素）。MonitorFromWindow + GetMonitorInfo 的样板收口，
    /// 供基座分片与窗口类型共用。
    /// </summary>
    internal static class MonitorArea
    {
        /// <summary>窗口所在显示器的工作区（不含任务栏区域）。</summary>
        internal static bool TryGetWorkArea(nint hwnd, out RECT workArea)
        {
            RECT monitorBounds;
            return TryGetBounds(hwnd, out monitorBounds, out workArea);
        }

        /// <summary>屏幕点所在显示器的工作区。</summary>
        internal static bool TryGetWorkAreaAtPoint(POINT screenPoint, out RECT workArea)
        {
            RECT monitorBounds;
            return TryGet(
                NativeMethods.MonitorFromPoint(screenPoint, MONITOR_DEFAULTTONEAREST),
                out monitorBounds, out workArea);
        }

        /// <summary>窗口所在显示器的显示器矩形与工作区（任务栏在左/顶时两者原点不同）。</summary>
        internal static bool TryGetBounds(nint hwnd, out RECT monitorBounds, out RECT workArea)
            => TryGet(
                NativeMethods.MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST),
                out monitorBounds, out workArea);

        /// <summary>
        /// 指定矩形所在显示器的显示器矩形与工作区。窗口矩形尚未更新时
        /// （WM_GETMINMAXINFO / WM_NCCALCSIZE 期间）须按**目标矩形**取显示器，
        /// 此处给的正是目标矩形。
        /// </summary>
        internal static bool TryGetBoundsAtRect(RECT windowRect, out RECT monitorBounds, out RECT workArea)
            => TryGet(
                NativeMethods.MonitorFromRect(ref windowRect, MONITOR_DEFAULTTONEAREST),
                out monitorBounds, out workArea);

        private static bool TryGet(nint monitor, out RECT monitorBounds, out RECT workArea)
        {
            monitorBounds = default(RECT);
            workArea = default(RECT);
            if (monitor == 0)
                return false;

            var info = new MONITORINFO
            {
                cbSize = (uint)Marshal.SizeOf(typeof(MONITORINFO)),
            };
            if (!NativeMethods.GetMonitorInfo(monitor, ref info))
                return false;

            monitorBounds = info.rcMonitor;
            workArea = info.rcWork;
            return true;
        }
    }
}
