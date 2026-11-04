using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>DWM 窗口能力封装。</summary>
    internal static class DwmWindow
    {
        /// <summary>DWM 合成是否可用（Win8+ 恒开，远程会话/服务进程例外）。</summary>
        internal static bool IsCompositionEnabled()
        {
            return NativeMethods.DwmIsCompositionEnabled(out var enabled) >= 0 && enabled;
        }

        /// <summary>
        /// 设置沉浸式深色标题栏。正式属性值 20（Win10 20H1+）；Win10 1809–1909
        /// 用旧值 19；1809 之前无此能力，直接跳过。
        /// 返回 true = 设置后需要补 NC 刷新（<see cref="RefreshNcTitleBar"/>）：
        /// Win10 全系设置后不自动重绘（21H2 实测仍如此），Win11 起才自动重绘；
        /// 确切分界未严格测定，暂按 Win11（build 22000）划线。
        /// </summary>
        internal static bool ApplyDarkMode(nint hwnd, bool useDark)
        {
            uint build = OsInfo.BuildNumber;
            if (build < 17763) return false;

            int attribute = build < 19041
                ? NativeConstants.DWMWA_USE_IMMERSIVE_DARK_MODE_LEGACY
                : NativeConstants.DWMWA_USE_IMMERSIVE_DARK_MODE;
            var value = useDark ? 1 : 0;
            _ = NativeMethods.DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
            return !OsInfo.IsWin11OrNewer;
        }

        /// <summary>
        /// 强制标题栏重绘：WM_NCACTIVATE 按当前激活态翻转一次。
        /// Win10 设置深色后不自动重绘，需此补偿；
        /// 比 SetWindowPos(SWP_FRAMECHANGED) 轻（不触发整个非客户区重算）。
        /// </summary>
        internal static void RefreshNcTitleBar(nint hwnd)
        {
            bool isActive = NativeMethods.GetActiveWindow() == hwnd;
            NativeMethods.SendMessage(hwnd, NativeConstants.WM_NCACTIVATE, isActive ? 0 : 1, 0);
            NativeMethods.SendMessage(hwnd, NativeConstants.WM_NCACTIVATE, isActive ? 1 : 0, 0);
        }

        /// <summary>
        /// 设置窗口圆角偏好。Win11 起有效，Win10 上静默跳过（返回 false）。
        /// </summary>
        internal static bool ApplyCornerPreference(nint hwnd, DwmCornerPreference preference)
        {
            if (!OsInfo.IsWin11OrNewer) return false;

            int value;
            switch (preference)
            {
                case DwmCornerPreference.DoNotRound: value = NativeConstants.DWMWCP_DONOTROUND; break;
                case DwmCornerPreference.Round: value = NativeConstants.DWMWCP_ROUND; break;
                case DwmCornerPreference.RoundSmall: value = NativeConstants.DWMWCP_ROUNDSMALL; break;
                default: value = NativeConstants.DWMWCP_DEFAULT; break;
            }
            return NativeMethods.DwmSetWindowAttribute(
                hwnd, NativeConstants.DWMWA_WINDOW_CORNER_PREFERENCE, ref value, sizeof(int)) >= 0;
        }

        /// <summary>
        /// 设置 DWM 颜色属性（边框 34/标题栏 35/文字 36）。Win11 起有效，
        /// Win10 上静默跳过（返回 false）。
        /// </summary>
        internal static bool ApplyColor(nint hwnd, int attribute, DwmColor color)
        {
            if (!OsInfo.IsWin11OrNewer) return false;

            int value = color.ToRaw();
            return NativeMethods.DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int)) >= 0;
        }
    }
}
