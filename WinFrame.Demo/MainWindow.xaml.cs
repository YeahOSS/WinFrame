namespace WinFrame.Demo
{
    public partial class MainWindow
    {
        public MainWindow()
        {
            InitializeComponent();
            Loaded += (s, e) =>
                StatusText.Text = $"Handle=0x{Handle:X}  DWM={(IsDwmEnabled ? "on" : "off")}";
            OpenDialogButton.Click += (s, e) => new DialogWindow { Owner = this }.ShowDialog();
            ProgrammaticMaximizeButton.Click += (s, e) => WindowState = System.Windows.WindowState.Maximized;
            StateChanging += (s, e) =>
            {
                StateEventText.Text = $"StateChanging: {e.NewState}";
                if (BlockMaximizeCheck.IsChecked == true && e.NewState == System.Windows.WindowState.Maximized)
                    e.Cancel = true;
            };
            DarkModeCheck.Click += (s, e) => DwmUseDarkMode = DarkModeCheck.IsChecked == true;
        }
    }
}
