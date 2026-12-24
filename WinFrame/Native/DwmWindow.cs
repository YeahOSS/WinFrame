using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>DWM 窗口能力封装。</summary>
    internal static class DwmWindow
    {
        /// <summary>
        /// DWM 合成是否可用。Win8+ 合成在设计上不可被应用禁用
        /// （DwmEnableComposition 被系统忽略），但 DWM 进程重启等异常
        /// 窗口期本 API 会真实翻 FALSE（实测 Win11 26100：翻 FALSE 期间
        /// DwmExtendFrameIntoClientArea 返回 0x80263001，DWM 恢复后回
        /// TRUE），故按真实状态查询——初始化恰落在窗口期的误判由
        /// WM_DWMCOMPOSITIONCHANGED 重放兜住（恢复时系统会再发该消息）。
        /// </summary>
        internal static bool IsCompositionEnabled()
        {
            return NativeMethods.DwmIsCompositionEnabled(out var enabled) >= 0 && enabled;
        }

        /// <summary>
        /// DWM 隐藏开关（attr 13）：true 时 DWM 不把窗口合成到桌面（用户
        /// 不可见），但保留其合成内容——任务栏缩略图/Alt+Tab 预览与
        /// PrintWindow 仍取实时内容。Win8+；更早系统静默跳过。
        /// </summary>
        internal static bool SetCloaked(nint hwnd, bool cloaked)
        {
            if (!OsInfo.IsWin8OrNewer) return false;
            int value = cloaked ? 1 : 0;
            return NativeMethods.DwmSetWindowAttribute(
                hwnd, NativeConstants.DWMWA_CLOAK, ref value, sizeof(int)) >= 0;
        }

        /// <summary>
        /// 读回实际 cloak 状态（attr 14，位标志 DWM_CLOAKED_*）。系统/Shell
        /// 也会自行 cloak 窗口，本值不等于 IsDwmCloaked 的请求值。
        /// </summary>
        internal static bool TryGetCloaked(nint hwnd, out int state)
        {
            state = 0;
            if (!OsInfo.IsWin8OrNewer) return false;
            return NativeMethods.DwmGetWindowAttribute(
                hwnd, NativeConstants.DWMWA_CLOAKED, ref state, sizeof(int)) >= 0;
        }

        /// <summary>
        /// 设置沉浸式深色标题栏。正式属性值 20（Win10 20H1+）；Win10 1809–1909
        /// 用旧值 19；1809 之前无此能力，直接跳过。
        /// 返回 true = 设置后需要补 NC 刷新（<see cref="RefreshNcTitleBar"/>）：
        /// Win10 全系设置后不自动重绘（21H2 实测仍如此），Win11 起才自动重绘；
        /// 确切分界未严格测定，暂按 Win11（build 22000）划线。
        /// </summary>
        internal static bool ApplyDarkMode(nint hwnd, bool useDark)
        {
            if (!OsInfo.IsWin10_1809OrNewer) return false;

            int attribute = OsInfo.IsWin10_2004OrNewer
                ? NativeConstants.DWMWA_USE_IMMERSIVE_DARK_MODE
                : NativeConstants.DWMWA_USE_IMMERSIVE_DARK_MODE_LEGACY;
            var value = useDark ? 1 : 0;
            _ = NativeMethods.DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
            return !OsInfo.IsWin11OrNewer;
        }

        /// <summary>
        /// 强制标题栏重绘：WM_NCACTIVATE 按当前激活态翻转一次。
        /// Win10 设置深色后不自动重绘，需此补偿；
        /// 比 SetWindowPos(SWP_FRAMECHANGED) 轻（不触发整个非客户区重算）。
        /// keepActive（KeepActiveVisuals）：窗口恒呈激活观感（外部失活通知
        /// 被拦），翻转序列固定 0→1 结束在激活态——若按真实激活态发 1→0，
        /// 真实失活时会把失活观感画上标题栏。调用方须让这两条消息绕过
        /// KeepActiveVisuals 拦截（wParam 被改成 1 就不翻转、不重绘）。
        /// </summary>
        internal static void RefreshNcTitleBar(nint hwnd, bool keepActive)
        {
            bool isActive = keepActive || NativeMethods.GetActiveWindow() == hwnd;
            NativeMethods.SendMessage(hwnd, NativeConstants.WM_NCACTIVATE, isActive ? 0 : 1, 0);
            NativeMethods.SendMessage(hwnd, NativeConstants.WM_NCACTIVATE, isActive ? 1 : 0, 0);
        }

        /// <summary>
        /// 设置窗口圆角偏好。Win11 起有效，Win10 上静默跳过（返回 false）。
        /// </summary>
        internal static bool ApplyCornerPreference(nint hwnd, DwmCornerPreference preference)
        {
            if (!OsInfo.IsWin11OrNewer) return false;

            int value;
            switch (preference)
            {
                case DwmCornerPreference.DoNotRound: value = NativeConstants.DWMWCP_DONOTROUND; break;
                case DwmCornerPreference.Round: value = NativeConstants.DWMWCP_ROUND; break;
                case DwmCornerPreference.RoundSmall: value = NativeConstants.DWMWCP_ROUNDSMALL; break;
                default: value = NativeConstants.DWMWCP_DEFAULT; break;
            }
            return NativeMethods.DwmSetWindowAttribute(
                hwnd, NativeConstants.DWMWA_WINDOW_CORNER_PREFERENCE, ref value, sizeof(int)) >= 0;
        }

        /// <summary>
        /// 设置 DWM 颜色属性（边框 34/标题栏 35/文字 36）。Win11 起有效，
        /// Win10 上静默跳过（返回 false）。
        /// </summary>
        internal static bool ApplyColor(nint hwnd, int attribute, DwmColor color)
        {
            if (!OsInfo.IsWin11OrNewer) return false;

            int value = color.ToRaw();
            return NativeMethods.DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int)) >= 0;
        }

        /// <summary>
        /// 设置系统背景材质。Win11 22H2（build 22621）起有效，更早静默跳过。
        /// </summary>
        internal static bool ApplyBackdrop(nint hwnd, DwmBackdrop backdrop)
        {
            if (!OsInfo.IsWin11_22H2OrNewer) return false;

            int value = (int)backdrop;
            return NativeMethods.DwmSetWindowAttribute(
                hwnd, NativeConstants.DWMWA_SYSTEMBACKDROP_TYPE, ref value, sizeof(int)) >= 0;
        }

        /// <summary>读回实际生效的背景材质值（attr 38）。</summary>
        internal static bool TryGetBackdrop(nint hwnd, out int value)
        {
            value = 0;
            if (!OsInfo.IsWin11_22H2OrNewer) return false;
            return NativeMethods.DwmGetWindowAttribute(
                hwnd, NativeConstants.DWMWA_SYSTEMBACKDROP_TYPE, ref value, sizeof(int)) >= 0;
        }

        /// <summary>
        /// 玻璃帧扩展开关：backdrop 材质只画在玻璃帧覆盖范围（默认仅原生
        /// 标题栏）背后，客户区要透出材质须把帧扩至全窗（四边距全 -1）；
        /// 还原收 0（纯色档收 0——无材质时透明像素合成出来是黑窗）。
        /// </summary>
        internal static bool ExtendFrameIntoClientArea(nint hwnd, bool toWholeWindow)
        {
            int m = toWholeWindow ? -1 : 0;
            var margins = new MARGINS { cxLeftWidth = m, cxRightWidth = m, cyTopHeight = m, cyBottomHeight = m };
            return NativeMethods.DwmExtendFrameIntoClientArea(hwnd, ref margins) >= 0;
        }

        /// <summary>
        /// 禁/解禁 DWM 窗口过渡动画（attr 3）。全屏几何落位、最大化往返期间
        /// 禁用：过渡动画的中间帧会把内容呈现到中间矩形（越过屏幕边缘一圈
        /// 边框厚度），快速连切时在相邻显示器闪内容带。属性在发起时读取、
        /// 落位后立即恢复（WindowBase.FullScreen 同款用法）。
        /// </summary>
        internal static void SetTransitionsDisabled(nint hwnd, bool disabled)
        {
            int value = disabled ? 1 : 0;
            _ = NativeMethods.DwmSetWindowAttribute(
                hwnd, NativeConstants.DWMWA_TRANSITIONS_FORCEDISABLED, ref value, sizeof(int));
        }
    }
}
