using System.Windows;

namespace WinFrame.Labs.GdiCorner
{
    public partial class LabWindow
    {
        private double _clientRadius; // 客户区边框当前圆角（DIP）

        public LabWindow()
        {
            InitializeComponent();
            // 最大化时客户区圆角收平（窗口外形由 WindowChrome / DWM 各自处理）
            StateChanged += (s, e) => UpdateClientCorner();
        }

        private void OnModeChecked(object sender, RoutedEventArgs e)
        {
            if (ReferenceEquals(sender, ModeDwmRound))
                SetMode(0, DwmCornerPreference.Round, 8);
            else if (ReferenceEquals(sender, ModeDwmSmall))
                SetMode(0, DwmCornerPreference.RoundSmall, 4);
            else if (ReferenceEquals(sender, ModeGdi8))
                SetMode(8, DwmCornerPreference.DoNotRound, 8);
            else if (ReferenceEquals(sender, ModeGdi4))
                SetMode(4, DwmCornerPreference.DoNotRound, 4);
            else
                SetMode(0, DwmCornerPreference.DoNotRound, 0);
        }

        // GDI 档直接驱动 WindowChrome.CornerRadius：其内部实现即
        // CreateRoundRectRgn + SetWindowRgn（见 README 原理），resize/最大化的
        // 区域重建亦由 WindowChrome 托管，实验不再自建 rgn 封装
        private void SetMode(double chromeRadius, DwmCornerPreference corner, double clientRadius)
        {
            _clientRadius = clientRadius;
            DwmCorner = corner;
            Chrome.CornerRadius = new CornerRadius(chromeRadius);
            UpdateClientCorner();
        }

        private void UpdateClientCorner()
        {
            ClientBorder.CornerRadius = WindowState == System.Windows.WindowState.Normal
                ? new CornerRadius(_clientRadius)
                : new CornerRadius(0);
        }

        private void CloseWindow(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
