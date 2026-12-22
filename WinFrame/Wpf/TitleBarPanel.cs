using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace WinFrame
{
    /// <summary>
    /// <see cref="TitleBar"/> 默认模板的分配面板：**右优先**——按钮逐个贴右缘
    /// 占其自然宽度，图标与内容槽在剩下的宽度里从左往右排，宽度不够就依次让位。
    ///
    /// 为什么需要它（实测）：Grid 的列从左往右排，总宽超出容器时溢出发生在
    /// **右侧**——窗口宽度 136（系统最小宽度，见下）时按钮组落在 [24,168]，
    /// 最右的关闭键被裁到只剩 8 DIP。DockPanel 在剩余为负时把子元素钳到 0
    /// （实测按钮落在 [0,144]，关闭键右缘照样被裁）；Canvas 能用
    /// `Canvas.Right` 做到「贴右 + 左溢出」（实测按钮落在 [-8,136]），但它
    /// 不做尺寸分配（给了 Left+Right 也不拉伸，元素恒用自然宽度），图标与
    /// 内容槽会保持自然宽度画在按钮下面。原生标题栏不这样：右端按钮组恒贴
    /// 右缘，宽度不够时从左往左依次让位（原生实测：最小化键被压窄到 43 物理
    /// px、图标被挤掉、标题消失，最大化键与关闭键始终完整）。自绘标题栏的
    /// 自然宽度（Padding 8 + 图标 16 + 间距 8 + 三键 3×48 = 176 DIP）大于
    /// 系统最小宽度（SM_CXMINTRACK 实测 170 物理 @125%DPI = 136 DIP，窗口拖
    /// 不到更窄），所以缩到最小宽度时必然触发这一分配。
    ///
    /// 角色不另设标注：直接复用标题栏既有的命中标注
    /// （<see cref="ChromeWindow.HitTest"/>）——`SystemMenu`=图标、
    /// `Minimize`/`Maximize`/`Help`/`Close`=按钮、其余（继承标题栏的
    /// `Caption`）＝内容槽。布局次序与命中角色同源，模板里不必维护第二套标注；
    /// 使用方自定义模板时同样按这套标注接入（自定义按钮标对应命中码即可）。
    ///
    /// 让位元素靠面板自裁（见构造函数），不需要额外的窗口级裁剪。
    /// RTL 无需特殊处理：FlowDirection 的镜像变换在渲染层应用，本面板的
    /// 逻辑坐标分配镜像后即为「按钮组贴视觉右缘」，两端行为对称。
    /// </summary>
    internal sealed class TitleBarPanel : Panel
    {
        /// <summary>
        /// 裁剪边界：让位元素（按钮/图标/内容槽）以负位或零宽排布时，其内容
        /// 仍会溢出绘制（WPF 元素不裁剪子内容，显式 Width 的元素也不服从
        /// 零宽 slot——实测 Rectangle/TextBlock/Button 都会溢出），故面板
        /// 自裁到自身边界。
        /// </summary>
        public TitleBarPanel()
        {
            ClipToBounds = true;
        }

        /// <summary>命中标注是否属于按钮组（标题栏三键及其自定义替代）。</summary>
        private static bool IsCaptionButton(HitTestCode code) =>
            code == HitTestCode.Minimize
            || code == HitTestCode.Maximize
            || code == HitTestCode.Help
            || code == HitTestCode.Close;

        /// <summary>
        /// 图标与按钮按自然宽度测量（它们的宽度是需求、不随容器变窄而缩），
        /// 内容槽只拿到扣掉两者后的剩余宽度（省略号/裁剪由内容自己处理）。
        /// </summary>
        protected override Size MeasureOverride(Size availableSize)
        {
            double iconWidth = 0;
            double buttonsWidth = 0;
            double height = 0;
            var contents = new List<UIElement>();

            foreach (UIElement child in InternalChildren)
            {
                var code = ChromeWindow.GetHitTest(child);
                if (IsCaptionButton(code))
                {
                    child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
                    buttonsWidth += child.DesiredSize.Width;
                    height = Math.Max(height, child.DesiredSize.Height);
                }
                else if (code == HitTestCode.SystemMenu)
                {
                    child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
                    iconWidth += child.DesiredSize.Width;
                    height = Math.Max(height, child.DesiredSize.Height);
                }
                else
                {
                    contents.Add(child);
                }
            }

            double titleWidth = 0;
            if (contents.Count > 0)
            {
                // 容器自身可能是 Auto 尺寸（无上限）——此时内容槽按自然宽度要
                double titleAvailable = double.IsInfinity(availableSize.Width)
                    ? double.PositiveInfinity
                    : Math.Max(0, availableSize.Width - iconWidth - buttonsWidth);
                foreach (UIElement content in contents)
                {
                    content.Measure(new Size(titleAvailable, availableSize.Height));
                    titleWidth = Math.Max(titleWidth, content.DesiredSize.Width);
                    height = Math.Max(height, content.DesiredSize.Height);
                }
            }

            // 期望宽度不越过可用宽度：报出超出值会让父级按该值给 arrange
            // 尺寸（实测 Border 就按子元素 desired 传 slot），分配基准随之
            // 失真——让位必须发生在 arrange 阶段，不在 measure 阶段
            double naturalWidth = iconWidth + titleWidth + buttonsWidth;
            double desiredWidth = double.IsInfinity(availableSize.Width)
                ? naturalWidth
                : Math.Min(naturalWidth, availableSize.Width);
            return new Size(desiredWidth, height);
        }

        /// <summary>
        /// 从右缘起分配：按钮逐个贴右占自然宽度（最右的关闭键最先拿到，
        /// 因此恒完整），放不下的按钮整体让位到左缘外（被面板裁剪）。
        ///
        /// 为什么是「让位」而不是原生的「压窄最左键」：原生非客户区自己算
        /// 按钮矩形，能把最小化键压到 43 物理 px 而字形仍居中；WPF 里按钮
        /// 宽度是样式显式值（<see cref="TitleBarButton"/> 默认样式 Width=48，
        /// 触摸场景使用方换 Style 拉宽），而显式 Width/MinWidth 都会让元素
        /// 不服从更窄的 arrange slot——实测给 19.2 DIP 的槽，按钮仍按 48
        /// 渲染并压到右邻按钮上（Min x=8 w=48 / Max x=27.2 w=48 重叠）。
        /// 要压窄只能由面板改写子元素宽度（属性侵入 + 原始值缓存），不值得，
        /// 故按「整键让位」处理；窗口最小宽度（136 DIP）下实际可见的是
        /// 最大化键与关闭键，两者恒完整。
        /// 图标与内容槽拿按钮组剩下的宽度，不够同样让位（0 宽=不上屏，
        /// 元素仍在树里，显隐属性语义不受影响）。
        /// </summary>
        protected override Size ArrangeOverride(Size finalSize)
        {
            double iconWidth = 0;
            FrameworkElement icon = null;
            var buttons = new List<UIElement>();
            var contents = new List<UIElement>();

            foreach (UIElement child in InternalChildren)
            {
                var code = ChromeWindow.GetHitTest(child);
                if (IsCaptionButton(code))
                {
                    buttons.Add(child);
                }
                else if (code == HitTestCode.SystemMenu)
                {
                    icon = child as FrameworkElement;
                    iconWidth += child.DesiredSize.Width;
                }
                else
                {
                    contents.Add(child);
                }
            }

            // 声明顺序即从左到右的排列顺序（与模板里的书写次序一致），
            // 故倒序贴右：最后声明的（关闭键）占最右，最先声明的（帮助键）
            // 最先让位。edge 递减后即本键的左边界（可能为负=放不下）
            double edge = finalSize.Width;
            for (int i = buttons.Count - 1; i >= 0; i--)
            {
                double width = buttons[i].DesiredSize.Width;
                edge -= width;
                // edge ≥ 0：贴右（左边界即起点）；edge < 0：本键放不下，整键
                // 让位到左缘外（保持自身宽度——压窄会与右邻重叠）。让位者
                // 仍占位（不减让），左侧的图标与内容槽因此按原生优先级继续
                // 让位，而不是来捡这块放不下的空间
                buttons[i].Arrange(new Rect(edge >= 0 ? edge : -width, 0, width, finalSize.Height));
            }

            // 图标：剩余够放就贴左（左距=宿主 Padding），不够就移出左缘让位
            // （有显式 Width 的元素不服从零宽 slot，只有移出可视区才不显示）
            double contentLeft = 0;
            if (icon != null)
            {
                if (edge >= iconWidth)
                {
                    icon.Arrange(new Rect(0, 0, iconWidth, finalSize.Height));
                    contentLeft = iconWidth;
                }
                else
                {
                    icon.Arrange(new Rect(-iconWidth, 0, iconWidth, finalSize.Height));
                }
            }
            // 内容槽：填满图标（或其让位位置）与按钮组之间的剩余宽度，
            // 宽度为 0 即不上屏（文本随 slot 省略/裁剪）
            double contentWidth = Math.Max(0, edge - contentLeft);
            foreach (UIElement content in contents)
                content.Arrange(new Rect(contentLeft, 0, contentWidth, finalSize.Height));

            return finalSize;
        }
    }
}
