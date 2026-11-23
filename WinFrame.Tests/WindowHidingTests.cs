using WinFrame.Interop;
using WinFrame.Native;
using static WinFrame.Interop.NativeConstants;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>隐藏与捕获保护：DWM Cloak / WDA 的读写、XAML 预设补偿、旧系统降级与正交性。</summary>
    public class WindowHidingTests
    {
        private sealed class TestWindow : SystemWindow
        {
        }

        private static int CloakedState(WindowBase window)
        {
            int state;
            Assert.True(DwmWindow.TryGetCloaked(window.Handle, out state));
            return state;
        }

        private static uint Affinity(WindowBase window)
        {
            uint value;
            Assert.True(DisplayAffinity.TryGet(window.Handle, out value));
            return value;
        }

        [Fact]
        public void Defaults_are_off()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow();
                try
                {
                    Assert.False(window.IsDwmCloaked);
                    Assert.Equal(CaptureProtectionMode.None, window.CaptureProtection);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Cloak_toggles_dwm_state_without_touching_window_visibility()
        {
            StaTestRunner.Run(() =>
            {
                if (!DwmWindow.IsCompositionEnabled() || OsInfo.BuildNumber < 9200) return;

                var window = new TestWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    Assert.Equal(0, CloakedState(window) & DWM_CLOAKED_APP);
                    int exStyleBefore = (int)NativeMethods.GetWindowLongPtr(
                        window.Handle, GWL_EXSTYLE);

                    window.IsDwmCloaked = true;
                    Assert.NotEqual(0, CloakedState(window) & DWM_CLOAKED_APP);
                    Assert.True(window.IsVisible);   // 可见位不动，窗口仍可交互
                    // Shell 列表归 ShowInAltTab：Cloak 不碰 TOOLWINDOW/APPWINDOW
                    int exStyleAfter = (int)NativeMethods.GetWindowLongPtr(
                        window.Handle, GWL_EXSTYLE);
                    Assert.Equal(
                        exStyleBefore & (WS_EX_TOOLWINDOW | WS_EX_APPWINDOW),
                        exStyleAfter & (WS_EX_TOOLWINDOW | WS_EX_APPWINDOW));

                    window.IsDwmCloaked = false;
                    Assert.Equal(0, CloakedState(window) & DWM_CLOAKED_APP);
                    Assert.True(window.IsVisible);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Cloak_preset_before_show_applies_on_handle_ready()
        {
            // XAML 预设：属性变更回调在句柄就绪前早退，句柄就绪时补偿应用
            StaTestRunner.Run(() =>
            {
                if (!DwmWindow.IsCompositionEnabled() || OsInfo.BuildNumber < 9200) return;

                var window = new TestWindow { Width = 300, Height = 200, IsDwmCloaked = true };
                window.Show();
                try
                {
                    Assert.NotEqual(0, CloakedState(window) & DWM_CLOAKED_APP);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Capture_protection_maps_to_display_affinity()
        {
            StaTestRunner.Run(() =>
            {
                if (!DwmWindow.IsCompositionEnabled() || OsInfo.BuildNumber < 6000) return;

                var window = new TestWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    Assert.Equal(WDA_NONE, Affinity(window));

                    window.CaptureProtection = CaptureProtectionMode.Monitor;
                    Assert.Equal(WDA_MONITOR, Affinity(window));

                    // 旧系统由本库显式降级；与官方「旧系统按 Monitor 处理」一致。
                    // 这里同时覆盖 Monitor→Exclude 的非 None 模式切换（内部先置
                    // None 再应用），读回应为目标值
                    window.CaptureProtection = CaptureProtectionMode.ExcludeFromCapture;
                    Assert.Equal(
                        OsInfo.BuildNumber >= 19041 ? WDA_EXCLUDEFROMCAPTURE : WDA_MONITOR,
                        Affinity(window));

                    window.CaptureProtection = CaptureProtectionMode.None;
                    Assert.Equal(WDA_NONE, Affinity(window));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Capture_protection_preset_before_show_applies_on_handle_ready()
        {
            StaTestRunner.Run(() =>
            {
                if (!DwmWindow.IsCompositionEnabled() || OsInfo.BuildNumber < 6000) return;

                var window = new TestWindow
                {
                    Width = 300,
                    Height = 200,
                    CaptureProtection = CaptureProtectionMode.Monitor,
                };
                window.Show();
                try
                {
                    Assert.Equal(WDA_MONITOR, Affinity(window));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Exclude_from_capture_degrades_to_monitor_before_19041()
        {
            // 纯逻辑：不依赖当前系统版本
            Assert.Equal(WDA_EXCLUDEFROMCAPTURE,
                DisplayAffinity.Normalize(WDA_EXCLUDEFROMCAPTURE, 19041));
            Assert.Equal(WDA_MONITOR,
                DisplayAffinity.Normalize(WDA_EXCLUDEFROMCAPTURE, 19040));
            Assert.Equal(WDA_MONITOR,
                DisplayAffinity.Normalize(WDA_MONITOR, 19040));
            Assert.Equal(WDA_NONE,
                DisplayAffinity.Normalize(WDA_NONE, 19040));
        }

        [Fact]
        public void Cloak_and_capture_protection_are_independent()
        {
            StaTestRunner.Run(() =>
            {
                if (!DwmWindow.IsCompositionEnabled() || OsInfo.BuildNumber < 9200) return;

                var window = new TestWindow
                {
                    Width = 300,
                    Height = 200,
                    IsDwmCloaked = true,
                    CaptureProtection = CaptureProtectionMode.Monitor,
                };
                window.Show();
                try
                {
                    Assert.NotEqual(0, CloakedState(window) & DWM_CLOAKED_APP);
                    Assert.Equal(WDA_MONITOR, Affinity(window));

                    // 解锁 Cloak 不影响 WDA（互不代劳）
                    window.IsDwmCloaked = false;
                    Assert.Equal(0, CloakedState(window) & DWM_CLOAKED_APP);
                    Assert.Equal(WDA_MONITOR, Affinity(window));
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
