using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace WinFrame.Labs.SnapLayoutHack
{
    /// <summary>
    /// Snap Layout 浮窗定位 hack 实验（pre-24H2 兜底）：WindowStyle=None 裸窗口
    /// + 三按钮纯视觉件，鼠标命中全走 WndProc（按屏幕位置返回 HTMINBUTTON/
    /// HTMAXBUTTON/HTCLOSE，shell 视同原生标题栏按钮）。机理三层：
    /// ① 触发=命中返回 HTMAXBUTTON 即开监控；② 监控=SetWinEventHook
    /// （CREATE..HIDE）捕获 shell 浮窗创建/显示（浮窗不在本进程）；
    /// ③ 移窗=按未公开类名比对后 SetWindowPos 到鼠标 X 中心点/标题栏底部。
    /// 停止监控三场景：移出标题栏、移出按钮、按下按钮。
    /// hack 性质：全局钩子 + 未公开类名，不进主线库，低版本兜底另立 Labs。
    /// </summary>
    public partial class LabWindow
    {
        // ── 消息 / 命中码 / 系统命令 ──
        private const uint WM_NCHITTEST = 0x0084;
        private const uint WM_NCLBUTTONDOWN = 0x00A1;
        private const uint WM_NCLBUTTONDBLCLK = 0x00A3;
        private const uint WM_NCMOUSELEAVE = 0x02A2;
        private const uint WM_SYSCOMMAND = 0x0112;

        private const int HTCLIENT = 1;
        private const int HTCAPTION = 2;
        private const int HTMINBUTTON = 8;
        private const int HTMAXBUTTON = 9;
        private const int HTCLOSE = 20;

        private const int SC_MINIMIZE = 0xF020;
        private const int SC_MAXIMIZE = 0xF030;
        private const int SC_RESTORE = 0xF120;
        private const int SC_CLOSE = 0xF060;

        // ── WinEvent（窗口创建/显示全局监控）──
        private const uint EVENT_OBJECT_CREATE = 0x8000;
        private const uint EVENT_OBJECT_DESTROY = 0x8001;
        private const uint EVENT_OBJECT_SHOW = 0x8002;
        private const uint EVENT_OBJECT_HIDE = 0x8003;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        private const int OBJID_WINDOW = 0;
        private const uint GA_ROOT = 2;

        // ── SetWindowPos / TrackMouseEvent / 显示器 ──
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint TME_LEAVE = 0x00000002;
        private const uint TME_NONCLIENT = 0x00000010;
        private const uint MONITOR_DEFAULTTONEAREST = 2;

        /// <summary>
        /// Snap 浮窗类名（未公开；Docs/chrome-window.md 脚注记录的调研结论，
        /// 2026-11-06 实测有效——比对捕获成立）。
        /// </summary>
        private const string FlyoutClassName = "XamlExplorerHostIslandWindow";

        private nint _hwnd;
        private nint _hook;
        // WinEvent 回调委托持字段防 GC（传给系统后托管侧无引用即被回收）
        private WinEventDelegate _winEventProc;
        private bool _monitoring;
        private int _lastHit;
        private int _hoverIndex = -1;

        public LabWindow()
        {
            InitializeComponent();
            SourceInitialized += (s, e) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(_hwnd).AddHook(new HwndSourceHook(WndProc));
                Log("句柄就绪，WndProc 已挂");
            };
            Closed += (s, e) => StopMonitor("窗口关闭");
        }

        // ── WndProc：命中分发 + 按钮命令 + 停止场景 ──

        private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
        {
            switch ((uint)msg)
            {
                case WM_NCHITTEST:
                    return HandleNcHitTest(lParam, ref handled);

                case WM_NCLBUTTONDOWN:
                    return HandleNcLButtonDown(wParam, lParam, ref handled);

                case WM_NCLBUTTONDBLCLK:
                    return HandleNcLButtonDblClk(wParam, lParam, ref handled);

                case WM_NCMOUSELEAVE:
                    // 鼠标离开窗口（NC leave）：三场景之「移出标题栏」兜底
                    // （鼠标移出窗口后不再有 NCHITTEST，靠 leave 事件收口）
                    if (_monitoring)
                        StopMonitor("移出标题栏（离开窗口）");
                    SetHover(-1);
                    break;
            }
            return default(nint);
        }

        /// <summary>
        /// 命中分发：屏幕坐标比对三按钮矩形（HTMINBUTTON/HTMAXBUTTON/HTCLOSE）
        /// 与标题条（HTCAPTION），其余 HTCLIENT。命中变化驱动监控状态机。
        /// </summary>
        private nint HandleNcHitTest(nint lParam, ref bool handled)
        {
            handled = true;
            int x = (short)((long)lParam & 0xFFFF);
            int y = (short)(((long)lParam >> 16) & 0xFFFF);
            int hit = HitTestAt(x, y);
            OnHitChanged(hit);
            return (nint)hit;
        }

        private int HitTestAt(int screenX, int screenY)
        {
            if (ContainsScreenPoint(MinButton, screenX, screenY))
                return HTMINBUTTON;
            if (ContainsScreenPoint(MaxButton, screenX, screenY))
                return HTMAXBUTTON;
            if (ContainsScreenPoint(CloseButton, screenX, screenY))
                return HTCLOSE;
            if (ContainsScreenPoint(TitleBar, screenX, screenY))
                return HTCAPTION;
            return HTCLIENT;
        }

        // 元素屏幕矩形（物理像素，PointToScreen 含 DPI 换算）内判定
        private static bool ContainsScreenPoint(
            System.Windows.FrameworkElement element, int screenX, int screenY)
        {
            if (element.ActualWidth <= 0 || element.ActualHeight <= 0)
                return false;
            Point origin = element.PointToScreen(new Point(0, 0));
            return screenX >= origin.X && screenX < origin.X + element.ActualWidth
                && screenY >= origin.Y && screenY < origin.Y + element.ActualHeight;
        }

        private static bool IsButtonHit(int hit)
        {
            return hit == HTMINBUTTON || hit == HTMAXBUTTON || hit == HTCLOSE;
        }

        /// <summary>
        /// 监控状态机：命中进 HTMAXBUTTON 立即开监控；监控中命中离开
        /// 三键即停（HTCAPTION=移出按钮、其余=移出标题栏）；按下按钮在
        /// NCLBUTTONDOWN 分支停。
        /// </summary>
        private void OnHitChanged(int hit)
        {
            SetHover(hit == HTMINBUTTON ? 0 : hit == HTMAXBUTTON ? 1 : hit == HTCLOSE ? 2 : -1);

            if (_monitoring)
            {
                if (!IsButtonHit(hit))
                    StopMonitor(hit == HTCAPTION ? "移出按钮（标题栏内）" : "移出标题栏");
            }
            else if (hit == HTMAXBUTTON)
            {
                StartMonitor();
            }

            // 进按钮区挂 NC leave 跟踪（移出窗口兜底）
            if (IsButtonHit(hit) && !IsButtonHit(_lastHit))
                TrackNcMouseLeave();
            _lastHit = hit;
        }

        private nint HandleNcLButtonDown(nint wParam, nint lParam, ref bool handled)
        {
            int hit = (int)(long)wParam;
            if (IsButtonHit(hit))
            {
                // 三场景之「按下按钮」：停监控后走 WM_SYSCOMMAND 系统命令管线
                if (_monitoring)
                    StopMonitor("按下按钮");
                ExecuteButtonCommand(hit);
                handled = true;
                return default(nint);
            }
            if (hit == HTCAPTION)
            {
                // 转 DefWindowProc：系统拖拽移动窗口
                handled = true;
                return DefWindowProcW(_hwnd, WM_NCLBUTTONDOWN, wParam, lParam);
            }
            return default(nint);
        }

        private nint HandleNcLButtonDblClk(nint wParam, nint lParam, ref bool handled)
        {
            int hit = (int)(long)wParam;
            if (hit == HTMAXBUTTON)
            {
                if (_monitoring)
                    StopMonitor("按下按钮（双击最大化）");
                ToggleMaximize();
                handled = true;
                return default(nint);
            }
            if (hit == HTCAPTION)
            {
                // 转 DefWindowProc：双击标题栏最大化/还原
                handled = true;
                return DefWindowProcW(_hwnd, WM_NCLBUTTONDBLCLK, wParam, lParam);
            }
            if (IsButtonHit(hit))
            {
                // 其余按钮双击：单击已发命令，吞掉重复
                handled = true;
            }
            return default(nint);
        }

        // ── 三键命令（WM_SYSCOMMAND 系统命令管线，同原生按钮路径）──

        private void ExecuteButtonCommand(int hit)
        {
            if (hit == HTMINBUTTON)
                PostSysCommand(SC_MINIMIZE);
            else if (hit == HTMAXBUTTON)
                ToggleMaximize();
            else if (hit == HTCLOSE)
                PostSysCommand(SC_CLOSE);
        }

        private void ToggleMaximize()
        {
            PostSysCommand(IsZoomed(_hwnd) ? SC_RESTORE : SC_MAXIMIZE);
        }

        private void PostSysCommand(int command)
        {
            PostMessageW(_hwnd, WM_SYSCOMMAND, (nint)command, 0);
        }

        // ── 监控（SetWinEventHook 全局窗口创建/显示捕获）──

        private void StartMonitor()
        {
            if (_monitoring)
                return;
            _monitoring = true;
            if (_winEventProc == null)
                _winEventProc = OnWinEvent;
            _hook = SetWinEventHook(
                EVENT_OBJECT_CREATE, EVENT_OBJECT_HIDE,
                default(nint), _winEventProc, 0, 0, WINEVENT_OUTOFCONTEXT);
            Log(string.Format("监控开启：SetWinEventHook CREATE..HIDE hook={0}", _hook));
            UpdateStatus();
        }

        private void StopMonitor(string reason)
        {
            if (!_monitoring)
                return;
            _monitoring = false;
            if (_hook != default(nint))
            {
                UnhookWinEvent(_hook);
                _hook = default(nint);
            }
            Log("监控停止：" + reason);
            UpdateStatus();
        }

        private void OnWinEvent(
            nint hWinEventHook, uint eventType, nint hwnd,
            int idObject, int idChild, uint idEventThread, uint dwmsEventTime)
        {
            // 只关心顶层窗口对象；本窗口不碰
            if (idObject != OBJID_WINDOW || idChild != 0)
                return;
            if (hwnd == default(nint) || hwnd == _hwnd)
                return;

            string className = GetClassNameOf(hwnd);

            // 发现模式：顶层窗口 SHOW 全记（目标机器上确认浮窗真实类名）
            if (eventType == EVENT_OBJECT_SHOW
                && DiscoverCheck.IsChecked == true
                && GetAncestor(hwnd, GA_ROOT) == hwnd)
            {
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                Log(string.Format("SHOW 顶层：{0} (pid {1})", className, pid));
            }

            if (!string.Equals(className, FlyoutClassName, StringComparison.Ordinal))
                return;

            if (eventType == EVENT_OBJECT_CREATE || eventType == EVENT_OBJECT_SHOW)
            {
                MoveFlyout(hwnd);
            }
            else if (eventType == EVENT_OBJECT_DESTROY)
            {
                Log("浮窗销毁");
            }
            else if (eventType == EVENT_OBJECT_HIDE)
            {
                Log("浮窗隐藏");
            }
        }

        /// <summary>
        /// 移窗：浮窗横坐标中心点对准鼠标 X、顶边贴标题栏底部；贴近
        /// 屏幕边缘时钳进鼠标所在屏（极限位置，不溢出屏幕）。
        /// CREATE 期尺寸未定（宽=0）只记不移，等 SHOW 时补。
        /// </summary>
        private void MoveFlyout(nint flyout)
        {
            RECT rect;
            if (!GetWindowRect(flyout, out rect))
                return;
            int width = rect.right - rect.left;
            int height = rect.bottom - rect.top;
            if (width <= 0)
            {
                Log("浮窗 CREATE 期尺寸未定，等 SHOW 补移");
                return;
            }

            POINT cursor;
            GetCursorPos(out cursor);
            Point titleBarBottom = TitleBar.PointToScreen(new Point(0, TitleBar.ActualHeight));
            int x = cursor.x - width / 2;
            int y = (int)titleBarBottom.Y;
            ClampToScreen(cursor, ref x, ref y, width, height);
            SetWindowPos(flyout, default(nint), x, y, 0, 0,
                SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            Log(string.Format(
                "移窗 {0}（{1}x{2}）→ ({3},{4})，鼠标 X={5}，标题栏底 Y={6}",
                flyout, width, height, x, y, cursor.x, (int)titleBarBottom.Y));
        }

        /// <summary>
        /// 极限位置：浮窗钳进鼠标所在屏矩形。中心 X 对准鼠标优先，
        /// 触边即钳（右/下缘先收、左/下缘兜底——浮窗比屏宽时停左上角）。
        /// </summary>
        private static void ClampToScreen(
            POINT cursor, ref int x, ref int y, int width, int height)
        {
            nint monitor = MonitorFromPoint(cursor, MONITOR_DEFAULTTONEAREST);
            var info = new MONITORINFO();
            info.cbSize = (uint)Marshal.SizeOf(typeof(MONITORINFO));
            if (!GetMonitorInfo(monitor, ref info))
                return;
            RECT screen = info.rcMonitor;
            if (x + width > screen.right)
                x = screen.right - width;
            if (y + height > screen.bottom)
                y = screen.bottom - height;
            if (x < screen.left)
                x = screen.left;
            if (y < screen.top)
                y = screen.top;
        }

        // nMaxCount 按字符数计（W 语义）；声明须 CharSet.Unicode——DllImport
        // 的 CharSet 同时管 StringBuilder 封送编码，缺省 ANSI 封送下 W 入口写的
        // UTF-16 首字符高字节 0x00 即 ANSI 终止（类名只剩首字符「X」）
        private static string GetClassNameOf(nint hwnd)
        {
            var sb = new StringBuilder(256);
            return GetClassNameW(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : string.Empty;
        }

        // ── 三键 hover 回写（NC 路径下 WPF IsMouseOver 不触发，手动改背景）──

        private void SetHover(int index)
        {
            if (_hoverIndex == index)
                return;
            ApplyButtonBrush(_hoverIndex, Brushes.Transparent);
            _hoverIndex = index;
            ApplyButtonBrush(_hoverIndex, Brushes.Gainsboro);
        }

        private void ApplyButtonBrush(int index, Brush brush)
        {
            System.Windows.Controls.Button button =
                index == 0 ? MinButton : index == 1 ? MaxButton : index == 2 ? CloseButton : null;
            if (button != null)
                button.Background = brush;
        }

        // ── 日志 ──

        private void Log(string message)
        {
            LogBox.AppendText(string.Format(
                "[{0:HH:mm:ss.fff}] {1}{2}", DateTime.Now, message, Environment.NewLine));
            LogBox.ScrollToEnd();
        }

        private void UpdateStatus()
        {
            StatusText.Text = _monitoring
                ? "监控中：等待浮窗（" + FlyoutClassName + "）创建/显示…"
                : "就绪：悬停最大化按钮开启监控；移出标题栏/按钮或按下按钮即停";
        }

        // ── P/Invoke（实验自带，net30 起可用） ──

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public uint cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TRACKMOUSEEVENT
        {
            public uint cbSize;
            public uint dwFlags;
            public nint hwndTrack;
            public uint dwHoverTime;
        }

        private delegate void WinEventDelegate(
            nint hWinEventHook, uint eventType, nint hwnd,
            int idObject, int idChild, uint idEventThread, uint dwmsEventTime);

        [DllImport("user32.dll", EntryPoint = "DefWindowProcW", ExactSpelling = true)]
        private static extern nint DefWindowProcW(nint hWnd, uint msg, nint wParam, nint lParam);

        [DllImport("user32.dll", EntryPoint = "PostMessageW", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostMessageW(nint hWnd, uint msg, nint wParam, nint lParam);

        [DllImport("user32.dll", EntryPoint = "GetClassNameW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern int GetClassNameW(nint hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", EntryPoint = "GetWindowRect", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

        [DllImport("user32.dll", EntryPoint = "GetCursorPos", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll", EntryPoint = "MonitorFromPoint", ExactSpelling = true)]
        private static extern nint MonitorFromPoint(POINT ptScreenCoords, uint dwFlags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll", EntryPoint = "GetAncestor", ExactSpelling = true)]
        private static extern nint GetAncestor(nint hwnd, uint gaFlags);

        [DllImport("user32.dll", EntryPoint = "IsZoomed", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsZoomed(nint hWnd);

        [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId", ExactSpelling = true)]
        private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", EntryPoint = "SetWindowPos", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(
            nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", EntryPoint = "SetWinEventHook", ExactSpelling = true)]
        private static extern nint SetWinEventHook(
            uint eventMin, uint eventMax, nint hmodWinEventProc,
            WinEventDelegate lpfnWinEventProc,
            uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll", EntryPoint = "UnhookWinEvent", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWinEvent(nint hWinEventHook);

        [DllImport("user32.dll", EntryPoint = "TrackMouseEvent", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT lpEventTrack);

        private void TrackNcMouseLeave()
        {
            var tme = new TRACKMOUSEEVENT
            {
                cbSize = (uint)Marshal.SizeOf(typeof(TRACKMOUSEEVENT)),
                dwFlags = TME_LEAVE | TME_NONCLIENT,
                hwndTrack = _hwnd,
                dwHoverTime = 0,
            };
            TrackMouseEvent(ref tme);
        }
    }
}
