using WinFrame.Interop;
using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// UIPI 消息放行封装：版本分档纯逻辑 + 当前系统真实窗口放行。
    /// </summary>
    public class WindowMessageFilterTests
    {
        // 期望值用 int 传：xUnit 的公开测试方法签名不能出现 internal 枚举类型
        [Theory]
        [InlineData(0u, 0)]      // Skip
        [InlineData(5999u, 0)]   // Skip
        [InlineData(6000u, 1)]   // ProcessGlobal
        [InlineData(7599u, 1)]   // ProcessGlobal
        [InlineData(7600u, 2)]   // PerWindow
        [InlineData(26100u, 2)]  // PerWindow
        public void Policy_follows_build_number(uint build, int expected)
        {
            Assert.Equal((MessageFilterPolicy)expected, WindowMessageFilter.GetPolicy(build));
        }

        [Fact]
        public void Allow_succeeds_on_real_window()
        {
            // 测试环境均为 Win7+：窗口级放行应成功（Snap 浮窗同路径）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    Assert.True(WindowMessageFilter.Allow(
                        window.Handle, NativeConstants.WM_GETTITLEBARINFOEX));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Revoke_succeeds_after_allow()
        {
            // 系统无过滤状态查询接口：只验证撤销调用路径成功
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    Assert.True(WindowMessageFilter.Allow(
                        window.Handle, NativeConstants.WM_GETTITLEBARINFOEX));
                    Assert.True(WindowMessageFilter.Revoke(
                        window.Handle, NativeConstants.WM_GETTITLEBARINFOEX));
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
