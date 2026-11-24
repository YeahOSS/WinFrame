using System;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>UIPI 消息过滤策略（按系统 build 分档）。</summary>
    internal enum MessageFilterPolicy
    {
        /// <summary>XP：无完整性级别（无 UIPI），无需放行。</summary>
        Skip,

        /// <summary>Vista：只有进程级 ChangeWindowMessageFilter（影响本进程所有窗口）。</summary>
        ProcessGlobal,

        /// <summary>Win7+：窗口级 ChangeWindowMessageFilterEx（推荐）。</summary>
        PerWindow,
    }

    /// <summary>
    /// UIPI 消息放行（ChangeWindowMessageFilter 家族）封装。
    /// 提权窗口默认收不到中/低完整性进程（shell、Explorer）发来的消息，
    /// 逐条放行后提权窗口才能收到拖放、任务栏等消息。
    /// 版本门槛：Vista 只有进程级 API；Win7 起有窗口级 Ex；XP 无 UIPI。
    /// 放行只作用于消息投递，不改变 COM/文件系统权限边界。
    /// 撤销按消息进行；窗口销毁时系统自动清理放行位。
    /// </summary>
    internal static class WindowMessageFilter
    {
        /// <summary>按 build 号选策略（纯函数，测试用）：Vista 起有消息过滤 API，
        /// Win7 起有窗口级 ChangeWindowMessageFilterEx（分界见 <see cref="OsInfo"/>）。</summary>
        internal static MessageFilterPolicy GetPolicy(uint buildNumber)
        {
            if (buildNumber < OsInfo.VistaBuild)
                return MessageFilterPolicy.Skip;
            return buildNumber < OsInfo.Win7Build
                ? MessageFilterPolicy.ProcessGlobal
                : MessageFilterPolicy.PerWindow;
        }

        /// <summary>
        /// 放行单条消息；系统过旧/调用失败返回 false。
        /// Vista 进程级路径忽略 hwnd（影响所有窗口），Win7+ 仅影响指定窗口。
        /// Win7+ 的 Ex 失败**不**回退进程级旧 API：旧 API 面向全进程窗口，
        /// 会把「单窗口放行」静默扩大为「全进程放行」并掩盖失败原因；
        /// 句柄就绪后 Ex 几乎不会失败，真失败应当由调用方诊断。
        /// </summary>
        internal static bool Allow(nint hwnd, uint message)
        {
            try
            {
                switch (GetPolicy(OsInfo.BuildNumber))
                {
                    case MessageFilterPolicy.PerWindow:
                        return NativeMethods.ChangeWindowMessageFilterEx(
                            hwnd, message, NativeConstants.MSGFLT_ALLOW, 0);

                    case MessageFilterPolicy.ProcessGlobal:
                        return NativeMethods.ChangeWindowMessageFilter(
                            message, NativeConstants.MSGFLT_ADD);

                    default:
                        return false;
                }
            }
            catch (EntryPointNotFoundException)
            {
                return false;
            }
        }

        /// <summary>
        /// 逐条放行；全部成功才返回 true（单条失败不中断，便于一次诊断）。
        /// </summary>
        internal static bool AllowAll(nint hwnd, uint[] messages)
        {
            bool all = true;
            for (int i = 0; i < messages.Length; i++)
                all &= Allow(hwnd, messages[i]);
            return all;
        }

        /// <summary>
        /// 按消息撤销放行；系统过旧/调用失败返回 false。
        /// 用 MSGFLT_DISALLOW 只移除该消息的放行位，不是 MSGFLT_RESET 整窗清零；
        /// 但放行位按窗口×消息共享、无调用方引用计数——同窗口同消息若还有
        /// 别的放行者，其放行也会被一并移除。误伤方向是功能退化（消息重新
        /// 受 UIPI 过滤），不会产生新的安全放松。窗口销毁时系统自动清理。
        /// Vista 进程级撤销影响本进程所有窗口（同进程级放行）。
        /// </summary>
        internal static bool Revoke(nint hwnd, uint message)
        {
            try
            {
                switch (GetPolicy(OsInfo.BuildNumber))
                {
                    case MessageFilterPolicy.PerWindow:
                        return NativeMethods.ChangeWindowMessageFilterEx(
                            hwnd, message, NativeConstants.MSGFLT_DISALLOW, 0);

                    case MessageFilterPolicy.ProcessGlobal:
                        return NativeMethods.ChangeWindowMessageFilter(
                            message, NativeConstants.MSGFLT_REMOVE);

                    default:
                        return false;
                }
            }
            catch (EntryPointNotFoundException)
            {
                return false;
            }
        }

        /// <summary>
        /// 逐条撤销；全部成功才返回 true（单条失败不中断，便于一次诊断）。
        /// </summary>
        internal static bool RevokeAll(nint hwnd, uint[] messages)
        {
            bool all = true;
            for (int i = 0; i < messages.Length; i++)
                all &= Revoke(hwnd, messages[i]);
            return all;
        }
    }
}
