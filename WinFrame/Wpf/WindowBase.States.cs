using System;
using System.Windows;
using System.Windows.Media;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    // 窗口状态只读 DP：供模板/消费者绑定（标题栏失活变色等）。
    // 值全部由基座消息管线维护，外部只读。禁用遮罩呈现由库承包
    //（DisableMaskBrush，与 IsWin32Enabled 同区块）。
    public abstract partial class WindowBase
    {
        // ── SizeMoveState ──

        private static readonly DependencyPropertyKey SizeMoveStatePropertyKey =
            DependencyProperty.RegisterReadOnly(
                nameof(SizeMoveState), typeof(SizeMoveState), typeof(WindowBase),
                new PropertyMetadata(SizeMoveState.None));

        public static readonly DependencyProperty SizeMoveStateProperty =
            SizeMoveStatePropertyKey.DependencyProperty;

        /// <summary>交互式移动/调整状态；程序化移动（含吸附）不计，保持 None。</summary>
        public SizeMoveState SizeMoveState => (SizeMoveState)GetValue(SizeMoveStateProperty);

        // 下一次 ENTERSIZEMOVE 的类型：SC_MOVE/SC_SIZE（键盘/系统菜单）
        // 或 WM_NCLBUTTONDOWN 的 HT 码（鼠标拖边框不经 WM_SYSCOMMAND）
        private SizeMoveState _pendingSizeMove = SizeMoveState.Moving;

        // ── IsWin32Enabled ──

        private static readonly DependencyPropertyKey IsWin32EnabledPropertyKey =
            DependencyProperty.RegisterReadOnly(
                nameof(IsWin32Enabled), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(true));

        public static readonly DependencyProperty IsWin32EnabledProperty =
            IsWin32EnabledPropertyKey.DependencyProperty;

        /// <summary>原生窗口当前是否启用；被模态对话框持有（WS_DISABLED）时为 false。禁用遮罩见 <see cref="DisableMaskBrush"/>。</summary>
        public bool IsWin32Enabled => (bool)GetValue(IsWin32EnabledProperty);

        // ── DisableMaskBrush ──

        // 默认遮罩刷：35% 黑（#59000000）。半透明遮罩的通行做法是纯黑不带
        // 色相（对任意内容色成立），强度分档：全屏强模态 40-50%、窗口级
        // 禁用 30-35%（Material 3 scrim 32%、Ant Design 45%）；禁用属轻
        // 场景取 35%。共享实例须冻结（DP 默认值多窗口共用）
        private static readonly Brush DefaultDisableMaskBrush = CreateDefaultMaskBrush();

        private static Brush CreateDefaultMaskBrush()
        {
            var brush = new SolidColorBrush(Color.FromArgb(0x59, 0x00, 0x00, 0x00));
            brush.Freeze();
            return brush;
        }

        /// <summary>
        /// 窗口禁用（<see cref="IsWin32Enabled"/>=false）期间叠加的遮罩刷；
        /// 默认 35% 黑（#59000000），置 null 关闭遮罩。覆盖范围随窗口类型：
        /// SystemWindow=客户区（原生标题栏是系统渲染层，遮罩无法覆盖），
        /// ChromeWindow=全窗（含自绘标题栏）。显隐/动画经共享样式
        /// WindowBase.DisabledMask（Generic.xaml）；自定义模板在内容顶层放
        /// 该样式的 Border 承接。
        /// </summary>
        public Brush DisableMaskBrush
        {
            get => (Brush)GetValue(DisableMaskBrushProperty);
            set => SetValue(DisableMaskBrushProperty, value);
        }

        public static readonly DependencyProperty DisableMaskBrushProperty =
            DependencyProperty.Register(nameof(DisableMaskBrush), typeof(Brush), typeof(WindowBase),
                new PropertyMetadata(DefaultDisableMaskBrush));

        // ── StateChanging 事前事件 ──
        // StateChanged/SizeChanged 都是事后通知；状态命令（最大化/最小化/还原）经
        // WM_SYSCOMMAND 在动作发生前到达，此时通知消费者可预处理或置 Cancel 取消。
        // 边界：只覆盖系统命令路径，程序化 WindowState 赋值不触发。

        /// <summary>窗口状态切换前触发（系统命令路径：标题栏按钮/系统菜单/双击标题栏）。</summary>
        public event EventHandler<StateChangingEventArgs> StateChanging;

        // ── 消息入口（由 WindowBase WndProc 主干调用）──

        private void HandleEnable(IntPtr wParam)
            => SetValue(IsWin32EnabledPropertyKey, wParam != IntPtr.Zero);

        private void HandleSysCommandSizeMove(IntPtr wParam)
        {
            switch (wParam.ToInt64() & SC_MASK)
            {
                case SC_MOVE:
                    _pendingSizeMove = SizeMoveState.Moving;
                    break;
                case SC_SIZE:
                    _pendingSizeMove = SizeMoveState.Resizing;
                    break;
            }
        }

        // 鼠标拖边框直接进移动/调整循环，不经 WM_SYSCOMMAND；用 HT 码补类型
        private void HandleNcLButtonDown(IntPtr wParam)
        {
            HitTestCode hit = (HitTestCode)(int)wParam;
            if (hit == HitTestCode.Caption)
                _pendingSizeMove = SizeMoveState.Moving;
            else if (hit >= HitTestCode.Left && hit <= HitTestCode.BottomRight)
                _pendingSizeMove = SizeMoveState.Resizing;
        }

        // 返回 true = 消费者取消，主干吞掉该命令
        private bool HandleSysCommandStateChanging(IntPtr wParam)
        {
            if (StateChanging == null) return false;

            WindowState newState;
            switch (wParam.ToInt64() & SC_MASK)
            {
                case SC_MAXIMIZE: newState = WindowState.Maximized; break;
                case SC_MINIMIZE: newState = WindowState.Minimized; break;
                case SC_RESTORE: newState = WindowState.Normal; break;
                default: return false;
            }

            var args = new StateChangingEventArgs(newState);
            StateChanging(this, args);
            return args.Cancel;
        }
    }
}
