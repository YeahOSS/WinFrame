using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>窗口状态只读 DP：WM_ENABLE / SIZEMOVE 循环 / 拖拽类型推定。</summary>
    public class WindowStateTests
    {
        private sealed class TestWindow : SystemWindow
        {
            // 合成的 SC_MOVE/SC_SIZE / 边框 NCLBUTTONDOWN 若落到 DefWindowProc 会进入
            // 模态拖拽循环挂死测试——认领这三类，其余命令（如 SC_MAXIMIZE）放行
            protected override IntPtr OnWndProc(int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
            {
                if (msg == (int)WM_NCLBUTTONDOWN)
                {
                    handled = true;
                }
                else if (msg == (int)WM_SYSCOMMAND)
                {
                    long cmd = wParam.ToInt64() & SC_MASK;
                    if (cmd == SC_MOVE || cmd == SC_SIZE)
                        handled = true;
                }
                return IntPtr.Zero;
            }
        }

        [Fact]
        public void Enable_message_toggles_IsWin32Enabled()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    Assert.True(window.IsWin32Enabled);
                    NativeMethods.SendMessage(window.Handle, WM_ENABLE, 0, 0);
                    Assert.False(window.IsWin32Enabled);
                    NativeMethods.SendMessage(window.Handle, WM_ENABLE, 1, 0);
                    Assert.True(window.IsWin32Enabled);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Derived_window_inherits_default_template()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow();
                window.Show();
                try
                {
                    window.ApplyTemplate();
                    Assert.NotNull(window.Template);
                    // 命中 Generic.xaml 的 SystemWindow 模板（遮罩层在树中）
                    // 而非回退的 Window 主题模板——DefaultStyleKey 经 metadata
                    // 默认值沿子类继承
                    Assert.NotNull(FindVisual<Border>(window, b => !b.IsHitTestVisible));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SystemWindow_resize_grip_follows_ResizeMode()
        {
            // 模板替换掉 WPF 默认 Window 模板后补回 ResizeGrip：
            // CanResizeWithGrip 显示且命中 HTBOTTOMRIGHT（WPF Window 的
            // grip NCHITTEST 特判随 ResizeGrip 自注册自动生效），
            // 最大化/全屏折叠、不抢命中
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    var grip = FindVisual<ResizeGrip>(window, null);
                    Assert.NotNull(grip);
                    Assert.Equal(Visibility.Collapsed, grip.Visibility);

                    window.ResizeMode = ResizeMode.CanResizeWithGrip;
                    window.UpdateLayout();
                    Assert.Equal(Visibility.Visible, grip.Visibility);

                    // 手柄中心=右下角 resize；邻近客户区不受影响
                    Point gripCenter = grip.PointToScreen(
                        new Point(grip.ActualWidth / 2, grip.ActualHeight / 2));
                    Assert.Equal((int)HitTestCode.BottomRight, HitTest(window, gripCenter));
                    Assert.Equal((int)HitTestCode.Client,
                        HitTest(window, window.PointToScreen(new Point(20, 20))));

                    window.WindowState = WindowState.Maximized;
                    window.UpdateLayout();
                    Assert.Equal(Visibility.Collapsed, grip.Visibility);
                    Assert.Equal((int)HitTestCode.Client,
                        HitTest(window, window.PointToScreen(new Point(20, 20))));

                    window.WindowState = WindowState.Normal;
                    window.UpdateLayout();
                    Assert.Equal(Visibility.Visible, grip.Visibility);

                    window.IsFullScreen = true;
                    window.UpdateLayout();
                    Assert.Equal(Visibility.Collapsed, grip.Visibility);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Disable_mask_follows_IsWin32Enabled()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                // 默认 35% 黑（#59000000）；置 null 关闭遮罩
                Assert.Equal(Color.FromArgb(0x59, 0, 0, 0),
                    ((SolidColorBrush)window.DisableMaskBrush).Color);
                window.DisableMaskBrush = Brushes.Black;
                window.Show();
                try
                {
                    window.ApplyTemplate();
                    var mask = FindVisual<Border>(window, b => !b.IsHitTestVisible);
                    Assert.NotNull(mask);
                    Assert.Equal(Visibility.Collapsed, mask.Visibility);
                    NativeMethods.SendMessage(window.Handle, WM_ENABLE, 0, 0);
                    Assert.Equal(Visibility.Visible, mask.Visibility);
                    NativeMethods.SendMessage(window.Handle, WM_ENABLE, 1, 0);
                    // 出=100ms 渐隐后摘除：渐隐期动画持有 Visibility（可见），
                    // 到点 Collapsed 退出视觉树（VS 调试点选不被顶层遮罩干扰）
                    Pump(TimeSpan.FromMilliseconds(250));
                    Assert.Equal(Visibility.Collapsed, mask.Visibility);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void IsModal_tracks_ShowDialog_not_Show()
        {
            StaTestRunner.Run(() =>
            {
                // Show 打开的窗口：IsModal 恒 false
                var plain = new TestWindow { Width = 300, Height = 200 };
                plain.Show();
                Assert.False(plain.IsModal);
                plain.Close();

                // ShowDialog 打开：会话内为 true（窗口生命周期内固定，返回后
                // 不复位——窗口此时已关闭，复位只会让消费者读到矛盾值）。
                // 断言点用 Loaded 而非 ContentRendered：后者依赖真实渲染帧，
                // 无内容窗口在部分环境下不触发，会让 ShowDialog 一直泵着
                var dialog = new TestWindow { Width = 300, Height = 200, ShowInTaskbar = false };
                bool loaded = false;
                bool? isModalInside = null;
                dialog.Loaded += (s, e) =>
                {
                    loaded = true;
                    isModalInside = dialog.IsModal;
                    dialog.Close();
                };
                dialog.ShowDialog();

                Assert.True(loaded);
                Assert.True(isModalInside);
                Assert.True(dialog.IsModal);
            });
        }

        [Fact]
        public void Modal_disables_owner_without_changing_IsModal()
        {
            StaTestRunner.Run(() =>
            {
                var owner = new TestWindow { Width = 300, Height = 200 };
                owner.Show();
                try
                {
                    Assert.False(owner.IsModal);
                    Assert.True(owner.IsWin32Enabled);

                    var dialog = new TestWindow
                    {
                        Width = 300, Height = 200,
                        Owner = owner, ShowInTaskbar = false,
                    };
                    bool? ownerEnabledInSession = null;
                    bool? dialogEnabledInSession = null;
                    dialog.Loaded += (s, e) =>
                    {
                        ownerEnabledInSession = owner.IsWin32Enabled;
                        dialogEnabledInSession = dialog.IsWin32Enabled;
                        dialog.Close();
                    };
                    dialog.ShowDialog();

                    // 模态禁用同线程全部顶层窗口（不止 owner），模态窗口自身不受影响
                    Assert.False(ownerEnabledInSession);
                    Assert.True(dialogEnabledInSession);
                    // 会话结束即恢复；被禁用期间 owner 的 IsModal 不因禁用而改变
                    Assert.True(owner.IsWin32Enabled);
                    Assert.False(owner.IsModal);
                    Assert.True(dialog.IsModal);
                }
                finally
                {
                    owner.Close();
                }
            });
        }

        // 消息泵推进渲染时钟：WPF 动画在 Dispatcher 帧上走，UI 线程 Sleep
        // 会冻住动画时钟，须泵消息等动画到点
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

        // 屏幕坐标 → WM_NCHITTEST（NC 消息 lParam=屏幕物理像素打包）
        private static int HitTest(SystemWindow window, Point screenPoint)
            => (int)NativeMethods.SendMessage(
                window.Handle, WM_NCHITTEST, 0,
                MakeLParam((int)screenPoint.X, (int)screenPoint.Y));

        private static nint MakeLParam(int x, int y)
            => (nint)((y << 16) | (x & 0xFFFF));

        // 视觉树查找（TitleBarTests 同款姿势）：遮罩 Border 唯一特征
        // IsHitTestVisible=False（WS_DISABLED 窗口无输入，遮罩不拦命中）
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

        [Fact]
        public void Syscommand_sc_size_marks_resizing()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    Assert.Equal(SizeMoveState.None, window.SizeMoveState);
                    NativeMethods.SendMessage(window.Handle, WM_SYSCOMMAND, SC_SIZE, 0);
                    NativeMethods.SendMessage(window.Handle, WM_ENTERSIZEMOVE, 0, 0);
                    Assert.Equal(SizeMoveState.Resizing, window.SizeMoveState);
                    NativeMethods.SendMessage(window.Handle, WM_EXITSIZEMOVE, 0, 0);
                    Assert.Equal(SizeMoveState.None, window.SizeMoveState);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void StateChanging_fires_before_maximize_executes()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                WindowState? requested = null;
                bool wasNormalAtEvent = false;
                window.StateChanging += (s, e) =>
                {
                    requested = e.NewState;
                    wasNormalAtEvent = window.WindowState == WindowState.Normal;   // 事前：尚未切换
                };
                window.Show();
                try
                {
                    NativeMethods.SendMessage(window.Handle, WM_SYSCOMMAND, SC_MAXIMIZE, 0);
                    Assert.Equal(WindowState.Maximized, requested);
                    Assert.True(wasNormalAtEvent);
                    Assert.Equal(WindowState.Maximized, window.WindowState);   // 未取消，命令照常执行
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void StateChanging_cancel_swallows_command()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                window.StateChanging += (s, e) =>
                {
                    if (e.NewState == WindowState.Maximized) e.Cancel = true;
                };
                window.Show();
                try
                {
                    NativeMethods.SendMessage(window.Handle, WM_SYSCOMMAND, SC_MAXIMIZE, 0);
                    Assert.Equal(WindowState.Normal, window.WindowState);   // 已取消，保持原状
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Nc_hit_test_classifies_drag_kind()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    // 鼠标拖边框不经 WM_SYSCOMMAND，类型由 HT 码推定
                    NativeMethods.SendMessage(window.Handle, WM_NCLBUTTONDOWN, (nint)(int)HitTestCode.BottomRight, 0);
                    NativeMethods.SendMessage(window.Handle, WM_ENTERSIZEMOVE, 0, 0);
                    Assert.Equal(SizeMoveState.Resizing, window.SizeMoveState);
                    NativeMethods.SendMessage(window.Handle, WM_EXITSIZEMOVE, 0, 0);

                    NativeMethods.SendMessage(window.Handle, WM_NCLBUTTONDOWN, (nint)(int)HitTestCode.Caption, 0);
                    NativeMethods.SendMessage(window.Handle, WM_ENTERSIZEMOVE, 0, 0);
                    Assert.Equal(SizeMoveState.Moving, window.SizeMoveState);
                    NativeMethods.SendMessage(window.Handle, WM_EXITSIZEMOVE, 0, 0);
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
