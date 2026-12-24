using System;
using System.Windows.Threading;
using WinFrame.Interop;
using WinFrame.Native;
using static WinFrame.Interop.NativeConstants;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>DWM 外观：深色标题栏读写、合成状态变化消息的异步重放与销毁防护。</summary>
    public class DwmAppearanceTests
    {
        private sealed class TestWindow : SystemWindow
        {
        }

        // 读回实际生效的属性值（Win10 1809–1909 的旧值 19 也可读）
        private static bool TryReadDarkMode(nint hwnd, out bool dark)
        {
            int value = 0;
            dark = false;
            int hr = NativeMethods.DwmGetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int));
            if (hr < 0)
                hr = NativeMethods.DwmGetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_LEGACY, ref value, sizeof(int));
            if (hr < 0) return false;
            dark = value != 0;
            return true;
        }

        [Fact]
        public void Set_before_show_applies_at_startup()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200, DwmUseDarkMode = true };
                window.Show();
                try
                {
                    if (window.IsDwmEnabled && TryReadDarkMode(window.Handle, out bool dark))
                        Assert.True(dark);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Toggle_at_runtime_updates_dwm_attribute()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    if (!window.IsDwmEnabled) return;

                    window.DwmUseDarkMode = true;
                    if (TryReadDarkMode(window.Handle, out bool dark))
                        Assert.True(dark);

                    window.DwmUseDarkMode = false;
                    if (TryReadDarkMode(window.Handle, out dark))
                        Assert.False(dark);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // 开 KeepActiveVisuals 时 Win10 深色刷新补偿必须仍能重绘标题栏：补偿发
        // 的 WM_NCACTIVATE 翻转消息若被 KeepActiveVisuals 拦截成 wParam=1，状态
        // 不翻转默认处理就不重绘——属性读回已变深，标题栏像素仍是浅色（本机
        // Win10 19044 实测）。判据：切深/浅后标题栏带平均亮度随之变暗/变亮。
        // KeepActiveVisuals 下补偿序列固定 0→1，终态仍是激活观感
        [Fact]
        public void Keep_active_visuals_dark_mode_toggle_repaints_title_bar()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow
                {
                    Width = 480, Height = 220,
                    KeepActiveVisuals = true,
                };
                window.Show();
                try
                {
                    if (!window.IsDwmEnabled) return;
                    PixelCapture.PumpForRender();
                    byte[] light = PixelCapture.Capture(window.Handle, out int width);
                    Assert.NotEmpty(light);
                    double lightLuma = TitleBarLuma(window.Handle, light, width);

                    window.DwmUseDarkMode = true;
                    PixelCapture.PumpForRender();
                    byte[] dark = PixelCapture.Capture(window.Handle, out int darkWidth);
                    Assert.Equal(light.Length, dark.Length);
                    double darkLuma = TitleBarLuma(window.Handle, dark, darkWidth);
                    Assert.True(darkLuma < lightLuma - 50,
                        $"深色切换后标题栏未重绘：亮度 {lightLuma:F1} → {darkLuma:F1}");

                    window.DwmUseDarkMode = false;
                    PixelCapture.PumpForRender();
                    byte[] back = PixelCapture.Capture(window.Handle, out int backWidth);
                    double backLuma = TitleBarLuma(window.Handle, back, backWidth);
                    Assert.True(backLuma > darkLuma + 50,
                        $"浅色切回后标题栏未重绘：亮度 {darkLuma:F1} → {backLuma:F1}");
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Composition_changed_reapplies_appearance_without_crashing()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    if (!window.IsDwmEnabled) return;
                    // 22H2 之前读回失败：只验消息路径不崩
                    bool supportsBackdrop = DwmWindow.TryGetBackdrop(window.Handle, out _);
                    if (supportsBackdrop)
                        window.DwmBackdropType = DwmBackdrop.Mica;
                    bool activeBefore = window.IsBackdropActive;

                    NativeMethods.SendMessage(window.Handle, WM_DWMCOMPOSITIONCHANGED, 0, 0);
                    // 重放排在 Background：同优先级空操作推一轮即排空
                    window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);

                    Assert.True(window.IsVisible);
                    if (supportsBackdrop)
                    {
                        Assert.True(DwmWindow.TryGetBackdrop(window.Handle, out int value));
                        Assert.Equal(DWMSBT_MAINWINDOW, value);
                        Assert.Equal(activeBefore, window.IsBackdropActive);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Composition_changed_queued_callback_skips_closed_window()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                window.Show();
                NativeMethods.SendMessage(window.Handle, WM_DWMCOMPOSITIONCHANGED, 0, 0);
                // 回调仍在队列、窗口已关：HwndSource 已摘，重放跳过且不崩
                window.Close();
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            });
        }

        // 标题栏带（避开四周边框与右侧三键按钮区）平均亮度：垂直取客户区
        // 顶边（= 标题栏下缘）与系统边框厚度之间的中间带，水平取窗口中线
        // 到按钮区左侧（标题为空，中段无文字）
        private static double TitleBarLuma(nint hwnd, byte[] pixels, int width)
        {
            NativeMethods.GetWindowRect(hwnd, out RECT win);
            NativeMethods.GetClientRect(hwnd, out RECT client);
            var topLeft = new POINT { X = client.left, Y = client.top };
            NativeMethods.ClientToScreen(hwnd, ref topLeft);
            int captionBottom = topLeft.Y - win.top; // 标题栏下缘相对窗口顶（物理像素）

            uint dpi = NativeMethods.GetDpiForWindow(hwnd);
            int frameY = Math.Max(1,
                NativeMethods.GetSystemMetricsForDpi(SM_CYSIZEFRAME, dpi)
                + NativeMethods.GetSystemMetricsForDpi(SM_CXPADDEDBORDER, dpi));
            int y0 = frameY + (captionBottom - frameY) / 4;
            int y1 = captionBottom - (captionBottom - frameY) / 4;
            int x0 = width / 2;
            int x1 = width - (int)(150 * dpi / 96.0); // 右侧 caption 按钮区约 138 DIP

            double sum = 0;
            int count = 0;
            for (int y = y0; y < y1; y++)
            {
                for (int x = x0; x < x1; x++)
                {
                    int i = (y * width + x) * 4;
                    sum += 0.114 * pixels[i] + 0.587 * pixels[i + 1] + 0.299 * pixels[i + 2];
                    count++;
                }
            }
            Assert.True(count > 0, "标题栏取样区为空");
            return sum / count;
        }
    }
}
