using System;
using System.Collections.Generic;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>窗口类型 smoke：类型可用、基座消息钩子链通。</summary>
    public class WindowTypesTests
    {
        private sealed class TestSystemWindow : SystemWindow
        {
            internal readonly List<int> SeenMessages = new List<int>();

            protected override IntPtr OnWndProc(int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
            {
                SeenMessages.Add(msg);
                return IntPtr.Zero;
            }
        }

        [Fact]
        public void System_window_smoke()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                window.Close();
            });
        }

        [Fact]
        public void OnWndProc_hook_reaches_subclass()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestSystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    // Show 期间与之后基座管线必有消息流过（WM_SIZE 等），
                    // 派生类收到即证明钩子链通
                    Assert.NotEmpty(window.SeenMessages);
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
