using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WinFrame.Labs.CloakCapture
{
    /// <summary>
    /// Cloak × 捕获保护矩阵探针。
    ///
    /// 状态轴：Normal / Cloak / Monitor / ExcludeFromCapture /
    /// Cloak+Monitor / Cloak+ExcludeFromCapture。设置走主库
    /// WindowBase.IsDwmCloaked / CaptureProtection，本 Lab 只保留读回与抓取。
    /// 捕获轴：屏幕 BitBlt（DWM 合成结果）与 PrintWindow(PW_RENDERFULLCONTENT,
    /// 窗口自身表面)。两轴叉乘回答两件事：
    ///   1) Cloak 后 PrintWindow 还能不能取到内容（"用户看不见、程序能截"）；
    ///   2) WDA 各模式对两条路径分别是什么表现。
    /// --auto 无人值守：跑完写结果文件（--out 指定，缺省 TEMP）并退出。
    /// </summary>
    public partial class LabWindow : SystemWindow
    {
        // 状态序列：矩阵行顺序（首项 Normal 也是收尾恢复态）
        private static readonly StateSpec[] States =
        {
            new StateSpec("Normal", false, CaptureProtectionMode.None),
            new StateSpec("Cloak", true, CaptureProtectionMode.None),
            new StateSpec("Monitor", false, CaptureProtectionMode.Monitor),
            new StateSpec("ExcludeFromCapture", false, CaptureProtectionMode.ExcludeFromCapture),
            new StateSpec("Cloak + Monitor", true, CaptureProtectionMode.Monitor),
            new StateSpec("Cloak + ExcludeFromCapture", true, CaptureProtectionMode.ExcludeFromCapture),
        };

        private sealed class StateSpec
        {
            public readonly string Name;
            public readonly bool Cloak;
            public readonly CaptureProtectionMode Wda;

            public StateSpec(string name, bool cloak, CaptureProtectionMode wda)
            {
                Name = name;
                Cloak = cloak;
                Wda = wda;
            }
        }

        private readonly TargetWindow _target;
        private readonly Window _backdrop;
        private readonly bool _autoMode;
        private readonly string _autoOutPath;

        // 矩阵结果：每状态两条路径（BitBlt / PrintWindow）
        private readonly string[] _matrixVerdicts = new string[States.Length * 2];
        private string _lastSummary = string.Empty;

        private DispatcherTimer _runTimer;
        private int _runStateIndex;
        private int _runPhase;
        private bool _running;
        private bool _syncingControls;

        public LabWindow()
        {
            InitializeComponent();

            string[] args = Environment.GetCommandLineArgs();
            _autoMode = HasArg(args, "--auto");
            _autoOutPath = GetArgValue(args, "--out");
            if (string.IsNullOrEmpty(_autoOutPath))
                _autoOutPath = Path.Combine(Path.GetTempPath(), "WinFrame.Labs.CloakCapture.result.txt");

            foreach (CaptureProtectionMode mode in Enum.GetValues(typeof(CaptureProtectionMode)))
                WdaBox.Items.Add(mode);
            WdaBox.SelectedItem = CaptureProtectionMode.None;

            _target = new TargetWindow();

            // 亮绿背板：目标窗透底时屏幕 BitBlt 看到的是它，而不是颜色不定的壁纸
            _backdrop = new Window
            {
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                ShowActivated = false,
                Background = Brushes.Lime,
                WindowStartupLocation = WindowStartupLocation.Manual,
            };
            _target.LocationChanged += (s, e) => PositionBackdrop();

            Closed += OnLabClosed;
            Loaded += OnLabLoaded;

            CloakCheck.Checked += OnManualCloakChanged;
            CloakCheck.Unchecked += OnManualCloakChanged;
            WdaBox.SelectionChanged += OnManualWdaChanged;
            ScreenGrabButton.Click += (s, e) => CaptureManual(true);
            PrintWindowButton.Click += (s, e) => CaptureManual(false);
            RunMatrixButton.Click += (s, e) => StartMatrix();

            AppendLog("提示：矩阵运行期间保持目标窗可见、勿被其他窗口遮挡。");
            AppendLog("背板：目标窗后方的亮绿实心窗，屏幕 BitBlt 看到绿色即透底。");
            AppendLog("判读阈值：品红≥8%=含内容；黑≥85%=黑块；亮绿≥50%=透底；其余=无目标内容。");
        }

        // ── 生命周期 ──

        private void OnLabLoaded(object sender, RoutedEventArgs e)
        {
            PlaceWindows();
            _backdrop.Show();
            _target.Show();
            UpdateStatus();

            if (!_autoMode) return;

            AppendLog("\n[--auto] 700ms 后自动跑矩阵。");
            // 无人值守兜底：矩阵流程异常时也要写结果并退出
            var watchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(25) };
            watchdog.Tick += (s, ev) =>
            {
                watchdog.Stop();
                if (!_autoMode) return;
                AppendLog("[--auto] 超时退出");
                WriteAutoResult();
            };
            watchdog.Start();

            var startTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            startTimer.Tick += (s, ev) =>
            {
                startTimer.Stop();
                StartMatrix();
            };
            startTimer.Start();
        }

        private void OnLabClosed(object sender, EventArgs e)
        {
            if (_runTimer != null)
            {
                _runTimer.Stop();
                _runTimer = null;
            }
            _target.Close();
            _backdrop.Close();
        }

        // 目标窗放工作区左上（背板垫在其后）；主窗按空间放右侧，放不下改放下方
        private void PlaceWindows()
        {
            Rect work = SystemParameters.WorkArea;
            const double margin = 16;
            const double targetPad = 48;   // 目标窗距工作区左上，给背板留余量
            const double targetWidth = 640;
            const double targetHeight = 420;

            _target.Left = work.Left + targetPad;
            _target.Top = work.Top + targetPad;
            _target.Width = targetWidth;
            _target.Height = targetHeight;
            PositionBackdrop();

            double rightStart = _target.Left + targetWidth + margin;
            if (rightStart + Width <= work.Right)
            {
                Left = rightStart;
                Top = work.Top + margin;
            }
            else
            {
                Left = work.Left + margin;
                Top = _target.Top + targetHeight + margin;
            }

            Height = Math.Min(Height, work.Height - 2 * margin);
        }

        // 背板紧贴目标窗外侧：透底时 BitBlt 看到的是亮绿而不是壁纸
        private void PositionBackdrop()
        {
            const double side = 12;
            _backdrop.Left = _target.Left - side;
            _backdrop.Top = _target.Top - side;
            _backdrop.Width = _target.Width + 2 * side;
            _backdrop.Height = _target.Height + 2 * side;
        }

        private nint TargetHwnd
        {
            get
            {
                nint hwnd = new WindowInteropHelper(_target).Handle;
                return hwnd;
            }
        }

        // ── 手动控制 ──

        private void OnManualCloakChanged(object sender, RoutedEventArgs e)
        {
            if (_syncingControls || _running) return;
            nint hwnd = TargetHwnd;
            if (hwnd == 0) return;
            _target.IsDwmCloaked = CloakCheck.IsChecked == true;
            UpdateStatus();
        }

        private void OnManualWdaChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingControls || _running) return;
            nint hwnd = TargetHwnd;
            if (hwnd == 0) return;
            _target.CaptureProtection = (CaptureProtectionMode)WdaBox.SelectedItem;
            UpdateStatus();
        }

        private void CaptureManual(bool fromScreen)
        {
            if (_running || TargetHwnd == 0) return;
            CaptureOutcome outcome = fromScreen ? CaptureScreen() : CapturePrintWindow();
            AppendOutcome(outcome, "  ");
            ShowOutcome(outcome);
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            nint hwnd = TargetHwnd;
            if (hwnd == 0)
            {
                StatusText.Text = "目标窗句柄未就绪";
                return;
            }

            uint wda;
            NativeApi.GetWindowDisplayAffinity(hwnd, out wda);
            int cloaked = NativeApi.GetCloaked(hwnd);

            StatusText.Text = "目标窗 0x" + ((long)hwnd).ToString("X")
                + "   WDA 读回=0x" + wda.ToString("X")
                + "   CLOAKED 读回=" + cloaked;
        }

        // ── 自动矩阵 ──

        private void StartMatrix()
        {
            if (_running || TargetHwnd == 0) return;

            _running = true;
            _runStateIndex = 0;
            _runPhase = 0;
            Array.Clear(_matrixVerdicts, 0, _matrixVerdicts.Length);
            SetControlsEnabled(false);
            AppendLog("\n==== 自动矩阵开始 ====");

            _runTimer = new DispatcherTimer(DispatcherPriority.Background);
            _runTimer.Interval = TimeSpan.FromMilliseconds(160);
            _runTimer.Tick += OnRunTick;
            _runTimer.Start();
        }

        private void OnRunTick(object sender, EventArgs e)
        {
            switch (_runPhase)
            {
                case 0:
                    {
                        StateSpec spec = States[_runStateIndex];
                        ApplyState(spec);
                        SyncControlsToState(spec);
                        UpdateStatus();
                        _runPhase = 1;
                        break;
                    }
                case 1:
                    {
                        CaptureOutcome outcome = CaptureScreen();
                        _matrixVerdicts[_runStateIndex * 2] = outcome.Verdict;
                        AppendOutcome(outcome, "  ");
                        ShowOutcome(outcome);
                        _runPhase = 2;
                        break;
                    }
                default:
                    {
                        CaptureOutcome outcome = CapturePrintWindow();
                        _matrixVerdicts[_runStateIndex * 2 + 1] = outcome.Verdict;
                        AppendOutcome(outcome, "  ");
                        ShowOutcome(outcome);
                        _runStateIndex++;
                        _runPhase = 0;
                        if (_runStateIndex >= States.Length) FinishMatrix();
                        break;
                    }
            }
        }

        private void FinishMatrix()
        {
            if (_runTimer != null)
            {
                _runTimer.Stop();
                _runTimer.Tick -= OnRunTick;
                _runTimer = null;
            }

            // 恢复 Normal：Cloak/WDA 不留残影
            ApplyState(States[0]);
            SyncControlsToState(States[0]);
            UpdateStatus();

            _running = false;
            SetControlsEnabled(true);

            _lastSummary = BuildSummary();
            AppendLog("\n==== 自动矩阵结果 ====");
            AppendLog(_lastSummary);

            if (_autoMode) WriteAutoResult();
        }

        private void ApplyState(StateSpec spec)
        {
            nint hwnd = TargetHwnd;
            // 设置走主库属性；非 None 模式间切换由库内部先置 None 再应用
            //（已显示窗口直接切换系统捕获器不刷新，实测 None 中转可刷新）
            _target.IsDwmCloaked = spec.Cloak;
            _target.CaptureProtection = spec.Wda;

            uint wda;
            NativeApi.GetWindowDisplayAffinity(hwnd, out wda);
            AppendLog(string.Format(
                "\n[{0}] IsDwmCloaked={1}  CaptureProtection={2}  （读回 CLOAKED={3} WDA=0x{4:X}）",
                spec.Name, spec.Cloak, spec.Wda, NativeApi.GetCloaked(hwnd), wda));
        }

        private void SyncControlsToState(StateSpec spec)
        {
            _syncingControls = true;
            CloakCheck.IsChecked = spec.Cloak;
            WdaBox.SelectedItem = spec.Wda;
            _syncingControls = false;
        }

        private void SetControlsEnabled(bool enabled)
        {
            RunMatrixButton.IsEnabled = enabled;
            CloakCheck.IsEnabled = enabled;
            WdaBox.IsEnabled = enabled;
            ScreenGrabButton.IsEnabled = enabled;
            PrintWindowButton.IsEnabled = enabled;
        }

        // ── 捕获 ──

        private CaptureOutcome CaptureScreen()
        {
            nint hwnd = TargetHwnd;
            if (hwnd == 0) return CaptureOutcome.Failed("句柄未就绪");

            NativeApi.RECT rect;
            NativeApi.GetWindowRect(hwnd, out rect);
            int width = rect.right - rect.left;
            int height = rect.bottom - rect.top;
            if (width <= 0 || height <= 0) return CaptureOutcome.Failed("窗口矩形无效");

            using (var surface = new DibSurface(width, height))
            {
                nint screenDc = NativeApi.GetDC(0);
                bool ok = NativeApi.BitBlt(
                    surface.Hdc, 0, 0, width, height, screenDc, rect.left, rect.top, NativeApi.SRCCOPY);
                NativeApi.ReleaseDC(0, screenDc);
                surface.ReadPixels();
                return CaptureOutcome.Judge(surface, ok, "屏幕 BitBlt");
            }
        }

        private CaptureOutcome CapturePrintWindow()
        {
            nint hwnd = TargetHwnd;
            if (hwnd == 0) return CaptureOutcome.Failed("句柄未就绪");

            NativeApi.RECT rect;
            NativeApi.GetWindowRect(hwnd, out rect);
            int width = rect.right - rect.left;
            int height = rect.bottom - rect.top;
            if (width <= 0 || height <= 0) return CaptureOutcome.Failed("窗口矩形无效");

            using (var surface = new DibSurface(width, height))
            {
                bool ok = NativeApi.PrintWindow(hwnd, surface.Hdc, NativeApi.PW_RENDERFULLCONTENT);
                int error = ok ? 0 : Marshal.GetLastWin32Error();
                surface.ReadPixels();
                CaptureOutcome outcome = CaptureOutcome.Judge(surface, ok, "PrintWindow(全内容)");
                outcome.Win32Error = error;
                return outcome;
            }
        }

        private void AppendOutcome(CaptureOutcome outcome, string prefix)
        {
            AppendLog(string.Format(
                "{0}{1}：{2}（品红 {3:P1}，黑 {4:P1}，亮绿 {5:P1}）{6}",
                prefix, outcome.Path, outcome.Verdict,
                outcome.MagentaRatio, outcome.BlackRatio, outcome.BackdropRatio,
                outcome.CallOk ? string.Empty : "  Win32Error=" + outcome.Win32Error));
        }

        private void ShowOutcome(CaptureOutcome outcome)
        {
            if (outcome.Image != null) PreviewImage.Source = outcome.Image;
        }

        // ── 结果输出 ──

        private string BuildSummary()
        {
            var sb = new StringBuilder();
            sb.AppendLine("状态\t屏幕 BitBlt\tPrintWindow(全内容)");
            for (int i = 0; i < States.Length; i++)
            {
                sb.AppendLine(States[i].Name + "\t"
                    + _matrixVerdicts[i * 2] + "\t"
                    + _matrixVerdicts[i * 2 + 1]);
            }
            return sb.ToString().TrimEnd();
        }

        private void WriteAutoResult()
        {
            var sb = new StringBuilder();
            sb.AppendLine("WinFrame.Labs.CloakCapture 自动矩阵结果");
            sb.AppendLine("时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("OS build: " + NativeApi.GetOsBuild());
            sb.AppendLine("判读: 品红≥8%=含内容; 黑≥85%=黑块; 亮绿≥50%=透底; 其余=无目标内容");
            sb.AppendLine();
            sb.AppendLine(_lastSummary);
            sb.AppendLine();
            sb.AppendLine("详细日志:");
            sb.AppendLine(ResultBox.Text);

            try
            {
                File.WriteAllText(_autoOutPath, sb.ToString());
            }
            catch (Exception ex)
            {
                AppendLog("写结果失败: " + ex.Message);
            }

            Close();
        }

        private void AppendLog(string text)
        {
            ResultBox.AppendText(text + Environment.NewLine);
            ResultBox.ScrollToEnd();
        }

        private static bool HasArg(string[] args, string name)
        {
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        private static string GetArgValue(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return null;
        }

        // ── 捕获结果判读 ──

        private sealed class CaptureOutcome
        {
            public string Path;
            public bool CallOk;
            public int Win32Error;
            public double MagentaRatio;
            public double BlackRatio;
            public double BackdropRatio;
            public string Verdict;
            public ImageSource Image;

            public static CaptureOutcome Judge(DibSurface surface, bool callOk, string path)
            {
                int total = surface.Width * surface.Height;
                int magenta = 0;
                int black = 0;
                int backdrop = 0;
                byte[] pixels = surface.Pixels;
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    byte b = pixels[i];
                    byte g = pixels[i + 1];
                    byte r = pixels[i + 2];
                    if (r > 180 && b > 180 && g < 100) magenta++;
                    else if (r < 20 && g < 20 && b < 20) black++;
                    else if (r < 80 && g > 180 && b < 80) backdrop++;   // 亮绿背板
                }

                double magentaRatio = total == 0 ? 0 : (double)magenta / total;
                double blackRatio = total == 0 ? 0 : (double)black / total;
                double backdropRatio = total == 0 ? 0 : (double)backdrop / total;

                string verdict;
                if (!callOk) verdict = "调用失败";
                else if (magentaRatio >= 0.08) verdict = "含内容";
                else if (blackRatio >= 0.85) verdict = "黑块";
                else if (backdropRatio >= 0.5) verdict = "无目标内容（透底，露出背板）";
                else verdict = "无目标内容（透底/空白）";

                return new CaptureOutcome
                {
                    Path = path,
                    CallOk = callOk,
                    MagentaRatio = magentaRatio,
                    BlackRatio = blackRatio,
                    BackdropRatio = backdropRatio,
                    Verdict = verdict,
                    Image = surface.ToImageSource(),
                };
            }

            public static CaptureOutcome Failed(string reason)
            {
                return new CaptureOutcome
                {
                    Path = "-",
                    CallOk = false,
                    Verdict = "失败：" + reason,
                };
            }
        }

        /// <summary>
        /// 32bpp top-down DIB 表面：GDI 画进来，直接读内存像素判读/转 BitmapSource。
        /// </summary>
        private sealed class DibSurface : IDisposable
        {
            private nint _hdc;
            private nint _hBitmap;
            private nint _hOld;
            private nint _bits;

            public int Width { get; private set; }
            public int Height { get; private set; }
            public byte[] Pixels { get; private set; }

            public nint Hdc
            {
                get { return _hdc; }
            }

            public DibSurface(int width, int height)
            {
                Width = Math.Max(1, width);
                Height = Math.Max(1, height);

                var info = new NativeApi.BITMAPINFO();
                info.bmiHeader.biSize = Marshal.SizeOf(typeof(NativeApi.BITMAPINFOHEADER));
                info.bmiHeader.biWidth = Width;
                info.bmiHeader.biHeight = -Height; // top-down：行序与 BitmapSource 一致
                info.bmiHeader.biPlanes = 1;
                info.bmiHeader.biBitCount = 32;
                info.bmiHeader.biCompression = NativeApi.BI_RGB;

                _hdc = NativeApi.CreateCompatibleDC(0);
                _hBitmap = NativeApi.CreateDIBSection(
                    _hdc, ref info, NativeApi.DIB_RGB_COLORS, out _bits, 0, 0);
                _hOld = NativeApi.SelectObject(_hdc, _hBitmap);
                Pixels = new byte[Width * Height * 4];
            }

            public void ReadPixels()
            {
                Marshal.Copy(_bits, Pixels, 0, Pixels.Length);
            }

            public ImageSource ToImageSource()
            {
                BitmapSource source = BitmapSource.Create(
                    Width, Height, 96, 96, PixelFormats.Bgra32, null, Pixels, Width * 4);
                source.Freeze();
                return source;
            }

            public void Dispose()
            {
                if (_hdc == 0) return;
                if (_hOld != 0) NativeApi.SelectObject(_hdc, _hOld);
                if (_hBitmap != 0) NativeApi.DeleteObject(_hBitmap);
                NativeApi.DeleteDC(_hdc);
                _hdc = 0;
            }
        }
    }
}
