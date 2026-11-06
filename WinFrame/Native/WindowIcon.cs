using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame.Native
{
    /// <summary>
    /// 窗口图标句柄解析（WM_GETICON / 类图标链）。链序按官方 Remarks
    /// 推荐：WM_GETICON 返回 0 → GetClassLongPtr 类图标 → LoadIcon 兜底
    /// （前三级由 <see cref="GetIconHandle"/> 返回，兜底单独取）。
    /// 返回的句柄均为共享/非拥有句柄，勿销毁。
    /// </summary>
    internal static class WindowIcon
    {
        /// <summary>
        /// 取窗口小图标句柄（标题栏显示用）。链：WM_GETICON(ICON_SMALL2,
        /// dpi) → GCLP_HICONSM → GCLP_HICON；全空返回 0。
        /// WM_GETICON 的 lParam=被取图标的 DPI（查询方按目标 DPI 要图标，
        /// 应答方可按 DPI 返不同图标），传调用方给的 dpi。
        /// </summary>
        internal static nint GetIconHandle(nint hwnd, uint dpi)
        {
            nint icon = NativeMethods.SendMessage(
                hwnd, WM_GETICON, (nint)ICON_SMALL2, (nint)dpi);
            if (icon != 0) return icon;

            icon = NativeMethods.GetClassLongPtr(hwnd, GCLP_HICONSM);
            if (icon != 0) return icon;

            return NativeMethods.GetClassLongPtr(hwnd, GCLP_HICON);
        }

        /// <summary>系统默认应用图标（共享句柄，勿销毁）。</summary>
        internal static nint GetDefaultAppIcon()
            => NativeMethods.LoadIcon(0, (nint)IDI_APPLICATION);
    }
}
