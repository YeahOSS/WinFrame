using System;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>WindowBase 时序契约：OnHandleReady 先于 DWM 状态采集，消息经 OnWndProc 主干。</summary>
    public class WindowBasePipelineTests
    {
        private sealed class ProbeWindow : SystemWindow
        {
            public bool DwmSeenDuringHandleReady;
            public bool HandleReadySawHwnd;
            public int WndProcMessageCount;

            protected override void OnHandleReady()
            {
                HandleReadySawHwnd = Handle != 0;
                DwmSeenDuringHandleReady = IsDwmEnabled;
            }

            protected override IntPtr OnWndProc(int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
            {
                WndProcMessageCount++;
                return IntPtr.Zero;
            }
        }

        [Fact]
        public void HandleReady_runs_with_hwnd_before_dwm_state_collected()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ProbeWindow();
                window.Show();
                try
                {
                    Assert.True(window.HandleReadySawHwnd);
                    Assert.False(window.DwmSeenDuringHandleReady);
                    Assert.True(window.IsDwmEnabled);   // Show 返回后基座已采集
                    Assert.True(window.WndProcMessageCount > 0);   // 主干有消息流过
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
