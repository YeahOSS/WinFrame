using System.Runtime.InteropServices;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>
    /// 操作系统版本判定（RtlGetVersion，manifest 无关）。
    /// 全库的 build 分界集中在这里：能力封装只按语义属性分支，不再各带私有常量。
    /// </summary>
    internal static class OsInfo
    {
        // ── build 分界（与 Windows 版本对照；新增分界保持递增）──
        internal const uint VistaBuild = 6000;        // Vista（2006）
        internal const uint Win7Build = 7600;         // Win7（2009）
        internal const uint Win8Build = 9200;         // Win8（2012；8.1 = 9600）
        internal const uint Win10Build = 10240;       // Win10 RTM（2015-07）
        internal const uint Win10_1809Build = 17763;  // Win10 1809（2018-10）
        internal const uint Win10_1903Build = 18362;  // Win10 1903（2019-05）
        internal const uint Win10_2004Build = 19041;  // Win10 2004（2020-05）
        internal const uint Win11Build = 22000;       // Win11 21H2（2021-10）
        internal const uint Win11_22H2Build = 22621;  // Win11 22H2（2022-09）

        private static readonly uint _buildNumber = QueryBuildNumber();

        /// <summary>真实系统 build 号（测试与诊断用）。</summary>
        internal static uint BuildNumber => _buildNumber;

        // ── 语义别名：当前系统是否至少为某版本 ──
        internal static bool IsVistaOrNewer => _buildNumber >= VistaBuild;
        internal static bool IsWin7OrNewer => _buildNumber >= Win7Build;
        internal static bool IsWin8OrNewer => _buildNumber >= Win8Build;
        internal static bool IsWin10OrNewer => _buildNumber >= Win10Build;
        internal static bool IsWin10_1809OrNewer => _buildNumber >= Win10_1809Build;
        internal static bool IsWin10_1903OrNewer => _buildNumber >= Win10_1903Build;
        internal static bool IsWin10_2004OrNewer => _buildNumber >= Win10_2004Build;
        /// <summary>Win11 起桌面合成全面改版（圆角等特性同期引入）。</summary>
        internal static bool IsWin11OrNewer => _buildNumber >= Win11Build;
        internal static bool IsWin11_22H2OrNewer => _buildNumber >= Win11_22H2Build;

        private static uint QueryBuildNumber()
        {
            var info = new RTL_OSVERSIONINFOEXW
            {
                dwOSVersionInfoSize = (uint)Marshal.SizeOf(typeof(RTL_OSVERSIONINFOEXW)),
            };
            return NativeMethods.RtlGetVersion(ref info) == 0 ? info.dwBuildNumber : 0;
        }
    }
}
