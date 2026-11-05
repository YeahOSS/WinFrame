using System.Windows;
using System.Windows.Controls.Primitives;

namespace WinFrame
{
    /// <summary>
    /// 标题栏双态按钮（最大化/还原用）：纯 ToggleButton 壳，只承担标题栏
    /// 背景/前景的交互呈现。双态语义（IsChecked）由使用方驱动——默认模板中
    /// 绑定窗口最大化状态并切换 Content 字形；图标字形由使用方经 Content 提供。
    /// </summary>
    public class TitleBarToggleButton : ToggleButton
    {
        static TitleBarToggleButton()
        {
            DefaultStyleKeyProperty.OverrideMetadata(
                typeof(TitleBarToggleButton),
                new FrameworkPropertyMetadata(typeof(TitleBarToggleButton)));
        }
    }
}
