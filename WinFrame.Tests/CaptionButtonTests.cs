using System;
using System.Runtime.InteropServices;
using System.Windows;
using WinFrame.Interop;
using Xunit;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame.Tests
{
    /// <summary>
    /// 标题栏三键显隐：ShowMinimizeButton/ShowMaximizeButton/ShowCloseButton
    /// 与 ResizeMode 正交（保留 resize 能力逐键裁剪）。原生侧=样式位/系统
    /// 菜单使能（灰显与隐藏随系统渲染），ChromeWindow=模板按钮隐藏。
    /// </summary>
    public class CaptionButtonTests
    {
        [Fact]
        public void Button_properties_default_to_true()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    Assert.True(window.ShowMinimizeButton);
                    Assert.True(window.ShowMaximizeButton);
                    Assert.True(window.ShowCloseButton);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void System_window_min_max_styles_follow_properties()
        {
            // min/max 能力位跟随属性清/置；恢复属性位回（resize 能力
            // WS_THICKFRAME 不受影响，本测试不动）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    AssertStyle(window, WS_MINIMIZEBOX, true);
                    AssertStyle(window, WS_MAXIMIZEBOX, true);

                    window.ShowMaximizeButton = false;
                    AssertStyle(window, WS_MAXIMIZEBOX, false);
                    AssertStyle(window, WS_MINIMIZEBOX, true);

                    window.ShowMinimizeButton = false;
                    AssertStyle(window, WS_MINIMIZEBOX, false);

                    window.ShowMinimizeButton = true;
                    window.ShowMaximizeButton = true;
                    AssertStyle(window, WS_MINIMIZEBOX, true);
                    AssertStyle(window, WS_MAXIMIZEBOX, true);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Button_properties_do_not_override_resize_mode()
        {
            // 属性不推翻 ResizeMode 的裁剪：NoResize 下置 true 不出按钮，
            // CanMinimize 只放行最小化位（与 WPF 按钮逻辑一致）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    window.ResizeMode = ResizeMode.NoResize;
                    window.ShowMinimizeButton = true;
                    window.ShowMaximizeButton = true;
                    AssertStyle(window, WS_MINIMIZEBOX, false);
                    AssertStyle(window, WS_MAXIMIZEBOX, false);

                    window.ResizeMode = ResizeMode.CanMinimize;
                    AssertStyle(window, WS_MINIMIZEBOX, true);
                    AssertStyle(window, WS_MAXIMIZEBOX, false);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Resize_mode_change_does_not_revert_button_properties()
        {
            // 关键回归：WPF 的 ResizeMode 变更重算样式位（NoResize→CanResize
            // 重置 min/max 两位）不得冲掉按钮属性的写入（WM_STYLECHANGING 覆写）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    window.ShowMinimizeButton = false;
                    window.ShowMaximizeButton = false;
                    window.ResizeMode = ResizeMode.CanResize;
                    AssertStyle(window, WS_MINIMIZEBOX, false);
                    AssertStyle(window, WS_MAXIMIZEBOX, false);

                    window.ShowMinimizeButton = true;
                    AssertStyle(window, WS_MINIMIZEBOX, true);
                    AssertStyle(window, WS_MAXIMIZEBOX, false);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Close_button_disable_greys_menu_item()
        {
            // 关闭按钮无样式位：SC_CLOSE 灰显（灰显随系统绘制，按钮不消失）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    window.ShowCloseButton = false;
                    Assert.NotEqual(0u, GetMenuState(window) & MF_GRAYED);

                    window.ShowCloseButton = true;
                    Assert.Equal(0u, GetMenuState(window) & MF_GRAYED);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Commands_ignored_when_buttons_removed()
        {
            // 命令能力闸：按钮移除后对应命令不动作（程序化途径
            // WindowState 赋值/Close() 不受属性约束）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow
                {
                    ShowMinimizeButton = false,
                    ShowMaximizeButton = false,
                    ShowCloseButton = false,
                };
                try
                {
                    bool closing = false;
                    window.Closing += (s, e) => closing = true;

                    window.MinimizeCommand.Execute(null);
                    Assert.Equal(WindowState.Normal, window.WindowState);
                    window.MaximizeRestoreCommand.Execute(null);
                    Assert.Equal(WindowState.Normal, window.WindowState);
                    window.CloseCommand.Execute(null);
                    Assert.False(closing);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SysCommand_close_gated_but_programmatic_close_allowed()
        {
            // Alt+F4 翻译后即 WM_SYSCOMMAND SC_CLOSE（灰显/菜单灰只拦点击，
            // 拦不住键盘路径）——命令管线闸吞掉；Close()/WM_CLOSE（系统
            // 关窗协议：关机/任务管理器同路径）是程序化途径，放行
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 260, ShowCloseButton = false };
                window.Show();
                try
                {
                    bool closing = false;
                    window.Closing += (s, e) => closing = true;

                    SendSysCommand(window, SC_CLOSE);
                    Assert.False(closing);
                    Assert.True(window.IsVisible);

                    window.Close();
                    Assert.True(closing);
                }
                finally
                {
                    window.Close();
                }

                var window2 = new SystemWindow { Width = 400, Height = 260, ShowCloseButton = false };
                window2.Show();
                try
                {
                    bool closing = false;
                    window2.Closing += (s, e) => closing = true;
                    NativeMethods.SendMessage(window2.Handle, WM_CLOSE, 0, 0);
                    Assert.True(closing);
                }
                finally
                {
                    window2.Close();
                }
            });
        }

        [Fact]
        public void SysCommand_restore_gated_only_when_zoomed_without_maximize()
        {
            // min/max 命令同闸（任务栏右键/直发同管线）；SC_RESTORE 分态：
            // 最大化态且无最大化按钮=锁住（程序化最大化的态不被交互掉出，
            // 进出只走 WindowState）；最小化态恒放行（恢复路径——任务栏
            // 点击/双击还原已最小化窗口，拦了窗口卡死）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow
                {
                    Width = 400,
                    Height = 260,
                    ShowMinimizeButton = false,
                    ShowMaximizeButton = false,
                };
                window.Show();
                try
                {
                    SendSysCommand(window, SC_MINIMIZE);
                    Assert.Equal(WindowState.Normal, window.WindowState);
                    SendSysCommand(window, SC_MAXIMIZE);
                    Assert.Equal(WindowState.Normal, window.WindowState);

                    // 程序化最大化不受约束，但交互还原被锁
                    window.WindowState = WindowState.Maximized;
                    SendSysCommand(window, SC_RESTORE);
                    Assert.Equal(WindowState.Maximized, window.WindowState);

                    // 程序化最小化：还原是恢复路径，放行
                    window.WindowState = WindowState.Normal;
                    window.WindowState = WindowState.Minimized;
                    SendSysCommand(window, SC_RESTORE);
                    Assert.Equal(WindowState.Normal, window.WindowState);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void NcLButtonDown_caption_swallowed_when_zoomed_without_maximize()
        {
            // 最大化态锁定连拖动一起锁：标题栏按下被吞——拖动本会
            // drag-to-restore（系统拖拽循环内还原+移动，不经 SC_RESTORE，
            // 命令闸拦不到故吞消息）。未吞时合成消息落 DefWindowProc 会进
            // 模态拖拽循环（WindowStateTests 同款防护说明），此处被吞故
            // 直接注入安全；真实拖拽为人工验证
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow
                {
                    Width = 400,
                    Height = 260,
                    ShowMaximizeButton = false,
                };
                window.Show();
                try
                {
                    window.WindowState = WindowState.Maximized;
                    NativeMethods.SendMessage(window.Handle, WM_NCLBUTTONDOWN,
                        (nint)(int)HitTestCode.Caption, 0);
                    Assert.Equal(WindowState.Maximized, window.WindowState);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Chrome_window_buttons_follow_show_properties()
        {
            // ChromeWindow：直接隐藏（原生灰显不复刻）；恢复属性按钮回来
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var minimize = FindButton(window, HitTestCode.Minimize);
                    var maximize = FindMaximizeButton(window);
                    var close = FindButton(window, HitTestCode.Close);
                    Assert.Equal(Visibility.Visible, minimize.Visibility);
                    Assert.Equal(Visibility.Visible, maximize.Visibility);
                    Assert.Equal(Visibility.Visible, close.Visibility);

                    window.ShowMinimizeButton = false;
                    window.ShowMaximizeButton = false;
                    window.ShowCloseButton = false;
                    Assert.Equal(Visibility.Collapsed, minimize.Visibility);
                    Assert.Equal(Visibility.Collapsed, maximize.Visibility);
                    Assert.Equal(Visibility.Collapsed, close.Visibility);

                    window.ShowMinimizeButton = true;
                    window.ShowMaximizeButton = true;
                    window.ShowCloseButton = true;
                    Assert.Equal(Visibility.Visible, minimize.Visibility);
                    Assert.Equal(Visibility.Visible, maximize.Visibility);
                    Assert.Equal(Visibility.Visible, close.Visibility);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Chrome_window_show_properties_compose_with_resize_mode()
        {
            // 与 ResizeMode 触发器同值叠加：任一命中即隐藏，恢复单侧另一侧仍压着
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var minimize = FindButton(window, HitTestCode.Minimize);

                    window.ResizeMode = ResizeMode.NoResize;
                    Assert.Equal(Visibility.Collapsed, minimize.Visibility);
                    window.ShowMinimizeButton = false;
                    Assert.Equal(Visibility.Collapsed, minimize.Visibility);

                    // ResizeMode 恢复可调：属性仍 false → 仍隐藏
                    window.ResizeMode = ResizeMode.CanResize;
                    Assert.Equal(Visibility.Collapsed, minimize.Visibility);
                    window.ShowMinimizeButton = true;
                    Assert.Equal(Visibility.Visible, minimize.Visibility);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 断言工具 ──

        private static void SendSysCommand(WindowBase window, int command)
            => NativeMethods.SendMessage(window.Handle, WM_SYSCOMMAND, (nint)command, 0);

        private static void AssertStyle(WindowBase window, int styleBit, bool present)
        {
            int style = (int)NativeMethods.GetWindowLongPtr(window.Handle, GWL_STYLE);
            Assert.Equal(present, (style & styleBit) != 0);
        }

        private static uint GetMenuState(WindowBase window)
        {
            nint menu = NativeMethods.GetSystemMenu(window.Handle, false);
            return GetMenuState(menu, (uint)SC_CLOSE, MF_BYCOMMAND);
        }

        private static TitleBarButton FindButton(ChromeWindow window, HitTestCode code)
        {
            var button = FindVisual<TitleBarButton>(window,
                b => ChromeWindow.GetHitTest(b) == code);
            Assert.NotNull(button);
            return button;
        }

        private static TitleBarToggleButton FindMaximizeButton(ChromeWindow window)
        {
            var button = FindVisual<TitleBarToggleButton>(window,
                b => ChromeWindow.GetHitTest(b) == HitTestCode.Maximize);
            Assert.NotNull(button);
            return button;
        }

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern uint GetMenuState(nint hMenu, uint uId, uint uFlags);

        private static T FindVisual<T>(DependencyObject root, Func<T, bool> predicate)
            where T : DependencyObject
        {
            return Walk(root);

            T Walk(DependencyObject parent)
            {
                T hit = parent as T;
                if (hit != null && (predicate == null || predicate(hit)))
                    return hit;
                int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);
                for (int i = 0; i < n; i++)
                {
                    T child = Walk(System.Windows.Media.VisualTreeHelper.GetChild(parent, i));
                    if (child != null)
                        return child;
                }
                return null;
            }
        }
    }
}
