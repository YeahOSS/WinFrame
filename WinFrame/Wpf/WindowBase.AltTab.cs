using System.Runtime.InteropServices;
using System.Windows;
using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    // Alt+Tab 可见性域：ShowInAltTab（默认 true）。Shell 的任务栏按钮与
    // Alt+Tab 列表共用同一组扩展样式位——TOOLWINDOW 是排除位，APPWINDOW
    // 是强制上屏位且优先于排除位（两位同时置位时任务栏与 Alt+Tab 都
    // 显示）。所以 false 必须同时置
    // TOOLWINDOW、摘 APPWINDOW，任务栏按钮连带消失（ShowInTaskbar=true
    // 被压制）——这两位组合不出「只藏 Alt+Tab、保留任务栏」。
    // 样式位在 WM_STYLECHANGING 统一修正（任何来源的写入都按属性覆写，
    // WPF 改 WindowStyle/ShowInTaskbar 冲不掉，与三键能力位同机制）；
    // 运行中切换需隐藏/显示一次强制 Shell 重枚举（WPF ShowInTaskbar
    // 动态切换同款 workaround）。
    public abstract partial class WindowBase
    {
        /// <summary>
        /// 是否在 Alt+Tab（任务切换）列表中出现，默认 true。
        /// false 置 WS_EX_TOOLWINDOW 并摘 WS_EX_APPWINDOW。
        /// </summary>
        /// <remarks>
        /// 与 ShowInTaskbar 重叠：Shell 两份列表共用样式过滤且 APPWINDOW
        /// 优先，无法只藏 Alt+Tab 而保留任务栏按钮——false 时任务栏按钮
        /// 一并消失（ShowInTaskbar=true 被压制）。副作用：窗口呈工具窗
        /// 形态（与 WindowStyle.ToolWindow 同一位，视觉一致——SystemWindow
        /// 标题栏图标与最大/最小化按钮消失、关闭按钮变红色小方块常驻、
        /// 最大/最小化动画消失、阴影变浅变小，失活时关闭按钮红色背景
        /// 消失、阴影不变；Snap 布局与 Win+方向键不受限）；WPF 对带
        /// TOOLWINDOW 位的窗口按屏幕坐标解释 GetWindowPlacement
        /// （Top/Left/RestoreBounds 换算分支不同）；依赖任务栏按钮的
        /// 能力（进度、跳转列表、缩略图）随之不可用。
        /// </remarks>
        public bool ShowInAltTab
        {
            get => (bool)GetValue(ShowInAltTabProperty);
            set => SetValue(ShowInAltTabProperty, value);
        }

        public static readonly DependencyProperty ShowInAltTabProperty =
            DependencyProperty.Register(nameof(ShowInAltTab), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(true, OnShowInAltTabChanged));

        // 句柄就绪：窗口尚未显示，Shell 首次枚举即新状态，只写位不刷新
        private void ApplyShowInAltTab()
        {
            if (_hwnd == 0) return;
            ChangeAltTabStyle(refreshShell: false);
        }

        private static void OnShowInAltTabChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var w = (WindowBase)d;
            if (w._hwnd == 0) return;
            // 隐藏态不刷新（SWP_SHOWWINDOW 会绕过 WPF 直接把窗口显示出来）；
            // 之后首次显示时 Shell 自然按新样式枚举
            w.ChangeAltTabStyle(refreshShell: w.IsVisible);
        }

        // 目标扩展样式：TOOLWINDOW = 属性关闭 || WPF 工具窗样式（该位归
        // WindowStyle.ToolWindow 与本人共用）；APPWINDOW 归 ShowInTaskbar，
        // 但 ShowInAltTab=false 时强制摘除（APPWINDOW 优先，留着就藏不住）
        private int ComputeAltTabExStyle(int exStyle)
        {
            bool toolWindow = !ShowInAltTab || WindowStyle == WindowStyle.ToolWindow;
            exStyle = toolWindow ? (exStyle | WS_EX_TOOLWINDOW) : (exStyle & ~WS_EX_TOOLWINDOW);
            exStyle = ShowInAltTab && ShowInTaskbar
                ? (exStyle | WS_EX_APPWINDOW)
                : (exStyle & ~WS_EX_APPWINDOW);
            return exStyle;
        }

        private void ChangeAltTabStyle(bool refreshShell)
        {
            int exStyle = (int)NativeMethods.GetWindowLongPtr(_hwnd, GWL_EXSTYLE);
            int target = ComputeAltTabExStyle(exStyle);
            if (target == exStyle) return;

            // Shell 不监听样式位变更：隐藏→改位→显示 强制重枚举
            if (refreshShell)
            {
                NativeMethods.SetWindowPos(_hwnd, 0, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE |
                    SWP_NOSENDCHANGING | SWP_HIDEWINDOW);
            }

            NativeMethods.SetWindowLongPtr(_hwnd, GWL_EXSTYLE, (nint)target);

            // 工具窗样式改变非客户区（标题栏图标/三键）：强制重算；刷新路径顺带
            // 重新显示（SWP_NOACTIVATE 不抢焦点）
            uint flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE |
                         SWP_NOSENDCHANGING | SWP_FRAMECHANGED;
            if (refreshShell) flags |= SWP_SHOWWINDOW;
            NativeMethods.SetWindowPos(_hwnd, 0, 0, 0, 0, 0, flags);
        }

        /// <summary>
        /// 扩展样式写入修正（WM_STYLECHANGING 官方语义：可检查并修改提议
        /// 值）：WPF 改 WindowStyle/ShowInTaskbar 会重算扩展样式位，先设
        /// 属性后改样式会被冲掉——任何来源的写入都在此按属性覆写
        /// TOOLWINDOW/APPWINDOW。不吞消息，系统按修正后的样式继续。
        /// </summary>
        private void EnforceAltTabStyles(nint lParam)
        {
            var ss = (STYLESTRUCT)Marshal.PtrToStructure(lParam, typeof(STYLESTRUCT));
            int target = ComputeAltTabExStyle(ss.styleNew);
            if (target == ss.styleNew) return;
            ss.styleNew = target;
            Marshal.StructureToPtr(ss, lParam, false);
        }
    }
}
