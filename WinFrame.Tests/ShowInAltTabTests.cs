using System.Windows;
using WinFrame.Interop;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>Alt+Tab 可见性：ShowInAltTab 对 TOOLWINDOW/APPWINDOW 两位的读写、样式修正与位置不变性。</summary>
    public class ShowInAltTabTests
    {
        private const int ToolWindow = NativeConstants.WS_EX_TOOLWINDOW;
        private const int AppWindow = NativeConstants.WS_EX_APPWINDOW;

        private static int ExStyle(WindowBase window)
            => (int)NativeMethods.GetWindowLongPtr(window.Handle, NativeConstants.GWL_EXSTYLE);

        [Fact]
        public void Defaults_to_true()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 200, Height = 120 };
                try
                {
                    Assert.True(window.ShowInAltTab);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Disabling_hides_from_alttab_and_taskbar()
        {
            // false = 置 TOOLWINDOW + 摘 APPWINDOW（APPWINDOW 优先，留着
            // 就藏不住）；恢复 true 时 APPWINDOW 随 ShowInTaskbar=true 回来
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200, Title = "AltTab" };
                window.Show();
                try
                {
                    int initial = ExStyle(window);
                    Assert.NotEqual(0, initial & AppWindow);   // ShowInTaskbar 默认 true
                    Assert.Equal(0, initial & ToolWindow);

                    window.ShowInAltTab = false;
                    int hidden = ExStyle(window);
                    Assert.NotEqual(0, hidden & ToolWindow);
                    Assert.Equal(0, hidden & AppWindow);

                    window.ShowInAltTab = true;
                    int shown = ExStyle(window);
                    Assert.Equal(0, shown & ToolWindow);
                    Assert.NotEqual(0, shown & AppWindow);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Preset_before_show_applies_on_handle_ready()
        {
            // XAML 预设：属性变更回调在句柄就绪前早退，句柄就绪时补偿应用
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200, ShowInAltTab = false };
                window.Show();
                try
                {
                    int exStyle = ExStyle(window);
                    Assert.NotEqual(0, exStyle & ToolWindow);
                    Assert.Equal(0, exStyle & AppWindow);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Tool_window_style_shares_the_bit()
        {
            // TOOLWINDOW 位归 WindowStyle.ToolWindow 与属性共用：
            // 属性 true 时不清 WPF 设的位，false 时保留位并摘 APPWINDOW
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow
                {
                    Width = 300,
                    Height = 200,
                    WindowStyle = WindowStyle.ToolWindow,
                };
                window.Show();
                try
                {
                    Assert.NotEqual(0, ExStyle(window) & ToolWindow);

                    window.ShowInAltTab = false;
                    int hidden = ExStyle(window);
                    Assert.NotEqual(0, hidden & ToolWindow);
                    Assert.Equal(0, hidden & AppWindow);

                    window.ShowInAltTab = true;
                    Assert.NotEqual(0, ExStyle(window) & ToolWindow);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Window_style_changes_keep_effective_bit()
        {
            // WPF 改 WindowStyle 会重算扩展样式位（清 TOOLWINDOW 再按样式
            // 设置）：WM_STYLECHANGING 修正保证属性态不被冲掉
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    window.ShowInAltTab = false;

                    window.WindowStyle = WindowStyle.None;
                    int none = ExStyle(window);
                    Assert.NotEqual(0, none & ToolWindow);
                    Assert.Equal(0, none & AppWindow);

                    window.WindowStyle = WindowStyle.SingleBorderWindow;
                    int bordered = ExStyle(window);
                    Assert.NotEqual(0, bordered & ToolWindow);
                    Assert.Equal(0, bordered & AppWindow);

                    window.ShowInAltTab = true;
                    int restored = ExStyle(window);
                    Assert.Equal(0, restored & ToolWindow);
                    Assert.NotEqual(0, restored & AppWindow);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Show_in_taskbar_change_does_not_bypass()
        {
            // ShowInTaskbar 变更会重写 APPWINDOW：属性关闭 Alt+Tab 期间
            // 任何来源的写入都被修正摘除；恢复后按 ShowInTaskbar 归还
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    window.ShowInAltTab = false;

                    window.ShowInTaskbar = false;
                    int noTaskbar = ExStyle(window);
                    Assert.NotEqual(0, noTaskbar & ToolWindow);
                    Assert.Equal(0, noTaskbar & AppWindow);

                    window.ShowInTaskbar = true;   // WPF 置 APPWINDOW → 修正摘除
                    int forced = ExStyle(window);
                    Assert.NotEqual(0, forced & ToolWindow);
                    Assert.Equal(0, forced & AppWindow);

                    window.ShowInAltTab = true;
                    int restored = ExStyle(window);
                    Assert.Equal(0, restored & ToolWindow);
                    Assert.NotEqual(0, restored & AppWindow);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Toggling_keeps_window_position()
        {
            // 工具窗位的 GetWindowPlacement 坐标语义不同（屏幕 vs 工作区）：
            // 切换前后物理矩形与 WPF 逻辑坐标都不得漂移
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow
                {
                    Width = 300,
                    Height = 200,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = 220,
                    Top = 160,
                };
                window.Show();
                try
                {
                    Assert.True(NativeMethods.GetWindowRect(window.Handle, out RECT before));

                    window.ShowInAltTab = false;
                    Assert.True(NativeMethods.GetWindowRect(window.Handle, out RECT after));

                    Assert.Equal(before.left, after.left);
                    Assert.Equal(before.top, after.top);
                    Assert.Equal(before.right, after.right);
                    Assert.Equal(before.bottom, after.bottom);
                    Assert.InRange(window.Left, 219.0, 221.0);
                    Assert.InRange(window.Top, 159.0, 161.0);
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
