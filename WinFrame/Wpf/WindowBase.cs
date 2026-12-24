using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    /// <summary>
    /// 全部窗口类型的基座：统一 WndProc 管线与初始化时序契约。
    /// </summary>
    public abstract partial class WindowBase : Window
    {
        // 关闭外部继承：基座只由库内窗口类型扩展；消费者选 SystemWindow/ChromeWindow
        private protected WindowBase()
        {
            // 三键命令按 ShowXxxButton 能力闸：按钮移除（原生灰显/自绘隐藏）
            // 后命令不动作，与按钮语义一致（程序化途径 WindowState 赋值/Close()
            // 不受属性约束）
            MinimizeCommand = new RelayCommand(() =>
            {
                if (!ShowMinimizeButton) return;
                ExecuteSystemCommand(SC_MINIMIZE, WindowState.Minimized);
            });
            MaximizeRestoreCommand = new RelayCommand(() =>
            {
                if (!IsResizable || !ShowMaximizeButton) return;
                if (IsZoomed)
                    ExecuteSystemCommand(SC_RESTORE, WindowState.Normal);
                else
                    ExecuteSystemCommand(SC_MAXIMIZE, WindowState.Maximized);
            });
            CloseCommand = new RelayCommand(() =>
            {
                if (!ShowCloseButton) return;
                ExecuteSystemCommand(SC_CLOSE, WindowState.Normal);
            });
            // 帮助键命令通道：UIA Invoke 与客户区路由点击经此进入帮助模式
            //（NC 命中路径由 ChromeWindow 直接进模式，不经过本命令，不双触发）
            EnterHelpModeCommand = new RelayCommand(EnterHelpMode);

            // F1 默认帮助处理：挂在标准帮助命令上，仅帮助管线有消费者时
            // 认领（内部绑定，消费侧自建绑定经路由命令优先级让位）
            CommandBindings.Add(new CommandBinding(
                ApplicationCommands.Help, OnHelpCommandExecuted, OnHelpCommandCanExecute));

            // 全屏命令：均不带默认手势（手势归属消费者，Demo 以
            // InputBinding 挂 F11/Esc 演示标准姿势）；Exit 的
            // CanExecute=IsFullScreen，无事可退时不吃键
            CommandBindings.Add(new CommandBinding(
                ToggleFullScreenCommand, OnToggleFullScreenExecuted));
            CommandBindings.Add(new CommandBinding(
                ExitFullScreenCommand, OnExitFullScreenExecuted, OnExitFullScreenCanExecute));
        }

        /// <summary>
        /// 经系统命令路径执行（与原生标题栏按钮/系统菜单同管线：
        /// StateChanging 事前事件可取消、系统动画与守卫一致）。
        /// 句柄未就绪（窗口未显示）时回落程序化赋值。
        /// </summary>
        private void ExecuteSystemCommand(int command, WindowState fallbackState)
        {
            if (_hwnd != 0)
                NativeMethods.SendMessage(_hwnd, WM_SYSCOMMAND, (nint)command, 0);
            else if (command == SC_CLOSE)
                Close();
            else
                WindowState = fallbackState;
        }

        /// <summary>最小化命令（三键共用语义，自定义按钮可绑定；ShowMinimizeButton 移除时不动作；走系统命令管线）。</summary>
        public ICommand MinimizeCommand { get; }

        /// <summary>最大化/还原切换命令（ResizeMode 不可调或 ShowMaximizeButton 移除时不动作；走系统命令管线）。</summary>
        public ICommand MaximizeRestoreCommand { get; }

        /// <summary>关闭命令（ShowCloseButton 移除时不动作）。</summary>
        public ICommand CloseCommand { get; }

        private protected bool IsResizable => ResizeMode >= ResizeMode.CanResize;

        /// <summary>
        /// 从右到左布局（RTL）。WPF 据此给 HWND 置 WS_EX_LAYOUTRTL——客户区
        /// 坐标原点随之跑到**右上角**（ClientToScreen(0,0) 给的是右缘）：
        /// 凡直接经 ClientToScreen/GetClientRect 换算客户区几何的地方都要
        /// 按本属性分支或做两极归一（见 ChromeWindow.HitTest / SystemMenu）。
        /// </summary>
        private protected bool IsRightToLeft =>
            FlowDirection == FlowDirection.RightToLeft;

        /// <summary>原生窗口是否最大化（hwnd 就绪前按 WindowState 回落）。</summary>
        private protected bool IsZoomed =>
            _hwnd != 0 ? NativeMethods.IsZoomed(_hwnd) : WindowState == WindowState.Maximized;

        /// <summary>样式位读-改-写：removeMask 先清、addMask 后置，无变化不写。</summary>
        private protected void ModifyWindowLong(int index, long removeMask, long addMask)
        {
            long oldValue = (long)NativeMethods.GetWindowLongPtr(Handle, index);
            long newValue = (oldValue & ~removeMask) | addMask;
            if (newValue != oldValue)
                NativeMethods.SetWindowLongPtr(Handle, index, (nint)(int)newValue);
        }

        private nint _hwnd;

        /// <summary>底层窗口句柄；<see cref="OnHandleReady"/> 之前为 0。</summary>
        protected internal nint Handle => _hwnd;

        /// <summary>
        /// NC 消息的 lParam 坐标 → 屏幕物理像素（lParam 低/高字为有符号
        /// 坐标，<see cref="NativeMethods.GetXLParam"/>/<see cref="NativeMethods.GetYLParam"/>
        /// 解包后经 ClientToScreen 换成屏幕坐标）。NC 族消息的 lParam 已是
        /// 屏幕坐标，客户区捕获期消息才是客户区坐标——两处共用本辅助。
        /// </summary>
        private protected POINT ClientToScreenPoint(nint lParam)
        {
            var point = new POINT
            {
                X = NativeMethods.GetXLParam(lParam),
                Y = NativeMethods.GetYLParam(lParam),
            };
            NativeMethods.ClientToScreen(Handle, ref point);
            return point;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            _hwnd = new WindowInteropHelper(this).Handle;
            if (_hwnd == 0) return;

            // DPI 基线：WM_DPICHANGED 的 OldDpi 取此值
            _lastDpi = NativeMethods.GetDpiForWindow(_hwnd);

            HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);

            // 模态标志先于子类初始化：OnHandleReady 里可能按模态分支
            // （模态窗口的自定义外观/可关闭策略）
            UpdateIsModal();

            // 时序契约：子类初始化（OnHandleReady）完成后基座才采集 DWM 状态。
            // 窗口刚创建时 DWM 框架状态未就绪，先采集会让子类拿到半成品状态做分支
            OnHandleReady();
            // 扩展项挂载须在子类样式初始化之后（句柄改造需窗口样式就绪）；
            // ChromeWindow 恒剥 WS_SYSMENU，句柄改造对其跳过（壳层取不到
            // 菜单），弹出走自建路径
            ApplySystemMenuIfReady();
            // 合成状态采集 + DWM 外观重放（采集时点见上：须在子类初始化之后）
            UpdateDwmComposition();
            ApplyShowIcon();
            ApplyShowTitle();
            ApplyShowHelp();
            UpdateEffectiveIcon();
            ApplyCaptionButtons();
            ApplyShowInAltTab();
            // 隐藏/捕获保护独立于样式位，放在样式初始化之后即可
            ApplyDwmCloaked();
            ApplyCaptureProtection();
            // 文件拖放：提权放行 + Win32 路径接管（见 FileDrop 分片）
            ApplyFileDrop();
            // Shell 拖放图像落点：内置挂接（不动 AllowDrop，见 ShellDrop 分片）
            ApplyShellDropImage();
            // 启动定位首修（CenterScreen/CenterOwner）先于全屏应用：EnterFullScreen
            // 保存的还原矩形即修正后的居中位（见 Positioning 分片）
            BeginStartupPositionCorrection();
            // XAML 预设 IsFullScreen=true：HWND 就绪后补一次应用（属性变更
            // 回调在句柄就绪前早退）；放在样式初始化全完成之后
            if (IsFullScreen)
                EnterFullScreen();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            // HWND 复用（先 Show 后 Hide + ShowDialog）不重触发 OnSourceInitialized，
            // 激活时补刷；值未变时 WPF 不触发 DP 变更通知，绑定侧无抖动
            UpdateIsModal();
        }

        // 生命周期 override 集中主文件：擦除位图句柄随窗释放（见 EraseBackground 分片）
        protected override void OnClosed(EventArgs e)
        {
            ReleaseFileDrop();
            ReleaseShellDropImage();
            ReleaseEraseBitmap();
            UnhookSystemMenuMouse();   // 兜底摘 WH_MOUSE 钩子（见 SystemMenuWpf 分片）
            base.OnClosed(e);
        }

        /// <summary>HWND 就绪通知：子类在此做样式/DWM 初始化。</summary>
        protected virtual void OnHandleReady()
        {
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            switch ((uint)msg)
            {
                case WM_ENTERSIZEMOVE:
                    // 用户开始原生拖拽/调整即终止启动定位修正：保留拖拽矩形优先于居中
                    EndStartupPositionCorrection();
                    SetValue(SizeMoveStatePropertyKey, _pendingSizeMove);
                    break;

                case WM_EXITSIZEMOVE:
                    SetValue(SizeMoveStatePropertyKey, SizeMoveState.None);
                    break;

                case WM_ERASEBKGND:
                    return HandleEraseBkgnd(wParam, ref handled);

                case WM_DROPFILES:
                    // Win32 文件拖放：释放 HDROP 后触发 FileDrop（见 FileDrop 分片）
                    return HandleDropFiles(wParam, ref handled);

                case WM_ENABLE:
                    HandleEnable(wParam);
                    break;

                case WM_GETSYSMENU:
                    // 任务栏菜单请求（见 SystemMenu 分片）：接管态在 lParam
                    // 坐标处自弹增强菜单，总阀关吞掉，未接管透传（shell
                    // 取句柄弹原生）
                    HandleGetSysMenu(lParam, ref handled);
                    break;

                case WM_SYSCOMMAND:
                    // 扩展项命令（自动路径 DefWindowProc 原生弹出点选回传）：
                    // 分发后消费，不进默认项管线
                    if (HandleSysCommandCustomItem(wParam))
                    {
                        handled = true;
                        return IntPtr.Zero;
                    }
                    // SC_KEYMENU / SC_MOUSEMENU 弹出引擎分派（见 SystemMenu
                    // 分片）：放行=DefWindowProc 弹句柄，拦截=自建弹出
                    if (HandleSysCommandMenuPopup(wParam, lParam))
                    {
                        handled = true;
                        return IntPtr.Zero;
                    }
                    HandleSysCommandSizeMove(wParam);
                    // 原生帮助按钮（WS_EX_CONTEXTHELP）：WPF 吞掉该系统命令
                    //（进不了系统帮助循环），手搓帮助循环代替——帮助模式入口
                    if (((long)wParam & SC_MASK) == SC_CONTEXTHELP)
                    {
                        EnterHelpMode();
                        handled = true;
                        return IntPtr.Zero;
                    }
                    // 三键能力闸先于 StateChanging：被禁命令不惊动消费者
                    if (HandleSysCommandCaptionButtonGate(wParam))
                    {
                        handled = true;
                        return IntPtr.Zero;
                    }
                    // 全屏语义闸同先于 StateChanging（见 FullScreen 分片）
                    if (HandleSysCommandFullScreenGate(wParam))
                    {
                        handled = true;
                        return IntPtr.Zero;
                    }
                    if (HandleSysCommandStateChanging(wParam))
                    {
                        handled = true;   // 消费者取消：吞掉命令
                        return IntPtr.Zero;
                    }
                    break;

                case WM_HELP:
                    // F1 未处理的后置翻译/菜单帮助项：按坐标派发帮助请求
                    return HandleHelp(lParam, ref handled);

                case WM_KEYDOWN:
                    // 帮助模式 ESC=取消（非帮助模式不拦截，落到子类钩子）
                    if (_isHelpMode)
                        return HandleHelpModeKeyDown(wParam, ref handled);
                    break;

                case WM_LBUTTONDOWN:
                    // 帮助模式下客户区点击=求助点（吞掉不落到控件）
                    if (_isHelpMode)
                        return HandleHelpModeLButtonDown(lParam, ref handled);
                    break;

                case WM_NCLBUTTONDOWN:
                    // 图标（HTSYSMENU）：拦截态吞进捕获状态机（单击释放
                    // 才弹、按住可拖）；放行态双击判定（阈值内第二击=执行
                    // 默认项），单击记录后放行落 DefWindowProc 弹增强菜单
                    //（弹出定位归系统）
                    if (HandleNcLButtonDownSystemMenu(wParam, lParam))
                    {
                        handled = true;
                        return IntPtr.Zero;
                    }
                    // 最大化态锁定（无最大化按钮）：吞标题栏按下——拖动
                    // 本会 drag-to-restore（系统拖拽循环内还原+移动，不经
                    // SC_RESTORE，命令闸拦不到故在此吞消息）
                    if ((long)wParam == (int)HitTestCode.Caption && IsZoomed && !WantMaximizeBox)
                    {
                        handled = true;
                        return IntPtr.Zero;
                    }
                    HandleNcLButtonDown(wParam);
                    break;

                case WM_NCLBUTTONDBLCLK:
                    // 图标双击=执行菜单默认项（DefWindowProc 硬编码 SC_CLOSE，
                    // 「执行默认命令」语义须接管）；吞掉防默认处理重发
                    if (HandleNcLButtonDblClkSystemMenu(wParam))
                    {
                        handled = true;
                        return IntPtr.Zero;
                    }
                    break;

                case WM_NCLBUTTONUP:
                    // 自建路径图标状态机：捕获期 NC 族停发的兜底释放入口
                    //（捕获态才接管；其余照落 OnWndProc 给子类按钮状态机）
                    if (_sysMenuPressed)
                        return HandleNcLButtonUpSystemMenu(wParam, lParam, ref handled);
                    break;

                case WM_NCRBUTTONUP:
                    // 标题栏右键弹菜单：弹出引擎分派（拦截=光标处自建
                    // 弹出，放行=落 DefWindowProc 弹句柄）；未认领照落 OnWndProc
                    HandleNcRButtonUp(wParam, ref handled);
                    if (handled) return IntPtr.Zero;
                    break;

                case WM_CONTEXTMENU:
                    // 上下文菜单请求（右键 NC 后置翻译）：仅标题栏带内弹系统
                    // 菜单；键盘菜单键/客户区右键属客户区上下文菜单语义，放行
                    HandleContextMenu(lParam, ref handled);
                    if (handled) return IntPtr.Zero;
                    break;

                case WM_MOUSEMOVE:
                    // 自建路径图标拖动：超拖拽阈值转系统拖拽（移动窗口）
                    if (_sysMenuPressed)
                        return HandleSystemMenuCapturedMove(lParam);
                    break;

                case WM_LBUTTONUP:
                    // 自建路径图标捕获期释放（SetCapture 后鼠标消息走客户区族）
                    if (_sysMenuPressed)
                        return HandleSystemMenuCapturedLButtonUp(lParam, ref handled);
                    break;

                case WM_INITMENU:
                    // 系统菜单弹出前：重建刷新灰显（菜单栏激活路径；无菜单
                    // 栏窗口弹出发 WM_INITMENUPOPUP 而非本消息）
                    HandleInitMenu(wParam);
                    break;

                case WM_INITMENUPOPUP:
                    // 弹出菜单即将显示：系统菜单句柄即重建（勾选/灰显刷新；
                    // 放行 DefWindowProc 弹出的刷新实际归此）
                    HandleInitMenuPopup(wParam);
                    break;

                case WM_EXITMENULOOP:
                    // 菜单循环退出（放行弹出收起）：图标点击收起打吞击点，
                    // 双击阈值内执行默认项（自建弹出的收起侧另有归口）
                    HandleExitMenuLoop();
                    break;

                case WM_WINDOWPOSCHANGING:
                    // 先让子类改写目标矩形（最大化窗口跨屏移动时 Shell 给的
                    // 尺寸是原屏的），再记录供后续 WM_GETMINMAXINFO /
                    // WM_NCCALCSIZE 取显示器——那时候窗口矩形尚未更新，
                    // MonitorFromWindow 仍指向旧屏
                    OnWindowPosChanging(lParam);
                    RecordPendingWindowPos(lParam);
                    break;

                case WM_STYLECHANGING:
                    // 样式写入修正（官方钦定入口：可检查并修改提议样式）：
                    // WPF 的 ResizeMode 变更重算样式位会冲掉按钮属性的写入，
                    // 按属性覆写 min/max 能力位；WindowStyle/ShowInTaskbar
                    // 变更重算扩展样式，按 ShowInAltTab 覆写 TOOLWINDOW/
                    // APPWINDOW（不吞，系统按修正后样式继续）。GWL_STYLE 的
                    // 三条规则一次 Marshal 往返跑完，写回仅在有变化时
                    if (wParam == (nint)GWL_STYLE)
                    {
                        var ss = (STYLESTRUCT)Marshal.PtrToStructure(lParam, typeof(STYLESTRUCT));
                        int style = ss.styleNew;
                        style = ApplyCaptionButtonRules(style);
                        style = ApplyChromeStyleRules(style);
                        if (style != ss.styleNew)
                        {
                            ss.styleNew = style;
                            Marshal.StructureToPtr(ss, lParam, false);
                        }
                    }
                    else if (wParam == (nint)GWL_EXSTYLE)
                        EnforceAltTabStyles(lParam);
                    break;

                case WM_DPICHANGED:
                    // WM_DPICHANGED 由 WPF 在 hook 之前消费——实测：同窗口
                    // 发自定义消息能到 hook，SendMessage 模拟的 WM_DPICHANGED
                    // 到不了（真实消息走同一窗口过程，同样不指望）。这里只
                    // 复查（真到 hook 时立即生效），可靠时机是下面的
                    // WM_WINDOWPOSCHANGED（不吞，WPF/默认处理照常）
                    CheckDpiChanged();
                    break;

                case WM_WINDOWPOSCHANGED:
                    // 跨屏移动/缩放必过本消息：复查 DPI（WM_DPICHANGED 被
                    // WPF 吞掉时，这是 DPI 变化通知的唯一可靠时机）
                    CheckDpiChanged();
                    break;

                case WM_DWMCOMPOSITIONCHANGED:
                    // 合成状态变化：Win8+ 官方称不再发（合成恒开），但 DWM
                    // 重启/会话切换等异常态实测仍会到达（WPF WindowChrome
                    // 0x80263001 崩溃即由此触发）。消息到达时 DWM 往往尚不可用，
                    // 同步重放同样失败，异步排一次（见 WindowBase.Dwm 分片）
                    Dispatcher.BeginInvoke(DispatcherPriority.Background,
                        new ExecuteCallback(ReapplyDwmAppearance));
                    break;

                case WM_NCACTIVATE:
                    // KeepActiveVisuals：按激活态转发，拦掉整个 inactive
                    // 渲染——初衷是材质不转暗淡；SystemWindow 的标题栏/
                    // 阴影/边框连带保持（副作用，Win10 同样生效；ChromeWindow
                    // 不复刻标题栏部分）。wParam 固定 1 转发默认处理；lParam
                    // 无原生标题栏的窗口恒 -1：默认处理会按经典主题重绘 NC 带，
                    // 而这类窗口的 NC 带已被接管（客户区顶到窗口顶），重绘落在
                    // 标题栏位置上就是一条 Classic 标题栏（Win10 实测：激活态
                    // 变化即闪）；-1 只跳过这次重绘，按 wParam 走的激活态处理
                    // 照常（MSDN 未文档化，与 WPF WindowChromeWorker 同款）。
                    // 有原生标题栏的窗口原样转发：默认处理的重绘是 NC 观感兜底，
                    // Win10 深色刷新补偿发的也是这组消息（见 DwmWindow.RefreshNcTitleBar）
                    // ——补偿期间（_ncRefreshInProgress）放行原样转发：拦截把翻转
                    // wParam 固定成 1，状态不翻转默认处理就不重绘，Win10 运行时切
                    // DwmUseDarkMode 标题栏不更新；补偿序列在 KeepActiveVisuals 下
                    // 固定 0→1，终态仍是激活观感
                    if (KeepActiveVisuals && !_ncRefreshInProgress)
                    {
                        handled = true;
                        return NativeMethods.DefWindowProc(_hwnd, WM_NCACTIVATE, 1,
                            HasNativeTitleBar ? lParam : (nint)(-1));
                    }
                    break;

            }

            return OnWndProc(msg, wParam, lParam, ref handled);
        }

        /// <summary>子类消息钩子；handled 置 true 时返回值即消息结果。</summary>
        protected virtual IntPtr OnWndProc(int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
            => IntPtr.Zero;

        /// <summary>
        /// GWL_STYLE 提议样式的窗口类型专属规则（WM_STYLECHANGING 提议值，
        /// 默认原样返回）。WPF 的 WindowStyle/ResizeMode 变更会**重算样式位**，
        /// 把子类在句柄就绪时剥掉/补上的位一起冲掉——不在此重做，那些修正
        /// 只活到第一次样式变更（ChromeWindow：剥 WS_SYSMENU/DLGFRAME）。
        /// 基座统一 Marshal 一次、依次跑各规则后写回（见 WndProc 分支）。
        /// </summary>
        private protected virtual int ApplyChromeStyleRules(int style)
        {
            return style;
        }
    }
}
