using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using WinFrame.Interop;
using WinFrame.Native;
using Xunit;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame.Tests
{
    /// <summary>
    /// 跨显示器移动最大化窗口（Win+Shift+方向键同款）后的几何回归。
    /// WM_GETMINMAXINFO / WM_NCCALCSIZE 到达时窗口矩形尚未更新，按
    /// MonitorFromWindow 取显示器会拿到**旧屏**：最大化矩形与客户区
    /// 便按旧屏工作区算，移动到新屏后短一截（副屏分辨率与主屏不同时
    /// 最明显）。需双显示器，单屏环境自动跳过。
    /// </summary>
    public class CrossMonitorTests
    {
        [Fact]
        public void Maximized_window_refills_target_work_area_after_cross_monitor_move()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    window.WindowState = WindowState.Maximized;
                    Pump(300);

                    if (!TryGetOtherMonitor(window.Handle, out MonitorBounds other))
                        return; // 单显示器：无从复现，跳过

                    Assert.True(MonitorArea.TryGetBounds(window.Handle, out RECT startMonitor, out RECT startWork),
                        "取起点显示器失败");

                    MoveMaximizedTo(window, other);
                    Pump(600);
                    AssertMaximizedGeometry(window.Handle, other, "移到另一显示器后");

                    var start = new MonitorBounds(startMonitor, startWork);
                    MoveMaximizedTo(window, start);
                    Pump(600);
                    AssertMaximizedGeometry(window.Handle, start, "移回原显示器后");
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 辅助 ──

        private struct MonitorBounds
        {
            public MonitorBounds(RECT monitor, RECT work)
            {
                Monitor = monitor;
                Work = work;
            }

            public RECT Monitor;
            public RECT Work;
        }

        /// <summary>取窗口所在显示器之外的另一个显示器；单屏环境返回 false。</summary>
        private static bool TryGetOtherMonitor(nint hwnd, out MonitorBounds other)
        {
            other = default(MonitorBounds);
            var monitors = new List<MonitorBounds>();
            _enumProc = (nint hMonitor, nint hdc, ref RECT rect, nint data) =>
            {
                var info = new MONITORINFO { cbSize = (uint)Marshal.SizeOf(typeof(MONITORINFO)) };
                if (NativeMethods.GetMonitorInfo(hMonitor, ref info))
                    monitors.Add(new MonitorBounds(info.rcMonitor, info.rcWork));
                return true;
            };
            EnumDisplayMonitors(0, 0, _enumProc, 0);

            if (monitors.Count < 2)
                return false;

            if (!MonitorArea.TryGetBounds(hwnd, out RECT here, out RECT _))
                return false;

            foreach (MonitorBounds candidate in monitors)
            {
                if (candidate.Monitor.left != here.left || candidate.Monitor.top != here.top)
                {
                    other = candidate;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 把最大化窗口移到目标显示器，**复刻 Shell 的 Win+Shift 行为**：
        /// 位置给目标显示器工作区左上（外扩一圈边框），尺寸**沿用当前值**
        /// ——Shell 只搬位置、不重算尺寸（实测它给出的是「目标屏位置 +
        /// 原屏尺寸」）。这正是问题所在：窗口矩形与随后 WM_NCCALCSIZE 按
        /// 目标工作区算出的客户区会对不上。
        /// </summary>
        private static void MoveMaximizedTo(WindowBase window, MonitorBounds target)
        {
            uint dpi = NativeMethods.GetDpiForWindow(window.Handle);
            int frameX = Math.Max(1,
                NativeMethods.GetSystemMetricsForDpi(SM_CXSIZEFRAME, dpi)
                + NativeMethods.GetSystemMetricsForDpi(SM_CXPADDEDBORDER, dpi));
            int frameY = Math.Max(1,
                NativeMethods.GetSystemMetricsForDpi(SM_CYSIZEFRAME, dpi)
                + NativeMethods.GetSystemMetricsForDpi(SM_CXPADDEDBORDER, dpi));

            NativeMethods.GetWindowRect(window.Handle, out RECT current);
            int width = current.right - current.left;
            int height = current.bottom - current.top;

            NativeMethods.SetWindowPos(window.Handle, 0,
                target.Work.left - frameX,
                target.Work.top - frameY,
                width, height,
                SWP_NOZORDER | SWP_NOACTIVATE);
        }

        /// <summary>
        /// 断言最大化几何：客户区铺满目标工作区，窗口矩形=工作区外扩一圈
        /// 边框，且**客户区不得超出窗口矩形**。最后一条是这组用例的重点：
        /// 只断言客户区会漏掉「窗口矩形没跟上显示器」——那时客户区是按目标
        /// 工作区算的、窗口还是原屏尺寸，客户区反而大于窗口（实测副屏
        /// window 1938×1168 / client 2400×1300），渲染被裁成「没铺满」。
        /// </summary>
        private static void AssertMaximizedGeometry(nint hwnd, MonitorBounds target, string stage)
        {
            RECT work = target.Work;
            RECT monitor = target.Monitor;

            uint dpi = NativeMethods.GetDpiForWindow(hwnd);
            int frameX = Math.Max(1,
                NativeMethods.GetSystemMetricsForDpi(SM_CXSIZEFRAME, dpi)
                + NativeMethods.GetSystemMetricsForDpi(SM_CXPADDEDBORDER, dpi));
            int frameY = Math.Max(1,
                NativeMethods.GetSystemMetricsForDpi(SM_CYSIZEFRAME, dpi)
                + NativeMethods.GetSystemMetricsForDpi(SM_CXPADDEDBORDER, dpi));

            GetClientScreenRect(hwnd, out RECT client);
            NativeMethods.GetWindowRect(hwnd, out RECT window);

            Assert.True(client.left == work.left && client.top == work.top
                && client.right == work.right && client.bottom == work.bottom,
                stage + "客户区应铺满所在显示器工作区。"
                + "实际 client=" + Fmt(client) + " work=" + Fmt(work));

            Assert.True(window.left == work.left - frameX && window.top == work.top - frameY
                && window.right == work.right + frameX && window.bottom == work.bottom + frameY,
                stage + "窗口矩形应为工作区外扩一圈系统边框。"
                + "实际 window=" + Fmt(window) + " 期望=["
                + (work.left - frameX) + "," + (work.top - frameY) + " "
                + (work.right + frameX) + "," + (work.bottom + frameY) + "]"
                + " monitor=" + Fmt(monitor));

            Assert.True(client.left >= window.left && client.top >= window.top
                && client.right <= window.right && client.bottom <= window.bottom,
                stage + "客户区不得超出窗口矩形（不一致即说明窗口矩形没跟上显示器）。"
                + "client=" + Fmt(client) + " window=" + Fmt(window));
        }

        private static string Fmt(RECT r)
            => "[" + r.left + "," + r.top + " " + r.right + "," + r.bottom + "]";

        private static void GetClientScreenRect(nint hwnd, out RECT clientScreen)
        {
            NativeMethods.GetClientRect(hwnd, out RECT client);
            var topLeft = new POINT { X = client.left, Y = client.top };
            var bottomRight = new POINT { X = client.right, Y = client.bottom };
            NativeMethods.ClientToScreen(hwnd, ref topLeft);
            NativeMethods.ClientToScreen(hwnd, ref bottomRight);
            clientScreen = new RECT
            {
                left = topLeft.X,
                top = topLeft.Y,
                right = bottomRight.X,
                bottom = bottomRight.Y,
            };
        }

        // 消息泵：等窗口移动/最大化落定（UI 线程 Sleep 会冻住 WPF 处理）
        private static void Pump(int milliseconds)
        {
            int deadline = Environment.TickCount + milliseconds;
            while (Environment.TickCount < deadline)
            {
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(
                    DispatcherPriority.Background, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame);
                Thread.Sleep(5);
            }
        }

        private delegate bool MonitorEnumProc(nint hMonitor, nint hdc, ref RECT lprcMonitor, nint dwData);

        private static MonitorEnumProc _enumProc; // 保持引用：回调被 GC 即悬空

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplayMonitors(
            nint hdc, nint lprcClip, MonitorEnumProc lpfnEnum, nint dwData);
    }
}
