using System.Runtime.InteropServices;
using System.Windows;
using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    // 标题栏三键显隐：ShowMinimizeButton/ShowMaximizeButton/ShowCloseButton
    //（默认 true）。与 ResizeMode 正交——ResizeMode 裁剪能力（NoResize 去
    // min/max、CanMinimize 去最大化），本组属性在保留 resize 能力的前提下
    // 逐键裁剪。原生侧落样式位/系统菜单，灰显与隐藏随系统渲染（min/max
    // 两位全无→按钮组只剩关闭；缺一位→缺的灰显；关闭灰显不消失）；
    // ChromeWindow 模板直接隐藏对应按钮，不复刻灰显
    public abstract partial class WindowBase
    {
        /// <summary>
        /// 标题栏是否显示最小化按钮，默认 true。与 ResizeMode 正交：
        /// false 清 WS_MINIMIZEBOX 能力位（不推翻 ResizeMode 的裁剪）。
        /// </summary>
        public bool ShowMinimizeButton
        {
            get => (bool)GetValue(ShowMinimizeButtonProperty);
            set => SetValue(ShowMinimizeButtonProperty, value);
        }

        public static readonly DependencyProperty ShowMinimizeButtonProperty =
            DependencyProperty.Register(nameof(ShowMinimizeButton), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(true, OnCaptionButtonChanged));

        /// <summary>
        /// 标题栏是否显示最大化按钮，默认 true。false 清 WS_MAXIMIZEBOX
        /// 能力位（保留 WS_THICKFRAME——窗口大小调节能力不受影响）。
        /// </summary>
        public bool ShowMaximizeButton
        {
            get => (bool)GetValue(ShowMaximizeButtonProperty);
            set => SetValue(ShowMaximizeButtonProperty, value);
        }

        public static readonly DependencyProperty ShowMaximizeButtonProperty =
            DependencyProperty.Register(nameof(ShowMaximizeButton), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(true, OnCaptionButtonChanged));

        /// <summary>
        /// 标题栏是否显示关闭按钮，默认 true。关闭按钮无样式位：false 使
        /// 系统菜单 SC_CLOSE 灰显（灰显随系统绘制，按钮不消失）。
        /// </summary>
        public bool ShowCloseButton
        {
            get => (bool)GetValue(ShowCloseButtonProperty);
            set => SetValue(ShowCloseButtonProperty, value);
        }

        public static readonly DependencyProperty ShowCloseButtonProperty =
            DependencyProperty.Register(nameof(ShowCloseButton), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(true, OnCaptionButtonChanged));

        // 目标能力位=「WPF 按 ResizeMode 会设的位」与 ShowXxxButton 的与：
        // 属性不推翻 ResizeMode 的裁剪（NoResize 下置 true 也不出按钮）
        private bool WantMinimizeBox => ShowMinimizeButton && ResizeMode != ResizeMode.NoResize;
        private bool WantMaximizeBox => ShowMaximizeButton && IsResizable;

        // 三键施加。min/max 写样式位（WM_STYLECHANGING 统一修正，两路径
        // 同一目标计算）；关闭改系统菜单 SC_CLOSE 使能——按钮点击使能
        // 查询系统菜单 SC_* 槽位（缺槽=按钮失灵），槽位由句柄改造的
        // 按钮锚点保障（见 SystemMenu.cs）。时机：句柄就绪、属性变更
        private protected void ApplyCaptionButtons()
        {
            if (_hwnd == 0) return;

            int style = (int)NativeMethods.GetWindowLongPtr(_hwnd, GWL_STYLE);
            int target = style;
            target = WantMinimizeBox ? (target | WS_MINIMIZEBOX) : (target & ~WS_MINIMIZEBOX);
            target = WantMaximizeBox ? (target | WS_MAXIMIZEBOX) : (target & ~WS_MAXIMIZEBOX);
            if (target != style)
                NativeMethods.SetWindowLongPtr(_hwnd, GWL_STYLE, (nint)target);

            nint menu = NativeMethods.GetSystemMenu(_hwnd, false);
            if (menu != 0)
            {
                _ = NativeMethods.EnableMenuItem(menu, (uint)SC_CLOSE,
                    MF_BYCOMMAND | (ShowCloseButton ? MF_ENABLED : MF_GRAYED));
            }
        }

        /// <summary>
        /// 样式写入修正（WM_STYLECHANGING 官方语义：可检查并修改提议值）：
        /// WPF 的 ResizeMode 变更会重算窗口样式位，先设按钮属性后改
        /// ResizeMode 会被冲掉——任何来源的样式写入都在此按属性覆写
        /// min/max 能力位。不吞消息，系统按修正后的样式继续。
        /// </summary>
        private void EnforceCaptionButtonStyles(nint lParam)
        {
            var ss = (STYLESTRUCT)Marshal.PtrToStructure(lParam, typeof(STYLESTRUCT));
            int style = ss.styleNew;
            style = WantMinimizeBox ? (style | WS_MINIMIZEBOX) : (style & ~WS_MINIMIZEBOX);
            style = WantMaximizeBox ? (style | WS_MAXIMIZEBOX) : (style & ~WS_MAXIMIZEBOX);
            ss.styleNew = style;
            Marshal.StructureToPtr(ss, lParam, false);
        }

        private static void OnCaptionButtonChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((WindowBase)d).ApplyCaptionButtons();
        }

        // 三键命令能力闸（WM_SYSCOMMAND 管线）：返回 true=吞掉命令。
        // 按钮灰显/菜单灰显只拦点击，Alt+F4（SC_CLOSE）、任务栏右键
        //（SC_MINIMIZE/SC_MAXIMIZE）与直发同走命令管线，闸在此统一拦住。
        // SC_RESTORE 分态：最小化态恒放行（恢复路径——任务栏点击/双击
        // 还原已最小化窗口，拦了窗口卡死）；最大化态且无最大化按钮
        //（WantMaximizeBox 与样式位同判）=锁住——程序化最大化的态不被
        // 交互掉出（双击/菜单/直发），进出只走 WindowState 赋值。
        // 程序化途径（WindowState 赋值/Close()/WM_CLOSE 系统关窗协议）
        // 不经命令管线，不受属性约束
        private bool HandleSysCommandCaptionButtonGate(nint wParam)
        {
            switch ((long)wParam & SC_MASK)
            {
                case SC_MINIMIZE:
                    return !ShowMinimizeButton;
                case SC_MAXIMIZE:
                    return !ShowMaximizeButton;
                case SC_RESTORE:
                    return IsZoomed && !WantMaximizeBox;
                case SC_CLOSE:
                    return !ShowCloseButton;
                default:
                    return false;
            }
        }
    }
}
