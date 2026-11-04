using System.IO;
using System.Windows;
using System.Windows.Media;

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
            // DWM 三色预设：文字色不放 None（官方未定义该态）
            Color rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
            var presets = new[]
            {
                DwmColor.Default,
                DwmColor.None,
                DwmColor.FromColor(rgb(0x20, 0x20, 0x20)),
                DwmColor.FromColor(rgb(0xC2, 0x3B, 0x3B)),
                DwmColor.FromColor(rgb(0x3B, 0x6E, 0xC2)),
            };
            var textPresets = new[]
            {
                DwmColor.Default,
                DwmColor.FromColor(rgb(0x20, 0x20, 0x20)),
                DwmColor.FromColor(rgb(0xE8, 0xE8, 0xE8)),
                DwmColor.FromColor(rgb(0xC2, 0x3B, 0x3B)),
            };
            foreach (var c in presets)
            {
                BorderColorBox.Items.Add(c);
                CaptionColorBox.Items.Add(c);
            }
            foreach (var c in textPresets)
                TextColorBox.Items.Add(c);
            BorderColorBox.SelectionChanged += (s, e) => DwmBorderColor = (DwmColor)BorderColorBox.SelectedItem;
            CaptionColorBox.SelectionChanged += (s, e) => DwmCaptionColor = (DwmColor)CaptionColorBox.SelectedItem;
            TextColorBox.SelectionChanged += (s, e) => DwmTextColor = (DwmColor)TextColorBox.SelectedItem;
            foreach (var backdrop in System.Enum.GetValues(typeof(DwmBackdrop)))
                BackdropBox.Items.Add(backdrop);
            // 材质档才谈扩帧与背景透明：Auto/None 下两者无意义（库侧纯色档
            // 恒不扩展），扩展开关禁用且窗口保持不透明底色
            BackdropBox.SelectionChanged += (s, e) =>
            {
                DwmBackdropType = (DwmBackdrop)BackdropBox.SelectedItem;
                bool wantsMaterial = DwmBackdropType != DwmBackdrop.Auto
                    && DwmBackdropType != DwmBackdrop.None;
                ExtendBackdropCheck.IsEnabled = wantsMaterial;
                if (wantsMaterial) ApplyExtendState();
                else Background = SystemColors.WindowBrush;
            };
            BackdropBox.SelectedItem = DwmBackdrop.Auto;
            ExtendBackdropCheck.Click += (s, e) => ApplyExtendState();
            KeepActiveCheck.Click += (s, e) => KeepActiveVisuals = KeepActiveCheck.IsChecked == true;
            OpenLabsButton.Click += (s, e) => StartLabs("WinFrame.Labs.GdiCorner.exe");
            OpenLayeredLabsButton.Click += (s, e) => StartLabs("WinFrame.Labs.LayeredBackdrop.exe");
        }

        // 按文件名启动 Labs 实验（与 Demo 同目录同 TFM 输出）。
        // 部分实验仅 net45/net8 档：net30 Demo 同目录没有实验 exe 时向 net45 档探测。
        // Path.Combine 多参重载是 .NET 4 起，net30 须两参嵌套
        private void StartLabs(string exe)
        {
            try
            {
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
        }

        // 扩展开关应用：勾选 = 玻璃帧扩至全窗 + 背景透明（透出材质的两条件，
        // 背景属消费者决策故由 Demo 联动）；取消 = 仅标题栏材质，还原窗口底色
        private void ApplyExtendState()
        {
            bool extend = ExtendBackdropCheck.IsChecked == true;
            DwmExtendFrameToClient = extend;
            Background = extend ? Brushes.Transparent : SystemColors.WindowBrush;
        }
    }
}
