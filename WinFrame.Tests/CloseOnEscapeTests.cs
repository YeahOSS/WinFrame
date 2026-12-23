using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// ESC 关闭模态窗（CloseOnEscape）。发键走真实输入路径：PostMessage
    /// WM_KEYDOWN/UP 经 Dispatcher 泵 → WPF 键盘路由（SendMessage 直发不
    /// 进 WPF 输入，FilterMessage 是泵前置钩子）。窗口需激活+聚焦，装载
    /// 后经 ApplicationIdle 两跳再发。收尾计时器兜底：ESC 未关窗时由测试
    /// 关闭，ClosedByEscape 标识关窗是否由 ESC 引发（Close() 收尾与 ESC
    /// 关窗在 ShowDialog 返回值上同收敛为 false，不可区分）。
    /// </summary>
    public class CloseOnEscapeTests
    {
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int VK_ESCAPE = 0x1B;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetFocus(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private sealed class TestWindow : SystemWindow
        {
        }

        /// <summary>发键与观察装置：ESC 路由/关窗归因/超时收尾。</summary>
        private sealed class EscapeProbe
        {
            private readonly Window _window;
            private DispatcherTimer _timer;
            private bool _settled;

            /// <summary>ESC 是否进入 WPF 键盘路由（诊断窗口未激活导致的假失败）。</summary>
            public bool KeyRouted { get; private set; }

            /// <summary>窗口是否在收尾计时器之前关闭（= 被 ESC 关）。</summary>
            public bool ClosedByEscape { get; private set; }

            public EscapeProbe(Window window)
            {
                _window = window;
                window.PreviewKeyDown += (s, e) =>
                {
                    if (e.Key == Key.Escape)
                        KeyRouted = true;
                };
                window.Closed += (s, e) =>
                {
                    if (_timer != null)
                        _timer.Stop();
                    ClosedByEscape = !_settled;
                };
            }

            /// <summary>收尾计时器：ESC 未关窗时关闭窗口，避免测试挂住。</summary>
            public void ArmTimeout()
            {
                _timer = new DispatcherTimer(
                    TimeSpan.FromMilliseconds(700), DispatcherPriority.Normal,
                    (s, e) =>
                    {
                        if (!_window.IsVisible)
                            return; // 已关闭，Closed 处理器负责判定
                        _settled = true;
                        _window.Close();
                    }, _window.Dispatcher);
                _timer.Start();
            }

            /// <summary>发一次 ESC（按下+抬起）。</summary>
            public void PostEscape()
            {
                var hwnd = new WindowInteropHelper(_window).Handle;
                PostMessage(hwnd, WM_KEYDOWN, (IntPtr)VK_ESCAPE, (IntPtr)0x00010001);
                PostMessage(hwnd, WM_KEYUP, (IntPtr)VK_ESCAPE, unchecked((IntPtr)(int)0xC0010001));
            }

            /// <summary>激活+聚焦窗口，两跳 ApplicationIdle 后发 ESC；afterPost 在
            /// ESC 处理完毕后再跑（供二次发键/中间断言）。</summary>
            public void ActivateAndPost(Action afterPost = null)
            {
                _window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    var hwnd = new WindowInteropHelper(_window).Handle;
                    SetForegroundWindow(hwnd);
                    SetFocus(hwnd);
                    _window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                    {
                        PostEscape();
                        if (afterPost != null)
                            _window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(afterPost));
                    }));
                }));
            }
        }

        [Fact]
        public void CloseOnEscape_closes_modal_dialog_without_cancel_button()
        {
            StaTestRunner.Run(() =>
            {
                var dialog = new TestWindow
                {
                    Width = 300, Height = 200, ShowInTaskbar = false,
                    CloseOnEscape = true,
                };
                var probe = new EscapeProbe(dialog);
                dialog.Loaded += (s, e) =>
                {
                    probe.ArmTimeout();
                    probe.ActivateAndPost();
                };
                dialog.ShowDialog();

                Assert.True(probe.KeyRouted, "ESC 未进入 WPF 路由（窗口未激活/聚焦？）");
                Assert.True(probe.ClosedByEscape, "ESC 未关闭模态窗（无取消按钮时应由库兜底）");
            });
        }

        [Fact]
        public void CloseOnEscape_yields_to_cancel_button()
        {
            StaTestRunner.Run(() =>
            {
                bool buttonClicked = false;
                var cancel = new Button { Content = "Cancel", IsCancel = true, Width = 90, Height = 28 };
                cancel.Click += (s, e) => buttonClicked = true;
                var dialog = new TestWindow
                {
                    Width = 300, Height = 200, ShowInTaskbar = false,
                    CloseOnEscape = true,
                    Content = cancel,
                };
                var probe = new EscapeProbe(dialog);
                dialog.Loaded += (s, e) =>
                {
                    probe.ArmTimeout();
                    probe.ActivateAndPost();
                };
                dialog.ShowDialog();

                Assert.True(probe.KeyRouted, "ESC 未进入 WPF 路由（窗口未激活/聚焦？）");
                Assert.True(buttonClicked, "ESC 未激活取消按钮（按钮优先让位失败）");
                Assert.True(probe.ClosedByEscape, "取消按钮路径应关闭模态窗");
            });
        }

        [Fact]
        public void CloseOnEscape_ignores_modeless_window_and_leaves_escape_to_consumer()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow
                {
                    Width = 300, Height = 200, ShowInTaskbar = false,
                    CloseOnEscape = true,
                };
                // 消费者自己的 ESC 手势（全屏退出同款用法）：实例绑定先于库的
                // 类绑定匹配（WPF 匹配序），天然优先；非模态下应由它执行
                bool consumerHandled = false;
                var consumerCommand = new RoutedUICommand("Probe", "Probe", typeof(CloseOnEscapeTests));
                window.CommandBindings.Add(new CommandBinding(
                    consumerCommand, (s, e) => consumerHandled = true));
                window.InputBindings.Add(new KeyBinding(consumerCommand, new KeyGesture(Key.Escape)));

                var probe = new EscapeProbe(window);
                window.Loaded += (s, e) =>
                {
                    probe.ArmTimeout();
                    probe.ActivateAndPost();
                };
                var frame = new DispatcherFrame();
                window.Closed += (s, e) => frame.Continue = false;
                window.Show();
                Dispatcher.PushFrame(frame);

                Assert.True(probe.KeyRouted, "ESC 未进入 WPF 路由（窗口未激活/聚焦？）");
                Assert.False(probe.ClosedByEscape, "非模态窗口不应被 ESC 关闭");
                Assert.True(consumerHandled, "非模态窗口中 ESC 应走消费者手势（未被库吃键）");
            });
        }

        [Fact]
        public void CloseOnEscape_defaults_off()
        {
            StaTestRunner.Run(() =>
            {
                // 默认关闭：与 WPF 原生一致（模态窗无取消按钮时 ESC 不关窗）
                var dialog = new TestWindow { Width = 300, Height = 200, ShowInTaskbar = false };
                var probe = new EscapeProbe(dialog);
                dialog.Loaded += (s, e) =>
                {
                    probe.ArmTimeout();
                    probe.ActivateAndPost();
                };
                dialog.ShowDialog();

                Assert.True(probe.KeyRouted, "ESC 未进入 WPF 路由（窗口未激活/聚焦？）");
                Assert.False(probe.ClosedByEscape, "默认关闭时 ESC 不应关闭模态窗");
            });
        }

        [Fact]
        public void CloseOnEscape_yields_to_help_mode_first()
        {
            StaTestRunner.Run(() =>
            {
                var dialog = new TestWindow
                {
                    Width = 300, Height = 200, ShowInTaskbar = false,
                    CloseOnEscape = true,
                };
                var probe = new EscapeProbe(dialog);
                bool visibleAfterFirstEscape = false;
                dialog.Loaded += (s, e) =>
                {
                    probe.ArmTimeout();
                    dialog.EnterHelpModeCommand.Execute(null);
                    probe.ActivateAndPost(() =>
                    {
                        // 第一次 ESC 应只退帮助模式、不关窗；第二次 ESC 再走关闭判定
                        visibleAfterFirstEscape = dialog.IsVisible;
                        probe.PostEscape();
                    });
                };
                dialog.ShowDialog();

                Assert.True(probe.KeyRouted, "ESC 未进入 WPF 路由（窗口未激活/聚焦？）");
                Assert.True(visibleAfterFirstEscape, "第一次 ESC 应只退帮助模式、不关窗");
                Assert.True(probe.ClosedByEscape, "第二次 ESC 应关闭窗口");
            });
        }
    }
}
