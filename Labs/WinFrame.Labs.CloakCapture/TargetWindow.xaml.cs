using System;
using System.Windows.Threading;

namespace WinFrame.Labs.CloakCapture
{
    /// <summary>
    /// 被测目标窗：品红底 + 50ms 走时时钟。
    /// </summary>
    public partial class TargetWindow : SystemWindow
    {
        private readonly DispatcherTimer _clock;

        public TargetWindow()
        {
            InitializeComponent();

            _clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _clock.Tick += (s, e) => ClockText.Text = DateTime.Now.ToString("HH:mm:ss.fff");
            _clock.Start();
            ClockText.Text = DateTime.Now.ToString("HH:mm:ss.fff");

            Closed += (s, e) => _clock.Stop();
        }
    }
}
