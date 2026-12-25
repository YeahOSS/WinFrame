using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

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

        // 取 z 序相邻窗口（GW_HWNDPREV=上方邻居；热区覆盖窗插到主窗上方用）
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern nint GetWindow(nint hWnd, uint uCmd);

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

        // 双击判定阈值（毫秒，图标双击=执行菜单默认项的第二次按下间隔）
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern uint GetDoubleClickTime();

        // 菜单项使能（MF_BYCOMMAND 按命令 ID）：返回先前状态（0=可用 1=灰显 -1=无此项）
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern int EnableMenuItem(nint hMenu, uint uIDEnableItem, uint uEnable);

        // ── 菜单构建/弹出（增强系统菜单）──

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern nint CreatePopupMenu();

        // 销毁菜单句柄（MF_POPUP 子菜单随父级销毁，勿单独 DestroyMenu）
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DestroyMenu(nint hMenu);

        // 追加项：MF_STRING 时 uIDNewItem=命令 ID、MF_POPUP 时=子菜单句柄、
        // MF_SEPARATOR 时忽略。lpNewItem 走 Unicode 字符串
        [DllImport("user32.dll", EntryPoint = "AppendMenuW", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool AppendMenu(nint hMenu, uint uFlags, nint uIDNewItem, [MarshalAs(UnmanagedType.LPWStr)] string lpNewItem);

        // 取菜单项文本（含 "&" 助记与 "\t" 后快捷键，系统本地化文案）：
        // 返回复制字符数，0=无此项。uIDItem 按 MF_BYCOMMAND 语义
        [DllImport("user32.dll", EntryPoint = "GetMenuStringW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        internal static extern int GetMenuString(nint hMenu, uint uIDItem, System.Text.StringBuilder lpString, int cchMax, uint flags);

        // 设置默认项（加粗呈现）：每菜单唯一槽位，后设覆盖先设。
        // fByPos：MF_BYCOMMAND=按命令 ID（0）/ MF_BYPOSITION=按位置
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern bool SetMenuDefaultItem(nint hMenu, uint uItem, uint fByPos);

        // 查询默认项：返回命令 ID（MF_BYCOMMAND），-1=无默认项
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern int GetMenuDefaultItem(nint hMenu, uint fByPos, uint gmdiFlags);

        // 设置菜单项属性（MIIM_BITMAP 挂系统内置位图 HBMMENU_*：图标
        // 由 user32 按 DPI 渲染，与原生系统菜单像素同款）
        [DllImport("user32.dll", EntryPoint = "SetMenuItemInfoW", ExactSpelling = true)]
        internal static extern bool SetMenuItemInfo(nint hMenu, uint uItem, bool fByPosition, ref MENUITEMINFO lpmii);

        // 查询菜单项属性（MIIM_BITMAP 读 hbmpItem；MIIM_FTYPE 读 fType）
        [DllImport("user32.dll", EntryPoint = "GetMenuItemInfoW", ExactSpelling = true)]
        internal static extern bool GetMenuItemInfo(nint hMenu, uint uItem, bool fByPosition, ref MENUITEMINFO lpmii);

        // 查询项状态：返回 MF_* 位组合（MF_CHECKED 等），-1=无此项
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern int GetMenuState(nint hMenu, uint uId, uint uFlags);

        // 移除项（MF_BYPOSITION 按位置；子菜单句柄保留不销毁）
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern bool RemoveMenu(nint hMenu, uint uPosition, uint uFlags);

        // 删除项（同 RemoveMenu，但子菜单句柄随项销毁）
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern bool DeleteMenu(nint hMenu, uint uPosition, uint uFlags);

        // 查询项数（-1=句柄无效）
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern int GetMenuItemCount(nint hMenu);

        // 弹出菜单（模态，自建弹出路径用）：TPM_RETURNCMD 时返回命令 ID
        //（0=被点击/ESC 收起），不发 WM_COMMAND。nReserved/prcRect 传 0；
        // 弹前 SetForegroundWindow 否则点击外部不自动收起
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern int TrackPopupMenu(nint hMenu, uint uFlags, int x, int y, int nReserved, nint hWnd, nint prcRect);

        // 置前台窗口（TrackPopupMenu 前置要求，MSDN 经典坑）
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetForegroundWindow(nint hWnd);

        // 创建窗口（系统类借道用：STATIC 顶层 + WS_SYSMENU 即有系统菜单
        // 模板，读文案后即毁）；hInstance 系统类传 0
        [DllImport("user32.dll", EntryPoint = "CreateWindowExW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        internal static extern nint CreateWindowEx(uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle, int x, int y, int nWidth, int nHeight, nint hWndParent, nint hMenu, nint hInstance, nint lpParam);

        // 注册窗口类（返回 ATOM，0=失败）；热区覆盖窗自注册类
        [DllImport("user32.dll", EntryPoint = "RegisterClassExW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern ushort RegisterClassEx(ref WNDCLASSEX lpwcx);

        // 分层窗口属性（热区覆盖窗整体 alpha=1 视觉不可见；可命中拖动）
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetLayeredWindowAttributes(nint hWnd, uint crKey, byte bAlpha, uint dwFlags);

        // 模块句柄（注册窗口类的 hInstance）；lpModuleName=null 取主模块
        [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        internal static extern nint GetModuleHandle(string lpModuleName);

        // layered 窗口内容更新：hdcSrc 的 32bpp 位图按 per-pixel alpha
        // 合成到屏幕，SourceConstantAlpha 再整体乘一层；pptDst 为屏幕坐标
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UpdateLayeredWindow(nint hWnd, nint hdcDst,
            ref POINT pptDst, ref SIZE psize, nint hdcSrc, ref POINT pptSrc,
            uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);

        // 销毁窗口
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DestroyWindow(nint hWnd);

        // ── 线程钩子（WPF 呈现双击判定观测点）──

        // 挂线程钩子（hMod 传 0，dwThreadId=GetCurrentThreadId）。
        // lpfn 委托必须由调用方持有防 GC（钩子期常驻）
        [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", ExactSpelling = true)]
        internal static extern nint SetWindowsHookEx(int idHook, HookProc lpfn, nint hMod, uint dwThreadId);

        // 链下一钩子（钩子过程标准收尾，返回值即消息结果）
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

        // 摘钩子
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UnhookWindowsHookEx(nint hhk);

        // 当前线程 id（SetWindowsHookEx 线程钩子的目标）
        [DllImport("kernel32.dll", ExactSpelling = true)]
        internal static extern uint GetCurrentThreadId();

        // ── 窗口几何与系统度量 ──

        // LPARAM 坐标宏：有符号 16 位拆分（NC 鼠标消息的 lParam 为屏幕像素）
        internal static int GetXLParam(nint lParam) => (short)((long)lParam & 0xFFFF);

        internal static int GetYLParam(nint lParam) => (short)(((long)lParam >> 16) & 0xFFFF);

        // LPARAM 坐标组装：与 GetXLParam/GetYLParam 互逆（MAKELPARAM 语义）
        internal static nint MakeLParam(int x, int y) => (nint)((y << 16) | (x & 0xFFFF));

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

        // 进程级旧版放行（Vista 只有此 API，无 hwnd 参数：影响本进程所有窗口；
        // Win7+ 优先窗口级 Ex，见 Native/WindowMessageFilter）
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ChangeWindowMessageFilter(uint message, uint flags);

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

        // 键态（高位=当前按下）：菜单被点击收起/ESC 收起判别用
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

        // 点所在窗口（按值传 POINT）；命中穿透窗口（WS_EX_TRANSPARENT 的
        // 拖放图像窗口）会被跳过，得到其下的真实窗口
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern nint WindowFromPoint(POINT point);

        // 祖先窗口（GA_ROOT 取顶层窗口）：判断命中窗口是否属于本窗口
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern nint GetAncestor(nint hWnd, uint gaFlags);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetClientRect(nint hWnd, out RECT lpRect);

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern int FillRect(nint hDC, in RECT lprc, nint hBrush);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ClientToScreen(nint hWnd, ref POINT lpPoint);

        // 屏幕→客户区（WM_DROPFILES 非客户区落点的 DragQueryPoint 给屏幕坐标）
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ScreenToClient(nint hWnd, ref POINT lpPoint);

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

        // 矩形所在显示器：传「即将生效的目标矩形」取显示器，绕开窗口矩形
        // 尚未更新时 MonitorFromWindow 仍指向旧屏的问题
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern nint MonitorFromRect(ref RECT lprc, uint dwFlags);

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

        // ── 捕获保护（SetWindowDisplayAffinity）──

        // Vista+：设置窗口显示亲和（WDA_*）；失败返回 false（旧系统/不支持的值）
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowDisplayAffinity(nint hWnd, uint dwAffinity);

        // 读回当前亲和（诊断/测试用）
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowDisplayAffinity(nint hWnd, out uint pdwAffinity);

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

        // ── 进程令牌（advapi32.dll / kernel32.dll）──

        // 打开当前进程令牌（TOKEN_QUERY 足够读 TokenElevation）
        [DllImport("advapi32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool OpenProcessToken(nint processHandle, uint desiredAccess, out nint tokenHandle);

        // 查询令牌信息；TokenElevation 输出 TOKEN_ELEVATION（4 字节）
        [DllImport("advapi32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetTokenInformation(
            nint tokenHandle, int tokenInformationClass, out TOKEN_ELEVATION tokenInformation,
            uint tokenInformationLength, out uint returnLength);

        // 伪句柄，不需要 CloseHandle（共享进程句柄）
        [DllImport("kernel32.dll", ExactSpelling = true)]
        internal static extern nint GetCurrentProcess();

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CloseHandle(nint handle);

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

        // ── shell32.dll（文件拖放）──

        // 注册/注销 WM_DROPFILES 接收（自动置/摘 WS_EX_ACCEPTFILES）
        [DllImport("shell32.dll", ExactSpelling = true)]
        internal static extern void DragAcceptFiles(
            nint hwnd, [MarshalAs(UnmanagedType.Bool)] bool fAccept);

        // iFile=0xFFFFFFFF 查文件数；lpszFile=null 查所需字符数（含结尾 NUL）。
        // CharSet.Unicode 不可省：缺省 Ansi 会让 StringBuilder 按单字节
        // 分配/解码，W 函数写入的 UTF-16 被截成首字节
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "DragQueryFileW", ExactSpelling = true)]
        internal static extern uint DragQueryFile(
            nint hDrop, uint iFile, StringBuilder lpszFile, uint cch);

        // 落点：返回非零=客户区坐标；零=非客户区（坐标为屏幕坐标）
        [DllImport("shell32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DragQueryPoint(nint hDrop, out POINT pt);

        // 释放 HDROP：每次 WM_DROPFILES 无论是否处理都必须调用一次
        [DllImport("shell32.dll", ExactSpelling = true)]
        internal static extern void DragFinish(nint hDrop);

        // ── ole32.dll（OLE 拖放目标）──

        // 撤销窗口的 OLE 拖放目标（WPF 创建 HwndSource 时无条件注册）；
        // 撤销不可恢复：窗口内 OLE 拖放（含控件级）全部失效
        [DllImport("ole32.dll", ExactSpelling = true)]
        internal static extern int RevokeDragDrop(nint hwnd);

        // ── ole32.dll（COM 类激活）──

        // 按 CLSID 建实例并直接取指定接口。对比 [ComImport] 类的
        // new 激活：后者经 CLR 的 RCW 缓存，而单例组件（如 DragDropHelper）
        // 每次激活返回同一 IUnknown 指针，跨公寓（每个测试线程一个新 STA）
        // 会复用属于别的公寓的包装而调用失败。这里直取指针，再由调用方
        // 用 Marshal.GetUniqueObjectForIUnknown 包装，绕过缓存
        [DllImport("ole32.dll", ExactSpelling = true)]
        internal static extern int CoCreateInstance(
            ref Guid rclsid, nint pUnkOuter, uint dwClsContext, ref Guid riid, out nint ppv);

        // ── ole32.dll（OLE 拖放介质）──

        // 释放 STGMEDIUM：按 tymed 释放载体，pUnkForRelease 非空时
        // 交它释放（调用方拿到的 medium 一律经此释放）
        [DllImport("ole32.dll", ExactSpelling = true)]
        internal static extern void ReleaseStgMedium(ref STGMEDIUM pmedium);

        [DllImport("ole32.dll", ExactSpelling = true)]
        internal static extern void CoTaskMemFree(nint pv);

        // ── 字符串资源（LoadString；标题栏按钮本地化语义名）──

        // LOAD_LIBRARY_AS_DATAFILE：只映射资源段，不跑 DllMain、不解析导入
        //（oleaccrc.dll 无导出且默认不在进程里，按数据文件加载最轻）
        [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        internal static extern nint LoadLibraryEx(string lpFileName, nint hFile, uint dwFlags);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        internal static extern bool FreeLibrary(nint hModule);

        // 返回拷入缓冲区的字符数（不含结尾 NUL）；资源缺失返回 0
        [DllImport("user32.dll", EntryPoint = "LoadStringW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        internal static extern int LoadString(nint hInstance, uint uID, StringBuilder lpBuffer, int cchBufferMax);

        // ── kernel32.dll（全局内存，HGLOBAL 介质）──

        // 失败返回 0（GMEM_MOVEABLE|GMEM_ZEROINIT 得到零初始化内存块）
        [DllImport("kernel32.dll", ExactSpelling = true)]
        internal static extern nint GlobalAlloc(uint uFlags, nint dwBytes);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        internal static extern nint GlobalLock(nint hMem);

        // 引用计数归零的返回值为 false，不是失败（锁计数语义）
        [DllImport("kernel32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GlobalUnlock(nint hMem);

        // 返回 NULL 表示成功，否则返回原句柄
        [DllImport("kernel32.dll", ExactSpelling = true)]
        internal static extern nint GlobalFree(nint hMem);

        // 块大小（字节）；无效句柄返回 0
        [DllImport("kernel32.dll", ExactSpelling = true)]
        internal static extern nint GlobalSize(nint hMem);

        // ── user32.dll（拖放源端）──

        // 异步投递（DDWM_UPDATEWINDOW 刷新拖放窗口）；仅在消息循环
        // 未阻塞时可靠，不要用于需要结果的场景
        [DllImport("user32.dll", EntryPoint = "PostMessageW", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool PostMessage(nint hWnd, uint msg, nint wParam, nint lParam);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindow(nint hWnd);

        // 真实可见位（WS_VISIBLE）：owned 窗口被 owner 最小化隐藏时 WPF 的
        // IsVisible 不变，只有这里查得到（热区覆盖窗显隐判据）
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindowVisible(nint hWnd);

        // 最小化状态（最小化窗口的 WS_VISIBLE 仍置位，须单独判断）
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsIconic(nint hWnd);

        // 格式名 → 剪贴板格式号（自定义格式注册；同进程内重复注册返回同值）
        [DllImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        internal static extern uint RegisterClipboardFormat(string lpszFormat);

        // 格式号 → 格式名（未注册/系统私有格式返回 0）
        [DllImport("user32.dll", EntryPoint = "GetClipboardFormatNameW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        internal static extern int GetClipboardFormatName(
            uint format, System.Text.StringBuilder lpszFormatName, int cchMaxCount);

        // ── shell32.dll（PIDL 与 Shell 数据对象）──

        // 文件路径 → 绝对 PIDL（NULL=失败，ILFree 释放）
        [DllImport("shell32.dll", EntryPoint = "ILCreateFromPathW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        internal static extern nint ILCreateFromPath(string pszPath);

        // 克隆 PIDL（含末尾终止符）
        [DllImport("shell32.dll", ExactSpelling = true)]
        internal static extern nint ILClone(nint pidl);

        // 原地移除末项（空 PIDL 返回 FALSE）
        [DllImport("shell32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ILRemoveLastID(nint pidl);

        // 指向末项 ITEMID 的指针（父 PIDL 存活期内有效；作为相对子 PIDL
        // 传入 SHCreateDataObject 的 apidl）
        [DllImport("shell32.dll", ExactSpelling = true)]
        internal static extern nint ILFindLastID(nint pidl);

        [DllImport("shell32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ILIsEqual(nint pidl1, nint pidl2);

        [DllImport("shell32.dll", ExactSpelling = true)]
        internal static extern void ILFree(nint pidl);

        // 合并两个 PIDL（父 + 相对/绝对子 → 绝对 PIDL；调用方 ILFree 释放）。
        // Shell IDList Array 的子 PIDL 常是相对父 PIDL，直接解析会被当成
        // 桌面下的项（静默解析成错误路径）
        [DllImport("shell32.dll", ExactSpelling = true)]
        internal static extern nint ILCombine(nint pidl1, nint pidl2);

        // PIDL → 名称（sigdn 选形态，见 NativeConstants.SIGDN_*；ppszName
        // 用 CoTaskMemFree 释放）。Vista+，XP 无此导出
        [DllImport("shell32.dll", ExactSpelling = true)]
        internal static extern int SHGetNameFromIDList(
            nint pidl, int sigdnName, out nint ppszName);

        // 已知文件夹 PIDL（CSIDL_DESKTOP=0；调用方 ILFree 释放）
        [DllImport("shell32.dll", ExactSpelling = true)]
        internal static extern int SHGetSpecialFolderLocation(
            nint hwndOwner, int nFolder, out nint ppidl);

        // Vista+：创建完整 Shell 语义的 IDataObject（FileDrop/FileNameW/
        // Shell ID List Array）。pidlFolder 为共同父目录 + 相对子 PIDL 时
        // 支持同父文件集；跨目录时传桌面 PIDL + 绝对子 PIDL（桌面 shell
        // folder 是唯一接受绝对 child PIDL 的 folder）。pdtInner 可 NULL，
        // riid=IID_IDataObject。XP 无此导出
        [DllImport("shell32.dll", ExactSpelling = true)]
        internal static extern int SHCreateDataObject(
            nint pidlFolder, uint cidl, nint[] apidl, IDataObject pdtInner,
            ref Guid riid, out nint ppv);
    }
}
