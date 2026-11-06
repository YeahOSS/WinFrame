using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace WinFrame.Labs.NativeChrome
{
    /// <summary>
    /// 原生 chrome 显隐开关实验：普通 WPF Window（默认 chrome，不引主线库）
    /// 直连三组 API——WTNCA 三标志（主题属性）、WS_SYSMENU 样式位、仿
    /// WinForms 的 ShowIcon 方案（DLGMODALFRAME + 清句柄 + 拦截）。
    /// Snap Layout / ShowIcon 调研探针，变量完全自控（拷贝优先于抽象）。
    /// </summary>
    public partial class LabWindow
    {
        private nint _hwnd;

        // ── 仿 WinForms ShowIcon 方案状态 ──
        private bool _iconStyleInitialized;
        private bool _hadDialogModalFrame;
        private bool _iconHidden;
        private bool _updatingIcon;
        private nint _savedSmallIcon;
        private nint _savedBigIcon;

        public LabWindow()
        {
            InitializeComponent();
            Icon = MakeDemoIcon();
            SourceInitialized += (s, e) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(_hwnd).AddHook(new HwndSourceHook(WndProc));
            };
            NoDrawCaptionCheck.Click += (s, e) => ApplyWtncaBit(0x00000001, NoDrawCaptionCheck.IsChecked == true);
            // 单项与合并框状态同步：程序设 IsChecked 不触发 Click，无递归
            NoDrawIconCheck.Click += (s, e) =>
            {
                ApplyWtncaBit(0x00000002, NoDrawIconCheck.IsChecked == true);
                CombinedIconCheck.IsChecked = NoDrawIconCheck.IsChecked == true && NoSysMenuCheck.IsChecked == true;
            };
            NoSysMenuCheck.Click += (s, e) =>
            {
                ApplyWtncaBit(0x00000004, NoSysMenuCheck.IsChecked == true);
                CombinedIconCheck.IsChecked = NoDrawIconCheck.IsChecked == true && NoSysMenuCheck.IsChecked == true;
            };
            // 合并 0x6：单次调用同设同清（ShowIcon 路线），勾/清同步两个单项框
            CombinedIconCheck.Click += (s, e) =>
            {
                bool on = CombinedIconCheck.IsChecked == true;
                ApplyWtncaBit(0x00000006, on);
                NoDrawIconCheck.IsChecked = on;
                NoSysMenuCheck.IsChecked = on;
            };
            RemoveSysMenuCheck.Click += (s, e) => ApplySysMenuStyle();
            HideIconCheck.Click += (s, e) => ApplyShowIcon();
            ResetIconButton.Click += (s, e) =>
            {
                Icon = MakeDemoIcon();
                RefreshStatus("重设 WPF Icon 属性（已触发 WM_SETICON）");
            };
        }

        // ── 实验变量 ──

        // WTNCA 单标志：dwMask 只含本位，可任意组合；属性只写不可读回。
        // 顺序黏滞：NODRAWICON 与 NOSYSMENU 须同设同清（合并 dwMask=0x6），
        // 分次清位（先清 NOSYSMENU 再清 NODRAWICON）图标永久空白
        private void ApplyWtncaBit(int bit, bool on)
        {
            var options = new WtaOptions { dwFlags = on ? (uint)bit : 0, dwMask = (uint)bit };
            int hr = SetWindowThemeAttribute(
                _hwnd, WTA_NONCLIENT, ref options, Marshal.SizeOf(typeof(WtaOptions)));
            RefreshStatus(string.Format(
                "WTNCA 位 0x{0:X} {1} hr=0x{2:X8}", bit, on ? "设" : "清", hr));
        }

        // WS_SYSMENU 样式位：勾=剥、取消=补；SWP_FRAMECHANGED 触发 NC/DWM 框架重算
        private void ApplySysMenuStyle()
        {
            int style = (int)GetWindowLongPtr(_hwnd, GWL_STYLE);
            bool remove = RemoveSysMenuCheck.IsChecked == true;
            int newStyle = remove ? style & ~WS_SYSMENU : style | WS_SYSMENU;
            if (newStyle != style)
                SetWindowLongPtr(_hwnd, GWL_STYLE, (nint)newStyle);
            SetWindowPos(_hwnd, 0, 0, 0, 0, 0,
                SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_FRAMECHANGED);
            RefreshStatus(string.Format(
                "WS_SYSMENU={0}", (newStyle & WS_SYSMENU) != 0 ? 1 : 0));
        }

        // 仿 WinForms ShowIcon：DLGMODALFRAME 防类图标回落绘制 + WM_SETICON
        // 设 0 清句柄（旧句柄存留待恢复）+ WndProc 拦截外部更新
        private void ApplyShowIcon()
        {
            bool show = HideIconCheck.IsChecked != true;
            int exStyle = (int)GetWindowLongPtr(_hwnd, GWL_EXSTYLE);
            if (!_iconStyleInitialized)
            {
                _iconStyleInitialized = true;
                _hadDialogModalFrame = (exStyle & WS_EX_DLGMODALFRAME) != 0;
            }
            int newExStyle = !show || _hadDialogModalFrame
                ? exStyle | WS_EX_DLGMODALFRAME
                : exStyle & ~WS_EX_DLGMODALFRAME;
            if (newExStyle != exStyle)
                SetWindowLongPtr(_hwnd, GWL_EXSTYLE, (nint)newExStyle);

            _updatingIcon = true;
            try
            {
                if (show)
                {
                    SendSetIcon(ICON_SMALL, _savedSmallIcon);
                    SendSetIcon(ICON_BIG, _savedBigIcon);
                    _iconHidden = false;
                }
                else
                {
                    _savedSmallIcon = SendSetIcon(ICON_SMALL, 0);
                    _savedBigIcon = SendSetIcon(ICON_BIG, 0);
                    _iconHidden = true;
                }
            }
            finally
            {
                _updatingIcon = false;
            }

            SetWindowPos(_hwnd, 0, 0, 0, 0, 0,
                SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_FRAMECHANGED);
            RefreshStatus(show
                ? "ShowIcon=显示（句柄已恢复）"
                : "ShowIcon=隐藏（仿 WinForms：DLGMODALFRAME + 清句柄）");
        }

        private nint SendSetIcon(int iconType, nint icon)
            => SendMessageW(_hwnd, WM_SETICON, (nint)iconType, icon);

        // 图标隐藏期间拦截外部 WM_SETICON（如 WPF Icon 属性变化）：
        // 新句柄留存（恢复时取最新图标），吞掉不落屏
        private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
        {
            if (msg == WM_SETICON && _iconHidden && !_updatingIcon)
            {
                if ((int)wParam == ICON_SMALL) _savedSmallIcon = lParam;
                else if ((int)wParam == ICON_BIG) _savedBigIcon = lParam;
                handled = true;
            }
            return 0;
        }

        private void RefreshStatus(string text)
        {
            StatusText.Text = text;
        }

        // 演示图标：几何绘制免资源文件
        private static ImageSource MakeDemoIcon()
        {
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xC2, 0x3B, 0x3B)), null, new Rect(0, 0, 16, 16));
                dc.DrawRectangle(Brushes.White, null, new Rect(4, 4, 8, 8));
            }
            var image = new DrawingImage(visual.Drawing);
            image.Freeze();
            return image;
        }

        // ── P/Invoke（实验自带，net30 起可用） ──

        private const int WTA_NONCLIENT = 1;
        private const int WS_SYSMENU = 0x00080000;
        private const int WS_EX_DLGMODALFRAME = 0x00000001;
        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const int WM_SETICON = 0x0080;
        private const int ICON_SMALL = 0;
        private const int ICON_BIG = 1;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_FRAMECHANGED = 0x0020;

        [StructLayout(LayoutKind.Sequential)]
        private struct WtaOptions
        {
            public uint dwFlags;
            public uint dwMask;
        }

        [DllImport("uxtheme.dll", ExactSpelling = true)]
        private static extern int SetWindowThemeAttribute(
            nint hwnd, int eAttribute, ref WtaOptions pvAttribute, int cbAttribute);

        // Get/SetWindowLongPtrW 仅 64 位系统导出，32 位进程走 Get/SetWindowLongW
        // （样式位 32 位足够）——按进程位数分派
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", ExactSpelling = true)]
        private static extern nint GetWindowLongPtrW(nint hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", ExactSpelling = true)]
        private static extern int GetWindowLongW(nint hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", ExactSpelling = true)]
        private static extern nint SetWindowLongPtrW(nint hWnd, int nIndex, nint dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW", ExactSpelling = true)]
        private static extern int SetWindowLongW(nint hWnd, int nIndex, int dwNewLong);

        private static nint GetWindowLongPtr(nint hWnd, int nIndex)
            => IntPtr.Size == 8
                ? GetWindowLongPtrW(hWnd, nIndex)
                : (nint)GetWindowLongW(hWnd, nIndex);

        private static nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong)
            => IntPtr.Size == 8
                ? SetWindowLongPtrW(hWnd, nIndex, dwNewLong)
                : (nint)SetWindowLongW(hWnd, nIndex, (int)dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowPos", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(
            nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        // WM_SETICON 读写：返回旧图标句柄（lParam=0 即清除）
        [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
        private static extern nint SendMessageW(nint hWnd, int msg, nint wParam, nint lParam);
    }
}
