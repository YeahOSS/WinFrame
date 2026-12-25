using System.Runtime.InteropServices;

namespace WinFrame.Interop
{
    // Win32 结构体（窗口域所需；按需增补）

    // Win32 矩形：right/bottom 为排除端点
    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        public int left;
        public int top;
        public int right;
        public int bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT
    {
        public int X;
        public int Y;
    }

    // 窗口尺寸/位置约束（WM_GETMINMAXINFO）：ptMaxSize/ptMaxPosition 为
    // 最大化矩形（系统按窗口样式推导，可改写），ptMin/MaxTrackSize 为拖拽
    // 调整的上下限
    [StructLayout(LayoutKind.Sequential)]
    internal struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    // 显示器度量：rcMonitor=显示器矩形，rcWork=工作区（不含任务栏）
    [StructLayout(LayoutKind.Sequential)]
    internal struct MONITORINFO
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    // 窗口安置：showCmd=SW_*，rcNormalPosition=普通态还原矩形。
    // length 须由调用方预填 Marshal.SizeOf（Win32 契约）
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

    // 窗口位置尺寸提议（WM_WINDOWPOSCHANGING）：x/y/cx/cy 是**目标**矩形，
    // 受 flags 的 SWP_NOMOVE/SWP_NOSIZE 约束（置位时对应分量无意义，
    // 须以窗口当前值为准）
    [StructLayout(LayoutKind.Sequential)]
    internal struct WINDOWPOS
    {
        public nint hwnd;
        public nint hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public uint flags;
    }

    // TrackMouseEvent：dwFlags=TME_* 掩码，dwHoverTime 对 LEAVE 无意义
    [StructLayout(LayoutKind.Sequential)]
    internal struct TRACKMOUSEEVENT
    {
        public uint cbSize;
        public uint dwFlags;
        public nint hwndTrack;
        public uint dwHoverTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct RTL_OSVERSIONINFOEXW
    {
        public uint dwOSVersionInfoSize;
        public uint dwMajorVersion;
        public uint dwMinorVersion;
        public uint dwBuildNumber;
        public uint dwPlatformId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szCSDVersion;
    }

    // DwmExtendFrameIntoClientArea 的边距：四字段全 -1 = 玻璃帧扩展至全窗，全 0 = 无扩展
    [StructLayout(LayoutKind.Sequential)]
    internal struct MARGINS
    {
        public int cxLeftWidth;
        public int cxRightWidth;
        public int cyTopHeight;
        public int cyBottomHeight;
    }

    // SetWindowThemeAttribute(WTA_NONCLIENT)：按 dwMask 掩码应用 dwFlags
    [StructLayout(LayoutKind.Sequential)]
    internal struct WTA_OPTIONS
    {
        public uint dwFlags;
        public uint dwMask;
    }

    // WM_STYLECHANGING/WM_STYLECHANGED 的 lParam：样式写入提议值
    //（官方语义：可检查并修改）。仅 style 两字段——ex 样式经
    // wParam=GWL_EXSTYLE 走同消息另行传递（SDK 头权威布局）
    [StructLayout(LayoutKind.Sequential)]
    internal struct STYLESTRUCT
    {
        public int styleOld;
        public int styleNew;
    }

    // WM_HELP 载荷：MousePos=求助点屏幕坐标（F1/菜单帮助项路径）；
    // 上下文字段对本库语义无意义（hItemHandle/dwContextId 恒 0）
    [StructLayout(LayoutKind.Sequential)]
    internal struct HELPINFO
    {
        public uint cbSize;
        public int iContextType;
        public int iCtrlId;
        public nint hItemHandle;
        public nint dwContextId;
        public POINT MousePos;
    }

    // WM_GETTITLEBARINFOEX 载荷（内联定长数组，cbSize 由调用方预填）。
    // rgrect/rgstate 索引按 MSDN：0/1=保留（不填）、2=最小化、3=最大化、
    // 4=帮助、5=关闭
    [StructLayout(LayoutKind.Sequential)]
    internal struct TITLEBARINFOEX
    {
        public uint cbSize;
        public RECT rcTitleBar;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
        public int[] rgstate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
        public RECT[] rgrect;
    }

    // CreateDIBSection 入参；biHeight 传负值表示自上而下（与 WPF CopyPixels 行序一致）
    [StructLayout(LayoutKind.Sequential)]
    internal struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    // 菜单项属性（Set/GetMenuItemInfoW）：MIIM_BITMAP 挂系统内置位图
    // HBMMENU_*，MIIM_FTYPE 读 fType（MFT_RADIOCHECK 等）
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct MENUITEMINFO
    {
        public uint cbSize;
        public uint fMask;
        public uint fType;
        public uint fState;
        public uint wID;
        public nint hSubMenu;
        public nint hbmpChecked;
        public nint hbmpUnchecked;
        public nint dwItemData;
        public nint dwTypeData;
        public uint cch;
        public nint hbmpItem;
    }

    // GetTokenInformation(TokenElevation) 输出：非 0 = 当前令牌已提权
    [StructLayout(LayoutKind.Sequential)]
    internal struct TOKEN_ELEVATION
    {
        public int TokenIsElevated;
    }

    // 尺寸（SHDRAGIMAGE 等）
    [StructLayout(LayoutKind.Sequential)]
    internal struct SIZE
    {
        public int cx;
        public int cy;
    }

    // 拖放图像描述（IDragSourceHelper::InitializeFromBitmap）：
    // ptOffset 是光标在图像中的位置（物理像素），默认 (0, 高度) 即
    // 图像左下角对齐光标、整体落在光标右下方；crColorKey 是 32bpp
    // 无 alpha 时的透明色键（有 alpha 通道时 Shell 忽略它）
    [StructLayout(LayoutKind.Sequential)]
    internal struct SHDRAGIMAGE
    {
        public SIZE sizeDragImage;
        public POINT ptOffset;
        public nint hbmpDragImage;
        public int crColorKey;
    }

    // 全局内存里的 DROPFILES 头（CF_HDROP 载荷）：pFiles=结构自身大小，
    // fWide=1 时文件名是 UTF-16 多字符串（双 NUL 结尾）
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct DROPFILES
    {
        public uint pFiles;
        public int ptX;
        public int ptY;
        public int fNC;
        public int fWide;
    }

    // UpdateLayeredWindow 的混合参数：AC_SRC_ALPHA（per-pixel alpha）时
    // SourceConstantAlpha 再整体乘一层（拖放图像的整体不透明度）
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    // 窗口类注册（RegisterClassEx）：自注册窗口类用（热区覆盖窗）
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct WNDCLASSEX
    {
        public uint cbSize;
        public uint style;
        public nint lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public nint hInstance;
        public nint hIcon;
        public nint hCursor;
        public nint hbrBackground;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string lpszMenuName;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string lpszClassName;
        public nint hIconSm;
    }

    // 类窗口过程（RegisterClassEx lpfnWndProc）：调用方持有 delegate 实例防 GC
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate nint WindowProcDelegate(nint hWnd, uint msg, nint wParam, nint lParam);

    // 钩子过程（SetWindowsHookEx lpfn）：调用方持有 delegate 实例防 GC
    internal delegate nint HookProc(int nCode, nint wParam, nint lParam);

    // WH_MOUSE 钩子 lParam：鼠标消息出队时点的观测快照
    //（pt=屏幕坐标，用于图标区命中查询）
    [StructLayout(LayoutKind.Sequential)]
    internal struct MOUSEHOOKSTRUCT
    {
        public POINT pt;
        public nint hwnd;
        public uint wHitTestCode;
        public nint dwExtraInfo;
    }

    // 拖放描述（目标端写进源数据对象的 "DropDescription" 格式）：
    // type=DROPIMAGE_*；szMessage 是格式串（**高亮**渲染，%1 处由
    // szInsert 替换，替换进去的那段为普通字体），szInsert 是插入文案；
    // 两者定长 MAX_PATH 宽字符
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct DROPDESCRIPTION
    {
        public int type;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szMessage;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szInsert;
    }
}
