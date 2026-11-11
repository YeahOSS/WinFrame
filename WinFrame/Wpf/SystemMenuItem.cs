using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace WinFrame
{
    /// <summary>
    /// 系统菜单项：继承 WPF <see cref="MenuItem"/>——Header/Icon/Command/
    /// CommandParameter/Items/IsCheckable/IsChecked/IsEnabled/Visibility 全部
    /// 原生语义（XAML 用法与 WPF 菜单一致）。两项身份：
    /// 默认项（<see cref="SystemCommand"/> 非 None）接管对应原生命令——
    /// 文案（Header）与图标（Icon）留空=库托管（系统本地化文案/图标
    /// 字体字形），赋值即覆盖；扩展项（None）追加在默认项之后。
    /// 无特殊属性的项与分隔线直接用原类（<see cref="MenuItem"/> /
    /// <see cref="Separator"/>）。集合见
    /// <see cref="SystemMenu.Items"/>（挂载时补齐原生槽位）。
    /// </summary>
    [ContentProperty(nameof(Items))]
    public class SystemMenuItem : MenuItem
    {
        /// <summary>
        /// 原生命令绑定（默认项标记）：非 <see cref="SystemMenuCommand.None"/>
        /// =该项为默认项，接管对应 SC_* 命令的文案/灰显/命令管线
        /// （详见 <see cref="SystemMenuCommand"/>）。预填默认项由库赋值；
        /// 扩展项保持 None。
        /// </summary>
        public SystemMenuCommand SystemCommand
        {
            get => (SystemMenuCommand)GetValue(SystemCommandProperty);
            set => SetValue(SystemCommandProperty, value);
        }

        public static readonly DependencyProperty SystemCommandProperty =
            DependencyProperty.Register(nameof(SystemCommand), typeof(SystemMenuCommand), typeof(SystemMenuItem),
                new PropertyMetadata(SystemMenuCommand.None));

        /// <summary>
        /// 默认项标记：加粗呈现（原生 MFT_DEFAULT 语义——仅加粗，菜单
        /// 打开时 Enter 执行的是选中项而非默认项）。HMENU 路径同一菜单
        /// 唯一槽位、后构建者覆盖（默认项与扩展项同设时后构建者胜）；
        /// 子菜单项可标（作用于所在子菜单），子菜单本身忽略。
        /// 图标双击执行默认项（IsDefault 优先，递归子菜单查找）。
        /// </summary>
        public bool IsDefault
        {
            get => (bool)GetValue(IsDefaultProperty);
            set => SetValue(IsDefaultProperty, value);
        }

        public static readonly DependencyProperty IsDefaultProperty =
            DependencyProperty.Register(nameof(IsDefault), typeof(bool), typeof(SystemMenuItem),
                new PropertyMetadata(false));

        /// <summary>
        /// 单选标记（默认 false）：原生 HMENU 路径透传 MFT_RADIOCHECK
        /// （系统画圆点替代对勾）；WPF 呈现路径无系统单选呈现，仅普通
        /// 对勾——单选观感由使用方自设 Icon。
        /// </summary>
        public bool IsRadioCheck
        {
            get => (bool)GetValue(IsRadioCheckProperty);
            set => SetValue(IsRadioCheckProperty, value);
        }

        public static readonly DependencyProperty IsRadioCheckProperty =
            DependencyProperty.Register(nameof(IsRadioCheck), typeof(bool), typeof(SystemMenuItem),
                new PropertyMetadata(false));
    }
}
