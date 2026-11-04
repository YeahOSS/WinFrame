using System.IO;
using System.Windows;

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
            ProgrammaticMaximizeButton.Click += (s, e) => WindowState = WindowState.Maximized;
            StateChanging += (s, e) =>
            {
                StateEventText.Text = $"StateChanging: {e.NewState}";
                if (BlockMaximizeCheck.IsChecked == true && e.NewState == WindowState.Maximized)
                    e.Cancel = true;
            };
            DarkModeCheck.Click += (s, e) => DwmUseDarkMode = DarkModeCheck.IsChecked == true;
            foreach (var pref in System.Enum.GetValues(typeof(DwmCornerPreference)))
                CornerBox.Items.Add(pref);
            CornerBox.SelectedItem = DwmCornerPreference.Default;
            CornerBox.SelectionChanged += (s, e) => DwmCorner = (DwmCornerPreference)CornerBox.SelectedItem;
            OpenLabsButton.Click += (s, e) =>
            {
                try
                {
                    // Labs 仅 net45/net8 档（实验需 WindowChrome）：net30 Demo 同目录
                    // 没有实验 exe，向 net45 档目录探测。
                    // Path.Combine 多参重载是 .NET 4 起，net30 须两参嵌套
                    string exe = "WinFrame.Labs.GdiCorner.exe";
                    string dir = Path.GetDirectoryName(GetType().Assembly.Location) ?? ".";
                    string path = Path.Combine(dir, exe);
                    if (!File.Exists(path))
                    {
                        string net45Dir = Path.Combine(Path.Combine(dir, ".."), "net45");
                        string fallback = Path.GetFullPath(Path.Combine(net45Dir, exe));
                        if (File.Exists(fallback)) path = fallback;
                    }
                    var psi = new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true };
                    System.Diagnostics.Process.Start(psi);
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    StatusText.Text = "Labs 未构建或不存在";
                }
            };
        }
    }
}
