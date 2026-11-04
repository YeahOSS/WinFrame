using System.Runtime.InteropServices;

namespace WinFrame.Interop
{
    // Win32 P/Invoke 声明，统一 DllImport(ExactSpelling = true)：
    // 不做 A/W 运行时探测，入口名必须写全（W 后缀）。句柄统一 nint，HRESULT 直接 int（>=0 成功）。
    // 只声明窗口域用到的函数，随特性按需补充。
    internal static class NativeMethods
    {
        // ── user32.dll ──

        [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
        internal static extern nint SendMessage(nint hWnd, uint msg, nint wParam, nint lParam);

        // 当前线程的活动窗口：取本窗口激活态不受前台切换影响（GetForegroundWindow 是全局前台）
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern nint GetActiveWindow();

        [DllImport("user32.dll", EntryPoint = "DefWindowProcW", ExactSpelling = true)]
        internal static extern nint DefWindowProc(nint hWnd, uint msg, nint wParam, nint lParam);

        // ── dwmapi.dll ──

        [DllImport("dwmapi.dll", ExactSpelling = true)]
        internal static extern int DwmIsCompositionEnabled([MarshalAs(UnmanagedType.Bool)] out bool pfEnabled);

        [DllImport("dwmapi.dll", ExactSpelling = true)]
        internal static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int pvAttribute, int cbAttribute);

        // int 输出重载：读回 bool 类 DWM 属性（如 USE_IMMERSIVE_DARK_MODE）验证设置结果
        [DllImport("dwmapi.dll", ExactSpelling = true)]
        internal static extern int DwmGetWindowAttribute(nint hwnd, int attribute, ref int pvAttribute, int cbAttribute);

        // 玻璃帧扩展：backdrop 材质只画在玻璃帧覆盖范围背后，扩至全窗（-1）才透得到客户区
        [DllImport("dwmapi.dll", ExactSpelling = true)]
        internal static extern int DwmExtendFrameIntoClientArea(nint hwnd, ref MARGINS pMarInset);

        // ── ntdll.dll ──

        // RtlGetVersion 不受 manifest 兼容层影响，返回真实版本
        [DllImport("ntdll.dll", ExactSpelling = true)]
        internal static extern int RtlGetVersion(ref RTL_OSVERSIONINFOEXW lpVersionInformation);
    }
}
