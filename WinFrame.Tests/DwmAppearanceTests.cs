using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>DWM 深色标题栏：DwmUseDarkMode 默认值、启动应用、运行时切换（读回 DWM 属性验证）。</summary>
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
    }
}
