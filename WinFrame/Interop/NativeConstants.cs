namespace WinFrame.Interop
{
    // Win32 常量（窗口域所需；按需增补，不做全集）
    internal static class NativeConstants
    {
        // ── Window messages ──
        // 尺寸变化（wParam=SIZE_*）：热区覆盖窗复查主窗最小化/还原的时机
        public const uint WM_SIZE = 0x0005;
        // 激活/失活（wParam=WA_*）：还原激活时主窗 z 序置顶，覆盖窗重插的时机
        public const uint WM_ACTIVATE = 0x0006;
        public const uint WM_ENABLE = 0x000A;
        // 显示/隐藏（wParam=是否显示）：owned 窗口随 owner 最小化被系统
        // 隐藏/还原时只有它到达，WPF 可见性属性不随之变化
        public const uint WM_SHOWWINDOW = 0x0018;
        // 系统关窗协议（关机/任务管理器/Close() 同路径）：SC_CLOSE 的
        // 默认处理即发本消息，三键能力闸拦 SC_CLOSE、不拦本消息
        public const uint WM_CLOSE = 0x0010;
        // 背景擦除：默认按窗口类背景刷白客户区（WPF 吞掉自己画），拦截
        // 改用窗口背景擦除即消启动白闪（WindowBase.EraseBackground）
        public const uint WM_ERASEBKGND = 0x0014;
        // 窗口尺寸/位置约束查询：lParam=MINMAXINFO*，最大化矩形统一入口
        //（见 ChromeWindow.CalcSize 分片）
        public const uint WM_GETMINMAXINFO = 0x0024;
        public const uint WM_NCCALCSIZE = 0x0083;
        public const uint WM_NCHITTEST = 0x0084;
        public const uint WM_NCPAINT = 0x0085;
        public const uint WM_NCACTIVATE = 0x0086;
        // 未公开绘制消息：DWM/uxtheme 画标题栏与框架的路径
        public const uint WM_NCUAHDRAWCAPTION = 0x00AE;
        public const uint WM_NCUAHDRAWFRAME = 0x00AF;
        public const uint WM_NCMOUSEMOVE = 0x00A0;
        public const uint WM_NCLBUTTONDOWN = 0x00A1;
        public const uint WM_NCLBUTTONUP = 0x00A2;
        public const uint WM_NCLBUTTONDBLCLK = 0x00A3;
        public const uint WM_NCRBUTTONUP = 0x00A5;
        public const uint WM_NCMOUSELEAVE = 0x02A2;
        // 标题栏元素矩形查询（shell 悬停最大化按钮浮窗锚点）：
        // lParam=TITLEBARINFOEX*，DefWindowProc 按原生按钮位置填充
        public const uint WM_GETTITLEBARINFOEX = 0x033F;
        public const uint WM_SYSCOMMAND = 0x0112;
        // 菜单栏被激活前通知（wParam=菜单句柄）：系统菜单弹出前刷新灰显
        public const uint WM_INITMENU = 0x0116;
        // 弹出菜单/子菜单即将显示（wParam=将被弹出的菜单句柄，lParam 高位
        // =是否窗口菜单）：TrackPopupMenu 家族（标题栏右键/Alt+Space/图标
        // 单击/任务栏缩略图）由系统发给 owner——无菜单栏窗口的弹出全走
        // 此消息，WM_INITMENU 只随菜单栏激活送达
        public const uint WM_INITMENUPOPUP = 0x0117;
        // 菜单循环退出（TrackPopupMenu 返回/DefWindowProc 弹出收起均发）：
        // 收起于图标点击在此打吞击点（只收起不重弹）
        public const uint WM_EXITMENULOOP = 0x0212;
        // 任务栏菜单请求（未文档化；wParam=0，lParam=屏幕坐标）：缩略图
        // 右键/Shift+右键任务栏按钮时 shell 送达，语义=应用在该坐标自弹
        // 系统菜单（DefWindowProc/WPF 均不处理）
        public const uint WM_GETSYSMENU = 0x0313;
        // 图标查询：WM_GETICON 的 lParam=被取图标的 DPI（查询方按目标
        // DPI 要图标，应答方可按 DPI 返不同图标）
        public const uint WM_GETICON = 0x007F;
        // wParam 类型码 ICON_SMALL2=应用提供的小图标（缺省回落系统生成
        // 图标，XP+ 语义），标题栏显示首选
        public const int ICON_SMALL2 = 2;
        // 窗口位置尺寸写入提议：lParam=WINDOWPOS*（目标矩形；此时窗口矩形
        // 尚未更新，是取「即将生效位置」所在显示器的唯一时机）
        public const uint WM_WINDOWPOSCHANGING = 0x0046;
        // 样式写入提议：wParam=GWL_STYLE/GWL_EXSTYLE 区分，lParam=
        // STYLESTRUCT*（proposed new styles，官方钦定可检查并修改）
        public const uint WM_STYLECHANGING = 0x007C;
        public const uint WM_ENTERSIZEMOVE = 0x0231;
        public const uint WM_EXITSIZEMOVE = 0x0232;
        // 客户区鼠标族：NC 按钮 SetCapture 后以客户区形式进来（NC 族停发）
        public const uint WM_MOUSEMOVE = 0x0200;
        public const uint WM_LBUTTONDOWN = 0x0201;
        public const uint WM_LBUTTONUP = 0x0202;
        // 帮助请求：F1 未处理经 DefWindowProc 翻译而来（lParam=HELPINFO*，
        // MousePos=求助点屏幕坐标）；菜单帮助项同路
        public const uint WM_HELP = 0x0053;
        // 上下文菜单请求：右键 NC 的 DefWindowProc 后置翻译/键盘菜单键
        // （VK_APPS）/Shift+F10。lParam=屏幕坐标，键盘触发为 (-1,-1)
        public const uint WM_CONTEXTMENU = 0x007B;
        public const uint WM_KEYDOWN = 0x0100;
        // 顶层 DPI 变化（每监视器 DPI）：wParam=新 DPI（x 低 16 位/y 高 16 位），
        // 图标按新 DPI 重解析
        public const uint WM_DPICHANGED = 0x02E0;
        // 系统设置变化（高对比度、SPI_SETBORDER 等）与主题变化：同 DPI
        // 下的系统度量也会变，按 DPI 键的边框厚度缓存需同步失效
        public const uint WM_SETTINGCHANGE = 0x001A;
        public const uint WM_THEMECHANGED = 0x031D;

        // 窗口位置/尺寸变更后（跨屏移动/缩放必过；DPI 复查的可靠时机，
        // 见 WindowBase 的 WM_DPICHANGED 注释）
        public const uint WM_WINDOWPOSCHANGED = 0x0047;
        // DWM 合成状态变化：Win8+ 合成恒开、官方称不再发送，但 DWM 重启/
        // 会话切换等异常态实测仍会到达（WPF WindowChrome 0x80263001 崩溃
        // 即由此触发）；库收到后异步重放 DWM 外观
        public const uint WM_DWMCOMPOSITIONCHANGED = 0x031E;
        // 文件拖放：wParam=HDROP（全局内存），发送方经 DragAcceptFiles 注册；
        // OLE 拖放跨完整性传数据另有未公开的 WM_COPYGLOBALDATA
        public const uint WM_DROPFILES = 0x0233;
        public const uint WM_COPYGLOBALDATA = 0x0049;
        public const uint WM_COPYDATA = 0x004A;

        // ── GetClassLongPtr（窗口类图标，nIndex）──
        public const int GCLP_HICON = -14;
        public const int GCLP_HICONSM = -34;

        // ── LoadIcon（系统共享图标）──
        // MAKEINTRESOURCE(32512)：默认应用图标（lpIconName 走整数资源 ID）
        public const int IDI_APPLICATION = 32512;

        // NCHITTEST 码主表走公开枚举 HitTestCode（见 Wpf/HitTestCode.cs）；
        // 热区覆盖窗的命中穿透（HTTRANSPARENT=-1）在 Native 层单列
        // （Native 不引用 Wpf）
        public const int HTTRANSPARENT = -1;

        // ── TrackMouseEvent ──
        public const uint TME_LEAVE = 0x00000002;
        public const uint TME_NONCLIENT = 0x00000010;

        // ── 系统度量 ──
        public const uint MONITOR_DEFAULTTONEAREST = 2;
        public const int SM_CXSIZEFRAME = 32;
        public const int SM_CYSIZEFRAME = 33;
        public const int SM_CXPADDEDBORDER = 92;
        // 拖拽判定阈值（图标拖动转系统拖拽：位移超阈值重发按下进移动循环）
        public const int SM_CXDRAG = 68;
        public const int SM_CYDRAG = 69;
        // 双击判定阈值（图标双击=执行菜单默认项）：第二次按下距上次
        // 点击位置/时间的容差
        public const int SM_CXDOUBLECLK = 42;
        public const int SM_CYDOUBLECLK = 43;

        // ── 窗口样式（Get/SetWindowLongPtr 的 nIndex）──
        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;
        // 窗口用户数据（热区覆盖窗存实例句柄）
        public const int GWLP_USERDATA = -21;
        // GetWindow 方向：z 序前一个（位于指定窗口上方的邻居）
        public const uint GW_HWNDPREV = 3;
        // WS_CAPTION = WS_BORDER|WS_DLGFRAME；剥 DLGFRAME 保留 BORDER 细边框
        public const int WS_CAPTION = 0x00C00000;
        public const int WS_THICKFRAME = 0x00040000;
        public const int WS_DLGFRAME = 0x00400000;
        // 系统菜单总闸：剥掉后原生图标/三键不绘制、菜单全路径禁绝，
        // 同时去掉系统对原生按钮位置的推断（Snap 浮窗热区）
        public const int WS_SYSMENU = 0x00080000;
        // 标题栏按钮能力位（WPF ResizeMode 同款裁剪）：min/max 两位全无
        // → 按钮组只剩关闭；缺一位 → 缺的灰显（不消失）
        public const int WS_MINIMIZEBOX = 0x00020000;
        public const int WS_MAXIMIZEBOX = 0x00010000;

        // 瞬态位/可见位：全屏样式保存还原时剥除或强制（WindowBase.FullScreen）
        public const int WS_VISIBLE = 0x10000000;
        // 无边框顶层窗口（拖放图像窗口）
        public const int WS_POPUP = unchecked((int)0x80000000);
        public const int WS_MINIMIZE = 0x20000000;
        public const int WS_MAXIMIZE = 0x01000000;
        // 扩展样式：标题栏帮助按钮（"?"）。Win32 只在 WS_MINIMIZEBOX 与
        // WS_MAXIMIZEBOX 都缺席时才渲染——帮助按钮与 min/max 互斥
        public const int WS_EX_CONTEXTHELP = 0x00000400;

        // Shell 可见性（任务栏按钮 / Alt+Tab 列表）：TOOLWINDOW 是排除位
        //（工具窗不进两份列表），APPWINDOW 是强制上屏位且优先于排除位
        //（两位同时置位时任务栏与 Alt+Tab 都显示）。
        // ShowInAltTab=false 同时置/摘两位，任务栏按钮连带消失
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_APPWINDOW = 0x00040000;

        // 边缘扩展样式：全屏剥除（Chromium FullscreenHandler 同款掩码）
        public const int WS_EX_DLGMODALFRAME = 0x00000001;
        public const int WS_EX_WINDOWEDGE = 0x00000100;
        public const int WS_EX_CLIENTEDGE = 0x00000200;
        public const int WS_EX_STATICEDGE = 0x00020000;

        // 接收 WM_DROPFILES 的扩展样式位（DragAcceptFiles 自动置/摘；
        // 热区覆盖窗另用 WndProc 的 HTTRANSPARENT 穿透，不置 TRANSPARENT）
        public const int WS_EX_ACCEPTFILES = 0x00000010;
        // 拖放图像窗口（DragImageWindow）：layered + 命中穿透（目标端
        // 判定不受遮挡）+ 不抢焦点 + 置顶（不主动激活）
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        // ── SetWindowDisplayAffinity（捕获保护）──
        // Vista+：窗口只显示在物理显示器上，屏幕捕获与 PrintWindow 均得黑块；
        // Win10 2004（build 19041+）：从捕获中排除（透出下层内容）
        public const uint WDA_NONE = 0x00000000;
        public const uint WDA_MONITOR = 0x00000001;
        public const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

        // ── ChangeWindowMessageFilterEx（UIPI 消息放行/撤销）──
        public const uint MSGFLT_ALLOW = 1;
        // 按消息移除放行（恢复默认过滤），不是 MSGFLT_RESET 的整窗清零
        public const uint MSGFLT_DISALLOW = 2;
        // 进程级旧 API（Vista）的等效标志，值同 ALLOW/DISALLOW
        public const uint MSGFLT_ADD = 1;
        public const uint MSGFLT_REMOVE = 2;

        // ── 进程令牌（GetTokenInformation）──
        public const uint TOKEN_QUERY = 0x0008;
        public const int TokenElevation = 20;

        // ── TITLEBARINFOEX 的 rgstate 状态位（STATE_SYSTEM_* 子集）──
        public const int STATE_SYSTEM_INVISIBLE = 0x00008000;

        // ── SetWindowThemeAttribute（uxtheme 公开 API）──
        // WTA_NONCLIENT：非客户区属性域，按 dwMask 掩码应用 dwFlags
        public const int WTA_NONCLIENT = 1;
        public const int WTNCA_NODRAWCAPTION = 0x00000001;
        public const int WTNCA_NODRAWICON = 0x00000002;
        // 主题层移除系统菜单（SDK 语义：不显示原生菜单）
        public const int WTNCA_NOSYSMENU = 0x00000004;

        // ── WM_SYSCOMMAND 命令 ──
        // wParam 低 4 位系统内部使用，比较前先掩掉（无官方命名常量）
        public const int SC_MASK = 0xFFF0;
        public const int SC_SIZE = 0xF000;
        public const int SC_MOVE = 0xF010;
        public const int SC_MINIMIZE = 0xF020;
        public const int SC_MAXIMIZE = 0xF030;
        public const int SC_CLOSE = 0xF060;
        public const int SC_RESTORE = 0xF120;
        // 原生帮助按钮点击（WS_EX_CONTEXTHELP）：默认处理进系统帮助循环，
        // WPF 吞掉该命令，接管方手搓帮助循环（见 WindowBase.Help）
        public const int SC_CONTEXTHELP = 0xF180;
        // 图标单击（NCLBUTTONDOWN(HTSYSMENU) 的默认翻译，wParam 低 4 位
        // 带命中码如 0xF093）：弹出走引擎分派（见 WindowBase.SystemMenu）
        public const int SC_MOUSEMENU = 0xF090;
        // 菜单键盘激活（lParam 语义：' '=Alt+Space、0=Alt 松开（置态+进
        // 系统菜单菜单循环）、鼠标坐标=鼠标唤起、scan code=Alt+字母）：
        // 分派见 WindowBase.SystemMenu 的 DecideSystemMenuPopup
        public const int SC_KEYMENU = 0xF100;

        // ── 窗口安置（WINDOWPLACEMENT.showCmd / SetWindowPos 标志）──
        public const int SW_SHOWNORMAL = 1;
        public const int SW_SHOWMAXIMIZED = 3;
        public const uint SWP_NOSIZE = 0x0001;

        // GetAncestor：取顶层窗口（判断命中窗口是否属于本窗口）
        public const uint GA_ROOT = 2;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        // 样式变更后强制 NC 重算（退出全屏重申框架）
        public const uint SWP_FRAMECHANGED = 0x0020;
        // 隐藏/显示刷新（Shell 列表不监听样式位变更：隐藏→改位→显示重枚举；
        // 与 WPF ShowInTaskbar 动态切换同款 workaround）
        public const uint SWP_HIDEWINDOW = 0x0080;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_NOSENDCHANGING = 0x0400;
        // SetWindowPos 的 hWndInsertAfter：置顶带（不抢焦点组合 SWP_NOACTIVATE）
        public static readonly nint HWND_TOPMOST = new System.IntPtr(-1);

        // ── 虚拟键码 ──
        public const int VK_LBUTTON = 0x01;
        public const int VK_ESCAPE = 0x1B;

        // ── 菜单（EnableMenuItem 的 uEnable / AppendMenu 的 uFlags）──
        // 关闭按钮无样式位：灰显走系统菜单 SC_CLOSE 使能态（灰显随系统绘制）
        public const uint MF_BYCOMMAND = 0x00000000;
        public const uint MF_BYPOSITION = 0x00000400;
        public const uint MF_ENABLED = 0x00000000;
        public const uint MF_GRAYED = 0x00000001;
        public const uint MF_STRING = 0x00000000;
        // 子菜单：uIDNewItem=子菜单句柄（由父菜单接管销毁）
        public const uint MF_POPUP = 0x00000010;
        public const uint MF_SEPARATOR = 0x00000800;
        public const uint MF_CHECKED = 0x00000008;

        // ── 菜单项类型（fType 位，AppendMenu uFlags 可混用）──
        public const uint MFT_RADIOCHECK = 0x00000200;
        public const uint MFT_SEPARATOR = 0x00002000;

        // ── MENUITEMINFO（fMask / hbmpItem 系统内置位图）──
        public const uint MIIM_BITMAP = 0x00000080;
        public const uint MIIM_FTYPE = 0x00000100;

        // 系统内置菜单位图（hbmpItem 特殊值，user32 按当前 DPI 渲染，
        // 与原生系统菜单图标像素同款）。实测系统菜单模板即用这组值
        public const int HBMMENU_POPUP_CLOSE = 8;
        public const int HBMMENU_POPUP_RESTORE = 9;
        public const int HBMMENU_POPUP_MAXIMIZE = 10;
        public const int HBMMENU_POPUP_MINIMIZE = 11;

        // ── TrackPopupMenu（uFlags）──
        // 右键语义（右键点击项同左键选中）；RETURNCMD=返回命令 ID 不发 WM_COMMAND；
        // LAYOUTRTL=菜单内容按从右到左排版（文本右对齐、快捷键右置、子菜单箭头在左），
        // 窗口是 RTL 时需显式给（TrackPopupMenu 不看窗口 FlowDirection，只按本标志）
        public const uint TPM_RIGHTBUTTON = 0x00000002;
        public const uint TPM_RETURNCMD = 0x00000100;
        public const uint TPM_LAYOUTRTL = 0x00008000;

        // ── DWMWINDOWATTRIBUTE ──
        // DWM 隐藏（Cloak）：13 写（BOOL，Win8+）；14 只读实际状态
        //（位标志：应用/Shell/继承自 owner；系统与 Shell 也会自行 cloak）
        public const int DWMWA_CLOAK = 13;
        public const int DWMWA_CLOAKED = 14;
        public const int DWM_CLOAKED_APP = 0x00000001;
        public const int DWM_CLOAKED_SHELL = 0x00000002;
        public const int DWM_CLOAKED_INHERITED = 0x00000004;

        // 沉浸式深色标题栏：正式值 20（Win10 20H1+/Win11）；19 是 Win10 1809–1909 的旧值；
        // 1809 之前无此能力
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE_LEGACY = 19;

        // 禁窗口过渡动画（全屏几何落位防过渡中间帧越界；落位后恢复）
        public const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;

        // 窗口圆角：Win11 起有效（Win10 上 DwmSetWindowAttribute 拒绝该属性）
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWCP_DEFAULT = 0;
        public const int DWMWCP_DONOTROUND = 1;
        public const int DWMWCP_ROUND = 2;
        public const int DWMWCP_ROUNDSMALL = 3;

        // DWM 颜色属性（Win11 起）：COLORREF 值 R | G<<8 | B<<16；
        // 特殊值 DEFAULT 恢复系统色，NONE 不绘制（文字色官方未定义 NONE）
        public const int DWMWA_BORDER_COLOR = 34;
        public const int DWMWA_CAPTION_COLOR = 35;
        public const int DWMWA_TEXT_COLOR = 36;
        public const int DWMWA_COLOR_DEFAULT = unchecked((int)0xFFFFFFFF);
        public const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);

        // 背景材质：Win11 22H2（build 22621）起有效，更早系统拒绝该属性
        public const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
        public const int DWMSBT_AUTO = 0;
        public const int DWMSBT_NONE = 1;
        public const int DWMSBT_MAINWINDOW = 2;
        public const int DWMSBT_TRANSIENTWINDOW = 3;
        public const int DWMSBT_TABBEDWINDOW = 4;

        // ── uxtheme PreferredAppMode（SetPreferredAppMode 参数）──
        // 社区逆向枚举语义，未读回验证：Default/AllowDark 下
        // ShouldAppsUseDarkMode() 读系统应用模式，ForceDark/ForceLight 强制
        public const int AppModeDefault = 0;
        public const int AppModeAllowDark = 1;
        public const int AppModeForceDark = 2;
        public const int AppModeForceLight = 3;

        // ── 全局内存（OLE 拖放介质，HGLOBAL） ──
        public const uint GMEM_MOVEABLE = 0x0002;
        public const uint GMEM_ZEROINIT = 0x0040;

        // ── OLE/COM HRESULT（数据对象实现返回） ──
        public const int S_OK = 0;
        public const int S_FALSE = 1;
        // GetCanonicalFormatEtc 应答：没有不同的规范形式，输出与输入相同
        // （S_FALSE 类成功码；WPF/WinForms DataObject 同样返回它）
        public const int DATA_S_SAMEFORMATETC = 0x00040130;
        public const int E_NOTIMPL = unchecked((int)0x80004001);
        public const int OLE_E_ADVISENOTSUPPORTED = unchecked((int)0x80040003);
        // 格式/介质类型不匹配：QueryGetData 未命中与 GetData 失败都用它
        public const int DV_E_FORMATETC = unchecked((int)0x80040064);
        public const int DV_E_TYMED = unchecked((int)0x80040069);
        public const int DV_E_DVASPECT = unchecked((int)0x8004006B);
        // GetDataHere 目标介质容量不足
        public const int STG_E_MEDIUMFULL = unchecked((int)0x80030070);

        // ── 拖放图像辅助（IDragSourceHelper2::SetFlags） ──
        // 允许拖放目标写 DropDescription 文本（否则只允许系统默认文案）
        public const uint DSH_ALLOWDROPDESCRIPTIONTEXT = 0x00000001;

        // ── COM 类激活（CoCreateInstance 的 dwClsContext） ──
        // 进程内组件：不走代理/跨进程编组
        public const uint CLSCTX_INPROC_SERVER = 0x00000001;

        // ── 已知文件夹（SHGetSpecialFolderLocation） ──
        public const int CSIDL_DESKTOP = 0x0000;

        // ── Shell 项名称形态（SHGetNameFromIDList 的 SIGDN 枚举，值取自
        // Windows SDK shobjidl_core.h） ──
        public const int SIGDN_NORMALDISPLAY = 0x00000000;
        public const int SIGDN_DESKTOPABSOLUTEPARSING = unchecked((int)0x80028000);
        public const int SIGDN_FILESYSPATH = unchecked((int)0x80058000);

        // ── 拖放窗口刷新（发给 Shell 的 DragWindow） ──
        public const uint DDWM_UPDATEWINDOW = 0x0403;

        // ── Shell 拖放格式名（RegisterClipboardFormat；CFSTR_*） ──
        // 源端 helper 写入的拖放图像与状态
        public const string CFSTR_DRAGIMAGEBITS = "DragImageBits";
        public const string CFSTR_ISSHOWINGLAYERED = "IsShowingLayered";
        public const string CFSTR_DRAGWINDOW = "DragWindow";
        // 文件拖放的完整 Shell 格式（SHCreateDataObject 自带）
        public const string CFSTR_FILENAMEW = "FileNameW";
        public const string CFSTR_SHELLIDLIST = "Shell IDList Array";
        public const string CFSTR_PREFERREDDROPEFFECT = "Preferred DropEffect";
        public const string CFSTR_INDRAGLOOP = "InShellDragLoop";
        // 拖放描述（目标端写源数据对象，源端 DSH_ALLOWDROPDESCRIPTIONTEXT 放行）
        public const string CFSTR_DROPDESCRIPTION = "DropDescription";

        // ── 拖放描述图标类型（DROPIMAGETYPE，值取自 Windows.Win32.winmd） ──
        // LINK=4（3 无定义——传 3 会渲染成无图标黑字）；COPY/MOVE/LINK
        // 与 DROPEFFECT 同名项取同值，是设计上的对齐而非巧合
        public const int DROPIMAGE_INVALID = -1;
        public const int DROPIMAGE_NONE = 0;
        public const int DROPIMAGE_COPY = 1;
        public const int DROPIMAGE_MOVE = 2;
        public const int DROPIMAGE_LINK = 4;

        // ── 剪贴板标准格式（FORMATETC.cfFormat） ──
        public const short CF_TEXT = 1;
        public const short CF_DIB = 8;
        public const short CF_UNICODETEXT = 13;
        public const short CF_HDROP = 15;

        // ── 线程钩子（SetWindowsHookEx idHook）──
        public const int WH_MOUSE = 7;

        // ── SetLayeredWindowAttributes ──
        // LWA_ALPHA：按整体 alpha 混合（热区覆盖窗 alpha=1 视觉不可见仍可命中）
        public const uint LWA_ALPHA = 0x00000002;

        // ── UpdateLayeredWindow（拖放图像窗口）──
        public const uint ULW_ALPHA = 0x00000002;
        public const byte AC_SRC_OVER = 0x00;
        public const byte AC_SRC_ALPHA = 0x01;

        // ── 模块加载（LoadLibraryEx dwFlags） ──

        // 只映射资源段：不执行 DllMain、不解析导入（读字符串资源用）
        public const uint LOAD_LIBRARY_AS_DATAFILE = 0x00000002;

        // ── GDI ──
        public const uint SRCCOPY = 0x00CC0020;
        public const uint BI_RGB = 0;
        public const uint DIB_RGB_COLORS = 0;
        // StretchBlt 拉伸模式：直接丢行/复制像素；默认 BLACKONWHITE 对非白底会抖动
        public const int COLORONCOLOR = 3;
    }
}
