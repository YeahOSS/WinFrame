using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinFrame.Interop;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// SizeToContent（窗口按内容自适应）回归。
    ///
    /// WPF 的算式是「模板内容 + NC」，而那个 NC 是**窗口创建时**量下来缓存
    /// 的——本类剥原生标题栏样式在 OnHandleReady，晚于 CreateWindowEx，量到
    /// 的是含原生标题栏的 NC（实测物理 47px），实际生效的只有 resize 边框
    /// （实测物理 9px）。首次测量因此把窗口撑高约一个系统标题栏，内容下方
    /// 留一条窗口底色（实测内容 300×200：窗口高 269.6，正解 239.2）。
    /// ChromeWindow 改为按「模板内容 desired + 实际 NC 内缩」自行算尺寸
    /// （见 ChromeWindow.SizeToContent.cs），本组用例锁定该算式。
    /// </summary>
    public class SizeToContentTests
    {
        [Fact]
        public void SizeToContent_client_area_fits_content_exactly()
        {
            StaTestRunner.Run(() =>
            {
                var window = NewChrome(SizeToContent.WidthAndHeight, 300, 200, out _);
                window.Show();
                try
                {
                    Settle(window);
                    FrameworkElement root = TemplateRoot(window);
                    Size client = ClientSizeDip(window);

                    // 客户区正好容纳模板内容（标题栏 + 内容）：修复前客户区
                    // 比内容高出一个系统标题栏（实测 262.4 vs 232）
                    Assert.True(Math.Abs(client.Height - root.ActualHeight) < 1.0,
                        "客户区高应等于模板内容高。client=" + F(client.Height)
                        + " content=" + F(root.ActualHeight));
                    Assert.True(Math.Abs(client.Width - root.ActualWidth) < 1.0,
                        "客户区宽应等于模板内容宽。client=" + F(client.Width)
                        + " content=" + F(root.ActualWidth));

                    // WPF 的渲染区（合成目标根视觉）与真实客户区必须一致：
                    // 自己按实际 NC 返回尺寸会破坏「窗口 = 客户区 + 缓存NC」
                    // 不变量，渲染区比客户区小一个标题栏，内容底部被裁
                    AssertRenderAreaMatchesClient(window);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SizeToContent_correct_on_first_frame()
        {
            // 首帧尺寸就要对：修复前首次测量用的是窗口创建时的 NC（含原生
            // 标题栏），窗口先以错误尺寸显示、重测后再缩回——表现为启动跳动
            StaTestRunner.Run(() =>
            {
                var window = NewChrome(SizeToContent.WidthAndHeight, 300, 200, out _);
                window.Show();
                try
                {
                    // 不 pump Dispatcher：这里量到的就是首次显示那一帧
                    FrameworkElement root = TemplateRoot(window);
                    NativeMethods.GetWindowRect(window.Handle, out RECT wr);
                    NativeMethods.GetClientRect(window.Handle, out RECT cr);
                    DpiScale dpi = VisualTreeHelper.GetDpi(window);
                    double windowH = (wr.bottom - wr.top) / dpi.DpiScaleY;
                    double actualNc = (wr.bottom - wr.top - (cr.bottom - cr.top)) / dpi.DpiScaleY;

                    Assert.True(Math.Abs(windowH - (root.ActualHeight + actualNc)) < 1.0,
                        "首帧窗口高应 = 模板内容 + 实际 NC。window=" + F(windowH)
                        + " content=" + F(root.ActualHeight) + " nc=" + F(actualNc));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SizeToContent_leaves_no_caption_sized_gap()
        {
            // 内容下方只该有底部 resize 边框（约 7 DIP），不该是一个系统
            // 标题栏（修复前实测 37.6）
            StaTestRunner.Run(() =>
            {
                var window = NewChrome(SizeToContent.WidthAndHeight, 300, 200, out Border content);
                window.Show();
                try
                {
                    Settle(window);
                    Rect box = content.TransformToAncestor(window).TransformBounds(
                        new Rect(0, 0, content.ActualWidth, content.ActualHeight));
                    double gap = window.ActualHeight - box.Bottom;
                    Assert.True(gap < 10,
                        "内容下方不该有标题栏高的留白。实测 " + F(gap));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SizeToContent_tracks_content_resize()
        {
            // 后续测量同样走本算式（每次测量都按实际 NC 算，不依赖 WPF
            // 缓存的 NC 是否已刷新）
            StaTestRunner.Run(() =>
            {
                var window = NewChrome(SizeToContent.WidthAndHeight, 300, 200, out Border content);
                window.Show();
                try
                {
                    // Loaded 触发后才恢复 SizeToContent（测试无消息循环，先 pump）
                    Settle(window);
                    Assert.Equal(SizeToContent.WidthAndHeight, window.SizeToContent);

                    content.Height = 320;
                    content.Width = 420;
                    Settle(window);

                    FrameworkElement root = TemplateRoot(window);
                    Size client = ClientSizeDip(window);
                    Assert.True(Math.Abs(client.Height - root.ActualHeight) < 1.0,
                        "改内容高后客户区应同步。client=" + F(client.Height)
                        + " content=" + F(root.ActualHeight));
                    Assert.True(Math.Abs(client.Width - root.ActualWidth) < 1.0,
                        "改内容宽后客户区应同步。client=" + F(client.Width)
                        + " content=" + F(root.ActualWidth));
                    Assert.True(window.ActualHeight > 320,
                        "窗口高应跟着内容长高。实测 " + F(window.ActualHeight));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SizeToContent_no_resize_mode()
        {
            // NoResize 走另一条内缩分支（Win11 顶 1px / Win10 四边 1px）
            StaTestRunner.Run(() =>
            {
                var window = NewChrome(SizeToContent.WidthAndHeight, 300, 200, out _);
                window.ResizeMode = ResizeMode.NoResize;
                window.Show();
                try
                {
                    Settle(window);
                    FrameworkElement root = TemplateRoot(window);
                    Size client = ClientSizeDip(window);
                    Assert.True(Math.Abs(client.Height - root.ActualHeight) < 1.0,
                        "NoResize 下客户区高应等于模板内容高。client=" + F(client.Height)
                        + " content=" + F(root.ActualHeight));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SizeToContent_rtl()
        {
            // RTL 只镜像水平布局，尺寸算式同一条（宽高两个分量一并覆盖）
            StaTestRunner.Run(() =>
            {
                var window = NewChrome(SizeToContent.WidthAndHeight, 300, 200, out _);
                window.FlowDirection = FlowDirection.RightToLeft;
                window.Show();
                try
                {
                    Settle(window);
                    FrameworkElement root = TemplateRoot(window);
                    Size client = ClientSizeDip(window);
                    Assert.True(Math.Abs(client.Width - root.ActualWidth) < 1.0,
                        "RTL 下客户区宽应等于模板内容宽。client=" + F(client.Width)
                        + " content=" + F(root.ActualWidth));
                    Assert.True(Math.Abs(client.Height - root.ActualHeight) < 1.0,
                        "RTL 下客户区高应等于模板内容高。client=" + F(client.Height)
                        + " content=" + F(root.ActualHeight));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SizeToContent_respects_min_size()
        {
            // 窗口限值由本算式自行夹取（覆盖 WPF 的返回值即绕过它的夹取）
            StaTestRunner.Run(() =>
            {
                var window = NewChrome(SizeToContent.WidthAndHeight, 300, 200, out _);
                window.MinHeight = 400;
                window.MinWidth = 500;
                window.Show();
                try
                {
                    Settle(window);
                    Assert.True(Math.Abs(window.ActualHeight - 400) < 1.0,
                        "窗口高应夹到 MinHeight=400。实测 " + F(window.ActualHeight));
                    Assert.True(Math.Abs(window.ActualWidth - 500) < 1.0,
                        "窗口宽应夹到 MinWidth=500。实测 " + F(window.ActualWidth));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SizeToContent_manual_untouched()
        {
            // 回归：手动定尺寸不受影响（不按内容自适应）
            StaTestRunner.Run(() =>
            {
                var content = new Border { Width = 300, Height = 200, Background = Brushes.Red };
                var window = new ChromeWindow
                {
                    Title = "STC",
                    Width = 420,
                    Height = 300,
                    SizeToContent = SizeToContent.Manual,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = content,
                };
                window.Show();
                try
                {
                    Settle(window);
                    Assert.True(Math.Abs(window.ActualWidth - 420) < 1.0,
                        "Manual 下窗口宽应保持 Width。实测 " + F(window.ActualWidth));
                    Assert.True(Math.Abs(window.ActualHeight - 300) < 1.0,
                        "Manual 下窗口高应保持 Height。实测 " + F(window.ActualHeight));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SizeToContent_center_owner_keeps_vertical_centering()
        {
            // 窗口尺寸在 Loaded 之后又被重测改写（NC 修正）：CenterOwner/
            // CenterScreen 的位置若仍按旧尺寸算，窗口会偏（实测竖直偏约
            // 15 DIP = 旧高度与正解之差的一半）
            StaTestRunner.Run(() =>
            {
                var owner = new ChromeWindow
                {
                    Title = "owner",
                    Width = 600,
                    Height = 400,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                };
                owner.Show();
                try
                {
                    owner.UpdateLayout();
                    var window = new ChromeWindow
                    {
                        Owner = owner,
                        Title = "STC",
                        SizeToContent = SizeToContent.WidthAndHeight,
                        WindowStartupLocation = WindowStartupLocation.CenterOwner,
                        Content = new Border
                        {
                            Width = 300,
                            Height = 200,
                            Background = Brushes.IndianRed,
                        },
                    };
                    window.Show();
                    try
                    {
                        Settle(window);
                        NativeMethods.GetWindowRect(owner.Handle, out RECT o);
                        NativeMethods.GetWindowRect(window.Handle, out RECT w);
                        double ownerCenterY = (o.top + o.bottom) / 2.0;
                        double windowCenterY = (w.top + w.bottom) / 2.0;
                        Assert.True(Math.Abs(ownerCenterY - windowCenterY) <= 2,
                            "CenterOwner 下子窗应竖直居中。owner 中心=" + F(ownerCenterY)
                            + " 子窗中心=" + F(windowCenterY));
                    }
                    finally
                    {
                        window.Close();
                    }
                }
                finally
                {
                    owner.Close();
                }
            });
        }

        [Fact]
        public void SizeToContent_system_window_unchanged()
        {
            // 回归：原生 chrome 窗口的 NC 真实存在，WPF 算的就是它——
            // 本类不得改变其行为
            StaTestRunner.Run(() =>
            {
                var content = new Border { Width = 300, Height = 200, Background = Brushes.Red };
                var window = new SystemWindow
                {
                    Title = "STC",
                    SizeToContent = SizeToContent.WidthAndHeight,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = content,
                };
                window.Show();
                try
                {
                    Settle(window);
                    NativeMethods.GetClientRect(window.Handle, out RECT cr);
                    DpiScale dpi = VisualTreeHelper.GetDpi(window);
                    double clientH = (cr.bottom - cr.top) / dpi.DpiScaleY;
                    Assert.True(Math.Abs(clientH - 200) < 1.0,
                        "SystemWindow 客户区高应等于内容高。实测 " + F(clientH));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SizeToContent_height_only_keeps_explicit_width()
        {
            // SizeToContent.Height 只放开高度：Width 是消费方显式设置的
            // 固定轴。修复前恢复时无条件 Width=NaN，窗口宽度跳到内容宽
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow
                {
                    Title = "STC",
                    SizeToContent = SizeToContent.Height,
                    Width = 400,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = new Border { Height = 200, Background = Brushes.IndianRed },
                };
                window.Show();
                try
                {
                    Settle(window);
                    Assert.Equal(SizeToContent.Height, window.SizeToContent);
                    Assert.True(Math.Abs(window.ActualWidth - 400) < 1.0,
                        "SizeToContent.Height 下显式 Width 应保留。实测 " + F(window.ActualWidth));
                    Assert.True(Math.Abs(window.Width - 400) < 1.0,
                        "Width 属性不应被置 NaN。实测 " + F(window.Width));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SizeToContent_width_only_keeps_explicit_height()
        {
            // 对称用例：SizeToContent.Width 下显式 Height 归消费方管
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow
                {
                    Title = "STC",
                    SizeToContent = SizeToContent.Width,
                    Height = 300,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = new Border { Width = 300, Height = 200, Background = Brushes.IndianRed },
                };
                window.Show();
                try
                {
                    Settle(window);
                    Assert.Equal(SizeToContent.Width, window.SizeToContent);
                    Assert.True(Math.Abs(window.ActualHeight - 300) < 1.0,
                        "SizeToContent.Width 下显式 Height 应保留。实测 " + F(window.ActualHeight));
                    Assert.True(Math.Abs(window.Height - 300) < 1.0,
                        "Height 属性不应被置 NaN。实测 " + F(window.Height));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SizeToContent_width_only_first_frame_has_no_caption_gap()
        {
            // SizeToContent.Width + Height 未设：固定轴由 WPF 按「内容 +
            // NC」自算，首帧修正也必须写实测值——只写自动轴的话 Manual
            // 过渡期仍按含原生标题栏的缓存 NC 撑高，首帧多一个系统标题栏
            StaTestRunner.Run(() =>
            {
                var window = NewChrome(SizeToContent.Width, 300, 200, out _);
                window.Show();
                try
                {
                    // 不 pump：量到的就是首次显示那一帧
                    FrameworkElement root = TemplateRoot(window);
                    NativeMethods.GetWindowRect(window.Handle, out RECT wr);
                    NativeMethods.GetClientRect(window.Handle, out RECT cr);
                    DpiScale dpi = VisualTreeHelper.GetDpi(window);
                    double windowH = (wr.bottom - wr.top) / dpi.DpiScaleY;
                    double actualNc = (wr.bottom - wr.top - (cr.bottom - cr.top)) / dpi.DpiScaleY;

                    Assert.True(Math.Abs(windowH - (root.ActualHeight + actualNc)) < 1.0,
                        "首帧窗口高应 = 模板内容 + 实际 NC。window=" + F(windowH)
                        + " content=" + F(root.ActualHeight) + " nc=" + F(actualNc));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SizeToContent_height_only_wraps_at_fixed_width()
        {
            // 固定轴宽度 + 换行内容：首帧测量必须按有限宽度换行。两轴都按
            // 无限测量会得到单行高度（首帧窗口过矮），恢复后重测才长高——
            // 正是本修正要消除的启动跳动
            StaTestRunner.Run(() =>
            {
                var text = new TextBlock
                {
                    Text = string.Join(" ", System.Linq.Enumerable.Repeat("wrap", 120)),
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 14,
                };
                var window = new ChromeWindow
                {
                    Title = "STC",
                    SizeToContent = SizeToContent.Height,
                    Width = 300,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = text,
                };
                window.Show();
                try
                {
                    double firstFrame = ClientSizeDip(window).Height;
                    Settle(window);
                    double settled = ClientSizeDip(window).Height;
                    Assert.True(Math.Abs(firstFrame - settled) < 2.0,
                        "换行内容首帧高应与稳定态一致。首帧 " + F(firstFrame)
                        + " 稳定 " + F(settled));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SizeToContent_restores_size_to_content_binding()
        {
            // 首帧修正暂设 Manual 会摘掉 SizeToContent 上的绑定：恢复时
            // 必须把绑定挂回去（否则消费方的绑定永久丢失）
            StaTestRunner.Run(() =>
            {
                var source = new SizeToContentSource { Mode = SizeToContent.Height };
                var window = new ChromeWindow
                {
                    Title = "STC",
                    Width = 400,
                    Content = new Border { Height = 200, Background = Brushes.IndianRed },
                };
                window.SetBinding(Window.SizeToContentProperty,
                    new System.Windows.Data.Binding("Mode") { Source = source });
                window.Show();
                try
                {
                    Settle(window);
                    Assert.Equal(SizeToContent.Height, window.SizeToContent);
                    Assert.NotNull(System.Windows.Data.BindingOperations.GetBindingExpression(
                        window, Window.SizeToContentProperty));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void SizeToContent_empty_template_does_not_crash()
        {
            // 空模板没有可视子元素：GetChild(this, 0) 会抛
            // ArgumentOutOfRange（该 API 不返回 null），显示阶段不得崩
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow
                {
                    Title = "STC",
                    SizeToContent = SizeToContent.WidthAndHeight,
                    Template = new ControlTemplate(typeof(ChromeWindow)),
                };
                window.Show();
                try
                {
                    Settle(window);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        private sealed class SizeToContentSource : System.ComponentModel.INotifyPropertyChanged
        {
            private SizeToContent _mode;

            public SizeToContent Mode
            {
                get { return _mode; }
                set
                {
                    _mode = value;
                    var handler = PropertyChanged;
                    if (handler != null)
                        handler(this, new System.ComponentModel.PropertyChangedEventArgs("Mode"));
                }
            }

            public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
        }

        // ── helpers ──

        private static ChromeWindow NewChrome(
            SizeToContent mode, double contentWidth, double contentHeight, out Border content)
        {
            content = new Border
            {
                Width = contentWidth,
                Height = contentHeight,
                Background = Brushes.IndianRed,
            };
            return new ChromeWindow
            {
                Title = "STC",
                SizeToContent = mode,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = content,
            };
        }

        // 模板根（标题栏 + ContentPresenter）：WPF 用于算窗口尺寸的「内容」
        private static FrameworkElement TemplateRoot(ChromeWindow window)
            => (FrameworkElement)VisualTreeHelper.GetChild(window, 0);

        // 让库排的队列项跑完（重测在 Loaded 优先级、重新居中在 Background）
        // 再布局一次：测试无消息循环，BeginInvoke 的回调不会自己跑
        private static void Settle(Window window)
        {
            window.Dispatcher.Invoke(
                new Action(() => { }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
        }

        /// <summary>
        /// 渲染区（合成目标根视觉）与真实客户区一致：两者之差应等于实际 NC。
        /// 不一致即 WPF 缓存的 NC 与生效的 NC 脱节——内容会被裁或留白。
        /// </summary>
        private static void AssertRenderAreaMatchesClient(ChromeWindow window)
        {
            var source = (System.Windows.Interop.HwndSource)PresentationSource.FromVisual(window);
            var renderRoot = (FrameworkElement)source.RootVisual;
            var templateRoot = TemplateRoot(window);

            NativeMethods.GetWindowRect(window.Handle, out RECT wr);
            NativeMethods.GetClientRect(window.Handle, out RECT cr);
            DpiScale dpi = VisualTreeHelper.GetDpi(window);

            double actualNc = (wr.bottom - wr.top - (cr.bottom - cr.top)) / dpi.DpiScaleY;
            double renderNc = renderRoot.RenderSize.Height - templateRoot.RenderSize.Height;

            Assert.True(Math.Abs(renderNc - actualNc) < 1.0,
                "渲染区与客户区之差应等于实际 NC。渲染 " + F(renderNc)
                + " 实际 " + F(actualNc)
                + "（窗口 " + F(renderRoot.RenderSize.Height)
                + " 模板根 " + F(templateRoot.RenderSize.Height) + "）");
        }

        private static Size ClientSizeDip(ChromeWindow window)
        {
            NativeMethods.GetClientRect(window.Handle, out RECT cr);
            DpiScale dpi = VisualTreeHelper.GetDpi(window);
            return new Size(
                (cr.right - cr.left) / dpi.DpiScaleX,
                (cr.bottom - cr.top) / dpi.DpiScaleY);
        }

        private static string F(double value) => value.ToString("0.0");
    }
}
