using System.Windows;
using WinFrame.Native;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    // DWM 外观：深色标题栏。后续材质能力沿用同一应用入口——深色必须先于
    // 材质设置，首帧合成即按目标色彩模式渲染，避免亮→暗跳变。
    public abstract partial class WindowBase
    {
        public static readonly DependencyProperty DwmUseDarkModeProperty =
            DependencyProperty.Register(nameof(DwmUseDarkMode), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(false, OnDwmAppearanceChanged));

        /// <summary>
        /// DWM 非客户区（标题栏/边框）是否按沉浸式深色渲染。
        /// Win10 1809+ 支持（1809–1909 走旧属性值 19）；更早系统静默无效。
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
        /// DWM 标题栏背景颜色。Win11+ 有效，Win10 上静默无效；
        /// None = 透明标题栏。自定义色会覆盖深色模式的标题栏观感。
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
        /// DWM 标题文字颜色。Win11+ 有效，Win10 上静默无效。
        /// 官方未定义 None 态（按 Default 处理）。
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
        /// 窗口类型是否带原生标题栏。无原生 chrome 的类型（如自定义标题栏窗口）
        /// 覆写为 false：Win10 路径的标题栏刷新补偿对它无意义。
        /// </summary>
        private protected virtual bool HasNativeTitleBar => true;

        // 句柄就绪后由基座调用一次，属性变更回调同路径
        private protected void ApplyDwmAppearance()
        {
            if (!_isDwmEnabled) return;
            bool needsRefresh = DwmWindow.ApplyDarkMode(_hwnd, DwmUseDarkMode);
            if (needsRefresh && HasNativeTitleBar)
                DwmWindow.RefreshNcTitleBar(_hwnd);
            _ = DwmWindow.ApplyCornerPreference(_hwnd, DwmCorner);
            _ = DwmWindow.ApplyColor(_hwnd, DWMWA_BORDER_COLOR, DwmBorderColor);
            _ = DwmWindow.ApplyColor(_hwnd, DWMWA_CAPTION_COLOR, DwmCaptionColor);
            _ = DwmWindow.ApplyColor(_hwnd, DWMWA_TEXT_COLOR, DwmTextColor);
        }

        private static void OnDwmAppearanceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var w = (WindowBase)d;
            if (w._hwnd != 0)
                w.ApplyDwmAppearance();
        }
    }
}
