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
    }
}
