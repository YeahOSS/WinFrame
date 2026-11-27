using System;
using System.Windows;
using WinFrame.Interop;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// 边框度量缓存失效与启动定位重放回归：
    /// 1) 缓存键是 DPI，但同 DPI 下的系统度量也会变（高对比度/主题、
    ///    SPI_SETBORDER、DWM 合成）——WM_SETTINGCHANGE/WM_THEMECHANGED
    ///    必须让它失效；
    /// 2) 重测后的启动定位重放只属于启动首帧修正，运行期打开 SizeToContent
    ///    不得把用户已挪走的窗口拉回启动居中位。
    /// </summary>
    public class FrameMetricsTests
    {
        [Fact]
        public void Setting_change_invalidates_frame_metrics()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 300 };
                window.Show();
                try
                {
                    FillFrameMetrics(window);
                    Assert.NotEqual(0u, window.FrameMetricsDpi);

                    NativeMethods.SendMessage(
                        window.Handle, NativeConstants.WM_SETTINGCHANGE, 0, 0);
                    Assert.Equal(0u, window.FrameMetricsDpi);

                    // 下次使用按新度量重算
                    FillFrameMetrics(window);
                    Assert.NotEqual(0u, window.FrameMetricsDpi);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Theme_change_invalidates_frame_metrics()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 300 };
                window.Show();
                try
                {
                    FillFrameMetrics(window);
                    Assert.NotEqual(0u, window.FrameMetricsDpi);

                    NativeMethods.SendMessage(
                        window.Handle, NativeConstants.WM_THEMECHANGED, 0, 0);
                    Assert.Equal(0u, window.FrameMetricsDpi);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Runtime_size_to_content_does_not_recenter()
        {
            // 启动 Manual（CenterScreen）→ 用户挪走窗口 → 运行期打开
            // SizeToContent：首帧重测的重定位不得把窗口拉回启动居中位
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow
                {
                    Width = 400,
                    Height = 300,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = new System.Windows.Controls.Border
                    {
                        Width = 300,
                        Height = 200,
                        Background = System.Windows.Media.Brushes.IndianRed,
                    },
                };
                window.Show();
                try
                {
                    Settle(window);
                    NativeMethods.GetWindowRect(window.Handle, out RECT before);

                    int x = before.left + 40;
                    int y = before.top + 30;
                    NativeMethods.SetWindowPos(
                        window.Handle, IntPtr.Zero, x, y, 0, 0,
                        NativeConstants.SWP_NOSIZE | NativeConstants.SWP_NOZORDER
                        | NativeConstants.SWP_NOACTIVATE);
                    Settle(window);
                    NativeMethods.GetWindowRect(window.Handle, out RECT moved);

                    window.SizeToContent = SizeToContent.WidthAndHeight;
                    Settle(window);

                    NativeMethods.GetWindowRect(window.Handle, out RECT after);
                    Assert.True(
                        Math.Abs(after.left - moved.left) <= 2
                        && Math.Abs(after.top - moved.top) <= 2,
                        "运行期打开 SizeToContent 不应重定位。前 "
                        + moved.left + "," + moved.top
                        + " 后 " + after.left + "," + after.top);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // 顶带命中会现算 resize 边框厚度（填充缓存）
        private static void FillFrameMetrics(ChromeWindow window)
        {
            Point top = window.PointToScreen(new Point(window.ActualWidth / 2, 0));
            NativeMethods.SendMessage(
                window.Handle, NativeConstants.WM_NCHITTEST, 0,
                NativeMethods.MakeLParam((int)top.X, (int)top.Y));
        }

        private static void Settle(Window window)
        {
            window.Dispatcher.Invoke(
                () => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
        }
    }
}
