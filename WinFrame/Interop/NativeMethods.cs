using System;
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

        // ── 窗口样式读写 ──
        // Get/SetWindowLongPtrW 仅 64 位系统导出，32 位进程只有 Get/SetWindowLongW
        //（值域 32 位，样式位足够）——按进程位数分派，勿混用（值截断/入口缺失）

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", ExactSpelling = true)]
        private static extern nint GetWindowLongPtrW(nint hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", ExactSpelling = true)]
        private static extern int GetWindowLongW(nint hWnd, int nIndex);

        // 32/64 分派：PtrW 仅 64 位导出，32 位进程走 Get/SetWindowLongW。
        // nint 无 Size 成员也不能 new（C# native int 语义），走 IntPtr.Size 与显式转换
        internal static nint GetWindowLongPtr(nint hWnd, int nIndex)
            => IntPtr.Size == 8
                ? GetWindowLongPtrW(hWnd, nIndex)
                : (nint)GetWindowLongW(hWnd, nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", ExactSpelling = true)]
        private static extern nint SetWindowLongPtrW(nint hWnd, int nIndex, nint dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW", ExactSpelling = true)]
        private static extern int SetWindowLongW(nint hWnd, int nIndex, int dwNewLong);

        internal static nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong)
            => IntPtr.Size == 8
                ? SetWindowLongPtrW(hWnd, nIndex, dwNewLong)
                : (nint)SetWindowLongW(hWnd, nIndex, (int)dwNewLong);

        // GetClassLongPtrW 仅 64 位系统导出，32 位进程只有 GetClassLongW
        //（同 GetWindowLongPtr 范式）。图标类索引 GCLP_HICON/GCLP_HICONSM
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW", ExactSpelling = true)]
        private static extern nint GetClassLongPtrW(nint hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetClassLongW", ExactSpelling = true)]
        private static extern uint GetClassLongW(nint hWnd, int nIndex);

        internal static nint GetClassLongPtr(nint hWnd, int nIndex)
            => IntPtr.Size == 8
                ? GetClassLongPtrW(hWnd, nIndex)
                : (nint)GetClassLongW(hWnd, nIndex);

        // 系统共享图标（hInstance=0 + 整数资源 ID）：句柄不归调用方，勿销毁
        [DllImport("user32.dll", EntryPoint = "LoadIconW", ExactSpelling = true)]
        internal static extern nint LoadIcon(nint hInstance, nint lpIconName);

        // ── 系统菜单 ──
        // bRevert=FALSE 取当前系统菜单句柄（不重置）；句柄不归调用方勿销毁。
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern nint GetSystemMenu(nint hWnd, [MarshalAs(UnmanagedType.Bool)] bool bRevert);

        // 菜单项使能（MF_BYCOMMAND 按命令 ID）：返回先前状态（0=可用 1=灰显 -1=无此项）
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern int EnableMenuItem(nint hMenu, uint uIDEnableItem, uint uEnable);

        // ── 窗口几何与系统度量 ──

        // LPARAM 坐标宏：有符号 16 位拆分（NC 鼠标消息的 lParam 为屏幕像素）
        internal static int GetXLParam(nint lParam) => (short)((long)lParam & 0xFFFF);

        internal static int GetYLParam(nint lParam) => (short)(((long)lParam >> 16) & 0xFFFF);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsZoomed(nint hWnd);

        // NC 鼠标跟踪：TME_NONCLIENT|TME_LEAVE 订阅 WM_NCMOUSELEAVE
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT lpEventTrack);

        // UIPI 消息放行：提权窗口收不到低完整性进程（shell）发来的消息，
        // 逐消息放行（Vista+；pChangeFilterStruct 可 NULL）
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ChangeWindowMessageFilterEx(
            nint hwnd, uint message, uint action, nint pChangeFilterStruct);

        // NC 按钮按下捕获：释放通知必达（拖出按钮/窗口外也能收口），
        // 捕获期间鼠标消息以客户区形式进来（NC 族停发）
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetCapture(nint hWnd);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ReleaseCapture();

        // 光标屏幕坐标（物理像素）：NCMOUSELEAVE 误报复查用
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetClientRect(nint hWnd, out RECT lpRect);

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern int FillRect(nint hDC, in RECT lprc, nint hBrush);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ClientToScreen(nint hWnd, ref POINT lpPoint);

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern int GetSystemMetrics(int nIndex);

        // 按 DPI 取度量（Win10 1607+）；GetDpiForWindow 同版本起
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern uint GetDpiForWindow(nint hWnd);

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern nint MonitorFromWindow(nint hwnd, uint dwFlags);

        // 点所在显示器（启动定位：CenterScreen 无 owner 时按光标定基准屏）
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern nint MonitorFromPoint(POINT ptScreenCoords, uint dwFlags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFO lpmi);

        // 窗口安置（全屏 placement 直达/还原矩形保存，见 WindowBase.FullScreen）
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(
            nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowPlacement(nint hWnd, ref WINDOWPLACEMENT lpwndpl);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPlacement(nint hWnd, ref WINDOWPLACEMENT lpwndpl);

        // ── gdi32.dll（背景擦除）──

        [DllImport("gdi32.dll", ExactSpelling = true)]
        internal static extern nint CreateSolidBrush(uint color);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeleteObject(nint hObject);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        internal static extern nint CreateCompatibleDC(nint hdc);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeleteDC(nint hdc);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        internal static extern nint SelectObject(nint hdc, nint h);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool BitBlt(nint hdc, int x, int y, int cx, int cy, nint hdcSrc, int x1, int y1, uint rop);

        // hdc 传 0 即可（BI_RGB 不查调色板）；ppvBits 返回像素缓冲指针
        [DllImport("gdi32.dll", ExactSpelling = true)]
        internal static extern nint CreateDIBSection(nint hdc, ref BITMAPINFOHEADER pbmi, uint usage, out nint ppvBits, nint hSection, uint offset);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool StretchBlt(nint hdcDest, int xDest, int yDest, int wDest, int hDest, nint hdcSrc, int xSrc, int ySrc, int wSrc, int hSrc, uint rop);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        internal static extern int SetStretchBltMode(nint hdc, int mode);

        // 返回 0 = ERROR（取整段客户区兜底），1 = NULLREGION（无可擦区域）
        [DllImport("gdi32.dll", ExactSpelling = true)]
        internal static extern int GetClipBox(nint hdc, out RECT lprc);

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

        // ── uxtheme.dll ──

        // 公开 API：抑制原生非客户区绘制（WTA_NONCLIENT 属性域；无 A/W 变体）。
        // 属性只写：uxtheme 无 GetWindowThemeAttribute 导出，设置后不可公开读回
        [DllImport("uxtheme.dll", ExactSpelling = true)]
        internal static extern int SetWindowThemeAttribute(
            nint hwnd, int eAttribute, ref WTA_OPTIONS pvAttribute, int cbAttribute);

        // 以下为未公开深色主题接口，按 ordinal 导入，Win10 1809 起。
        // ordinal 135 在 1809 是 AllowDarkModeForApp，1903 起换成 SetPreferredAppMode（语义变了）

        // 进程闸门（1903+）：mode 0=Default 1=AllowDark 2=ForceDark 3=ForceLight，返回先前值
        [DllImport("uxtheme.dll", EntryPoint = "#135", ExactSpelling = true)]
        internal static extern int SetPreferredAppMode(int appMode);

        // 进程闸门（1809–1903，同一 ordinal 的旧语义）
        [DllImport("uxtheme.dll", EntryPoint = "#135", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool AllowDarkModeForApp([MarshalAs(UnmanagedType.Bool)] bool allow);

        // 窗口级深色开关（可运行时切换）
        [DllImport("uxtheme.dll", EntryPoint = "#133", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool AllowDarkModeForWindow(nint hwnd, [MarshalAs(UnmanagedType.Bool)] bool allow);

        // 菜单重取主题（切换后刷新，系统菜单立即换深浅）
        [DllImport("uxtheme.dll", EntryPoint = "#136", ExactSpelling = true)]
        internal static extern void FlushMenuThemes();
    }
}
