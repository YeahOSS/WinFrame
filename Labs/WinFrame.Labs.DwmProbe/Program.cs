using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace WinFrame.Labs.DwmProbe
{
    /// <summary>
    /// DWM 可用性探针：可见顶层窗口 + 200ms 轮询，观察三件事——
    ///   1) WM_DWMCOMPOSITIONCHANGED 等消息是否到达；
    ///   2) DwmIsCompositionEnabled 返回值是否随 DWM 进程重启翻转；
    ///   3) DwmExtendFrameIntoClientArea 是否复现 0x80263001。
    /// 输出走 stdout（每行 flush），不落盘。
    /// </summary>
    internal static class Program
    {
        private const uint WM_DESTROY = 0x0002;
        private const uint WM_CLOSE = 0x0010;
        private const uint WM_TIMER = 0x0113;
        private const uint WM_SETTINGCHANGE = 0x001A;
        private const uint WM_DISPLAYCHANGE = 0x007E;
        private const uint WM_POWERBROADCAST = 0x0218;
        private const uint WM_THEMECHANGED = 0x031A;
        private const uint WM_DWMCOMPOSITIONCHANGED = 0x031E;
        private const uint WM_DWMNCRENDERINGCHANGED = 0x031F;
        private const uint WM_DWMCOLORIZATIONCOLORCHANGED = 0x0320;
        private const uint WM_WTSSESSION_CHANGE = 0x02B1;

        private static readonly DateTime Start = DateTime.UtcNow;
        private static IntPtr _hwnd;
        private static bool _lastEnabled;
        private static int _lastExtendHr = int.MinValue;
        private static int _tick;
        private static int _durationSeconds = 40;
        private static int _killAtSeconds;
        private static bool _killed;
        private static bool _waitOnExit;
        private static WndProcDelegate _wndProc;   // 保活：委托被 GC 会崩

        private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct WNDCLASSW
        {
            public uint style;
            public WndProcDelegate lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpszMenuName;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpszClassName;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int ptX;
            public int ptY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS
        {
            public int cxLeftWidth;
            public int cxRightWidth;
            public int cyTopHeight;
            public int cyBottomHeight;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RTL_OSVERSIONINFOEXW
        {
            public uint dwOSVersionInfoSize;
            public uint dwMajorVersion;
            public uint dwMinorVersion;
            public uint dwBuildNumber;
            public uint dwPlatformId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szCSDVersion;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern ushort RegisterClassW(ref WNDCLASSW lpWndClass);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowExW(
            int dwExStyle, string lpClassName, string lpWindowName, int dwStyle,
            int x, int y, int nWidth, int nHeight,
            IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

        [DllImport("user32.dll")]
        private static extern bool TranslateMessage(ref MSG lpMsg);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr DispatchMessageW(ref MSG lpMsg);

        [DllImport("user32.dll")]
        private static extern IntPtr SetTimer(IntPtr hWnd, IntPtr nIDEvent, uint uElapse, IntPtr lpTimerFunc);

        [DllImport("user32.dll")]
        private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string lpModuleName);

        [DllImport("kernel32.dll")]
        private static extern bool AllocConsole();

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetConsoleWindow();

        private const int STD_INPUT_HANDLE = -10;
        private const int STD_OUTPUT_HANDLE = -11;

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll")]
        private static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

        [DllImport("user32.dll")]
        private static extern void PostQuitMessage(int nExitCode);

        [DllImport("dwmapi.dll")]
        private static extern int DwmIsCompositionEnabled([MarshalAs(UnmanagedType.Bool)] out bool pfEnabled);

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS pMarInset);

        [DllImport("ntdll.dll", ExactSpelling = true)]
        private static extern int RtlGetVersion(ref RTL_OSVERSIONINFOEXW info);

        // 从无控制台的 GUI 进程以继承句柄方式启动时 stdout 无处可写：
        // 自建控制台并重绑 Console.Out，保证日志可见（命令行启动已有控制台，跳过）
        private static void EnsureConsole()
        {
            if (GetConsoleWindow() != IntPtr.Zero) return;
            if (!AllocConsole()) return;
            var writer = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
            Console.SetOut(writer);
        }

        // 交互式控制台（手动运行 / Demo 入口 / 双击 exe）在退出前等按键，
        // 避免日志一闪而过；stdin/stdout 被重定向（脚本/管道）时不等待，
        // 保持可自动化。wait 参数可强制等待。
        private static bool ShouldWaitOnExit()
        {
            if (_waitOnExit) return true;
            uint mode;
            return GetConsoleMode(GetStdHandle(STD_INPUT_HANDLE), out mode)
                && GetConsoleMode(GetStdHandle(STD_OUTPUT_HANDLE), out mode);
        }

        private static void Log(string text)
        {
            Console.WriteLine(string.Format("[{0,6}ms] {1}",
                (int)(DateTime.UtcNow - Start).TotalMilliseconds, text));
            Console.Out.Flush();
        }

        private static void ProbeApi(string tag)
        {
            bool enabled;
            int hrIs = DwmIsCompositionEnabled(out enabled);
            if (enabled != _lastEnabled)
            {
                _lastEnabled = enabled;
                Log(string.Format("API DwmIsCompositionEnabled hr=0x{0:X8} enabled={1}  <== CHANGED ({2})",
                    hrIs, enabled, tag));
            }

            var margins = new MARGINS();
            int hrExtend = DwmExtendFrameIntoClientArea(_hwnd, ref margins);
            if (hrExtend != _lastExtendHr)
            {
                _lastExtendHr = hrExtend;
                Log(string.Format("API DwmExtendFrameIntoClientArea hr=0x{0:X8}  <== CHANGED ({1})",
                    hrExtend, tag));
            }
        }

        // 只结束当前会话的 dwm.exe（多会话机器上不波及其它会话）；系统会自动重启它
        private static void KillSessionDwm()
        {
            int sessionId = Process.GetCurrentProcess().SessionId;
            foreach (var process in Process.GetProcessesByName("dwm"))
            {
                if (process.SessionId != sessionId) continue;
                Log("killing dwm.exe pid=" + process.Id + " session=" + sessionId);
                try
                {
                    process.Kill();
                }
                catch (Exception ex)
                {
                    Log("kill failed: " + ex.GetType().Name + ": " + ex.Message);
                }
            }
        }

        private static IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            switch (msg)
            {
                case WM_TIMER:
                    _tick++;
                    ProbeApi("tick");
                    if (_tick % 25 == 0)
                        Log("tick (steady) enabled=" + _lastEnabled);
                    if (_killAtSeconds > 0 && !_killed
                        && (DateTime.UtcNow - Start).TotalSeconds >= _killAtSeconds)
                    {
                        _killed = true;
                        KillSessionDwm();
                    }
                    if ((DateTime.UtcNow - Start).TotalSeconds >= _durationSeconds)
                        PostMessageW(hWnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    return IntPtr.Zero;

                case WM_DWMCOMPOSITIONCHANGED:
                    Log("MSG WM_DWMCOMPOSITIONCHANGED (0x031E)");
                    ProbeApi("on-message");
                    return IntPtr.Zero;

                case WM_DWMNCRENDERINGCHANGED:
                    Log("MSG WM_DWMNCRENDERINGCHANGED (0x031F) wParam=" + wParam);
                    return IntPtr.Zero;

                case WM_DWMCOLORIZATIONCOLORCHANGED:
                    Log("MSG WM_DWMCOLORIZATIONCOLORCHANGED (0x0320)");
                    return IntPtr.Zero;

                case WM_THEMECHANGED:
                    Log("MSG WM_THEMECHANGED (0x031A)");
                    return IntPtr.Zero;

                case WM_SETTINGCHANGE:
                    Log("MSG WM_SETTINGCHANGE (0x001A)");
                    return IntPtr.Zero;

                case WM_DISPLAYCHANGE:
                    Log("MSG WM_DISPLAYCHANGE (0x007E)");
                    return IntPtr.Zero;

                case WM_WTSSESSION_CHANGE:
                    Log("MSG WM_WTSSESSION_CHANGE (0x02B1) wParam=" + wParam);
                    return IntPtr.Zero;

                case WM_POWERBROADCAST:
                    Log("MSG WM_POWERBROADCAST (0x0218) wParam=" + wParam);
                    return IntPtr.Zero;

                case WM_CLOSE:
                    Log("closing");
                    PostMessageW(hWnd, WM_DESTROY, IntPtr.Zero, IntPtr.Zero);
                    return IntPtr.Zero;

                case WM_DESTROY:
                    PostQuitMessage(0);
                    return IntPtr.Zero;
            }
            return DefWindowProcW(hWnd, msg, wParam, lParam);
        }

        private static void Main(string[] args)
        {
            EnsureConsole();
            if (args.Length > 0)
                int.TryParse(args[0], out _durationSeconds);
            if (args.Length > 1)
                int.TryParse(args[1], out _killAtSeconds);
            if (args.Length > 2)
                _waitOnExit = string.Equals(args[2], "wait", StringComparison.OrdinalIgnoreCase);
            if (_durationSeconds <= 0) _durationSeconds = 40;

            var info = new RTL_OSVERSIONINFOEXW();
            info.dwOSVersionInfoSize = (uint)Marshal.SizeOf(typeof(RTL_OSVERSIONINFOEXW));
            RtlGetVersion(ref info);

            bool enabled0;
            int hr0 = DwmIsCompositionEnabled(out enabled0);
            _lastEnabled = enabled0;
            Log(string.Format(
                "start build={0} DwmIsCompositionEnabled hr=0x{1:X8} enabled={2} duration={3}s killAt={4}s wait={5}",
                info.dwBuildNumber, hr0, enabled0, _durationSeconds, _killAtSeconds, _waitOnExit));

            _wndProc = WndProc;
            var wc = new WNDCLASSW
            {
                lpfnWndProc = _wndProc,
                hInstance = GetModuleHandleW(null),
                lpszClassName = "WinFrameDwmProbeWnd",
            };
            if (RegisterClassW(ref wc) == 0)
            {
                Log("RegisterClass failed err=" + Marshal.GetLastWin32Error());
                return;
            }

            // 可见顶层窗口（不可见窗口可能收不到广播），不抢焦点、不进任务栏
            _hwnd = CreateWindowExW(
                0x00000080,                 // WS_EX_TOOLWINDOW
                wc.lpszClassName, "WinFrame DWM probe",
                unchecked((int)0x90000000), // WS_VISIBLE | WS_POPUP
                20, 20, 180, 40,
                IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
            if (_hwnd == IntPtr.Zero)
            {
                Log("CreateWindowEx failed err=" + Marshal.GetLastWin32Error());
                return;
            }
            ShowWindow(_hwnd, 4);           // SW_SHOWNOACTIVATE
            SetTimer(_hwnd, (IntPtr)1, 200, IntPtr.Zero);
            ProbeApi("startup");

            MSG msg;
            while (GetMessageW(out msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessageW(ref msg);
            }
            Log("exit");
            if (ShouldWaitOnExit())
            {
                Log("press any key to exit ...");
                try
                {
                    Console.ReadKey(true);
                }
                catch (InvalidOperationException)
                {
                    // 输入句柄不可读（异常启动方式）：不等，直接退出
                }
            }
        }
    }
}
