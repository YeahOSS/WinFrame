using System.Windows;
using System.Windows.Controls.Primitives;

namespace WinFrame
{
    /// <summary>
    /// 标题栏双态按钮：纯 ToggleButton 壳，只承担标题栏背景/前景的交互
    /// 呈现。双态语义（IsChecked）由使用方驱动，图标字形由使用方经
    /// Content 提供。默认模板不使用（四键均为 <see cref="TitleBarButton"/>：
    /// 原生标题栏按钮无 Toggle 语义），保留给使用方做自定义双态按钮。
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
