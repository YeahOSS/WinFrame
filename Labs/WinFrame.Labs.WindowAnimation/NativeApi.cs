using System;
using System.Runtime.InteropServices;

namespace WinFrame.Labs.WindowAnimation
{
    /// <summary>
    /// Lab 自带的 P/Invoke（惯例：变量自控，不污染主线 Interop）。
    /// </summary>
    internal static class NativeApi
    {
        internal const int WS_POPUP = unchecked((int)0x80000000);
        internal const int WS_EX_TOPMOST = 0x00000008;
        internal const int WS_EX_TOOLWINDOW = 0x00000080;
        internal const int WS_EX_LAYERED = 0x00080000;
        internal const int WS_EX_NOACTIVATE = 0x08000000;
        internal const int WS_EX_NOREDIRECTIONBITMAP = 0x00200000;

        internal const int SW_SHOWNOACTIVATE = 4;
        internal const int SW_HIDE = 0;
        internal const uint WM_SHOWWINDOW = 0x0018;

        // ── 几何后端 ──
        internal const uint WM_SYSCOMMAND = 0x0112;
        internal const int SC_MASK = 0xFFF0;
        internal const int SC_MINIMIZE = 0xF020;
        internal const int SC_MAXIMIZE = 0xF030;
        internal const int SC_RESTORE = 0xF120;

        internal const uint WM_SETREDRAW = 0x000B;

        internal const int SW_SHOWNORMAL = 1;
        internal const int SW_SHOWMINIMIZED = 2;
        internal const int SW_SHOWMAXIMIZED = 3;

        internal const uint SWP_NOZORDER = 0x0004;
        internal const uint SWP_NOACTIVATE = 0x0010;

        internal const uint RDW_INVALIDATE = 0x0001;
        internal const uint RDW_ALLCHILDREN = 0x0080;
        internal const uint RDW_UPDATENOW = 0x0100;

        internal const uint MONITOR_DEFAULTTONEAREST = 2;

        internal const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        internal const int DWMWA_CLOAK = 13;
        internal const int DWMWA_CLOAKED = 14;
        internal const int DWMWA_NCRENDERING_POLICY = 2;
        internal const int DWMNCRP_DISABLED = 1;

        internal const uint DWM_TNP_RECTDESTINATION = 0x00000001;
        internal const uint DWM_TNP_RECTSOURCE = 0x00000002;
        internal const uint DWM_TNP_OPACITY = 0x00000004;
        internal const uint DWM_TNP_VISIBLE = 0x00000008;

        [StructLayout(LayoutKind.Sequential)]
        internal struct RECT
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MARGINS
        {
            public int cxLeftWidth;
            public int cyTopHeight;
            public int cxRightWidth;
            public int cyBottomHeight;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct DWM_THUMBNAIL_PROPERTIES
        {
            public uint dwFlags;
            public RECT rcDestination;
            public RECT rcSource;
            public byte opacity;
            public int fVisible;
            public int fSourceClientAreaOnly;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern nint CreateWindowExW(
            int dwExStyle, string lpClassName, string lpWindowName, int dwStyle,
            int x, int y, int nWidth, int nHeight,
            nint hWndParent, nint hMenu, nint hInstance, nint lpParam);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool DestroyWindow(nint hWnd);

        [DllImport("user32.dll")]
        internal static extern bool ShowWindow(nint hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        internal static extern bool IsWindow(nint hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

        [StructLayout(LayoutKind.Sequential)]
        internal struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct WINDOWPLACEMENT
        {
            public uint length;
            public uint flags;
            public int showCmd;
            public POINT ptMinPosition;
            public POINT ptMaxPosition;
            public RECT rcNormalPosition;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MONITORINFO
        {
            public uint cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(
            nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        internal static extern bool GetWindowPlacement(nint hWnd, ref WINDOWPLACEMENT lpwndpl);

        [DllImport("user32.dll")]
        internal static extern bool SetWindowPlacement(nint hWnd, ref WINDOWPLACEMENT lpwndpl);

        [DllImport("user32.dll")]
        internal static extern nint MonitorFromWindow(nint hwnd, uint dwFlags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
        internal static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
        internal static extern nint SendMessage(nint hWnd, uint msg, nint wParam, nint lParam);

        [DllImport("user32.dll", EntryPoint = "DefWindowProcW", ExactSpelling = true)]
        internal static extern nint DefWindowProc(nint hWnd, uint msg, nint wParam, nint lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool RedrawWindow(nint hWnd, nint lprcUpdate, nint hrgnUpdate, uint flags);

        [DllImport("user32.dll", EntryPoint = "FindWindowW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        internal static extern nint FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", EntryPoint = "FindWindowExW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        internal static extern nint FindWindowEx(nint hWndParent, nint hWndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("dwmapi.dll")]
        internal static extern int DwmRegisterThumbnail(nint destWindow, nint sourceWindow, out nint thumbnail);

        [DllImport("dwmapi.dll")]
        internal static extern int DwmUnregisterThumbnail(nint thumbnail);

        [DllImport("dwmapi.dll")]
        internal static extern int DwmUpdateThumbnailProperties(nint thumbnail, ref DWM_THUMBNAIL_PROPERTIES props);

        [DllImport("dwmapi.dll")]
        internal static extern int DwmGetWindowAttribute(nint hwnd, int attribute, ref RECT value, int size);

        [DllImport("dwmapi.dll")]
        internal static extern int DwmGetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

        [DllImport("dwmapi.dll")]
        internal static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

        [DllImport("dwmapi.dll")]
        internal static extern int DwmExtendFrameIntoClientArea(nint hwnd, ref MARGINS margins);

        internal static bool TryGetExtendedFrameBounds(nint hwnd, out RECT bounds)
        {
            bounds = default;
            return DwmGetWindowAttribute(
                hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, ref bounds,
                Marshal.SizeOf(typeof(RECT))) >= 0;
        }

        internal static bool SetCloak(nint hwnd, bool cloak)
        {
            int value = cloak ? 1 : 0;
            return DwmSetWindowAttribute(hwnd, DWMWA_CLOAK, ref value, sizeof(int)) >= 0;
        }
    }
}