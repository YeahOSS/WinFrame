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
            foreach (var pref in System.Enum.GetValues(typeof(DwmCornerPreference)))
                CornerBox.Items.Add(pref);
            CornerBox.SelectedItem = DwmCornerPreference.Default;
            CornerBox.SelectionChanged += (s, e) => DwmCorner = (DwmCornerPreference)CornerBox.SelectedItem;
        }
    }
}
