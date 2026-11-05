using System.Windows;
using System.Windows.Controls;

namespace WinFrame
{
    /// <summary>
    /// 标题栏按钮（三键及自定义按钮通用）：纯 Button 壳，只承担标题栏
    /// 背景/前景的交互呈现（悬停/按压/关闭红/失活灰，见默认样式）。
    /// 图标字形由使用方经 Content 提供（默认样式在 ChromeWindow 模板中局部定义）。
    /// </summary>
    public class TitleBarButton : Button
    {
        static TitleBarButton()
        {
            DefaultStyleKeyProperty.OverrideMetadata(
                typeof(TitleBarButton),
                new FrameworkPropertyMetadata(typeof(TitleBarButton)));
        }
    }
}
