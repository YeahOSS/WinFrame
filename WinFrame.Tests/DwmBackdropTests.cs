using WinFrame.Interop;
using WinFrame.Native;
using static WinFrame.Interop.NativeConstants;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>背景材质：默认值、运行时切换读回（Win11 22H2+）、IsBackdropActive。</summary>
    public class DwmBackdropTests
    {
        private sealed class TestWindow : SystemWindow
        {
        }

        [Fact]
        public void DwmBackdropType_defaults_to_Auto()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow();
                Assert.Equal(DwmBackdrop.Auto, window.DwmBackdropType);
                Assert.True(window.DwmExtendFrameToClient);
                Assert.False(window.KeepActiveVisuals);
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
                    int value;
                    if (!DwmWindow.TryGetBackdrop(window.Handle, out value))
                        return; // 22H2 之前：属性不存在，静默跳过路径

                    window.DwmBackdropType = DwmBackdrop.Mica;
                    Assert.True(DwmWindow.TryGetBackdrop(window.Handle, out value));
                    Assert.Equal(DWMSBT_MAINWINDOW, value);
                    Assert.True(window.IsBackdropActive);

                    window.DwmBackdropType = DwmBackdrop.None;
                    Assert.True(DwmWindow.TryGetBackdrop(window.Handle, out value));
                    Assert.Equal(DWMSBT_NONE, value);
                    Assert.False(window.IsBackdropActive);
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
