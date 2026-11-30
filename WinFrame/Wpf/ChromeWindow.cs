using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using WinFrame.Interop;
using WinFrame.Native;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    /// <summary>
    /// 自绘 chrome 窗口：原生标题栏由自绘标题栏替代，非客户区命中与
    /// resize 帧经 WndProc 接管（不使用 WindowChrome）。能力分批落地：
    /// 原生 chrome 移除（含 NC 几何接管）、命中与标题栏按钮支持、
    /// Snap 浮窗热区（WS_SYSMENU 剥除+按钮坐标汇报）、DWM 框架与
    /// 区域、自绘标题栏控件。菜单自定义（取原生菜单文本/命令、插入项、
    /// 调用方自绘）后续。
    /// </summary>
    public partial class ChromeWindow : WindowBase
    {
        // 无原生标题栏：Win10 路径的标题栏刷新补偿对它无意义
        private protected override bool HasNativeTitleBar => false;

        static ChromeWindow()
        {
            // 默认模板走 Themes/Generic.xaml（TitleBar + ContentPresenter）
            DefaultStyleKeyProperty.OverrideMetadata(
                typeof(ChromeWindow),
                new FrameworkPropertyMetadata(typeof(ChromeWindow)));
        }

        protected override void OnHandleReady()
        {
            // 系统菜单文案抢读：剥 WS_SYSMENU 后 GetSystemMenu 返回 NULL
            //（见 WindowBase.SystemMenu 文案段），必须在剥位前读自身
            EnsureSystemMenuTextsLoaded();
            SuppressNativeTitleBar();
            ApplyChromeStyleMasks();
            // UIPI 放行：提权运行时 shell 的 WM_GETTITLEBARINFOEX 跨不过
            // 完整性边界，浮窗失去锚点（版本门槛与 XP 防护见 Native 封装）
            _ = WindowMessageFilter.Allow(Handle, WM_GETTITLEBARINFOEX);

            // SizeToContent：首帧尺寸修正（暂设 Manual + 按实测 NC 定尺寸，
            // 显示后恢复——详见 SizeToContent 分片）。恢复排在 Dispatcher
            // 队列（不挂 Loaded：那时机在无消息循环的宿主里不会来）
            if (SizeToContent != SizeToContent.Manual)
            {
                PrepareSizeToContentFirstFrame();
                Dispatcher.BeginInvoke(
                    DispatcherPriority.Loaded,
                    new ExecuteCallback(RestoreSizeToContent));
            }

            // 初始 NC hover：窗口显示后按光标刷新一次。不能只挂
            // OnActivated——ShowActivated=false 的窗口不会被激活，
            // 光标停在按钮上（未移动）时 hover 永不建立
            Dispatcher.BeginInvoke(
                DispatcherPriority.Loaded,
                new ExecuteCallback(RefreshNcHoverFromCursor));
        }

        /// <summary>
        /// DPI 变化：隐形 resize 边框度量按 DPI 缓存（见 CalcSize），
        /// 换屏后须重算（先于 DpiChanged 事件，事件处理器读到新值）。
        /// </summary>
        private protected override void OnDpiChanged()
        {
            InvalidateFrameMetrics();
        }

        /// <summary>
        /// 经主题引擎抑制原生标题栏内容绘制：文字、图标不再出现，
        /// 恒带 WTNCA_NOSYSMENU（与 WS_SYSMENU 恒剥一致，防右键/键盘
        /// 路径唤起原生菜单）。只挡绘制不动框架合成（框架白条另由
        /// Win10 样式修正处理）。
        /// </summary>
        private void SuppressNativeTitleBar()
        {
            uint flags = WTNCA_NODRAWCAPTION | WTNCA_NODRAWICON | WTNCA_NOSYSMENU;
            var options = new WTA_OPTIONS
            {
                dwFlags = flags,
                dwMask = flags,
            };
            _ = NativeMethods.SetWindowThemeAttribute(
                Handle, WTA_NONCLIENT, ref options, Marshal.SizeOf(typeof(WTA_OPTIONS)));
        }

        /// <summary>
        /// 本类接管的样式位规则（**单一事实来源**，两条落地路径共用）：
        ///
        /// **WS_SYSMENU 恒剥不补**——原生图标/三键不再绘制（半透明标题栏背景
        /// 不再透出原生按钮）、菜单全路径禁绝（大范围拖拽区无右键菜单困扰），
        /// 系统对原生按钮位置的推断随之失效：Snap 浮窗锚点改经
        /// WM_GETTITLEBARINFOEX 汇报按钮坐标。曾试过总闸开时补回该位打通壳层取
        /// 菜单，实测 Snap 浮窗热区与半透明修复双双回归（样式位一旦存在系统即
        /// 重推原生按钮位置/绘制），故恒剥：壳层（任务栏缩略图）对本类取不到
        /// 菜单，与剥除态一致。
        ///
        /// **Win10 另剥 WS_DLGFRAME**（保留 WS_BORDER 细边框）消白头条/对话框
        /// 粗边框——主题属性抑制只挡绘制不管框架合成，Win10 DWM 仍按 WS_CAPTION
        /// 在窗口顶部合成一条原生标题栏高度的白条；DLGFRAME 对话框边框让侧/底边
        /// 比顶边粗。Win11 DWM 不看这套样式，不动。**NoResize 时补
        /// WS_THICKFRAME** 作 DWM 阴影依据（Win10 只为带 thickframe 的窗口画
        /// 阴影）；resize 交互由命中测试按 ResizeMode 拦截，样式仅作用于 DWM 合成。
        /// </summary>
        private void GetChromeStyleMasks(out int removeMask, out int addMask)
        {
            removeMask = WS_SYSMENU;
            addMask = 0;
            if (!OsInfo.IsWin11OrNewer)
            {
                removeMask |= WS_DLGFRAME;
                if (!IsResizable)
                    addMask = WS_THICKFRAME;
            }
        }

        /// <summary>
        /// 规则作用于**当前**样式位（句柄就绪时一次）。启动这一次接不到
        /// WM_STYLECHANGING——初始样式由 CreateWindowEx 的 dwStyle 直接给定、
        /// 不发该消息（实测：去掉这里的剥位，「保持 WS_SYSMENU 剥离」的契约
        /// 测试即失败），故与 <see cref="EnforceChromeStyles"/> 各司其职。
        /// </summary>
        private void ApplyChromeStyleMasks()
        {
            GetChromeStyleMasks(out int removeMask, out int addMask);
            ModifyWindowLong(GWL_STYLE, removeMask, addMask);
        }

        /// <summary>
        /// 规则（见 <see cref="GetChromeStyleMasks"/>）作用于**提议**样式：
        /// WPF 的 WindowStyle/ResizeMode 变更**重算样式位**，把句柄就绪时剥掉的位
        /// 加了回来。不重做则原生菜单/三键重画，且 Win10 的 DWM 会重按 WS_CAPTION
        /// 在窗口顶部合成一条原生标题栏高度的白条（消费侧实测：WindowStyle 切
        /// None 再还原后出现白色厚边框，焦点变化触发 NC 重绘时呈 Classic 样式）。
        /// 走提议修正而非写入后再剥，避免「加了又剥」的中间态闪烁。
        /// </summary>
        private protected override void EnforceChromeStyles(nint lParam)
        {
            GetChromeStyleMasks(out int removeMask, out int addMask);
            var ss = (STYLESTRUCT)Marshal.PtrToStructure(lParam, typeof(STYLESTRUCT));
            ss.styleNew = (ss.styleNew & ~removeMask) | addMask;
            Marshal.StructureToPtr(ss, lParam, false);
        }

        /// <summary>
        /// NC 绘制/激活/几何接管：与 WTNCA 同一目标（原生 chrome 移除），
        /// 兜住主题/DWM 在 NC 带的残余绘制，并收掉标题栏空间。
        /// </summary>
        protected override IntPtr OnWndProc(int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            switch ((uint)msg)
            {
                case WM_GETMINMAXINFO:
                    // 最大化矩形统一（不吞：WPF 的 Min/MaxWidth 约束照常）
                    ApplyMaximizedBounds(lParam);
                    break;

                case WM_NCCALCSIZE:
                    HandleNcCalcSize(lParam);
                    handled = true;
                    return IntPtr.Zero;

                case WM_NCHITTEST:
                    return HandleNcHitTest(lParam, ref handled);

                case WM_NCLBUTTONDOWN:
                    return HandleNcLButtonDown(wParam, ref handled);

                case WM_NCLBUTTONUP:
                    return HandleNcLButtonUp(wParam, ref handled);

                case WM_NCLBUTTONDBLCLK:
                    return HandleNcLButtonDblClk(wParam, ref handled);

                case WM_NCMOUSELEAVE:
                    return HandleNcMouseLeave();

                case WM_MOUSEMOVE:
                    // NC 按钮 SetCapture 后 NC 族停发、鼠标消息以客户区形式
                    // 进来：捕获期重查命中刷 hover
                    if (_ncPressed != null)
                        return HandleCapturedMouseMove(lParam);
                    // 非捕获：鼠标在客户区（NC 区域才发 NCMOUSEMOVE）——
                    // NC hover 清零；NCHITTEST 不承担 hover（旧坐标探测会
                    // 把 hover 拉回旧按钮）
                    ClearNcHover();
                    break;

                case WM_LBUTTONUP:
                    return HandleCapturedLButtonUp(lParam, ref handled);

                case WM_NCPAINT:
                    // 全屏：样式已剥 CAPTION/THICKFRAME、NCCALCSIZE 零内缩，
                    // 非客户区并不存在；失活时默认 NCPAINT 路径仍会画经典
                    // 蓝框（瞬态），吞掉。
                    // Win10：无条件吞掉 NCPAINT。边框线（激活黑边/失活淡边）
                    // 由 DWM 在合成期绘制，与 NCPAINT 无关（吞不吞观感一致）；
                    // uxtheme 默认绘制对无标题栏窗口只会在 NC 带里填白，吞掉
                    // 更确定。Win11 **保留默认绘制**：恒吞实测回归——窗口丢失
                    // DWM 阴影、NC 带露出白色 Classic 厚边框（消费侧实测），
                    // 勿把两条分支合并
                    if ((IsFullScreen && !IsZoomed) || !OsInfo.IsWin11OrNewer)
                        handled = true;
                    break;

                case WM_NCUAHDRAWCAPTION:
                case WM_NCUAHDRAWFRAME:
                    // 激活切换/主题变化的重绘路径，不落屏
                    handled = true;
                    break;

                case WM_NCACTIVATE:
                    // lParam=-1 转 DefWindowProc：防激活切换画经典蓝框
                    //（Win10 实测 lParam=0 会闪蓝框）
                    handled = true;
                    return NativeMethods.DefWindowProc(Handle, WM_NCACTIVATE, wParam, -1);

                case WM_NCMOUSEMOVE:
                    // 标题栏区域每帧到达（含 Snap 浮窗接管 NCHITTEST
                    // 期间）：hover 与 TME_LEAVE 跟踪由它维持
                    return HandleNcMouseMove(lParam);

                case WM_SETTINGCHANGE:
                case WM_THEMECHANGED:
                    // 同 DPI 下的系统度量也会变（高对比度/主题切换、
                    // SPI_SETBORDER、DWM 合成）：resize 边框厚度缓存不能
                    // 只按 DPI 失效，否则客户区内缩/命中热区/最大化矩形
                    // 会继续用旧度量
                    InvalidateFrameMetrics();
                    break;

                case WM_GETTITLEBARINFOEX:
                    return HandleGetTitleBarInfoEx(lParam, ref handled);
            }
            return base.OnWndProc(msg, wParam, lParam, ref handled);
        }
    }
}
