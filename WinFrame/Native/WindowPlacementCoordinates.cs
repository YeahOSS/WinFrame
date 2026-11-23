using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame.Native
{
    /// <summary>
    /// WINDOWPLACEMENT 与屏幕坐标的换算。坐标单位随 WS_EX_TOOLWINDOW 位
    /// 变化：普通顶层窗口=工作区坐标（原点=所在显示器工作区左上角），
    /// 工具窗=屏幕坐标；其余几何 API（GetWindowRect/SetWindowPos/
    /// MONITORINFO）一律屏幕坐标，跨界读写都要经这里换算。偏移 =
    /// rcWork 原点 - rcMonitor 原点：任务栏在左/顶时非零（任务栏厚度），
    /// 在右/底时为 0。
    /// </summary>
    internal static class WindowPlacementCoordinates
    {
        /// <summary>窗口是否带工具窗样式位（决定 placement 的坐标单位）。</summary>
        internal static bool IsToolWindow(nint hwnd)
            => ((int)NativeMethods.GetWindowLongPtr(hwnd, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0;

        /// <summary>工作区坐标 → 屏幕坐标（工具窗原样返回）。</summary>
        internal static RECT WorkspaceToScreen(RECT rc, bool toolWindow, int workDx, int workDy)
        {
            if (toolWindow) return rc;
            rc.left += workDx;
            rc.top += workDy;
            rc.right += workDx;
            rc.bottom += workDy;
            return rc;
        }

        /// <summary>屏幕坐标 → 工作区坐标（<see cref="WorkspaceToScreen"/> 的逆）。</summary>
        internal static RECT ScreenToWorkspace(RECT rc, bool toolWindow, int workDx, int workDy)
        {
            if (toolWindow) return rc;
            rc.left -= workDx;
            rc.top -= workDy;
            rc.right -= workDx;
            rc.bottom -= workDy;
            return rc;
        }
    }
}
