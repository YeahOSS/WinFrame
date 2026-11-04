using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>DWM 窗口圆角：DwmCorner 默认值、启动应用、运行时切换（读回 attr 33 验证，Win11）。</summary>
    public class DwmCornerTests
    {
        private sealed class TestWindow : SystemWindow
        {
        }

        // 读回实际生效的圆角偏好；Win10 无此属性返回失败
        private static bool TryReadCorner(nint hwnd, out int value)
        {
            value = 0;
            return NativeMethods.DwmGetWindowAttribute(
                hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref value, sizeof(int)) >= 0;
        }

        [Fact]
        public void DwmCorner_defaults_to_Default()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow();
                Assert.Equal(DwmCornerPreference.Default, window.DwmCorner);
            });
        }

        [Fact]
        public void Set_before_show_applies_at_startup()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200, DwmCorner = DwmCornerPreference.Round };
                window.Show();
                try
                {
                    if (window.IsDwmEnabled && TryReadCorner(window.Handle, out int value))
                        Assert.Equal(DWMWCP_ROUND, value);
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
                    if (!window.IsDwmEnabled || !TryReadCorner(window.Handle, out _))
                        return; // 非 Win11：属性不存在，静默跳过路径

                    window.DwmCorner = DwmCornerPreference.DoNotRound;
                    Assert.True(TryReadCorner(window.Handle, out int value));
                    Assert.Equal(DWMWCP_DONOTROUND, value);

                    window.DwmCorner = DwmCornerPreference.RoundSmall;
                    Assert.True(TryReadCorner(window.Handle, out value));
                    Assert.Equal(DWMWCP_ROUNDSMALL, value);
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
