using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame.Native
{
    /// <summary>
    /// uxtheme 未公开的深色主题接口封装（Win10 1809 起）：系统菜单等 Win32
    /// 原生部件由 uxtheme 绘制，WPF 自绘覆盖不到，深色须走这套配方。
    /// </summary>
    internal static class UxThemeWindow
    {
        /// <summary>
        /// 系统菜单深浅开关。配方：进程闸门（深=ForceDark 浅=ForceLight，
        /// 强制档不读系统状态）→ 窗口级开关 → FlushMenuThemes 刷新。
        /// 1809 之前无此能力，返回 false。
        /// </summary>
        internal static bool ApplyMenuDarkMode(nint hwnd, bool dark)
        {
            if (!SetAppGate(dark)) return false;

            _ = NativeMethods.AllowDarkModeForWindow(hwnd, dark);
            NativeMethods.FlushMenuThemes();
            return true;
        }

        // 闸门按版本分派：1903（build 18362）起 ordinal 135 是 SetPreferredAppMode，
        // 用强制档 ForceDark/ForceLight——AllowDark/Default 档下
        // ShouldAppsUseDarkMode()（菜单绘制的深色判定源）读系统应用模式，
        // 浅色系统恒 false，菜单深不了（需求：浅色系统下勾深色也要深）。
        // 1809–1903 是旧语义 AllowDarkModeForApp(dark)，无强制档，
        // 深浅跟随系统（浅色系统下深色无效 = 能力边界）。
        private static bool SetAppGate(bool dark)
        {
            uint build = OsInfo.BuildNumber;
            if (build < 17763) return false;

            if (build >= 18362)
                _ = NativeMethods.SetPreferredAppMode(dark ? AppModeForceDark : AppModeForceLight);
            else
                _ = NativeMethods.AllowDarkModeForApp(dark);
            return true;
        }
    }
}
