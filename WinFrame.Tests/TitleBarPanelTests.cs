using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// 标题栏分配契约（<see cref="TitleBarPanel"/>，默认模板的分配面板）：
    /// 右优先——按钮组贴右恒完整，图标与内容槽在剩余宽度里让位。
    ///
    /// 锚点是系统真值：自绘标题栏自然宽度（Padding 8 + 图标 16 + 间距 8 +
    /// 三键 3×48 = 176 DIP）大于**系统最小窗口宽度**（SM_CXMINTRACK 实测
    /// 170 物理 @125% DPI，折算 136 DIP；该值随 DPI 缩放，各档折算同为
    /// 136 DIP，窗口拖不到更窄）——缩到最小宽度时必然触发让位。
    ///
    /// 与原生对照（本机实测）：原生非客户区自己算按钮矩形，同宽度下把
    /// 最小化键压窄到 43 物理 px（字形仍居中可见）、图标被挤掉、标题消失，
    /// 最大化键与关闭键始终完整。自绘侧按钮宽度是样式显式值（显式 Width
    /// 不服从更窄的 arrange slot，压窄会与右邻重叠），故放不下的按钮改为
    /// **整键让位**——最窄宽度下可见的是最大化键与关闭键。
    /// </summary>
    public class TitleBarPanelTests
    {
        /// <summary>系统最小窗口宽度（DIP）：见类型注释的实测锚定。</summary>
        private const double MinWindowWidth = 136;

        [Fact]
        public void Buttons_stay_intact_at_min_window_width()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow
                {
                    Width = MinWindowWidth,
                    Height = 200,
                    Title = "Narrow",
                };
                window.Show();
                try
                {
                    // 窗口受系统最小宽度约束，实际宽度即最小宽度
                    Assert.Equal(MinWindowWidth, window.ActualWidth, 1);

                    var closeButton = FindButton(window, HitTestCode.Close);
                    var maximizeButton = FindButton(window, HitTestCode.Maximize);
                    Rect close = Box(closeButton, window);
                    Rect maximize = Box(maximizeButton, window);

                    // 关闭键与最大化键完整落在窗口内，且宽度未被压缩
                    Assert.Equal(closeButton.Width, close.Width, 1);
                    Assert.Equal(maximizeButton.Width, maximize.Width, 1);
                    Assert.True(close.Left >= -0.5,
                        "关闭键左缘越出窗口。close=" + Fmt(close));
                    Assert.True(close.Right <= window.ActualWidth + 0.5,
                        "关闭键右缘越出窗口。close=" + Fmt(close)
                        + " window=" + window.ActualWidth);
                    Assert.True(maximize.Left >= -0.5 && maximize.Right <= close.Left + 0.5,
                        "最大化键应完整且贴在关闭键左侧。max=" + Fmt(maximize)
                        + " close=" + Fmt(close));

                    // 让位判据以分配面板自身的可视区为界（面板左缘 = 窗口左缘 +
                    // 标题栏 Padding，落在面板外即被面板裁剪、不上屏）
                    var panel = FindVisual<Panel>(window,
                        p => p.GetType().Name == "TitleBarPanel");
                    Assert.NotNull(panel);
                    Rect panelBox = Box(panel, window);

                    // 放不下的按钮整体让位（不是压窄：显式 Width 的元素不服从
                    // 更窄的槽，压窄会与右邻重叠——实测 Min x=8 w=48 压在
                    // Max x=27.2 w=48 上），故最小化键在最窄宽度下移出可视区
                    var minimizeButton = FindButton(window, HitTestCode.Minimize);
                    Rect minimize = Box(minimizeButton, window);
                    Assert.True(minimize.Right <= panelBox.Left + 0.5,
                        "最小化键应整体让位到面板可视区外。min=" + Fmt(minimize)
                        + " panel=" + Fmt(panelBox));

                    // 图标与标题让位：图标移出左缘（显式 Width 元素不服从零宽
                    // slot，只有移出可视区才不显示）、标题压到 0 宽——元素都
                    // 还在树里，ShowIcon/ShowTitle 的显隐语义不受影响
                    var icon = FindVisual<Rectangle>(window,
                        r => ChromeWindow.GetHitTest(r) == HitTestCode.SystemMenu);
                    Assert.NotNull(icon);
                    Rect iconBox = Box(icon, window);
                    Assert.True(iconBox.Right <= panelBox.Left + 0.5,
                        "图标应让位到面板可视区外。icon=" + Fmt(iconBox)
                        + " panel=" + Fmt(panelBox));

                    // 标题槽（ContentPresenter）压到 0 宽：槽自带 ClipToBounds，
                    // 文本内容随之不可见（内容元素仍在树里，ShowTitle 语义不变）
                    var titleSlot = FindVisual<ContentPresenter>(window,
                        c => c.Name == "TitleContent");
                    Assert.NotNull(titleSlot);
                    Assert.Equal(0, titleSlot.ActualWidth);
                    Assert.NotNull(FindVisual<TextBlock>(window, t => t.Text == "Narrow"));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Layout_unchanged_when_window_is_wide()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 600, Height = 300, Title = "Wide" };
                window.Show();
                try
                {
                    var titleBar = FindVisual<TitleBar>(window, null);
                    var icon = FindVisual<Rectangle>(window,
                        r => ChromeWindow.GetHitTest(r) == HitTestCode.SystemMenu);
                    var close = FindButton(window, HitTestCode.Close);
                    var title = FindVisual<TextBlock>(window, t => t.Text == "Wide");

                    Rect bar = Box(titleBar, window);
                    Rect iconBox = Box(icon, window);
                    Rect closeBox = Box(close, window);
                    Rect titleBox = Box(title, window);

                    // 图标贴左内距（TitleBar 默认 Padding）、三键贴右缘、
                    // 标题排在图标右侧——与改动前的 Grid 布局一致
                    Assert.Equal(8, iconBox.Left, 1);
                    Assert.True(Math.Abs(closeBox.Right - bar.Right) < 1,
                        "三键应贴标题栏右缘。close=" + Fmt(closeBox) + " bar=" + Fmt(bar));
                    Assert.True(titleBox.Left >= iconBox.Right,
                        "标题应在图标右侧。title=" + Fmt(titleBox) + " icon=" + Fmt(iconBox));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // 逻辑坐标（相对窗口）：LTR 下即屏幕上的左右关系
        private static Rect Box(FrameworkElement element, Window window)
        {
            Point origin = element.TranslatePoint(new Point(0, 0), window);
            return new Rect(origin, new Size(element.ActualWidth, element.ActualHeight));
        }

        private static string Fmt(Rect r) =>
            string.Format("L{0:F1} T{1:F1} R{2:F1} B{3:F1}",
                r.Left, r.Top, r.Right, r.Bottom);

        private static FrameworkElement FindButton(Window window, HitTestCode hitTest) =>
            FindVisual<FrameworkElement>(window, e => ChromeWindow.GetHitTest(e) == hitTest);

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
