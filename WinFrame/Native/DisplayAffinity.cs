using System;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>
    /// 捕获保护（SetWindowDisplayAffinity）封装。
    /// WDA 是 Vista+ API；ExcludeFromCapture 值需 Win10 2004（19041+），
    /// 更早系统官方语义即按 Monitor 处理，本层显式降级设置以便读回一致。
    /// </summary>
    internal static class DisplayAffinity
    {
        /// <summary>按 build 归一化请求值：旧系统把 ExcludeFromCapture 降为 Monitor。</summary>
        internal static uint Normalize(uint requested, uint buildNumber)
        {
            if (requested == NativeConstants.WDA_EXCLUDEFROMCAPTURE
                && buildNumber < OsInfo.Win10_2004Build)
                return NativeConstants.WDA_MONITOR;
            return requested;
        }

        /// <summary>
        /// 应用捕获保护；系统过旧/调用失败返回 false（属性保持请求值）。
        /// ExcludeFromCapture 被拒（如分层窗口）时退回 Monitor，至少保住黑块保护。
        /// </summary>
        internal static bool Apply(nint hwnd, uint requested)
        {
            if (!OsInfo.IsVistaOrNewer) return false;
            try
            {
                uint normalized = Normalize(requested, OsInfo.BuildNumber);
                if (NativeMethods.SetWindowDisplayAffinity(hwnd, normalized))
                    return true;
                return normalized == NativeConstants.WDA_EXCLUDEFROMCAPTURE
                    && NativeMethods.SetWindowDisplayAffinity(hwnd, NativeConstants.WDA_MONITOR);
            }
            catch (EntryPointNotFoundException)
            {
                return false;
            }
        }

        /// <summary>读回实际生效的亲和值（诊断/测试用）。</summary>
        internal static bool TryGet(nint hwnd, out uint affinity)
        {
            affinity = NativeConstants.WDA_NONE;
            if (!OsInfo.IsVistaOrNewer) return false;
            try
            {
                return NativeMethods.GetWindowDisplayAffinity(hwnd, out affinity);
            }
            catch (EntryPointNotFoundException)
            {
                return false;
            }
        }
    }
}
