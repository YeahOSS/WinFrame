using System;
using System.Runtime.InteropServices;
using System.Windows;
using WinFrame.Interop;
using WinFrame.Native;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    /// <summary>
    /// ChromeWindow 的 NC 几何接管：WM_NCCALCSIZE 客户区矩形计算——
    /// 标题栏空间移除、隐形 resize 边框内缩、最大化对齐工作区；
    /// WM_GETMINMAXINFO 最大化矩形统一。
    /// </summary>
    public partial class ChromeWindow
    {
        /// <summary>
        /// 最大化矩形统一为「工作区外扩一圈系统边框」：系统默认按窗口样式
        /// 推导——带 WS_CAPTION 的可调整大小窗口=工作区外扩，而 Win10 剥
        /// WS_DLGFRAME（失 WS_CAPTION 语义）/NoResize（无 WS_THICKFRAME）
        /// 时推导成「显示器矩形外扩」：窗口盖住任务栏区域（shell 视作全屏
        /// 收起任务栏）且客户区外溢出屏、内容四周被裁（本机对照实测）。
        /// 这里只改最大化几何，normal 态与 Snap 半屏不受影响。
        /// </summary>
        private void ApplyMaximizedBounds(nint lParam)
        {
            // 取「即将生效位置」所在显示器：本消息先于窗口移动到达，按句柄
            // 取仍是旧屏——跨屏最大化时会按旧屏工作区算最大化矩形，窗口因此
            // 落不回目标屏（实测 Win+Shift 跨屏后客户区仍是原屏尺寸）
            if (!TryGetTargetMonitorBounds(out RECT monitorBounds, out RECT workArea))
                return;
            GetResizeBorderThickness(out int frameX, out int frameY);
            var info = (MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(MINMAXINFO));
            ComputeMaximizedBounds(monitorBounds, workArea, frameX, frameY,
                out info.ptMaxPosition, out info.ptMaxSize);
            Marshal.StructureToPtr(info, lParam, false);
        }

        /// <summary>
        /// 最大化窗口跨显示器移动（Win+Shift+方向键）时修正目标矩形。
        ///
        /// Shell 给的目标矩形是「**目标显示器**位置 + **原显示器**尺寸」——
        /// 它只搬位置、不重算尺寸（实测日志：副屏位置上带着主屏的
        /// cx=1938 cy=1168）。不修正则窗口矩形小于目标工作区，而
        /// WM_NCCALCSIZE 按目标工作区给出的客户区反而**大于**窗口
        /// （实测 window 1938×1168 / client 2400×1300），客户区被裁，
        /// 看起来就是「没铺满」。这里按目标显示器的工作区外扩重算，
        /// 与 WM_GETMINMAXINFO 同一算法。
        /// </summary>
        private protected override void OnWindowPosChanging(nint lParam)
        {
            // 只在最大化态介入；位置与尺寸都是调用方给的才谈得上跨屏移动
            if (!IsZoomed)
                return;

            var pos = (WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(WINDOWPOS));
            if ((pos.flags & (SWP_NOMOVE | SWP_NOSIZE)) != 0)
                return;

            var target = new RECT
            {
                left = pos.x,
                top = pos.y,
                right = pos.x + pos.cx,
                bottom = pos.y + pos.cy,
            };
            if (!MonitorArea.TryGetBoundsAtRect(target, out RECT monitorBounds, out RECT workArea))
                return;

            GetResizeBorderThickness(out int frameX, out int frameY);
            ComputeMaximizedBounds(monitorBounds, workArea, frameX, frameY,
                out POINT position, out POINT size);

            // ComputeMaximizedBounds 给的是相对显示器原点的偏移（ptMaxPosition
            // 语义），窗口矩形要的是屏幕绝对坐标
            pos.x = monitorBounds.left + position.X;
            pos.y = monitorBounds.top + position.Y;
            pos.cx = size.X;
            pos.cy = size.Y;
            Marshal.StructureToPtr(pos, lParam, false);
        }

        /// <summary>
        /// 最大化矩形的位置与尺寸（纯函数可单测）：位置给**相对显示器原点**
        /// 的偏移——系统按此语义换算（内部再叠显示器原点），给虚拟屏幕绝对
        /// 坐标会被叠两次原点，副屏原点为负时窗口甩出屏外（实测副屏在左时
        /// 窗口左移到 -4809、屏上只剩窄条）；尺寸含外扩带。
        /// </summary>
        internal static void ComputeMaximizedBounds(
            RECT monitorBounds, RECT workArea, int frameX, int frameY,
            out POINT maxPosition, out POINT maxSize)
        {
            maxPosition = new POINT
            {
                X = (workArea.left - monitorBounds.left) - frameX,
                Y = (workArea.top - monitorBounds.top) - frameY,
            };
            maxSize = new POINT
            {
                X = (workArea.right - workArea.left) + (frameX * 2),
                Y = (workArea.bottom - workArea.top) + (frameY * 2),
            };
        }

        /// <summary>
        /// NC 几何接管：客户区四边内缩出隐形 resize 边框，标题栏空间（顶带）
        /// 随之移除（最大化例外：客户区对齐工作区，见 ApplyNonClientInsets）。
        /// 不调 DefWindowProc——默认按 WS_CAPTION 留出标题栏空间。
        /// wParam=TRUE 时 lParam 为 NCCALCSIZE_PARAMS*，其 rgrc0 是首字段
        /// （同地址），统一按 RECT 读写。返回 0 不用 WVR_HREDRAW|WVR_VREDRAW：
        /// 主题/accent/解锁切换会重查本消息，WVR 强制的整窗重绘让内容瞬移
        /// 一帧（消费侧实测）；最大化/还原的重绘由 WPF WM_SIZE 全量渲染兜底。
        /// </summary>
        private void HandleNcCalcSize(nint lParam)
        {
            var clientRect = (RECT)Marshal.PtrToStructure(lParam, typeof(RECT));
            ApplyNonClientInsets(ref clientRect);
            Marshal.StructureToPtr(clientRect, lParam, false);
        }

        /// <summary>
        /// system 模式内缩：边框在客户区外（Width/Height 含不可见边框），
        /// 四边内缩量见 <see cref="TryGetClientInsets"/>；最大化例外——
        /// 客户区直接取所在显示器工作区。
        /// </summary>
        private void ApplyNonClientInsets(ref RECT clientRect)
        {
            // 最大化：客户区=所在显示器工作区，不做「按窗口矩形内缩」。
            // 最大化矩形由系统按工作区外悬一圈边框厚给出（Win10/Win11 同
            // 机制，供 DWM 把 resize 边框画到屏幕外），外悬量=系统边框
            // 度量；若按矩形内缩就等于赌外悬量，赌错则客户区外溢——覆盖
            // 任务栏且四周内容出屏被裁（Win10 分支零内缩即此坑，实测）。
            // 取工作区则任何外悬量下客户区都停在任务栏之上
            // 显示器同样取「即将生效位置」所在屏（理由见 ApplyMaximizedBounds）
            if (IsZoomed && TryGetTargetMonitorBounds(out RECT _, out RECT workArea))
            {
                clientRect = workArea;
                return;
            }

            if (!TryGetClientInsets(out Thickness insets))
                return;

            clientRect.left += (int)insets.Left;
            clientRect.top += (int)insets.Top;
            clientRect.right -= (int)insets.Right;
            clientRect.bottom -= (int)insets.Bottom;
        }

        /// <summary>
        /// 客户区相对窗口矩形的内缩量（**物理像素**）：可调整大小 = resize
        /// 边框厚度减 1（只露出 1px DWM 框架带，见下）；顶带另按 normal 态
        /// 计：Win11 0px 无顶带、Win10 1px 供 DWM 黑边。NoResize =
        /// Win11 顶 1px（DWM 阴影/圆角的锚定带）/ Win10 四边 1px。
        ///
        /// **减 1 的由来**（实测）：DWM 在窗口可见边缘画「边框线 + 内侧 1px
        /// 白色高光」两像素；客户区按整个边框厚度内缩就把这 2px 全留成框架
        /// 带，而 resize 的增量重绘只画边框线、漏掉高光像素——拖拽放大后
        /// 新增的那段呈「白线/黑块」断续残留（黑块＝高光位未绘制），纵横向
        /// 对称（拖底边→左右两侧，拖左右→底部），RedrawWindow(RDW_FRAME)
        /// 与 SWP_FRAMECHANGED 均无法补救。少缩 1px 让客户区盖住高光位，
        /// 框架带恰为 1px 的边框线（对照 SystemWindow：其框架带本就 1px，
        /// 故从未见此现象），实测残留消失。
        ///
        /// 最大化与全屏返回 false：客户区不按窗口矩形内缩（最大化对齐
        /// 工作区、全屏覆盖整个窗口矩形），没有固定内缩量可言。
        /// </summary>
        private bool TryGetClientInsets(out Thickness insets)
        {
            insets = default(Thickness);
            if (IsZoomed || IsFullScreen)
                return false;

            if (IsResizable)
            {
                GetResizeBorderThickness(out int frameX, out int frameY);
                insets = new Thickness(
                    Math.Max(1, frameX - 1), NormalClientTopInset,
                    Math.Max(1, frameX - 1), Math.Max(1, frameY - 1));
            }
            else if (OsInfo.IsWin11OrNewer)
            {
                insets = new Thickness(0, 1, 0, 0);
            }
            else
            {
                insets = new Thickness(1, 1, 1, 1);
            }
            return true;
        }

        /// <summary>
        /// normal 态顶带内缩：Win11 0px（DWM 边框画在框架外缘，不依赖内缩）、
        /// Win10 1px（DWM 画的激活黑边/阴影需要顶带）。
        /// </summary>
        private static int NormalClientTopInset => OsInfo.IsWin11OrNewer ? 0 : 1;

        // 隐形 resize 边框厚度缓存：该值在 WM_NCCALCSIZE（拖动/缩放每帧）、
        // WM_GETMINMAXINFO、WM_NCHITTEST（鼠标移动每帧）里都要用——每次
        // 现算要 3 次 P/Invoke（GetDpiForWindow + GetSystemMetricsForDpi ×2）。
        // 按窗口实例缓存；失效：DPI 变化（按新 DPI 重算），以及**同 DPI 下**
        // 的系统度量/主题变化（高对比度、SPI_SETBORDER、DWM 合成——
        // WM_SETTINGCHANGE/WM_THEMECHANGED，见 OnWndProc）。
        private uint _frameMetricsDpi;
        private int _frameMetricsX;
        private int _frameMetricsY;

        /// <summary>隐形 resize 边框厚度（DPI 感知）：系统边框+padding 边框。</summary>
        private void GetResizeBorderThickness(out int horizontal, out int vertical)
        {
            uint dpi = NativeMethods.GetDpiForWindow(Handle);
            if (dpi != 0 && dpi == _frameMetricsDpi)
            {
                horizontal = _frameMetricsX;
                vertical = _frameMetricsY;
                return;
            }

            horizontal = Math.Max(1,
                GetSystemMetric(SM_CXSIZEFRAME, dpi) + GetSystemMetric(SM_CXPADDEDBORDER, dpi));
            vertical = Math.Max(1,
                GetSystemMetric(SM_CYSIZEFRAME, dpi) + GetSystemMetric(SM_CXPADDEDBORDER, dpi));

            if (dpi != 0)
            {
                _frameMetricsDpi = dpi;
                _frameMetricsX = horizontal;
                _frameMetricsY = vertical;
            }
        }

        /// <summary>
        /// 边框度量缓存失效：DPI 变化（OnDpiChanged）与同 DPI 下的系统
        /// 度量/主题变化（WM_SETTINGCHANGE/WM_THEMECHANGED，见 OnWndProc）
        /// 共用。
        /// </summary>
        private void InvalidateFrameMetrics()
        {
            _frameMetricsDpi = 0;
        }

        // 缓存键（internal 供测试断言失效）
        internal uint FrameMetricsDpi => _frameMetricsDpi;

        private static int GetSystemMetric(int metric, uint dpi)
            => dpi != 0
                ? NativeMethods.GetSystemMetricsForDpi(metric, dpi)
                : NativeMethods.GetSystemMetrics(metric);
    }
}
