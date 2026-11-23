using System;
using System.Runtime.InteropServices;
using System.Windows;
using WinFrame.Interop;
using WinFrame.Native;
using static WinFrame.Interop.NativeConstants;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>全屏（IsFullScreen）：进入盖显示器、退出还原、状态守卫与命令闸。</summary>
    public class FullScreenTests
    {
        // ── 进入：几何盖显示器、frame 样式剥除、chrome 收起 ──

        [Fact]
        public void SystemWindow_enter_covers_monitor_and_strips_frame()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 300 };
                window.Show();
                try
                {
                    window.IsFullScreen = true;
                    AssertFullScreenGeometry(window);
                    // frame 样式剥除：原生 chrome（标题栏/边框/resize）随之收起
                    int style = (int)NativeMethods.GetWindowLongPtr(window.Handle, GWL_STYLE);
                    Assert.Equal(0, style & (WS_CAPTION | WS_THICKFRAME));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void ChromeWindow_enter_covers_monitor_and_collapses_title_bar()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 300 };
                window.Show();
                try
                {
                    var titleBar = window.Template.FindName("TitleBar", window) as TitleBar;
                    Assert.NotNull(titleBar);
                    Assert.Equal(Visibility.Visible, titleBar.Visibility);

                    window.IsFullScreen = true;
                    AssertFullScreenGeometry(window);
                    // 默认模板折叠标题栏（chrome 收起语义，与 SystemWindow 对称）
                    Assert.Equal(Visibility.Collapsed, titleBar.Visibility);

                    window.IsFullScreen = false;
                    Assert.Equal(Visibility.Visible, titleBar.Visibility);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 退出：几何/样式/状态还原 ──

        [Fact]
        public void Exit_restores_geometry_and_frame_styles()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 300 };
                window.Show();
                try
                {
                    NativeMethods.GetWindowRect(window.Handle, out RECT before);
                    int styleBefore = (int)NativeMethods.GetWindowLongPtr(window.Handle, GWL_STYLE);

                    window.IsFullScreen = true;
                    window.IsFullScreen = false;

                    NativeMethods.GetWindowRect(window.Handle, out RECT after);
                    AssertRectEqual(before, after);
                    int styleAfter = (int)NativeMethods.GetWindowLongPtr(window.Handle, GWL_STYLE);
                    Assert.Equal(styleBefore & (WS_CAPTION | WS_THICKFRAME),
                        styleAfter & (WS_CAPTION | WS_THICKFRAME));
                    Assert.Equal(WindowState.Normal, window.WindowState);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Tool_window_enter_exit_restores_geometry()
        {
            // ShowInAltTab=false 置 WS_EX_TOOLWINDOW：placement 的坐标单位
            // 变为屏幕坐标，与普通窗（工作区坐标）的换算互不影响
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 300, ShowInAltTab = false };
                window.Show();
                try
                {
                    NativeMethods.GetWindowRect(window.Handle, out RECT before);
                    window.IsFullScreen = true;
                    AssertFullScreenGeometry(window);
                    window.IsFullScreen = false;

                    NativeMethods.GetWindowRect(window.Handle, out RECT after);
                    AssertRectEqual(before, after);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Tool_window_exit_returns_to_maximized_with_saved_restore_bounds()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 300, ShowInAltTab = false };
                window.Show();
                try
                {
                    RECT normalBounds = GetPlacement(window).rcNormalPosition;

                    window.WindowState = WindowState.Maximized;
                    window.IsFullScreen = true;
                    Assert.Equal(WindowState.Normal, window.WindowState);
                    window.IsFullScreen = false;

                    Assert.Equal(WindowState.Maximized, window.WindowState);
                    // 工具窗 rcNormalPosition 本就是屏幕坐标，往返不得漂移
                    AssertRectEqual(normalBounds, GetPlacement(window).rcNormalPosition);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── placement 坐标单位（任务栏左/顶时工作区原点≠屏幕原点）──

        [Fact]
        public void Placement_coordinates_normalize_work_area_offset()
        {
            var screen = new RECT { left = 100, top = 80, right = 500, bottom = 380 };

            // 普通窗：工作区坐标 = 屏幕坐标 - (rcWork 原点 - rcMonitor 原点)
            var workspace = WindowPlacementCoordinates.ScreenToWorkspace(
                screen, toolWindow: false, workDx: 60, workDy: 40);
            AssertRectEqual(
                new RECT { left = 40, top = 40, right = 440, bottom = 340 }, workspace);
            AssertRectEqual(
                screen,
                WindowPlacementCoordinates.WorkspaceToScreen(
                    workspace, toolWindow: false, workDx: 60, workDy: 40));

            // 工具窗：placement 本就是屏幕坐标，偏移不参与
            AssertRectEqual(
                screen,
                WindowPlacementCoordinates.ScreenToWorkspace(
                    screen, toolWindow: true, workDx: 60, workDy: 40));
            AssertRectEqual(
                screen,
                WindowPlacementCoordinates.WorkspaceToScreen(
                    screen, toolWindow: true, workDx: 60, workDy: 40));
        }

        [Fact]
        public void Exit_returns_to_maximized_with_saved_restore_bounds()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 300 };
                window.Show();
                try
                {
                    RECT normalBounds = GetPlacement(window).rcNormalPosition;

                    window.WindowState = WindowState.Maximized;
                    window.IsFullScreen = true;
                    // 进入用 SW_SHOWNORMAL 直达全屏矩形，WPF 状态随之 Normal
                    Assert.Equal(WindowState.Normal, window.WindowState);
                    window.IsFullScreen = false;

                    Assert.Equal(WindowState.Maximized, window.WindowState);
                    // rcNormalPosition 静默写回：之后从最大化还原回到原大小
                    AssertRectEqual(normalBounds, GetPlacement(window).rcNormalPosition);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 全屏禁最大化：命令闸 + 状态守卫 ──

        [Fact]
        public void Maximize_command_swallowed_in_fullscreen()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 300 };
                window.Show();
                try
                {
                    window.IsFullScreen = true;
                    // 命令闸：SC_MAXIMIZE 吞掉（Win+Up/任务栏菜单/直发同管线）
                    NativeMethods.SendMessage(window.Handle, WM_SYSCOMMAND, (nint)SC_MAXIMIZE, 0);
                    Assert.Equal(WindowState.Normal, window.WindowState);
                    Assert.True(window.IsFullScreen);
                    AssertFullScreenGeometry(window);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Programmatic_maximize_reset_in_fullscreen()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 300 };
                window.Show();
                try
                {
                    window.IsFullScreen = true;
                    // 守卫兜命令闸外的路径（Snap 布局/程序化赋值）：拨回 Normal
                    window.WindowState = WindowState.Maximized;
                    Assert.Equal(WindowState.Normal, window.WindowState);
                    Assert.True(window.IsFullScreen);
                    AssertFullScreenGeometry(window);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── XAML 预设补偿 ──

        [Fact]
        public void Preset_before_show_applies_on_handle_ready()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 300, IsFullScreen = true };
                window.Show();
                try
                {
                    Assert.True(window.IsFullScreen);
                    AssertFullScreenGeometry(window);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 命中降级：全屏禁 resize ──

        [Fact]
        public void ChromeWindow_resize_hit_disabled_in_fullscreen()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 300 };
                window.Show();
                try
                {
                    NativeMethods.GetWindowRect(window.Handle, out RECT wr);
                    int x = wr.left + 2;
                    int y = (wr.top + wr.bottom) / 2;

                    // 对照：普通态左缘命中 resize
                    nint hit = NativeMethods.SendMessage(window.Handle, WM_NCHITTEST, 0, MakeLParam(x, y));
                    Assert.Equal((nint)(int)HitTestCode.Left, hit);

                    window.IsFullScreen = true;
                    // 全屏窗口即整个屏幕：边缘命中降级为客户区
                    hit = NativeMethods.SendMessage(window.Handle, WM_NCHITTEST, 0, MakeLParam(x, y));
                    Assert.Equal((nint)(int)HitTestCode.Client, hit);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 命令：Toggle 切换、Exit 只出不进（CanExecute 门控）──

        [Fact]
        public void Toggle_command_flips_fullscreen()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 300 };
                window.Show();
                try
                {
                    WindowBase.ToggleFullScreenCommand.Execute(null, window);
                    Assert.True(window.IsFullScreen);
                    WindowBase.ToggleFullScreenCommand.Execute(null, window);
                    Assert.False(window.IsFullScreen);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Exit_command_only_exits()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 300 };
                window.Show();
                try
                {
                    // 不在全屏：CanExecute=false，执行被拒（无事可退不吃键）
                    Assert.False(WindowBase.ExitFullScreenCommand.CanExecute(null, window));
                    WindowBase.ExitFullScreenCommand.Execute(null, window);
                    Assert.False(window.IsFullScreen);

                    window.IsFullScreen = true;
                    Assert.True(WindowBase.ExitFullScreenCommand.CanExecute(null, window));
                    WindowBase.ExitFullScreenCommand.Execute(null, window);
                    Assert.False(window.IsFullScreen);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Toggle_command_can_execute_always()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 300 };
                window.Show();
                try
                {
                    Assert.True(WindowBase.ToggleFullScreenCommand.CanExecute(null, window));
                    window.IsFullScreen = true;
                    Assert.True(WindowBase.ToggleFullScreenCommand.CanExecute(null, window));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 断言/装配辅助 ──

        private static void AssertFullScreenGeometry(WindowBase window)
        {
            var monitor = NativeMethods.MonitorFromWindow(window.Handle, MONITOR_DEFAULTTONEAREST);
            var mi = new MONITORINFO();
            mi.cbSize = (uint)Marshal.SizeOf(typeof(MONITORINFO));
            Assert.True(NativeMethods.GetMonitorInfo(monitor, ref mi));
            NativeMethods.GetWindowRect(window.Handle, out RECT actual);
            AssertRectEqual(mi.rcMonitor, actual);
        }

        private static void AssertRectEqual(RECT expected, RECT actual)
        {
            Assert.True(
                expected.left == actual.left && expected.top == actual.top
                && expected.right == actual.right && expected.bottom == actual.bottom,
                $"rect mismatch: expected ({expected.left},{expected.top},{expected.right},{expected.bottom})"
                + $" actual ({actual.left},{actual.top},{actual.right},{actual.bottom})");
        }

        private static WINDOWPLACEMENT GetPlacement(WindowBase window)
        {
            var placement = new WINDOWPLACEMENT();
            placement.length = (uint)Marshal.SizeOf(typeof(WINDOWPLACEMENT));
            Assert.True(NativeMethods.GetWindowPlacement(window.Handle, ref placement));
            return placement;
        }

        private static nint MakeLParam(int x, int y)
            => (nint)((y << 16) | (x & 0xFFFF));
    }
}
