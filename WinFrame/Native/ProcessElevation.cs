using System;
using System.Runtime.InteropServices;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>
    /// 进程提权状态（令牌 TokenElevation）。
    /// 不用 IsUserAnAdmin：它判断的是管理员组成员身份，UAC 关闭时普通
    /// 启动也返回 true，与「当前令牌是否已提权」不是一回事，且该 API
    /// 已废弃。令牌提权态在进程生命周期内不变，首次查询后缓存。
    /// </summary>
    internal static class ProcessElevation
    {
        private static readonly bool _isElevated = QueryIsElevated();

        /// <summary>当前进程是否以提权令牌运行（Vista 以下恒 false）。</summary>
        internal static bool IsElevated => _isElevated;

        /// <summary>直接查询令牌（测试用；不读缓存）。</summary>
        internal static bool QueryIsElevated()
        {
            // TokenElevation 是 Vista+ 令牌信息类
            if (!OsInfo.IsVistaOrNewer)
                return false;

            nint token = 0;
            try
            {
                if (!NativeMethods.OpenProcessToken(
                        NativeMethods.GetCurrentProcess(),
                        NativeConstants.TOKEN_QUERY,
                        out token))
                    return false;

                uint returnedSize;
                return NativeMethods.GetTokenInformation(
                        token,
                        NativeConstants.TokenElevation,
                        out TOKEN_ELEVATION elevation,
                        (uint)Marshal.SizeOf(typeof(TOKEN_ELEVATION)),
                        out returnedSize)
                    && elevation.TokenIsElevated != 0;
            }
            catch (EntryPointNotFoundException)
            {
                return false;
            }
            finally
            {
                // GetCurrentProcess 返回伪句柄不关闭；令牌句柄必须关
                if (token != 0)
                    NativeMethods.CloseHandle(token);
            }
        }
    }
}
