using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace WinFrame.Labs.NativeFlash
{
    public partial class LabWindow
    {
        public LabWindow()
        {
            InitializeComponent();
            DelaySlider.ValueChanged += (s, e) => UpdateDelayLabel();
            UpdateDelayLabel();
        }

        // 连开用 DispatcherTimer 状态机（不用 async/Task：net30 无 System.Threading.Tasks）
        private DispatcherTimer _timer;
        private int _run;          // 0=空闲 1=原生支 2=库窗支
        private int _step;
        private int _count;
        private IntPtr _native;    // 当前原生窗
        private Window _libWindow; // 当前库窗

        private int DelayMs => (int)DelaySlider.Value;

        private void UpdateDelayLabel() => DelayLabel.Text = DelayMs + " ms";

        private void OnRunNative(object sender, RoutedEventArgs e) => StartRun(1);

        private void OnRunDirect(object sender, RoutedEventArgs e) => StartRun(3);

        private void OnRunLibrary(object sender, RoutedEventArgs e) => StartRun(2);

        private void StartRun(int run)
        {
            if (_timer != null) return;   // 已在跑
            _run = run;
            _step = 0;
            _count = 0;
            SetBusy(true);
            _timer = new DispatcherTimer { Interval = TimeSpan.Zero };
            _timer.Tick += OnTick;
            _timer.Start();
        }

        private void Next(TimeSpan interval)
        {
            _timer.Interval = interval;
            _timer.Start();
        }

        private void OnTick(object sender, EventArgs e)
        {
            _timer.Stop();
            if (_run == 1)
                TickNative();
            else
                TickLibrary();
        }

        // 原生支：创建 → [延迟] → 显示 → 驻留 400 → 销毁 → 间歇 120 → 下一个
        // _run==3 为一步式（创建即终位，无修正步骤、无延迟语义）
        private void TickNative()
        {
            switch (_step)
            {
                case 0:
                    if (_count >= 20) { Finish(_run == 3 ? "原生一步式完成" : "原生支完成"); return; }
                    _count++;
                    StatusText.Text = (_run == 3 ? "原生一步式：# " : "原生：# ") + _count +
                        " / 20" + (_run == 3 ? "" : "（延迟 " + DelayMs + " ms）");
                    _native = _run == 3 ? NativeFlashWindow.CreateAtTarget() : NativeFlashWindow.Create();
                    _step = 1;
                    if (_run != 3 && DelayMs > 0)
                    {
                        Next(TimeSpan.FromMilliseconds(DelayMs));
                        return;
                    }
                    TickNative();   // 零延迟/一步式：同拍直接显示（最小间隔）
                    return;

                case 1:
                    NativeFlashWindow.Show(_native);
                    _step = 2;
                    Next(TimeSpan.FromMilliseconds(400));
                    return;

                case 2:
                    NativeFlashWindow.Destroy(_native);
                    _native = IntPtr.Zero;
                    _step = 0;
                    Next(TimeSpan.FromMilliseconds(120));
                    return;
            }
        }

        // 库窗支：开 → 驻留 550 → 关 → 间歇 100 → 下一个
        private void TickLibrary()
        {
            switch (_step)
            {
                case 0:
                    if (_count >= 20) { Finish("库窗支完成"); return; }
                    _count++;
                    StatusText.Text = "库窗：# " + _count + " / 20";
                    _libWindow = new SystemWindow
                    {
                        Owner = this,
                        Width = 460,
                        Height = 300,
                        WindowStartupLocation = WindowStartupLocation.CenterOwner,
                        Content = new Border { Background = Brushes.Black },
                    };
                    _libWindow.Show();
                    _step = 1;
                    Next(TimeSpan.FromMilliseconds(550));
                    return;

                case 1:
                    _libWindow.Close();
                    _libWindow = null;
                    _step = 0;
                    Next(TimeSpan.FromMilliseconds(100));
                    return;
            }
        }

        private void Finish(string text)
        {
            _timer.Stop();
            _timer = null;
            _run = 0;
            StatusText.Text = text;
            SetBusy(false);
        }

        private void SetBusy(bool busy)
        {
            RunNativeButton.IsEnabled = !busy;
            RunDirectButton.IsEnabled = !busy;
            RunLibraryButton.IsEnabled = !busy;
            DelaySlider.IsEnabled = !busy;
        }
    }
}
