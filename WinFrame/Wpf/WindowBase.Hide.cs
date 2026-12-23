using System.Windows;
using WinFrame.Interop;
using WinFrame.Native;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    // 隐藏与捕获保护：两个正交维度，均在 HWND 层由 DWM/捕获管线生效，
    // 不改窗口样式位，因此与 ShowInAltTab/ShowInTaskbar 互不代劳：
    //   IsDwmCloaked      → DWM 不把窗口合成到桌面（屏幕不可见）；
    //   CaptureProtection → 屏幕捕获与窗口表面抓取（WDA）。
    // 句柄就绪前只记账，OnSourceInitialized 统一补应用（XAML 预设同路）。
    public abstract partial class WindowBase
    {
        public static readonly DependencyProperty IsDwmCloakedProperty =
            DependencyProperty.Register(nameof(IsDwmCloaked), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(false, OnIsDwmCloakedChanged));

        /// <summary>
        /// DWM 桌面合成隐藏（DWMWA_CLOAK），默认 false。true 时 DWM 不把
        /// 窗口合成到桌面：屏幕上不可见，但窗口仍存在——可见位、焦点、
        /// Z 序、任务栏按钮与 Alt+Tab 条目都不变；DWM 仍保留其合成内容
        /// （官方语义 still composed by DWM），任务栏缩略图/Alt+Tab 预览
        /// 照常显示实时内容，PrintWindow 也能抓到实时内容。Win8+ 有效，
        /// 更早系统静默无效。Shell 列表的显隐归 ShowInAltTab，彻底隐身
        /// 需两者叠加。本属性是请求态；系统/Shell 也会自行 cloak 窗口，
        /// 实际状态以 DWMWA_CLOAKED 为准。
        /// </summary>
        public bool IsDwmCloaked
        {
            get => (bool)GetValue(IsDwmCloakedProperty);
            set => SetValue(IsDwmCloakedProperty, value);
        }

        public static readonly DependencyProperty CaptureProtectionProperty =
            DependencyProperty.Register(nameof(CaptureProtection), typeof(CaptureProtectionMode), typeof(WindowBase),
                new PropertyMetadata(CaptureProtectionMode.None, OnCaptureProtectionChanged));

        /// <summary>
        /// 捕获保护（SetWindowDisplayAffinity），默认 None。Monitor 让捕获
        /// 中的窗口本体变黑块（外侧透明边框仍露背景）；ExcludeFromCapture
        /// 让窗口从屏幕捕获中排除（透出下层内容，Win10 2004/build 19041+，
        /// 更早系统本库降级为 Monitor）；PrintWindow 对两种非 None 模式都是黑块。
        /// 实测窗口表面抓取（PrintWindow）同样被挡——覆盖面不止截屏工具。
        /// 窗口仍照常显示、可交互；Alt+Tab/任务栏不受影响。Vista+ 有效，
        /// 且要求 DWM 合成开启（Win8+ 恒开）。更早系统上，或 ExcludeFromCapture
        /// 设置被拒（如分层窗口）时，按降级后的 Monitor 生效；属性仍读请求值，
        /// 实际生效值以 GetWindowDisplayAffinity 读回为准。
        /// </summary>
        public CaptureProtectionMode CaptureProtection
        {
            get => (CaptureProtectionMode)GetValue(CaptureProtectionProperty);
            set => SetValue(CaptureProtectionProperty, value);
        }

        private static void OnIsDwmCloakedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var w = (WindowBase)d;
            if (w._hwnd != 0)
                w.ApplyDwmCloaked();
        }

        private static void OnCaptureProtectionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var w = (WindowBase)d;
            if (w._hwnd == 0) return;

            // 实测：已显示窗口在两种非 None 模式间直接切换，系统捕获器可能
            // 沿用旧模式的效果；先置 None 再应用目标值，强制捕获管线重新评估
            var oldMode = (CaptureProtectionMode)e.OldValue;
            var newMode = (CaptureProtectionMode)e.NewValue;
            if (oldMode != CaptureProtectionMode.None
                && newMode != CaptureProtectionMode.None
                && oldMode != newMode)
                DisplayAffinity.Apply(w._hwnd, (uint)CaptureProtectionMode.None);

            w.ApplyCaptureProtection();
        }

        // 基座在句柄就绪序列里调用一次，属性变更回调同路径
        private void ApplyDwmCloaked()
        {
            DwmWindow.SetCloaked(_hwnd, IsDwmCloaked);
        }

        // 不抢激活地隐藏窗口（SWP 通道，不动 WPF 可见性状态）。noSendChanging
        // 供「隐藏→改位→显示」成对路径抑制 WM_WINDOWPOSCHANGING 通知
        //（AltTab 强制重枚举复用）
        private void HideWindowNoActivate(bool noSendChanging = false)
        {
            uint flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_HIDEWINDOW;
            if (noSendChanging) flags |= SWP_NOSENDCHANGING;
            NativeMethods.SetWindowPos(_hwnd, 0, 0, 0, 0, 0, flags);
        }

        private void ApplyCaptureProtection()
        {
            DisplayAffinity.Apply(_hwnd, (uint)CaptureProtection);
        }
    }
}
