using System;
using System.Runtime.InteropServices;

namespace WinFrame.Labs.CloakCapture
{
    /// <summary>
    /// Lab 自带的 P/Invoke：隐藏/捕获保护的**设置**走主库 WindowBase
    /// （IsDwmCloaked / CaptureProtection），这里只保留读回与 GDI 抓取。
    /// </summary>
    internal static class NativeApi
    {
        // ── DWM 读回 ──
        // CLOAKED=14：只读查询实际 cloak 状态（系统/Shell 也会自行 cloak）
        internal const int DWMWA_CLOAKED = 14;

        // ── GDI 捕获 ──
        internal const uint SRCCOPY = 0x00CC0020;
        internal const uint DIB_RGB_COLORS = 0;
        internal const int BI_RGB = 0;
        // PrintWindow 的 DWM 全内容模式（Win8.1+）：走合成路径才抓得到 WPF/D3D 客户区
        internal const uint PW_RENDERFULLCONTENT = 0x00000002;

        [StructLayout(LayoutKind.Sequential)]
        internal struct RECT
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct BITMAPINFOHEADER
        {
            public int biSize;
            public int biWidth;
            public int biHeight;
            public short biPlanes;
            public short biBitCount;
            public int biCompression;
            public int biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public int biClrUsed;
            public int biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            // 32bpp BI_RGB 不用颜色表；占位保证结构尺寸符合 BITMAPINFO
            public uint bmiColors;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct RTL_OSVERSIONINFOW
        {
            public uint dwOSVersionInfoSize;
            public uint dwMajorVersion;
            public uint dwMinorVersion;
            public uint dwBuildNumber;
            public uint dwPlatformId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szCSDVersion;
        }

        // ── dwmapi.dll ──

        [DllImport("dwmapi.dll")]
        internal static extern int DwmGetWindowAttribute(nint hwnd, int attribute, ref int pvAttribute, int cbAttribute);

        // ── user32.dll ──

        // 读回主库 CaptureProtection 的实际生效值（诊断用）
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowDisplayAffinity(nint hwnd, out uint affinity);

        [DllImport("user32.dll")]
        internal static extern nint GetDC(nint hWnd);

        [DllImport("user32.dll")]
        internal static extern int ReleaseDC(nint hWnd, nint hDC);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool PrintWindow(nint hwnd, nint hdcBlt, uint nFlags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(nint hwnd, out RECT lpRect);

        // ── gdi32.dll ──

        [DllImport("gdi32.dll")]
        internal static extern nint CreateCompatibleDC(nint hdc);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeleteDC(nint hdc);

        [DllImport("gdi32.dll")]
        internal static extern nint CreateDIBSection(
            nint hdc, ref BITMAPINFO pbmi, uint usage, out nint ppvBits, nint hSection, uint offset);

        [DllImport("gdi32.dll")]
        internal static extern nint SelectObject(nint hdc, nint h);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeleteObject(nint ho);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool BitBlt(nint hdc, int x, int y, int cx, int cy, nint hdcSrc, int x1, int y1, uint rop);

        // ── ntdll.dll ──

        [DllImport("ntdll.dll")]
        private static extern int RtlGetVersion(ref RTL_OSVERSIONINFOW lpVersionInformation);

        // ── 封装 ──

        internal static int GetCloaked(nint hwnd)
        {
            int value = 0;
            return DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, ref value, sizeof(int)) >= 0 ? value : -1;
        }

        internal static uint GetOsBuild()
        {
            var info = new RTL_OSVERSIONINFOW
            {
                dwOSVersionInfoSize = (uint)Marshal.SizeOf(typeof(RTL_OSVERSIONINFOW)),
            };
            return RtlGetVersion(ref info) == 0 ? info.dwBuildNumber : 0;
        }
    }
}
