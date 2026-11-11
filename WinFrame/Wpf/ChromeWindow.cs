using System;
using System.Runtime.InteropServices;
using System.Windows;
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
            // WS_SYSMENU 恒剥不补——原生图标/三键不再绘制（半透明标题栏
            // 背景不再透出原生按钮）、菜单全路径禁绝（大范围拖拽区无右键
            // 菜单困扰），系统对原生按钮位置的推断随之失效：Snap 浮窗锚点
            // 改经 WM_GETTITLEBARINFOEX 汇报按钮坐标。曾试过总闸开时补回
            // 该位打通壳层取菜单，实测 Snap 浮窗热区与半透明修复双双回归
            //（样式位一旦存在系统即重推原生按钮位置/绘制），故恒剥：
            // 壳层（任务栏缩略图）对本类取不到菜单，与剥除态一致
            RemoveSystemMenuStyle();
            // UIPI 放行：提权运行时 shell 的 WM_GETTITLEBARINFOEX 跨不过
            // 完整性边界，浮窗失去锚点
            _ = NativeMethods.ChangeWindowMessageFilterEx(
                Handle, WM_GETTITLEBARINFOEX, MSGFLT_ALLOW, 0);
            // Win10：剥 WS_DLGFRAME（保留 WS_BORDER 细边框）消白头条/对话框
            // 粗边框——主题属性抑制只挡绘制不管框架合成，Win10 DWM 仍按
            // WS_CAPTION 在窗口顶部合成一条原生标题栏高度的白条；DLGFRAME
            // 对话框边框让侧/底边比顶边粗。Win11 DWM 不看这套样式，不动。
            // NoResize 时补 WS_THICKFRAME 作 DWM 阴影依据（Win10 只为带
            // thickframe 的窗口画阴影）；resize 交互由命中测试按 ResizeMode
            // 拦截，样式仅作用于 DWM 合成
            if (!OsInfo.IsWin11OrNewer)
            {
                RemoveDialogFrameStyle();
                if (!IsResizable)
                    AddThickFrameStyle();
            }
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

        /// <summary>Win10 专用：剥掉 WS_DLGFRAME（保留 WS_BORDER 细边框）。</summary>
        private void RemoveDialogFrameStyle()
        {
            ModifyWindowLong(GWL_STYLE, WS_DLGFRAME, 0);
        }

        /// <summary>
        /// 剥掉 WS_SYSMENU（系统菜单总闸）：原生图标/三键不绘制、
        /// 菜单全路径禁绝。WPF 的 WindowStyle 切换只动 WS_CAPTION 位组、
        /// 不碰该位（实测），句柄就绪剥一次即可。
        /// </summary>
        private void RemoveSystemMenuStyle()
        {
            ModifyWindowLong(GWL_STYLE, WS_SYSMENU, 0);
        }

        /// <summary>Win10 NoResize 专用：补 WS_THICKFRAME 作 DWM 阴影依据。</summary>
        private void AddThickFrameStyle()
        {
            ModifyWindowLong(GWL_STYLE, 0, WS_THICKFRAME);
        }

        /// <summary>
        /// NC 绘制/激活/几何接管：与 WTNCA 同一目标（原生 chrome 移除），
        /// 兜住主题/DWM 在 NC 带的残余绘制，并收掉标题栏空间。
        /// </summary>
        protected override IntPtr OnWndProc(int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            switch ((uint)msg)
            {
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
                    // 进来：仅捕获期接管（重查命中刷 hover），其余回落 WPF
                    return HandleCapturedMouseMove(lParam);

                case WM_LBUTTONUP:
                    return HandleCapturedLButtonUp(lParam, ref handled);

                case WM_NCPAINT:
                    // 全屏：样式已剥 CAPTION/THICKFRAME、NCCALCSIZE 零内缩，
                    // 非客户区并不存在；失活时默认 NCPAINT 路径仍会画经典
                    // 蓝框（瞬态），吞掉。
                    // Win10：无条件吞掉 NCPAINT。边框线（激活黑边/失活淡边）
                    // 由 DWM 在合成期绘制，与 NCPAINT 无关（吞不吞观感一致）；
                    // uxtheme 默认绘制对无标题栏窗口只会在 NC 带里填白，吞掉
                    // 更确定。Win11 不动（DWM 画边框线，默认路径无害）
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

                case WM_GETTITLEBARINFOEX:
                    return HandleGetTitleBarInfoEx(lParam, ref handled);
            }
            return base.OnWndProc(msg, wParam, lParam, ref handled);
        }

        /// <summary>
        /// NC 几何接管：客户区四边内缩出隐形 resize 边框，标题栏空间（顶带）
        /// 随之移除。不调 DefWindowProc——默认按 WS_CAPTION 留出标题栏空间。
        /// wParam=TRUE 时 lParam 为 NCCALCSIZE_PARAMS*，其 rgrc0 是首字段
        /// （同地址），统一按 RECT 读写。返回 0 不用 WVR_HREDRAW|WVR_VREDRAW：
        /// 主题/accent/解锁切换会重查本消息，WVR 强制的整窗重绘让内容瞬移
        /// 一帧（消费侧实测）；最大化/还原的重绘由 WPF WM_SIZE 全量渲染兜底。
        /// </summary>
        private void HandleNcCalcSize(nint lParam)
        {
            var clientRect = (RECT)Marshal.PtrToStructure(lParam, typeof(RECT));
            // 全屏：客户区直接覆盖整个窗口矩形——不内缩 resize 边框，也不留
            // 顶锚（frame 样式已剥，非客户区不存在）
            if (!IsFullScreen || IsZoomed)
                ApplyNonClientInsets(ref clientRect);
            Marshal.StructureToPtr(clientRect, lParam, false);
        }

        /// <summary>
        /// system 模式内缩：边框在客户区外（Width/Height 含不可见边框），
        /// 四边内缩量=系统 resize 边框厚度。
        /// </summary>
        private void ApplyNonClientInsets(ref RECT clientRect)
        {
            if (IsResizable)
            {
                // Win10 最大化零内缩：Win10 最大化矩形不外悬（即工作区），
                // NC 带会露在屏幕边缘成白条；最大化也无需 resize 带。
                // Win11 不能零内缩：最大化矩形外悬出屏幕一圈边框厚度，
                // 内缩恰使客户区对齐工作区、外悬带保持透明（带的裁剪在
                // 区域接管时收掉）
                if (!OsInfo.IsWin11OrNewer && IsZoomed)
                    return;

                GetResizeBorderThickness(Handle, out int frameX, out int frameY);
                clientRect.left += frameX;
                clientRect.top += GetClientTopInset(IsZoomed, frameY);
                clientRect.right -= frameX;
                clientRect.bottom -= frameY;
            }
            else
            {
                // NoResize：顶 1px 锚（Win10 四边 1px）——DWM 阴影/圆角的
                // 锚定带，带内绘制由 NC 绘制吞掉兜底
                clientRect.top += 1;
                if (!OsInfo.IsWin11OrNewer)
                {
                    clientRect.left += 1;
                    clientRect.right -= 1;
                    clientRect.bottom -= 1;
                }
            }
        }

        /// <summary>
        /// 顶带内缩：最大化=系统边框高；normal 顶锚 Win11 0px（DWM 边框画
        /// 在框架外缘不依赖内缩）、Win10 1px（DWM 画的激活黑边/阴影需要顶带）。
        /// </summary>
        private static int GetClientTopInset(bool isMaximized, int frameY)
            => isMaximized ? frameY : (OsInfo.IsWin11OrNewer ? 0 : 1);

        /// <summary>隐形 resize 边框厚度（DPI 感知）：系统边框+padding 边框。</summary>
        private static void GetResizeBorderThickness(nint hwnd, out int horizontal, out int vertical)
        {
            uint dpi = NativeMethods.GetDpiForWindow(hwnd);
            horizontal = GetSystemMetric(SM_CXSIZEFRAME, dpi) + GetSystemMetric(SM_CXPADDEDBORDER, dpi);
            vertical = GetSystemMetric(SM_CYSIZEFRAME, dpi) + GetSystemMetric(SM_CXPADDEDBORDER, dpi);
            horizontal = Math.Max(1, horizontal);
            vertical = Math.Max(1, vertical);
        }

        private static int GetSystemMetric(int metric, uint dpi)
            => dpi != 0
                ? NativeMethods.GetSystemMetricsForDpi(metric, dpi)
                : NativeMethods.GetSystemMetrics(metric);
    }
}
