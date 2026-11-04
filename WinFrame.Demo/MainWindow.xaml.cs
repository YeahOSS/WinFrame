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
        }
    }
}
