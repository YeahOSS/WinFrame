using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinFrame.Interop;
using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// RTL（FlowDirection=RightToLeft）布局回归。
    ///
    /// WPF 在 RTL 下会给 HWND 置 WS_EX_LAYOUTRTL，客户区坐标原点随之跑到
    /// **右上角**——凡直接经 ClientToScreen/GetClientRect 换算客户区几何处
    /// 都会拿到倒装矩形，命中测试整条退化（三键点不动、标题栏不可拖）。
    /// 自绘标题栏的图像内容还会被镜像翻转，标注里的方向码与镜像后的视觉
    /// 位置脱节。本组用例逐条锁定这些点。
    /// </summary>
    public class RtlTests
    {
        // ── 标题栏布局 ──

        [Fact]
        public void Rtl_title_bar_puts_icon_right_and_buttons_left()
        {
            StaTestRunner.Run(() =>
            {
                var window = NewRtlWindow();
                window.Show();
                try
                {
                    var titleBar = FindVisual<TitleBar>(window, null);
                    var icon = FindIcon(window);
                    var minimize = FindButton(window, HitTestCode.Minimize);
                    var close = FindButton(window, HitTestCode.Close);

                    Rect bar = ScreenBox(titleBar, window);
                    Rect iconBox = ScreenBox(icon, window);
                    Rect minBox = ScreenBox(minimize, window);
                    Rect closeBox = ScreenBox(close, window);

                    // 图标在标题栏右半、按钮组在左半（LTR 的镜像）
                    Assert.True(iconBox.Left > bar.Left + bar.Width / 2,
                        "RTL 下图标应在标题栏右半。icon=" + Fmt(iconBox) + " bar=" + Fmt(bar));
                    Assert.True(minBox.Right < bar.Left + bar.Width / 2,
                        "RTL 下三键应在标题栏左半。min=" + Fmt(minBox) + " bar=" + Fmt(bar));

                    // 按钮组内部次序同样镜像：自左向右 关闭 → 最大化 → 最小化
                    Assert.True(closeBox.Left < minBox.Left,
                        "RTL 下关闭键应在最小化键左侧。close=" + Fmt(closeBox) + " min=" + Fmt(minBox));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 命中分发 ──

        [Fact]
        public void Rtl_hit_test_dispatches_caption_roles()
        {
            // WS_EX_LAYOUTRTL 让 ClientToScreen 把客户区 (0,0) 映射到屏幕右上、
            // (W,H) 到左下：resize 热区的客户区矩形倒装后，整条窗口左边被判成
            // HTLEFT，三键与标题栏的命中全被抢走（实测 RTL 下三键均返回 10）
            StaTestRunner.Run(() =>
            {
                var window = NewRtlWindow();
                window.Show();
                try
                {
                    Assert.Equal((int)HitTestCode.SystemMenu,
                        HitTest(window, Center(FindIcon(window))));
                    Assert.Equal((int)HitTestCode.Minimize,
                        HitTest(window, Center(FindButton(window, HitTestCode.Minimize))));
                    Assert.Equal((int)HitTestCode.Maximize,
                        HitTest(window, Center(FindButton(window, HitTestCode.Maximize))));
                    Assert.Equal((int)HitTestCode.Close,
                        HitTest(window, Center(FindButton(window, HitTestCode.Close))));

                    // 标题文本区（非标注元素）默认 Caption
                    var title = FindVisual<TextBlock>(window, t => t.Text == "RTL");
                    Assert.Equal((int)HitTestCode.Caption, HitTest(window, Center(title)));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Rtl_title_bar_screen_rect_is_well_formed()
        {
            // 标题栏矩形按极点映射算（PointToScreen 在 RTL 下把局部 (0,0) 映射到
            // 右边缘、(W,H) 到左边缘），直接当 left/right 会得到 left>right 的
            // 倒矩形——「点在矩形内」的判断随之全部落空
            StaTestRunner.Run(() =>
            {
                var window = NewRtlWindow();
                window.Show();
                try
                {
                    Assert.True(window.TryGetTitleBarScreenRect(out RECT bounds), "取标题栏矩形失败");
                    Assert.True(bounds.left < bounds.right && bounds.top < bounds.bottom,
                        "标题栏矩形不得倒装。实际=[" + bounds.left + "," + bounds.top
                        + " " + bounds.right + "," + bounds.bottom + "]");

                    NativeMethods.GetWindowRect(window.Handle, out RECT wr);
                    Assert.True(bounds.left >= wr.left && bounds.right <= wr.right,
                        "标题栏矩形应落在窗口矩形内。bars=" + bounds.left + ".." + bounds.right
                        + " window=" + wr.left + ".." + wr.right);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 图标图像不被镜像翻转 ──

        [Fact]
        public void Rtl_icon_bitmap_is_not_mirrored()
        {
            // RTL 下自绘标题栏整体镜像，位图内容跟着左右翻转（带方向语义的
            // 图标会反）——模板已给图标局部复位 FlowDirection=LTR 抵消
            StaTestRunner.Run(() =>
            {
                AssertSampledLeftIsRed(FlowDirection.LeftToRight);
                AssertSampledLeftIsRed(FlowDirection.RightToLeft);
            });
        }

        // ── resize 手柄：标注方向码与镜像后的视觉位置一致 ──

        [Fact]
        public void Rtl_resize_grip_direction_code_matches_visual_side()
        {
            StaTestRunner.Run(() =>
            {
                // LTR：手柄在右下，命中码 BottomRight
                AssertGripSide(FlowDirection.LeftToRight, rightSide: true, HitTestCode.BottomRight);
                // RTL：WPF 把 HorizontalAlignment=Right 镜像到左下，命中码须同步互换
                AssertGripSide(FlowDirection.RightToLeft, rightSide: false, HitTestCode.BottomLeft);
            });
        }

        // ── 系统菜单排版 ──

        [Fact]
        public void Rtl_wpf_system_menu_inherits_flow_direction()
        {
            // ContextMenu 挂在自己的 Popup 上、不在窗口视觉树内，FlowDirection
            // 无从继承，须显式传递（与 HMENU 路径的 TPM_LAYOUTRTL 对应）
            StaTestRunner.Run(() =>
            {
                var window = NewRtlWindow();
                window.Show();
                try
                {
                    Assert.Equal(FlowDirection.RightToLeft,
                        window.BuildWpfSystemMenu().FlowDirection);
                }
                finally
                {
                    window.Close();
                }

                var ltr = NewWindow(FlowDirection.LeftToRight);
                ltr.Show();
                try
                {
                    Assert.Equal(FlowDirection.LeftToRight,
                        ltr.BuildWpfSystemMenu().FlowDirection);
                }
                finally
                {
                    ltr.Close();
                }
            });
        }

        // ── 客户区坐标语义 ──

        [Fact]
        public void Rtl_carries_ws_ex_layoutrtl()
        {
            // 本组用例全部结论的前提：WPF 在 RTL 下给 HWND 置 WS_EX_LAYOUTRTL，
            // 客户区坐标自右缘起算。该位消失即上游改法变更，下面各条要重估
            StaTestRunner.Run(() =>
            {
                var window = NewRtlWindow();
                window.Show();
                try
                {
                    long ex = (long)NativeMethods.GetWindowLongPtr(
                        window.Handle, NativeConstants.GWL_EXSTYLE);
                    Assert.True((ex & WS_EX_LAYOUTRTL) != 0,
                        "RTL 窗口应带 WS_EX_LAYOUTRTL。EXSTYLE=0x" + ex.ToString("X8"));
                }
                finally
                {
                    window.Close();
                }

                var ltr = NewWindow(FlowDirection.LeftToRight);
                ltr.Show();
                try
                {
                    long ex = (long)NativeMethods.GetWindowLongPtr(
                        ltr.Handle, NativeConstants.GWL_EXSTYLE);
                    Assert.True((ex & WS_EX_LAYOUTRTL) == 0,
                        "LTR 窗口不该带 WS_EX_LAYOUTRTL。EXSTYLE=0x" + ex.ToString("X8"));
                }
                finally
                {
                    ltr.Close();
                }
            });
        }

        [Fact]
        public void Ltr_layout_unchanged()
        {
            // 回归：LTR 下图标在左、关闭键在最右（镜像逻辑不得误伤）
            StaTestRunner.Run(() =>
            {
                var window = NewWindow(FlowDirection.LeftToRight);
                window.Show();
                try
                {
                    var titleBar = FindVisual<TitleBar>(window, null);
                    Rect bar = ScreenBox(titleBar, window);
                    Rect iconBox = ScreenBox(FindIcon(window), window);
                    Rect minBox = ScreenBox(FindButton(window, HitTestCode.Minimize), window);
                    Rect closeBox = ScreenBox(FindButton(window, HitTestCode.Close), window);

                    Assert.True(iconBox.Right < bar.Left + bar.Width / 2,
                        "LTR 下图标应在标题栏左半。icon=" + Fmt(iconBox));
                    Assert.True(minBox.Left > bar.Left + bar.Width / 2,
                        "LTR 下三键应在标题栏右半。min=" + Fmt(minBox));
                    Assert.True(closeBox.Left > minBox.Left,
                        "LTR 下关闭键应在最小化键右侧。close=" + Fmt(closeBox));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── helpers ──

        private const long WS_EX_LAYOUTRTL = 0x00400000L;

        private static ChromeWindow NewRtlWindow() => NewWindow(FlowDirection.RightToLeft);

        private static ChromeWindow NewWindow(FlowDirection direction)
            => new ChromeWindow
            {
                Width = 400,
                Height = 260,
                Title = "RTL",
                FlowDirection = direction,
            };

        // 图标载体：模板里标 HitTest=SystemMenu 的元素（Shape 而非 Image——
        // Image 自带 ImageAutomationPeer，会往 UIA 树里多挂一个无名节点）
        private static FrameworkElement FindIcon(ChromeWindow window)
            => FindVisual<FrameworkElement>(window, i => ChromeWindow.GetHitTest(i) == HitTestCode.SystemMenu);

        private static FrameworkElement FindButton(ChromeWindow window, HitTestCode hitTest)
            => FindVisual<FrameworkElement>(window, b => ChromeWindow.GetHitTest(b) == hitTest);

        // 元素占据的窗口逻辑矩形：TransformBounds 在镜像下亦给出正确包围盒
        private static Rect ScreenBox(FrameworkElement element, Visual ancestor)
            => element.TransformToAncestor(ancestor).TransformBounds(
                new Rect(0, 0, element.ActualWidth, element.ActualHeight));

        private static Point Center(FrameworkElement element)
            => element.PointToScreen(new Point(element.ActualWidth / 2, element.ActualHeight / 2));

        private static string Fmt(Rect r)
            => "[" + r.Left.ToString("0.0") + "," + r.Top.ToString("0.0")
            + " " + r.Right.ToString("0.0") + "," + r.Bottom.ToString("0.0") + "]";

        private static int HitTest(ChromeWindow window, Point screenPoint)
            => (int)NativeMethods.SendMessage(
                window.Handle, NativeConstants.WM_NCHITTEST, 0,
                NativeMethods.MakeLParam((int)screenPoint.X, (int)screenPoint.Y));

        private static void AssertGripSide(
            FlowDirection direction, bool rightSide, HitTestCode expected)
        {
            var window = new ChromeWindow
            {
                Width = 400,
                Height = 260,
                ResizeMode = ResizeMode.CanResizeWithGrip,
                FlowDirection = direction,
            };
            window.Show();
            try
            {
                var grip = FindVisual<System.Windows.Controls.Primitives.ResizeGrip>(
                    window, g => g.IsVisible);
                Assert.NotNull(grip);

                Rect box = ScreenBox(grip, window);
                bool isRight = box.Left > window.ActualWidth / 2;
                Assert.True(isRight == rightSide,
                    direction + " 手柄应在" + (rightSide ? "右" : "左") + "下角。实际=" + Fmt(box));

                Assert.Equal((int)expected, HitTest(window, Center(grip)));
            }
            finally
            {
                window.Close();
            }
        }

        // 左半纯红、右半纯蓝的图标渲染后取样：左取样应比右取样红
        private static void AssertSampledLeftIsRed(FlowDirection direction)
        {
            var window = new ChromeWindow
            {
                Width = 400,
                Height = 260,
                Title = "ICON",
                Icon = HalfRedHalfBlueIcon(),
                FlowDirection = direction,
            };
            window.Show();
            try
            {
                window.UpdateLayout();
                FrameworkElement icon = FindIcon(window);
                Assert.NotNull(icon);

                DpiScale dpi = VisualTreeHelper.GetDpi(window);
                int pw = (int)Math.Ceiling(window.ActualWidth * dpi.DpiScaleX);
                int ph = (int)Math.Ceiling(window.ActualHeight * dpi.DpiScaleY);
                var rtb = new RenderTargetBitmap(
                    pw, ph, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                rtb.Render(window);

                int stride = pw * 4;
                var pixels = new byte[stride * ph];
                rtb.CopyPixels(pixels, stride, 0);

                Rect box = ScreenBox(icon, window);
                int x0 = (int)Math.Round(box.Left * dpi.DpiScaleX);
                int x1 = (int)Math.Round(box.Right * dpi.DpiScaleX);
                int yc = (int)Math.Round((box.Top + (box.Height / 2)) * dpi.DpiScaleY);
                Assert.True(yc >= 0 && yc < ph && x1 > x0, "图标取样越界");

                int quarter = Math.Max(1, (x1 - x0) / 4);
                int leftRed = Red(pixels, stride, x0 + quarter, yc);
                int rightRed = Red(pixels, stride, x1 - quarter, yc);
                Assert.True(leftRed > rightRed,
                    direction + " 图标左取样应更红（内容被 RTL 镜像翻转了）。"
                    + "左R=" + leftRed + " 右R=" + rightRed);
            }
            finally
            {
                window.Close();
            }
        }

        private static int Red(byte[] pixels, int stride, int x, int y)
            => pixels[(y * stride) + (x * 4) + 2];

        private static BitmapSource HalfRedHalfBlueIcon()
        {
            const int size = 16;
            var pixels = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int i = ((y * size) + x) * 4;
                    bool left = x < size / 2;
                    pixels[i] = (byte)(left ? 0 : 255);       // B
                    pixels[i + 1] = 0;                        // G
                    pixels[i + 2] = (byte)(left ? 255 : 0);   // R
                    pixels[i + 3] = 255;                      // A
                }
            }
            return BitmapSource.Create(
                size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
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
