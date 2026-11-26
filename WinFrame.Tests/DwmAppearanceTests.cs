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
        public void DwmUseDarkMode_defaults_to_false()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow();
                Assert.False(window.DwmUseDarkMode);
            });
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
    }
}
