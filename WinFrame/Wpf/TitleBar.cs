using System.Windows;
using System.Windows.Controls;

namespace WinFrame
{
    /// <summary>
    /// 自绘标题栏控件。中区为内容槽：Content 默认经样式绑定窗口 Title
    /// （显示标题文本），可设为任意自定义标题栏内容；模板固定件=图标+
    /// 三键（最小化/最大化/关闭）。
    /// </summary>
    public class TitleBar : ContentControl
    {
        static TitleBar()
        {
            DefaultStyleKeyProperty.OverrideMetadata(
                typeof(TitleBar),
                new FrameworkPropertyMetadata(typeof(TitleBar)));
        }
    }
}
