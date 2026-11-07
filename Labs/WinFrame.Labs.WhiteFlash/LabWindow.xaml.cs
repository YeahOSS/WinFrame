using System.Windows;

namespace WinFrame.Labs.WhiteFlash
{
    public partial class LabWindow
    {
        public LabWindow()
        {
            InitializeComponent();
            // XAML 初始赋值不触发 ValueChanged，手动同步一次（默认最大值开箱即观察）
            void SyncLatency()
            {
                Latency.DelayMs = (int)LatencySlider.Value;
                LatencyLabel.Text = $"{Latency.DelayMs} ms";
            }
            LatencySlider.ValueChanged += (s, e) => SyncLatency();
            SyncLatency();
        }

        private void OnOpenDark(object sender, RoutedEventArgs e)
            => new DarkWindow { Owner = this }.Show();

        private void OnOpenGradient(object sender, RoutedEventArgs e)
            => new GradientWindow { Owner = this }.Show();

        private void OnOpenNative(object sender, RoutedEventArgs e)
            => new NativeDarkWindow { Owner = this }.Show();

        private void OnOpenNativeGradient(object sender, RoutedEventArgs e)
            => new NativeGradientWindow { Owner = this }.Show();
    }
}
