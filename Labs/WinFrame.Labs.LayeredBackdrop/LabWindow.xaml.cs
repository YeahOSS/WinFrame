using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace WinFrame.Labs.LayeredBackdrop
{
    /// <summary>
    /// 分层透明窗口（WS_EX_LAYERED）× DWM 系统材质兼容性实验。
    /// 不引用主线库：P/Invoke 自带，变量完全自控（拷贝优先于抽象）。
    /// </summary>
    public partial class LabWindow
    {
        // attr 38 原始值（DWMSBT_*）
        private enum BackdropValue
        {
            Auto = 0,
            None = 1,
            Mica = 2,
            Acrylic = 3,
            MicaAlt = 4,
        }

        private nint _hwnd;

        public LabWindow()
        {
            InitializeComponent();
            SourceInitialized += (s, e) => _hwnd = new WindowInteropHelper(this).Handle;
            CloseButton.Click += (s, e) => Close();
            foreach (var v in Enum.GetValues(typeof(BackdropValue)))
                BackdropBox.Items.Add(v);
            BackdropBox.SelectedItem = BackdropValue.Auto;
            BackdropBox.SelectionChanged += (s, e) => ApplyBackdrop();
            ExtendCheck.Click += (s, e) => ApplyExtend();
            DarkCheck.Click += (s, e) => ApplyDark();
        }

        // ── 实验变量 ──

        private void ApplyBackdrop()
        {
            int value = (int)(BackdropValue)BackdropBox.SelectedItem;
            int hr = DwmSetWindowAttribute(_hwnd, 38, ref value, sizeof(int));
            RefreshStatus($"attr38 设置 {value} ({(BackdropValue)value}) hr=0x{hr:X8}");
        }

        private void ApplyExtend()
        {
            int m = ExtendCheck.IsChecked == true ? -1 : 0;
            var margins = new MARGINS { cxLeftWidth = m, cxRightWidth = m, cyTopHeight = m, cyBottomHeight = m };
            int hr = DwmExtendFrameIntoClientArea(_hwnd, ref margins);
            RefreshStatus($"扩帧 {m} hr=0x{hr:X8}");
        }

        private void ApplyDark()
        {
            int value = DarkCheck.IsChecked == true ? 1 : 0;
            int hr = DwmSetWindowAttribute(_hwnd, 20, ref value, sizeof(int));
            RefreshStatus($"attr20 设置 {value} hr=0x{hr:X8}");
        }

        // 设置与读回都显示：分层窗口是否「接受」属性、读回是否一致
        private void RefreshStatus(string prefix)
        {
            int read = 0;
            int hr = DwmGetWindowAttribute(_hwnd, 38, ref read, sizeof(int));
            StatusText.Text = hr >= 0
                ? $"{prefix}；读回={read} ({(BackdropValue)read})"
                : $"{prefix}；读回失败 hr=0x{hr:X8}";
        }

        private void OnHeaderPressed(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        // ── P/Invoke（实验自带，net30 起可用） ──

        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS
        {
            public int cxLeftWidth;
            public int cxRightWidth;
            public int cyTopHeight;
            public int cyBottomHeight;
        }

        [DllImport("dwmapi.dll", ExactSpelling = true)]
        private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll", ExactSpelling = true)]
        private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, ref int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll", ExactSpelling = true)]
        private static extern int DwmExtendFrameIntoClientArea(nint hwnd, ref MARGINS pMarInset);
    }
}
