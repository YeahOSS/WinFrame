using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinFrame.Interop;
using WinFrame.Native;

namespace WinFrame
{
    // 图标与标题显隐域：ShowIcon/ShowTitle 显隐（窗口类型经
    // ApplyShowIcon/ApplyShowTitle 落地）+ EffectiveIcon 生效图标
    //（Icon 优先，空则按 WM_GETICON/类图标链解析原生图标）
    public abstract partial class WindowBase
    {
        static WindowBase()
        {
            // 挂 Icon 变更回调刷新生效图标（metadata 回调与 Window 自带的
            // 合并，CoerceValueCallback 继承——新 metadata 不带即沿用基类）
            IconProperty.OverrideMetadata(typeof(WindowBase),
                new FrameworkPropertyMetadata(null, OnIconChanged));
        }

        /// <summary>
        /// 标题栏是否显示图标，默认 true。SystemWindow 经 Win32 绘制抑制
        /// （WTNCA NODRAWICON+NOSYSMENU 同设同清），ChromeWindow 经自绘
        /// 标题栏的图标元素显隐——同一属性两种落地，观感一致。
        /// </summary>
        public bool ShowIcon
        {
            get => (bool)GetValue(ShowIconProperty);
            set => SetValue(ShowIconProperty, value);
        }

        public static readonly DependencyProperty ShowIconProperty =
            DependencyProperty.Register(nameof(ShowIcon), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(true, OnShowIconChanged));

        // 句柄就绪后由基座调用一次，属性变更回调同路径；窗口类型各自落地
        private protected virtual void ApplyShowIcon()
        {
        }

        private static void OnShowIconChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var w = (WindowBase)d;
            if (w._hwnd != 0)
                w.ApplyShowIcon();
        }

        /// <summary>
        /// 标题栏是否显示标题文本，默认 true。SystemWindow 经 Win32 绘制
        /// 抑制（WTNCA NODRAWCAPTION 单独一位），ChromeWindow 经自绘标题栏
        /// 的中区内容槽显隐——同一属性两种落地，观感一致。
        /// </summary>
        public bool ShowTitle
        {
            get => (bool)GetValue(ShowTitleProperty);
            set => SetValue(ShowTitleProperty, value);
        }

        public static readonly DependencyProperty ShowTitleProperty =
            DependencyProperty.Register(nameof(ShowTitle), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(true, OnShowTitleChanged));

        private protected virtual void ApplyShowTitle()
        {
        }

        private static void OnShowTitleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var w = (WindowBase)d;
            if (w._hwnd != 0)
                w.ApplyShowTitle();
        }

        private static readonly DependencyPropertyKey EffectiveIconPropertyKey =
            DependencyProperty.RegisterReadOnly(nameof(EffectiveIcon), typeof(ImageSource), typeof(WindowBase),
                new PropertyMetadata(null));

        public static readonly DependencyProperty EffectiveIconProperty = EffectiveIconPropertyKey.DependencyProperty;

        /// <summary>
        /// 生效图标：Icon 非空即 Icon；空则解析原生图标（WM_GETICON 的
        /// ICON_SMALL2 查询带 DPI lParam → 类图标 GCLP_HICONSM/GCLP_HICON
        /// → 系统默认应用图标兜底）。自绘标题栏的图标显示源。
        /// </summary>
        public ImageSource EffectiveIcon => (ImageSource)GetValue(EffectiveIconProperty);

        private static void OnIconChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((WindowBase)d).UpdateEffectiveIcon();
        }

        // 刷新生效图标。时机：句柄就绪、Icon 变更、WM_DPICHANGED（按新 DPI
        // 重解析）。解析产物冻结（跨线程/性能），链上句柄均为共享句柄不销毁
        private protected void UpdateEffectiveIcon()
        {
            if (Icon != null)
            {
                SetValue(EffectiveIconPropertyKey, Icon);
                return;
            }
            if (_hwnd == 0)
            {
                SetValue(EffectiveIconPropertyKey, null);
                return;
            }

            nint hicon = WindowIcon.GetIconHandle(_hwnd, NativeMethods.GetDpiForWindow(_hwnd));
            if (hicon == 0)
                hicon = WindowIcon.GetDefaultAppIcon();
            if (hicon == 0)
            {
                SetValue(EffectiveIconPropertyKey, null);
                return;
            }

            BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(
                hicon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            if (source.CanFreeze) source.Freeze();
            SetValue(EffectiveIconPropertyKey, source);
        }
    }
}
