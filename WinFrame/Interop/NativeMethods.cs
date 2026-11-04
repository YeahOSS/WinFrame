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

        // ── dwmapi.dll ──

        [DllImport("dwmapi.dll", ExactSpelling = true)]
        internal static extern int DwmIsCompositionEnabled([MarshalAs(UnmanagedType.Bool)] out bool pfEnabled);
    }
}
