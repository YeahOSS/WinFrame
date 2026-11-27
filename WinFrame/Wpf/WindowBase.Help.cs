using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    // 标题栏帮助按钮域：ShowHelpButton 显隐（SystemWindow 落
    // WS_EX_CONTEXTHELP 样式位、ChromeWindow 模板按钮显隐）+ 帮助请求
    // 管线。三个入口同一出口：
    //   原生"?"按钮（SC_CONTEXTHELP）/ChromeWindow 帮助键 → 帮助模式
    //     （问号光标，再点内容区控件求助，ESC 取消）；
    //   F1（ApplicationCommands.Help 命令绑定）→ 对焦点控件直接派发；
    //   WM_HELP（F1 未处理的后置翻译/菜单帮助项）→ 按坐标派发。
    // 派发路由：命中元素向上最近的 HelpTopic 继承值为共同参数——
    // HelpRequested 通知恒触发、HelpCommand 绑定且可执行时同次执行
    //（Button.Click+Command 同款双触发，互不压制）
    public abstract partial class WindowBase
    {
        /// <summary>
        /// 标题栏是否显示帮助按钮（"?"），默认 false。SystemWindow 落
        /// WS_EX_CONTEXTHELP 样式位——Win32 只在最小化/最大化按钮都缺席时
        /// 才渲染帮助按钮（两者互斥），且工具窗框架（ToolWindow 样式位）
        /// 下不渲染（即使 min/max 缺席）；普通窗口需配合
        /// ShowMinimizeButton=false / ShowMaximizeButton=false（或
        /// ResizeMode.NoResize）；ChromeWindow
        /// 为自绘按钮，不复刻该互斥（可与三键共存）。点击不进命令管线，
        /// 而是进入帮助模式（见 <see cref="HelpCommand"/>）。
        /// 只控按钮显隐、不是能力闸：帮助管线（F1/WM_HELP 派发）的可用性
        /// 由消费者决定（有 <see cref="HelpCommand"/>/<see cref="HelpRequested"/>
        /// 即认领），与本属性无关——区别于三键显隐附带命令闸：三键改变
        /// 窗口状态需守卫键盘路径（Alt+F4 等），帮助只发回调、无状态可守。
        /// </summary>
        public bool ShowHelpButton
        {
            get => (bool)GetValue(ShowHelpButtonProperty);
            set => SetValue(ShowHelpButtonProperty, value);
        }

        public static readonly DependencyProperty ShowHelpButtonProperty =
            DependencyProperty.Register(nameof(ShowHelpButton), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(false, OnShowHelpButtonChanged));

        // 句柄就绪后由基座调用一次，属性变更回调同路径；窗口类型各自落地
        //（SystemWindow 写样式位；ChromeWindow 模板绑定属性直读，无动作）
        private protected virtual void ApplyShowHelp()
        {
        }

        private static void OnShowHelpButtonChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var w = (WindowBase)d;
            if (w._hwnd != 0)
                w.ApplyShowHelp();
        }

        /// <summary>
        /// 上下文帮助主题令牌（附加、可继承）：帮助请求命中元素沿树向上
        /// 最近的继承值作为 <see cref="HelpCommand"/> 参数与
        /// <see cref="HelpRequestedEventArgs.Topic"/>。
        /// </summary>
        public static readonly DependencyProperty HelpTopicProperty =
            DependencyProperty.RegisterAttached(
                "HelpTopic",
                typeof(object),
                typeof(WindowBase),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

        public static object GetHelpTopic(DependencyObject obj) => obj.GetValue(HelpTopicProperty);

        public static void SetHelpTopic(DependencyObject obj, object value) => obj.SetValue(HelpTopicProperty, value);

        /// <summary>
        /// 帮助请求执行的命令：参数=命中点最近继承的 HelpTopic 值（无标注
        /// 为 null，永不传视图对象）。与 <see cref="HelpRequested"/> 同次
        /// 触发、互不压制（Button.Command + Click 同款双触发语义）：事件是
        /// 请求通知恒触发，命令是绑定动作、CanExecute 通过才执行。
        /// </summary>
        public ICommand HelpCommand
        {
            get => (ICommand)GetValue(HelpCommandProperty);
            set => SetValue(HelpCommandProperty, value);
        }

        public static readonly DependencyProperty HelpCommandProperty =
            DependencyProperty.Register(nameof(HelpCommand), typeof(ICommand), typeof(WindowBase),
                new PropertyMetadata(null));

        /// <summary>
        /// 进入上下文帮助模式（问号光标，下一次客户区点击=求助点，ESC 取消；
        /// 与原生"?"按钮同语义）。自绘帮助键的 Command 通道：UIA Invoke 与
        /// 客户区路由点击经此进入（NC 命中路径直接进模式，不经过命令，不双
        /// 触发）。区别于 <see cref="HelpCommand"/>——后者是帮助请求本身的
        /// 出口（携带 HelpTopic），本命令只负责进入求助模式、不派发请求。
        /// </summary>
        public ICommand EnterHelpModeCommand { get; }

        /// <summary>
        /// 帮助请求通知（恒触发）：与 <see cref="HelpCommand"/> 同次触发、
        /// 互不压制（Button.Click + Command 同款双触发语义）。
        /// </summary>
        public event EventHandler<HelpRequestedEventArgs> HelpRequested;

        /// <summary>路由帮助请求：HelpRequested 通知恒触发，HelpCommand 可执行时同次执行。</summary>
        private protected void DispatchHelpRequest(FrameworkElement element)
        {
            object topic = GetHelpTopic(element ?? (DependencyObject)this);

            // 与 Button 的 Click+Command 同款双触发（ButtonBase.OnClick：
            // 先 RaiseEvent 后执行命令）：事件=请求通知（恒触发），命令=
            // 绑定动作（CanExecute 通过才执行），互不压制
            HelpRequested?.Invoke(this, new HelpRequestedEventArgs(topic));
            var command = HelpCommand;
            if (command != null && command.CanExecute(topic))
                command.Execute(topic);
        }

        /// <summary>按屏幕坐标（物理像素）命中测试并派发帮助请求。</summary>
        private protected void DispatchHelpRequestAt(int screenX, int screenY)
        {
            DispatchHelpRequest(ResolveHelpElement(
                InputHitTest(PointFromScreen(new Point(screenX, screenY))) as FrameworkElement));
        }

        /// <summary>
        /// 命中元素归一化到所属控件：ControlTemplate 内部件归到模板宿主，
        /// DataTemplate 内容（TemplatedParent 是 ContentPresenter 非
        /// Control）保持作者原样。
        /// </summary>
        internal static FrameworkElement ResolveHelpElement(FrameworkElement hit)
        {
            FrameworkElement element = hit;
            while (element?.TemplatedParent is Control control)
                element = control;
            return element;
        }

        // ── 帮助模式（手搓帮助循环，两个窗口类型共用）──
        // WPF 吞掉原生帮助按钮的 SC_CONTEXTHELP（进不了系统帮助循环），
        // 且 ChromeWindow 自绘按钮本无系统循环——统一手搓：问号光标 +
        // WPF 捕获，下一次客户区点击=求助点（吞掉不落到控件），ESC 取消

        private protected bool _isHelpMode;
        private Cursor _previousCursor;

        private protected void EnterHelpMode()
        {
            _isHelpMode = true;
            _previousCursor = Cursor;
            Cursor = Cursors.Help;
            Mouse.Capture(this);
        }

        private void ExitHelpMode()
        {
            _isHelpMode = false;
            Cursor = _previousCursor;
            _previousCursor = null;
            Mouse.Capture(null);
        }

        // 帮助模式下客户区点击=求助点：退出模式并派发（吞掉点击）
        private IntPtr HandleHelpModeLButtonDown(nint lParam, ref bool handled)
        {
            if (!_isHelpMode)
                return IntPtr.Zero;

            ExitHelpMode();
            // 客户区坐标 → 屏幕点：与 NC 捕获/菜单路径共用基座辅助
            POINT pt = ClientToScreenPoint(lParam);
            DispatchHelpRequestAt(pt.X, pt.Y);
            handled = true;
            return IntPtr.Zero;
        }

        // 帮助模式下 ESC=取消
        private IntPtr HandleHelpModeKeyDown(nint wParam, ref bool handled)
        {
            if (!_isHelpMode || (int)wParam != VK_ESCAPE)
                return IntPtr.Zero;

            ExitHelpMode();
            handled = true;
            return IntPtr.Zero;
        }

        // ── WM_HELP（F1 未处理的后置翻译/菜单帮助项）──

        private bool _helpSquelch;
        private bool _isInHelpDispatch;

        private IntPtr HandleHelp(nint lParam, ref bool handled)
        {
            // 吞掉 F1 命令绑定派发后 DefWindowProc 翻译未处理 KeyDown
            // 而来的 WM_HELP：标志无条件消费——残留 true（如测试隔离失败）
            // 只会误吞紧随的一条
            bool squelch = _helpSquelch;
            _helpSquelch = false;
            if (squelch)
            {
                handled = true;
                return (IntPtr)1;
            }

            // 防重入：帮助模式循环未结束时处理器开模态对话框，对话框上的
            // 点击会在前一条 WM_HELP 返回前再生成一条
            if (_isInHelpDispatch) return IntPtr.Zero;
            _isInHelpDispatch = true;
            try
            {
                var info = (HELPINFO)Marshal.PtrToStructure(lParam, typeof(HELPINFO));
                DispatchHelpRequestAt(info.MousePos.X, info.MousePos.Y);
                handled = true;
                return (IntPtr)1;
            }
            finally
            {
                _isInHelpDispatch = false;
            }
        }

        // ── F1（ApplicationCommands.Help 命令绑定）──
        // 仅在帮助管线有消费者时认领（内部绑定优先级让位消费侧自建绑定）

        private void OnHelpCommandCanExecute(object sender, CanExecuteRoutedEventArgs e)
        {
            e.CanExecute = HelpCommand != null || HelpRequested != null;
        }

        private void OnHelpCommandExecuted(object sender, ExecutedRoutedEventArgs e)
        {
            // DefWindowProc 可能把未处理的 KeyDown 翻译成紧随的 WM_HELP：
            // 吞标志必须在 Dispatch 前置好（Dispatch 可能阻塞在模态对话框里，
            // 嵌套 WM_HELP 进不来）
            _helpSquelch = true;
            DispatchHelpRequest(
                ResolveHelpElement(Keyboard.FocusedElement as FrameworkElement) ?? this);
            e.Handled = true;
        }
    }
}
