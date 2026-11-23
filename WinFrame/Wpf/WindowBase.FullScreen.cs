using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using WinFrame.Interop;
using WinFrame.Native;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    // 全屏（IsFullScreen）：窗口覆盖所在显示器全矩形（含任务栏），chrome
    // 收起、不可调整大小；退出恢复进入前的位置、尺寸与 WindowState。
    // 配方 Chromium FullscreenHandler 同款（时序经实测校准）：保存还原态
    // → 剥 frame 样式 → placement 直达显示器矩形 → Shell 登记。两型差异
    // 与踩雷时序见 Docs/full-screen.md。
    public abstract partial class WindowBase
    {
        // ── IsFullScreen ──

        public static readonly DependencyProperty IsFullScreenProperty =
            DependencyProperty.Register(
                nameof(IsFullScreen), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(false, OnIsFullScreenChanged));

        /// <summary>
        /// 全屏开关：窗口覆盖整个显示器（含任务栏），chrome 收起、不可
        /// 调整大小；退出时恢复进入前的位置、尺寸与 WindowState。XAML
        /// 预设 true 由句柄就绪补偿应用。
        /// </summary>
        public bool IsFullScreen
        {
            get => (bool)GetValue(IsFullScreenProperty);
            set => SetValue(IsFullScreenProperty, value);
        }

        // 全屏前的窗口几何、样式与 WindowState，供退出恢复（Chromium 同款保存）
        private RECT _fullScreenRestoreBounds;
        private WindowState _fullScreenRestoreState;
        private int _fullScreenRestoreStyle;
        private int _fullScreenRestoreExStyle;
        private bool _isFullScreenApplied;
        // 材质路径退出的几何收缩推迟一帧：挂起期间 EnterFullScreen 不得
        // 重存还原矩形（hwnd 仍在全屏几何，重存即污染）；版本号作废旧
        // 定时器，防快速连切时多个定时器互相清挂起标志
        private bool _restorePending;
        private int _restoreVersion;

        private static void OnIsFullScreenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var w = (WindowBase)d;
            // ExitFullScreenCommand.CanExecute 随 IsFullScreen 变，刷新命令
            // 状态让绑 Esc 的手势立即开/关（否则靠下次输入事件自动 requery）
            CommandManager.InvalidateRequerySuggested();

            // HWND 未就绪时由 OnSourceInitialized 补偿应用
            if (w._hwnd == 0) return;

            if ((bool)e.NewValue) w.EnterFullScreen();
            else w.ExitFullScreen();
        }

        // ── 进出转换 ──

        private void EnterFullScreen()
        {
            // rcNormalPosition 的单位随工具窗位而变（普通窗=工作区坐标、
            // 工具窗=屏幕坐标），与其余几何 API 的屏幕坐标换算；偏移按
            // 窗口所在显示器取（任务栏在左/顶时 = 任务栏厚度，右/底为 0）
            var monitor = NativeMethods.MonitorFromWindow(_hwnd, MONITOR_DEFAULTTONEAREST);
            var mi = new MONITORINFO();
            mi.cbSize = (uint)Marshal.SizeOf(typeof(MONITORINFO));
            if (monitor == 0 || !NativeMethods.GetMonitorInfo(monitor, ref mi))
                return;

            bool toolWindow = WindowPlacementCoordinates.IsToolWindow(_hwnd);
            int workDx = mi.rcWork.left - mi.rcMonitor.left;
            int workDy = mi.rcWork.top - mi.rcMonitor.top;

            if (!_isFullScreenApplied)
            {
                _fullScreenRestoreState = WindowState;

                // 样式在 zoomed 状态下保存会带 WS_MAXIMIZE 瞬态位——由
                // SetFullScreenStyle 还原分支的掩码剥除，这里不动
                _fullScreenRestoreStyle =
                    (int)NativeMethods.GetWindowLongPtr(_hwnd, GWL_STYLE);
                _fullScreenRestoreExStyle =
                    (int)NativeMethods.GetWindowLongPtr(_hwnd, GWL_EXSTYLE);

                // 还原矩形经 GetWindowPlacement 直接取 rcNormalPosition——
                // 最大化窗口无需先归位 normal（归位会把窗口落到普通矩形，
                // 闪出背后窗口）。普通窗读回的是工作区坐标，统一归一化为
                // 屏幕坐标（SetWindowPos 消费）；工具窗本就是屏幕坐标
                if (!_restorePending)
                {
                    var current = new WINDOWPLACEMENT();
                    current.length = (uint)Marshal.SizeOf(typeof(WINDOWPLACEMENT));
                    if (NativeMethods.GetWindowPlacement(_hwnd, ref current))
                        _fullScreenRestoreBounds = WindowPlacementCoordinates.WorkspaceToScreen(
                            current.rcNormalPosition, toolWindow, workDx, workDy);
                    else
                        NativeMethods.GetWindowRect(_hwnd, out _fullScreenRestoreBounds);
                }
                // else：上次材质路径退出的几何收缩还没执行（延迟一帧），
                // hwnd 仍停在全屏几何、rcNormalPosition 是全屏矩形——此刻
                // 重存会污染还原目标（退出后窗口变"准最大化"），沿用旧值
            }

            _isFullScreenApplied = true;
            // 必须先剥样式、再 placement 直达——两个替代顺序都已实测踩雷：
            // ① 勿加"最大化中转"（先 WindowState=Maximized）：触发全屏禁
            //    最大化守卫（IsFullScreen 此时已为 true），普通态进入退化成
            //    最大化→立即还原往返，uxtheme 框架绘制被打回经典模式，
            //    退出后底边常驻经典蓝带
            // ② 勿带框架样式先做全屏几何变更（placement/SetWindowPos 同样
            //    中招）：uxtheme 同样经典化，退出后底边常驻蓝带
            // 代价：材质路径首次进全屏可能闪一帧经典蓝框（DWM 帧状态冷
            // 初始化窗口期，后续切换不闪）——可接受，不修
            SetFullScreenStyle(enable: false);
            // 禁 DWM 过渡动画再落位：从最大化进全屏时 restore 过渡动画的
            // 中间帧会把全屏内容呈现到最大化外悬矩形（越过屏幕边缘一圈
            // 边框厚度）——快速连切时退出打断播放中的动画，最后一帧中间帧
            // 在相邻显示器留一条全高内容带。禁动画直接落位则不存在中间帧；
            // 属性在过渡发起时读取，落位后立即恢复
            DwmWindow.SetTransitionsDisabled(_hwnd, true);
            // placement 直达全屏矩形（SW_SHOWNORMAL 还原单步到位），全程
            // 盖屏不经普通矩形。rcNormalPosition=全屏矩形仅供本次 restore，
            // 按 placement 的单位写（普通窗=工作区坐标、工具窗=屏幕坐标）；
            // 真正的还原矩形已在上面归一化为屏幕坐标，退出时写回
            var placement = new WINDOWPLACEMENT();
            placement.length = (uint)Marshal.SizeOf(typeof(WINDOWPLACEMENT));
            placement.showCmd = SW_SHOWNORMAL;
            placement.ptMinPosition = new POINT { X = -1, Y = -1 };
            placement.ptMaxPosition = new POINT { X = -1, Y = -1 };
            placement.rcNormalPosition = WindowPlacementCoordinates.ScreenToWorkspace(
                mi.rcMonitor, toolWindow, workDx, workDy);
            NativeMethods.SetWindowPlacement(_hwnd, ref placement);
            DwmWindow.SetTransitionsDisabled(_hwnd, false);
            // 显式向 Shell 登记全屏（Chromium 同款：样式启发式探测不可靠）
            TaskbarList.MarkFullscreenWindow(_hwnd, true);
        }

        private void ExitFullScreen()
        {
            if (!_isFullScreenApplied) return;
            _isFullScreenApplied = false;

            if (_fullScreenRestoreState == WindowState.Maximized)
            {
                // 拨正 WPF 状态（通常 no-op；边角：任务栏自动隐藏时全屏
                // 矩形=最大化矩形，进入的 placement 还原无尺寸变化、WPF
                // 收不到 WM_SIZE 仍以为最大化——这里归位拨回，SW_RESTORE
                // 目标=全屏矩形，零距离无视觉变化）
                WindowState = WindowState.Normal;
                SetFullScreenStyle(enable: true);
                // 禁 DWM 过渡动画再最大化（与 EnterFullScreen 同款）：
                // 最大化矩形外悬出屏幕一圈边框厚度，收缩过渡动画的中间帧
                // 在相邻显示器闪出全高内容带
                DwmWindow.SetTransitionsDisabled(_hwnd, true);
                // 直接从全屏几何最大化：SW_MAXIMIZE 自全屏收缩到工作区
                //（同原点只差任务栏条），全程盖屏。勿用 placement 一步
                // 到位——其内部 = 同步 restore→maximize 两步，普通矩形会
                // 闪帧露出背后窗口
                WindowState = WindowState.Maximized;
                DwmWindow.SetTransitionsDisabled(_hwnd, false);
                // WPF 最大化把 rcNormalPosition 写成了全屏矩形——已最大化
                // 窗口上 SetWindowPlacement 只更新存储的还原矩形、窗口
                // 纹丝不动，借此静默改回进入全屏前保存的还原矩形，保证
                // 之后从最大化还原时回到原大小。写回值按 placement 单位
                // （屏幕坐标的还原矩形转回工作区坐标；工具窗原样）
                int workDx = 0, workDy = 0;
                var monitor = NativeMethods.MonitorFromWindow(_hwnd, MONITOR_DEFAULTTONEAREST);
                var mi = new MONITORINFO();
                mi.cbSize = (uint)Marshal.SizeOf(typeof(MONITORINFO));
                if (monitor != 0 && NativeMethods.GetMonitorInfo(monitor, ref mi))
                {
                    workDx = mi.rcWork.left - mi.rcMonitor.left;
                    workDy = mi.rcWork.top - mi.rcMonitor.top;
                }
                var placement = new WINDOWPLACEMENT();
                placement.length = (uint)Marshal.SizeOf(typeof(WINDOWPLACEMENT));
                placement.showCmd = SW_SHOWMAXIMIZED;
                placement.ptMinPosition = new POINT { X = -1, Y = -1 };
                placement.ptMaxPosition = new POINT { X = -1, Y = -1 };
                placement.rcNormalPosition = WindowPlacementCoordinates.ScreenToWorkspace(
                    _fullScreenRestoreBounds, WindowPlacementCoordinates.IsToolWindow(_hwnd),
                    workDx, workDy);
                NativeMethods.SetWindowPlacement(_hwnd, ref placement);
            }
            else
            {
                // 拨正 WPF 状态（边角同最大化分支：任务栏自动隐藏时全屏
                // 矩形=最大化矩形，进入的 placement 还原无尺寸变化、WPF
                // 收不到 WM_SIZE 仍以为最大化——归位拨回，SW_RESTORE
                // 目标=全屏矩形，零距离无视觉变化）
                WindowState = WindowState.Normal;
                // 样式在全屏几何下还原：蓝框是 DWM 在样式变更后的下一次
                // 合成时画在窗口当前边缘的产物——此刻窗口满屏，框架贴
                // 屏幕边缘不可见。若同步收缩，合成时窗口已在屏幕中央、
                // 蓝框可见，故材质路径把收缩推迟一帧（纯几何变化不触发
                // 框架重画）；无材质无蓝框问题，直接收缩
                SetFullScreenStyle(enable: true);
                if (IsBackdropActive)
                {
                    _restorePending = true;
                    int version = ++_restoreVersion;
                    var timer = new DispatcherTimer(DispatcherPriority.Background);
                    timer.Interval = TimeSpan.FromMilliseconds(50);
                    timer.Tick += (s, e) =>
                    {
                        timer.Stop();
                        // 有更新的退出接管（版本失效），原子的收缩由它负责
                        if (version != _restoreVersion) return;
                        _restorePending = false;
                        // 延迟期间可能已重新进入全屏或窗口已关闭
                        if (_hwnd == 0 || _isFullScreenApplied) return;
                        RestoreFullScreenBounds();
                    };
                    timer.Start();
                }
                else
                {
                    // 同步收缩并作废可能存留的旧定时器（版本号+挂起标志）
                    _restorePending = false;
                    _restoreVersion++;
                    RestoreFullScreenBounds();
                }
            }

            TaskbarList.MarkFullscreenWindow(_hwnd, false);

            // 样式+几何还原后重申 DWM 框架：退到 Normal 时没有状态变化事件，
            // 翻转不重做则阴影丢失（Win10）；材质路径此刻窗口仍在全屏几何
            //（收缩被推迟），重申产生的框架绘制同样在屏幕边缘不可见
            ApplyDwmAppearance();
            RefreshNonClientFrame();
        }

        // 把窗口从全屏矩形拉回进入前保存的普通矩形（纯几何变化，不带
        // FRAMECHANGED——样式已在 ExitFullScreen 里还原并重申过框架）
        private void RestoreFullScreenBounds()
        {
            NativeMethods.SetWindowPos(
                _hwnd, 0,
                _fullScreenRestoreBounds.left, _fullScreenRestoreBounds.top,
                _fullScreenRestoreBounds.right - _fullScreenRestoreBounds.left,
                _fullScreenRestoreBounds.bottom - _fullScreenRestoreBounds.top,
                SWP_NOZORDER | SWP_NOACTIVATE);
        }

        /// <summary>
        /// 全屏样式切换（Chromium FullscreenHandler 同款配方）：剥离 frame
        /// 样式 WS_CAPTION|WS_THICKFRAME 与边缘扩展样式（WS_EX_WINDOWEDGE
        /// 等），退出时还原进入前保存的值。
        /// </summary>
        private void SetFullScreenStyle(bool enable)
        {
            int style = (int)NativeMethods.GetWindowLongPtr(_hwnd, GWL_STYLE);
            int exStyle = (int)NativeMethods.GetWindowLongPtr(_hwnd, GWL_EXSTYLE);

            int newStyle, newExStyle;
            if (enable)
            {
                // 还原时保 WS_VISIBLE（Chromium 同款，crbug.com/1062251）；
                // 剥 WS_MAXIMIZE/WS_MINIMIZE 瞬态位——最大化进入时样式在
                // zoomed 状态下保存、自带该位，不剥则 hwnd 自称最大化与
                // WPF 状态错位（窗口状态只由 WPF WindowState 恢复）
                newStyle = (_fullScreenRestoreStyle & ~(WS_MAXIMIZE | WS_MINIMIZE)) | WS_VISIBLE;
                newExStyle = _fullScreenRestoreExStyle;
            }
            else
            {
                newStyle = style & ~(WS_CAPTION | WS_THICKFRAME);
                newExStyle = exStyle & ~(WS_EX_DLGMODALFRAME | WS_EX_WINDOWEDGE
                    | WS_EX_CLIENTEDGE | WS_EX_STATICEDGE);
            }

            if (newStyle != style)
                NativeMethods.SetWindowLongPtr(_hwnd, GWL_STYLE, (nint)newStyle);
            if (newExStyle != exStyle)
                NativeMethods.SetWindowLongPtr(_hwnd, GWL_EXSTYLE, (nint)newExStyle);
        }

        // 样式变更后 NC 重算/框架重申（SWP_FRAMECHANGED，零几何变化）
        private void RefreshNonClientFrame()
        {
            NativeMethods.SetWindowPos(_hwnd, 0, 0, 0, 0, 0,
                SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        }

        // ── 命令（手势外置）──

        /// <summary>
        /// 全屏切换命令（toggle）。不带默认手势——与帮助管线同哲学：
        /// 库给能力与路由，手势归属消费者（kiosk/调试器等 F11 另有用途的
        /// 场景不挂 InputBinding 即可）。推荐挂 F11：
        /// <c>window.InputBindings.Add(new KeyBinding(WindowBase.ToggleFullScreenCommand, new KeyGesture(Key.F11)))</c>。
        /// </summary>
        public static readonly RoutedUICommand ToggleFullScreenCommand =
            new RoutedUICommand("Toggle Full Screen", "ToggleFullScreen", typeof(WindowBase));

        /// <summary>
        /// 退出全屏命令（只出不进）。CanExecute = <see cref="IsFullScreen"/>：
        /// 无事可退时命令不可执行、手势不被吞（Esc 照常走取消语义）。逃生
        /// 门绑本命令不绑 Toggle——幂等安全，误按不会反向进入全屏。推荐挂 Esc。
        /// </summary>
        public static readonly RoutedUICommand ExitFullScreenCommand =
            new RoutedUICommand("Exit Full Screen", "ExitFullScreen", typeof(WindowBase));

        private void OnToggleFullScreenExecuted(object sender, ExecutedRoutedEventArgs e)
        {
            IsFullScreen = !IsFullScreen;
        }

        private void OnExitFullScreenExecuted(object sender, ExecutedRoutedEventArgs e)
        {
            IsFullScreen = false;
        }

        private void OnExitFullScreenCanExecute(object sender, CanExecuteRoutedEventArgs e)
        {
            e.CanExecute = IsFullScreen;
            e.Handled = true;
        }

        // ── 状态交互 ──

        // 全屏语义闸（WM_SYSCOMMAND 管线，先于 StateChanging）：全屏锁几何——
        // 最大化（Win+Up / 任务栏菜单 / 直发）、移动（任务栏拖动）、大小
        // 全部吞掉不惊动消费者（菜单灰显同款集合，见 IsDefaultCommandEnabled；
        // SC_RESTORE 放行=最小化恢复路径）。返回 true = 吞掉命令
        private bool HandleSysCommandFullScreenGate(nint wParam)
        {
            if (!IsFullScreen)
                return false;
            long command = (long)wParam & SC_MASK;
            return command == SC_MAXIMIZE || command == SC_MOVE || command == SC_SIZE;
        }

        /// <inheritdoc />
        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            // 全屏语义下不接受最大化（守卫兜命令闸外的路径：Snap 布局 /
            // 程序化赋值），避免几何错乱
            if (IsFullScreen && WindowState == WindowState.Maximized)
                WindowState = WindowState.Normal;
        }
    }
}
