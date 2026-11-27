using System.Windows;
using System.Windows.Controls;

namespace WinFrame
{
    /// <summary>
    /// 自绘标题栏控件。中区为内容槽：Content 默认经样式绑定窗口 Title
    /// （显示标题文本），可设为任意自定义标题栏内容；模板固定件=图标+
    /// 三键（最小化/最大化/关闭）。
    ///
    /// UIA 面由默认模板声明式赋值（Generic.xaml）：四键的
    /// AutomationProperties.Name 取系统同源本地化文案
    /// （<see cref="CaptionButtonTextExtension"/>），AutomationId 用系统
    /// 约定英文标识；最大化键随 WindowState 在「最大化 / 还原」间切换
    /// 名与 id（原生同款，实测最大化态 Name=[还原]、AutomationId=[Restore]）。
    /// HelpText/AcceleratorKey/ItemStatus 原生本就为空，不填。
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
