using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WinFrame
{
    // ESC 关闭模态窗（CloseOnEscape）：opt-in，仅 ShowDialog 打开的窗口
    // 生效——ESC = 取消（DialogResult=false）。让位链自外向内：消费者自己
    // 的 ESC 绑定 > 库内帮助模式（ESC 先退帮助模式）> 窗口内的 IsCancel
    // 按钮（WPF 原生通道，ESC 控制字符是取消按钮的访问键，由
    // AccessKeyManager 在输入路由末端激活）> 本命令。非模态窗口与本开关
    // 关闭时完全不介入、连键都不吃（ContinueRouting），ESC 照常走消费者
    // 手势（全屏退出等）。机制、让位实测与踩坑见 Docs/escape-to-close.md。
    //
    // 绑定挂类级（RegisterClassInputBinding/CommandBinding，静态一次注册）：
    // 手势匹配实例 InputBindings 先于类 InputBindings，消费者自己的 ESC
    // 绑定天然优先于本命令，无需在集合位次上做文章；开关语义（含"不开
    // 即零影响"）全部由 CanExecute 表达，窗口实例上零绑定、零字段。
    public abstract partial class WindowBase
    {
        // ── CloseOnEscape ──

        public static readonly DependencyProperty CloseOnEscapeProperty =
            DependencyProperty.Register(
                nameof(CloseOnEscape), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(false));

        /// <summary>
        /// 模态窗 ESC 关闭开关（默认 false）。置 true 后，<see cref="Window.ShowDialog"/>
        /// 打开的窗口按 ESC 等价「取消」：DialogResult 置 false 并关闭。让位链：
        /// 消费者 ESC 绑定与帮助模式优先，窗口内存在启用的 IsCancel 按钮时让位给
        /// WPF 原生通道（按钮优先）；非模态窗口不介入。
        /// </summary>
        public bool CloseOnEscape
        {
            get => (bool)GetValue(CloseOnEscapeProperty);
            set => SetValue(CloseOnEscapeProperty, value);
        }

        private static readonly RoutedCommand EscapeCancelCommand =
            new RoutedCommand("EscapeCancel", typeof(WindowBase));

        // 类级绑定静态一次注册。用字段初始化器而非静态构造函数：本类已有
        // 显式静态构造函数（Icon 分片），不能再加第二个；字段初始化器先于
        // 静态构造函数体执行，且在本类任何实例/静态使用前完成，无顺序依赖
        private static readonly bool EscapeBindingsRegistered = RegisterEscapeBindings();

        private static bool RegisterEscapeBindings()
        {
            CommandManager.RegisterClassInputBinding(
                typeof(WindowBase),
                new KeyBinding(EscapeCancelCommand, new KeyGesture(Key.Escape)));
            CommandManager.RegisterClassCommandBinding(
                typeof(WindowBase),
                new CommandBinding(
                    EscapeCancelCommand, OnEscapeCancelExecuted, OnEscapeCancelCanExecute));
            return true;
        }

        // 类级绑定对全体 WindowBase 窗口参与匹配，开没开开关由 CanExecute 闸；
        // 可执行时唯一入口是本命令的 ESC 手势（命令不公开），DialogResult 的
        // 模态前提由同一闸保证（非模态不让执行）
        private static void OnEscapeCancelExecuted(object sender, ExecutedRoutedEventArgs e)
            => ((WindowBase)sender).DialogResult = false;

        private static void OnEscapeCancelCanExecute(object sender, CanExecuteRoutedEventArgs e)
        {
            var w = (WindowBase)sender;

            // 开关关闭 / 帮助模式优先（ESC 先退帮助模式，让路不吃键、消息下到
            // WndProc 帮助分支，下一次 ESC 再走关闭判定）/ 非模态不介入（ESC
            // 照常走消费者手势，如全屏退出）/ 按钮优先（存在启用的取消按钮时
            // 让位给 WPF 原生通道——ESC 控制字符本就是取消按钮的访问键，按钮
            // Click 业务与 DialogResult 语义由原生路径完成）——四条让位路径：
            // 不吃键（ContinueRouting）也不阻断后续
            if (!w.CloseOnEscape || w._isHelpMode || !w.IsModal || w.HasEnabledCancelButton())
            {
                e.CanExecute = false;
                e.ContinueRouting = true;
                return;
            }

            e.CanExecute = true;
        }

        // 可用的取消按钮 = IsCancel 且启用且可见（类型限定 Button——只有
        // Button.IsCancel 会注册 \x1B 访问键，与原生通道的注册者同集）。
        // 对齐原生通道的匹配筛选：AccessKeyManager 跳过非启用/不可见目标。
        // 仅遍历可视树：弹层（Popup/ContextMenu）自带独立可视树与访问键
        // 作用域，不属对话框按钮语境
        private bool HasEnabledCancelButton() => HasEnabledCancelButton(this);

        private static bool HasEnabledCancelButton(DependencyObject root)
        {
            if (root is Button button && button.IsCancel && button.IsEnabled && button.IsVisible)
                return true;

            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
                if (HasEnabledCancelButton(VisualTreeHelper.GetChild(root, i)))
                    return true;

            return false;
        }
    }
}
