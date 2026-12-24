using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using WinFrame.Native;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    // DWM 外观：统一经 ApplyDwmAppearance 应用，固定顺序「深色 → 圆角 →
    // 颜色 → 材质」；材质深浅跟随色彩模式（实测），顺序敏感性未实测。
    public abstract partial class WindowBase
    {
        public static readonly DependencyProperty DwmUseDarkModeProperty =
            DependencyProperty.Register(nameof(DwmUseDarkMode), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(false, OnDwmAppearanceChanged));

        /// <summary>
        /// 窗口深色开关，一体驱动两件事：DWM 非客户区（标题栏/边框）沉浸式
        /// 深色（Win10 1809+，1809–1909 走旧属性值 19）+ 系统菜单深色
        /// （标题栏右键/Alt+Space，uxtheme 未公开配方，见文档）。更早系统静默无效。
        /// </summary>
        public bool DwmUseDarkMode
        {
            get => (bool)GetValue(DwmUseDarkModeProperty);
            set => SetValue(DwmUseDarkModeProperty, value);
        }

        public static readonly DependencyProperty DwmCornerProperty =
            DependencyProperty.Register(nameof(DwmCorner), typeof(DwmCornerPreference), typeof(WindowBase),
                new PropertyMetadata(DwmCornerPreference.Default, OnDwmAppearanceChanged));

        /// <summary>
        /// DWM 窗口圆角偏好。Win11+ 有效，Win10 上静默无效。
        /// </summary>
        public DwmCornerPreference DwmCorner
        {
            get => (DwmCornerPreference)GetValue(DwmCornerProperty);
            set => SetValue(DwmCornerProperty, value);
        }

        /// <summary>
        /// DWM 窗口边框颜色。Win11+ 有效，Win10 上静默无效；
        /// None = 不画边框。
        /// </summary>
        public DwmColor DwmBorderColor
        {
            get => (DwmColor)GetValue(DwmBorderColorProperty);
            set => SetValue(DwmBorderColorProperty, value);
        }

        public static readonly DependencyProperty DwmBorderColorProperty =
            DependencyProperty.Register(nameof(DwmBorderColor), typeof(DwmColor), typeof(WindowBase),
                new PropertyMetadata(DwmColor.Default, OnDwmAppearanceChanged));

        /// <summary>
        /// DWM 标题栏背景颜色，原生标题栏窗口专属（自绘标题栏窗口无可
        /// 着色的原生标题栏，设置无视觉效果）。Win11+ 有效，Win10 上
        /// 静默无效；None = 透明标题栏。自定义色会覆盖深色模式的
        /// 标题栏观感。
        /// </summary>
        public DwmColor DwmCaptionColor
        {
            get => (DwmColor)GetValue(DwmCaptionColorProperty);
            set => SetValue(DwmCaptionColorProperty, value);
        }

        public static readonly DependencyProperty DwmCaptionColorProperty =
            DependencyProperty.Register(nameof(DwmCaptionColor), typeof(DwmColor), typeof(WindowBase),
                new PropertyMetadata(DwmColor.Default, OnDwmAppearanceChanged));

        /// <summary>
        /// DWM 标题文字颜色，原生标题栏窗口专属（自绘标题栏窗口无可
        /// 着色的原生标题栏，设置无视觉效果）。Win11+ 有效，Win10 上
        /// 静默无效；官方未定义 None 态（按 Default 处理）。
        /// </summary>
        public DwmColor DwmTextColor
        {
            get => (DwmColor)GetValue(DwmTextColorProperty);
            set => SetValue(DwmTextColorProperty, value);
        }

        public static readonly DependencyProperty DwmTextColorProperty =
            DependencyProperty.Register(nameof(DwmTextColor), typeof(DwmColor), typeof(WindowBase),
                new PropertyMetadata(DwmColor.Default, OnDwmAppearanceChanged));

        /// <summary>
        /// 系统背景材质。Win11 22H2+ 有效，更早静默无效；
        /// 材质透出需窗口 Background 为 Transparent（见文档），清屏色由库处理。
        /// </summary>
        public DwmBackdrop DwmBackdropType
        {
            get => (DwmBackdrop)GetValue(DwmBackdropTypeProperty);
            set => SetValue(DwmBackdropTypeProperty, value);
        }

        public static readonly DependencyProperty DwmBackdropTypeProperty =
            DependencyProperty.Register(nameof(DwmBackdropType), typeof(DwmBackdrop), typeof(WindowBase),
                new PropertyMetadata(DwmBackdrop.Auto, OnDwmAppearanceChanged));

        /// <summary>
        /// 材质档是否把玻璃帧扩展至全窗（默认 true）：材质画到客户区背后。
        /// 关掉则仅原生标题栏有材质，客户区保持常规不透明（清屏色还原白）。
        /// 纯色档（Auto/None）恒不扩展。
        /// </summary>
        public bool DwmExtendFrameToClient
        {
            get => (bool)GetValue(DwmExtendFrameToClientProperty);
            set => SetValue(DwmExtendFrameToClientProperty, value);
        }

        public static readonly DependencyProperty DwmExtendFrameToClientProperty =
            DependencyProperty.Register(nameof(DwmExtendFrameToClient), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(true, OnDwmAppearanceChanged));

        private static readonly DependencyPropertyKey IsBackdropActivePropertyKey =
            DependencyProperty.RegisterReadOnly(nameof(IsBackdropActive), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(false));

        public static readonly DependencyProperty IsBackdropActiveProperty = IsBackdropActivePropertyKey.DependencyProperty;

        /// <summary>材质是否实际生效（读回 attr 38，值为材质档时为 true）。</summary>
        public bool IsBackdropActive => (bool)GetValue(IsBackdropActiveProperty);

        /// <summary>
        /// 失活时是否保持激活观感，默认 false（随系统失活变灰）。初衷是
        /// 背景特效：失活时材质不转暗淡（Win11，亮暗另受 DwmUseDarkMode
        /// 影响）。拦截的是整个 inactive 渲染，SystemWindow 上标题栏前景/
        /// 背景色、阴影颜色与半径、边框颜色一并无变化——副作用而非目标
        /// （Win10 同样生效）；ChromeWindow 不复刻，自绘标题栏失活转灰
        /// 照常。
        /// </summary>
        public bool KeepActiveVisuals
        {
            get => (bool)GetValue(KeepActiveVisualsProperty);
            set => SetValue(KeepActiveVisualsProperty, value);
        }

        public static readonly DependencyProperty KeepActiveVisualsProperty =
            DependencyProperty.Register(nameof(KeepActiveVisuals), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(false));

        /// <summary>
        /// 窗口类型是否带原生标题栏。无原生 chrome 的类型（如自定义标题栏窗口）
        /// 覆写为 false：Win10 路径的标题栏刷新补偿对它无意义；KeepActiveVisuals
        /// 拦 WM_NCACTIVATE 时的 lParam 转发也随之分岔（见 WndProc 分支注释）。
        /// </summary>
        private protected virtual bool HasNativeTitleBar => true;

        // 合成状态采集结果，采集点见 UpdateDwmComposition
        private bool _isDwmEnabled;

        // Win10 深色刷新补偿发送 WM_NCACTIVATE 翻转期间置位：WndProc 的
        // KeepActiveVisuals 拦截对这两条消息放行（wParam 翻转才能触发重绘）
        private bool _ncRefreshInProgress;

        /// <summary>
        /// DWM 合成是否启用。Win8+ 合成在设计上不可被应用禁用，但 DWM
        /// 重启等窗口期会短暂为 false（见 <see cref="DwmWindow.IsCompositionEnabled"/>）；
        /// 收到 WM_DWMCOMPOSITIONCHANGED 后异步重采并重放外观。
        /// <see cref="OnHandleReady"/> 执行期间尚未赋值（恒 false），
        /// 其中的分支不得依赖本属性。
        /// </summary>
        protected internal bool IsDwmEnabled => _isDwmEnabled;

        // 句柄就绪后由基座调用一次，属性变更回调同路径。
        // 固定顺序：深色 → 圆角 → 颜色 → 材质（顺序敏感性未实测，仅保持统一）
        private protected void ApplyDwmAppearance()
        {
            ApplyMenuDarkMode();
            if (!_isDwmEnabled) return;
            bool needsRefresh = DwmWindow.ApplyDarkMode(_hwnd, DwmUseDarkMode);
            if (needsRefresh && HasNativeTitleBar)
            {
                _ncRefreshInProgress = true;
                try
                {
                    DwmWindow.RefreshNcTitleBar(_hwnd, KeepActiveVisuals);
                }
                finally
                {
                    _ncRefreshInProgress = false;
                }
            }
            _ = DwmWindow.ApplyCornerPreference(_hwnd, DwmCorner);
            _ = DwmWindow.ApplyColor(_hwnd, DWMWA_BORDER_COLOR, DwmBorderColor);
            _ = DwmWindow.ApplyColor(_hwnd, DWMWA_CAPTION_COLOR, DwmCaptionColor);
            _ = DwmWindow.ApplyColor(_hwnd, DWMWA_TEXT_COLOR, DwmTextColor);
            ApplyBackdrop();
        }

        // 合成状态采集 + 外观重放：句柄就绪与 WM_DWMCOMPOSITIONCHANGED 两条
        // 路径共用。合成状态会短暂为 false（见 IsDwmEnabled），故每次重放前
        // 重采，采集时点须在子类样式初始化之后
        private void UpdateDwmComposition()
        {
            _isDwmEnabled = DwmWindow.IsCompositionEnabled();
            ApplyDwmAppearance();
        }

        // WM_DWMCOMPOSITIONCHANGED 的异步重放：消息到达瞬间 DWM 往往尚不可用，
        // 同步重放同样失败，排到 Background 给合成器恢复留出时间。排队期间
        // 窗口可能已销毁——HwndSource 已摘即跳过，避免把属性写到可能被复用的
        // 句柄上。
        private void ReapplyDwmAppearance()
        {
            if (HwndSource.FromHwnd(_hwnd) == null) return;
            UpdateDwmComposition();
        }

        // net30 无无参 Action：Dispatcher 回调复用 RelayCommand 的
        // ExecuteCallback（同签名，不再各分片重复声明）

        // 材质只画在玻璃帧覆盖范围（默认仅原生标题栏）背后：客户区要透出材质
        // 须扩帧至全窗。扩帧 + 清屏色由库管理（材质档透明、非扩展/纯色档还原
        // 白——无材质时透明像素合成出来是黑窗），WPF 层 Background 是否透明
        // 留给消费者（见文档）。不支持材质的系统两者皆不动，白底照常。
        private void ApplyBackdrop()
        {
            bool wantsMaterial = DwmBackdropType != DwmBackdrop.Auto && DwmBackdropType != DwmBackdrop.None;
            bool extend = wantsMaterial && DwmExtendFrameToClient;
            bool applied = DwmWindow.ApplyBackdrop(_hwnd, DwmBackdropType);
            if (applied)
            {
                bool extended = DwmWindow.ExtendFrameIntoClientArea(_hwnd, extend);
                var target = HwndSource.FromHwnd(_hwnd)?.CompositionTarget;
                // 扩帧失败（DWM 瞬时不稳）保持白底：透明清屏色配不上材质
                // 会合成出黑窗；下一轮合成状态变化重放再试
                if (target != null)
                {
                    target.BackgroundColor = extend && extended ? Colors.Transparent : SystemColors.WindowColor;
                }
            }

            if (DwmWindow.TryGetBackdrop(_hwnd, out int actual))
                SetValue(IsBackdropActivePropertyKey, actual >= DWMSBT_MAINWINDOW && actual <= DWMSBT_TABBEDWINDOW);
        }

        // 系统菜单深色跟随 DwmUseDarkMode（一体开关）。只在值变化时调 uxtheme：
        // FlushMenuThemes 全局刷新菜单主题，无谓反复调用有开销。
        // 未设置=跟随系统默认；值一经变化即强制深/浅（ForceDark/ForceLight）
        private bool _menuDarkApplied;

        private void ApplyMenuDarkMode()
        {
            if (_hwnd == 0 || DwmUseDarkMode == _menuDarkApplied) return;
            if (UxThemeWindow.ApplyMenuDarkMode(_hwnd, DwmUseDarkMode))
                _menuDarkApplied = DwmUseDarkMode;
        }

        private static void OnDwmAppearanceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var w = (WindowBase)d;
            if (w._hwnd != 0)
                w.ApplyDwmAppearance();
        }
    }
}
