using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinFrame.Interop;
using Xunit;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame.Tests
{
    /// <summary>
    /// 标题栏帮助按钮（ShowHelpButton）与帮助请求管线：SystemWindow 落
    /// WS_EX_CONTEXTHELP 样式位（Win32 与 min/max 互斥，库不干预）；
    /// ChromeWindow 自绘帮助键显隐+NC 点击进帮助模式。请求路由：
    /// HelpTopic 继承值 → HelpCommand → HelpRequested；入口=帮助模式
    /// 点击/F1/WM_HELP。
    /// </summary>
    public class HelpButtonTests
    {
        [Fact]
        public void ShowHelpButton_defaults_to_false()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    Assert.False(window.ShowHelpButton);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void System_window_toggles_context_help_ex_style()
        {
            // WS_EX_CONTEXTHELP 位随属性清/置；恢复属性位回
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    AssertExStyle(window, WS_EX_CONTEXTHELP, false);

                    window.ShowHelpButton = true;
                    AssertExStyle(window, WS_EX_CONTEXTHELP, true);

                    window.ShowHelpButton = false;
                    AssertExStyle(window, WS_EX_CONTEXTHELP, false);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void WmHelp_routes_to_help_requested_with_window_topic()
        {
            // WM_HELP（F1 未处理的后置翻译/菜单帮助项同路）：命中点无标注
            // 回落窗口自身 HelpTopic
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 260 };
                WindowBase.SetHelpTopic(window, "window-root");
                bool raised = false;
                object topic = null;
                window.HelpRequested += (s, e) =>
                {
                    raised = true;
                    topic = e.Topic;
                };
                window.Show();
                try
                {
                    SendWmHelp(window, window.PointToScreen(new Point(200, 130)));

                    Assert.True(raised);
                    Assert.Equal("window-root", topic);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void WmHelp_resolves_topic_at_mouse_pos()
        {
            // 命中点上的标注元素胜出（上下文帮助语义）
            StaTestRunner.Run(() =>
            {
                var button = new Button { Content = "?" };
                WindowBase.SetHelpTopic(button, "button-topic");
                var window = new SystemWindow
                {
                    Width = 400,
                    Height = 260,
                    Content = button,
                };
                WindowBase.SetHelpTopic(window, "window-root");
                object topic = null;
                window.HelpRequested += (s, e) => topic = e.Topic;
                window.Show();
                try
                {
                    Point center = button.PointToScreen(
                        new Point(button.ActualWidth / 2, button.ActualHeight / 2));
                    SendWmHelp(window, center);

                    Assert.Equal("button-topic", topic);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void HelpCommand_and_help_requested_both_fire()
        {
            // 与 Button 的 Command+Click 同款双触发（互不压制）：事件=请求
            // 通知恒触发，命令=绑定动作 CanExecute 通过才执行，同一 topic。
            // 命令拒绝执行时事件照发（通知语义不依赖命令）
            StaTestRunner.Run(() =>
            {
                var command = new TestCommand();
                var window = new SystemWindow { Width = 400, Height = 260 };
                WindowBase.SetHelpTopic(window, "window-root");
                window.HelpCommand = command;
                bool raised = false;
                object eventTopic = null;
                window.HelpRequested += (s, e) =>
                {
                    raised = true;
                    eventTopic = e.Topic;
                };
                window.Show();
                try
                {
                    ApplicationCommands.Help.Execute(null, window);

                    Assert.True(raised);
                    Assert.Equal("window-root", eventTopic);
                    Assert.True(command.Executed);
                    Assert.Equal("window-root", command.Parameter);

                    // 命令拒绝执行：事件照发、命令不执行
                    command.Accepts = false;
                    command.Executed = false;
                    raised = false;
                    ApplicationCommands.Help.Execute(null, window);
                    Assert.True(raised);
                    Assert.False(command.Executed);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Help_command_binding_claimed_only_with_consumer()
        {
            // F1 绑定仅在帮助管线有消费者时认领（无消费者不打断默认 F1 链）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    Assert.False(ApplicationCommands.Help.CanExecute(null, window));

                    window.HelpRequested += (s, e) => { };
                    Assert.True(ApplicationCommands.Help.CanExecute(null, window));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void F1_resolves_topic_from_keyboard_focus()
        {
            // F1 对焦点控件直接派发（不进帮助模式）
            StaTestRunner.Run(() =>
            {
                var box = new TextBox();
                WindowBase.SetHelpTopic(box, "focused-topic");
                var window = new SystemWindow { Width = 400, Height = 260, Content = box };
                object topic = null;
                window.HelpRequested += (s, e) => topic = e.Topic;
                window.Show();
                try
                {
                    box.Focus();
                    Assert.Same(box, Keyboard.FocusedElement);

                    ApplicationCommands.Help.Execute(null, box);

                    Assert.Equal("focused-topic", topic);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Chrome_window_help_button_follows_property()
        {
            // 默认隐藏（反向触发）；置 true 显示，复置 false 收回
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var help = FindHelpButton(window);
                    Assert.Equal(Visibility.Collapsed, help.Visibility);

                    window.ShowHelpButton = true;
                    Assert.Equal(Visibility.Visible, help.Visibility);

                    window.ShowHelpButton = false;
                    Assert.Equal(Visibility.Collapsed, help.Visibility);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Chrome_window_help_button_hit_test()
        {
            // 可见时帮助键中心命中 HTHELP（TITLEBARINFOEX 槽 4 同源）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    window.ShowHelpButton = true;
                    window.UpdateLayout();

                    var help = FindHelpButton(window);
                    Point center = help.PointToScreen(
                        new Point(help.ActualWidth / 2, help.ActualHeight / 2));
                    Assert.Equal((int)HitTestCode.Help, HitTest(window, center));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Chrome_window_help_click_enters_help_mode_then_click_dispatches()
        {
            // 帮助键 NC 点击=进帮助模式（问号光标+捕获）；随后客户区点击=
            // 求助点（吞掉点击并派发），ESC/点击退出模式
            StaTestRunner.Run(() =>
            {
                var button = new Button { Content = "help me" };
                WindowBase.SetHelpTopic(button, "content-topic");
                var window = new ChromeWindow
                {
                    Width = 400,
                    Height = 260,
                    ShowHelpButton = true,
                    Content = button,
                };
                object topic = null;
                window.HelpRequested += (s, e) => topic = e.Topic;
                window.Show();
                try
                {
                    // 帮助键 NC 点击：不进命令管线，进帮助模式
                    SendMessage(window, WM_NCLBUTTONDOWN, (int)HitTestCode.Help);
                    SendMessage(window, WM_NCLBUTTONUP, (int)HitTestCode.Help);
                    Assert.Same(window, Mouse.Captured);

                    // 帮助模式下点内容按钮：派发其 HelpTopic 并退出模式
                    Point center = button.PointToScreen(
                        new Point(button.ActualWidth / 2, button.ActualHeight / 2));
                    var client = new POINT { X = (int)center.X, Y = (int)center.Y };
                    ScreenToClient(window.Handle, ref client);
                    NativeMethods.SendMessage(window.Handle, WM_LBUTTONDOWN, 0,
                        MakeLParam(client.X, client.Y));

                    Assert.Equal("content-topic", topic);
                    Assert.NotSame(window, Mouse.Captured);
                }
                finally
                {
                    if (window.IsLoaded) window.Close();
                }
            });
        }

        // ── 断言/注入工具 ──

        private sealed class TestCommand : ICommand
        {
            public bool Accepts { get; set; } = true;
            public bool Executed { get; set; }
            public object Parameter { get; private set; }
#pragma warning disable 67 // 事件未使用（ICommand 契约成员）
            public event EventHandler CanExecuteChanged;
#pragma warning restore 67
            public bool CanExecute(object parameter) => Accepts;
            public void Execute(object parameter)
            {
                Executed = true;
                Parameter = parameter;
            }
        }

        private static void AssertExStyle(WindowBase window, int styleBit, bool present)
        {
            int exStyle = (int)NativeMethods.GetWindowLongPtr(window.Handle, GWL_EXSTYLE);
            Assert.Equal(present, (exStyle & styleBit) != 0);
        }

        private static void SendWmHelp(WindowBase window, Point mousePos)
        {
            var info = new HELPINFO
            {
                cbSize = (uint)Marshal.SizeOf(typeof(HELPINFO)),
                MousePos = new POINT { X = (int)mousePos.X, Y = (int)mousePos.Y },
            };
            nint ptr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(HELPINFO)));
            try
            {
                Marshal.StructureToPtr(info, ptr, false);
                NativeMethods.SendMessage(window.Handle, WM_HELP, 0, ptr);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        private static void SendMessage(WindowBase window, uint msg, int wParam)
            => NativeMethods.SendMessage(window.Handle, msg, (nint)wParam, 0);

        private static nint MakeLParam(int x, int y)
            => (nint)((y << 16) | (x & 0xFFFF));

        // 屏幕→客户区坐标（物理像素，WM_LBUTTONDOWN 注入用）
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ScreenToClient(nint hWnd, ref POINT lpPoint);

        private static int HitTest(ChromeWindow window, Point screenPoint)
            => (int)NativeMethods.SendMessage(
                window.Handle, WM_NCHITTEST, 0,
                MakeLParam((int)screenPoint.X, (int)screenPoint.Y));

        private static TitleBarButton FindHelpButton(ChromeWindow window)
        {
            var button = FindVisual<TitleBarButton>(window,
                b => ChromeWindow.GetHitTest(b) == HitTestCode.Help);
            Assert.NotNull(button);
            return button;
        }

        private static T FindVisual<T>(DependencyObject root, Func<T, bool> predicate)
            where T : DependencyObject
        {
            return Walk(root);

            T Walk(DependencyObject parent)
            {
                T hit = parent as T;
                if (hit != null && (predicate == null || predicate(hit)))
                    return hit;
                int n = VisualTreeHelper.GetChildrenCount(parent);
                for (int i = 0; i < n; i++)
                {
                    T r = Walk(VisualTreeHelper.GetChild(parent, i));
                    if (r != null) return r;
                }
                return null;
            }
        }
    }
}
