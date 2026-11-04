using System.Runtime.InteropServices;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>
    /// 操作系统版本判定（RtlGetVersion，manifest 无关）。
    /// </summary>
    internal static class OsInfo
    {
        private static readonly uint _buildNumber = QueryBuildNumber();

        /// <summary>真实系统 build 号（测试与诊断用）。</summary>
        internal static uint BuildNumber => _buildNumber;

        /// <summary>Win11 起桌面合成全面改版（圆角等特性同期引入）。</summary>
        internal static bool IsWin11OrNewer => _buildNumber >= 22000;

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
