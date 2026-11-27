using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// 自绘标题栏按钮的 UIA 面：语义名（系统同源本地化文案，见
    /// <see cref="CaptionButtonTexts"/>）+ AutomationId（系统约定英文
    /// 标识，与原生标题栏按钮实测一致），最大化键随窗口状态在
    /// 「最大化 / 还原」间切换；装饰性图标不进控件/内容视图。
    /// </summary>
    public class CaptionButtonAutomationTests
    {
        [Fact]
        public void Caption_buttons_expose_system_names_and_ids()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 420, Height = 280 };
                window.Show();
                try
                {
                    window.UpdateLayout();

                    AssertCaption(window, HitTestCode.Minimize, CaptionButtonTexts.Minimize, "Minimize");
                    AssertCaption(window, HitTestCode.Maximize, CaptionButtonTexts.Maximize, "Maximize");
                    AssertCaption(window, HitTestCode.Close, CaptionButtonTexts.Close, "Close");

                    // 帮助键默认折叠：名/id 在模板应用时即就位（不随显隐）
                    AssertCaption(window, HitTestCode.Help, CaptionButtonTexts.Help, "Help");
                    window.ShowHelpButton = true;
                    window.UpdateLayout();
                    AssertCaption(window, HitTestCode.Help, CaptionButtonTexts.Help, "Help");
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Maximize_button_switches_name_and_id_with_window_state()
        {
            // 原生同款：最大化态 Name=[还原]、AutomationId=[Restore]，
            // 还原后切回（实测原生标题栏按钮行为）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 420, Height = 280 };
                window.Show();
                try
                {
                    window.UpdateLayout();
                    var button = FindCaptionButton(window, HitTestCode.Maximize);
                    Assert.Equal(CaptionButtonTexts.Maximize, AutomationProperties.GetName(button));
                    Assert.Equal("Maximize", AutomationProperties.GetAutomationId(button));

                    window.WindowState = WindowState.Maximized;
                    Pump(TimeSpan.FromMilliseconds(200));
                    Assert.Equal(WindowState.Maximized, window.WindowState);
                    Assert.Equal(CaptionButtonTexts.Restore, AutomationProperties.GetName(button));
                    Assert.Equal("Restore", AutomationProperties.GetAutomationId(button));

                    window.WindowState = WindowState.Normal;
                    Pump(TimeSpan.FromMilliseconds(200));
                    Assert.Equal(CaptionButtonTexts.Maximize, AutomationProperties.GetName(button));
                    Assert.Equal("Maximize", AutomationProperties.GetAutomationId(button));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Maximize_button_exposes_no_toggle_pattern()
        {
            // 原生标题栏最大化键是纯 Button（无 TogglePattern）：自绘同款，
            // peer 为 ButtonAutomationPeer、无 Toggle 模式、有 Invoke
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 420, Height = 280 };
                window.Show();
                try
                {
                    window.UpdateLayout();
                    var button = FindCaptionButton(window, HitTestCode.Maximize);
                    Assert.NotNull(button);

                    var peer = UIElementAutomationPeer.CreatePeerForElement(button);
                    Assert.IsType<ButtonAutomationPeer>(peer);
                    Assert.Null(peer.GetPattern(PatternInterface.Toggle));
                    Assert.NotNull(peer.GetPattern(PatternInterface.Invoke));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Help_button_uia_invoke_enters_help_mode()
        {
            // UIA Invoke 走 Button.OnClick → Command（EnterHelpModeCommand）
            // → 进入帮助模式（问号光标 + 捕获）；鼠标 NC 命中是另一条路径
            //（ReleaseNcButton），两条都进同一模式、不双触发
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 420, Height = 280, ShowHelpButton = true };
                window.Show();
                try
                {
                    window.UpdateLayout();
                    var help = FindCaptionButton(window, HitTestCode.Help);
                    Assert.NotNull(help);

                    var peer = UIElementAutomationPeer.CreatePeerForElement(help);
                    var invoke = peer == null ? null : peer.GetPattern(PatternInterface.Invoke) as IInvokeProvider;
                    Assert.NotNull(invoke);
                    invoke.Invoke();
                    // ButtonAutomationPeer.Invoke 经 Dispatcher 异步派发，
                    // 泵消息等 Click/Command 落地
                    Pump(TimeSpan.FromMilliseconds(200));

                    Assert.Same(window, Mouse.Captured);
                    Assert.Same(Cursors.Help, window.Cursor);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Title_icon_creates_no_automation_peer()
        {
            // 原生标题栏图标不进 UIA 树：图标载体（Shape）不创建 peer，
            // 无 peer 即不在任何 UIA 视图里
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 420, Height = 280 };
                window.Show();
                try
                {
                    window.UpdateLayout();
                    var icon = FindVisual<Rectangle>(
                        window, r => ChromeWindow.GetHitTest(r) == HitTestCode.SystemMenu);
                    Assert.NotNull(icon);
                    Assert.Null(UIElementAutomationPeer.CreatePeerForElement(icon));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 断言/查找工具 ──

        // 语义名出现私用区码位即说明回落到了 Content 图标字形：BMP 私用区
        //（U+E000~U+F8FF）与增补平面（图标字形的 U+F02B7 等，char 层面是
        // 代理对）
        private const int PrivateUseStart = 0xE000;
        private const int PrivateUseEnd = 0xF8FF;

        private static bool IsGlyphChar(char c)
            => char.IsSurrogate(c) || (c >= PrivateUseStart && c <= PrivateUseEnd);

        private static void AssertCaption(
            ChromeWindow window, HitTestCode code, string name, string automationId)
        {
            var button = FindCaptionButton(window, code);
            Assert.NotNull(button);
            Assert.Equal(name, AutomationProperties.GetName(button));
            Assert.Equal(automationId, AutomationProperties.GetAutomationId(button));
            Assert.DoesNotContain(AutomationProperties.GetName(button), IsGlyphChar);
        }

        private static FrameworkElement FindCaptionButton(ChromeWindow window, HitTestCode code)
            => FindVisual<FrameworkElement>(window, e => ChromeWindow.GetHitTest(e) == code);

        private static T FindVisual<T>(DependencyObject root, Func<T, bool> predicate = null)
            where T : DependencyObject
        {
            var hit = root as T;
            if (hit != null && (predicate == null || predicate(hit)))
                return hit;
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var found = FindVisual(VisualTreeHelper.GetChild(root, i), predicate);
                if (found != null)
                    return found;
            }
            return null;
        }

        private static void Pump(TimeSpan duration)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = duration };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
    }
}
