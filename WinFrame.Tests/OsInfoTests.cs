using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    public class OsInfoTests
    {
        [Fact]
        public void RtlGetVersion_returns_real_build_number()
        {
            // 开发机为 Win10+；RtlGetVersion 不受 manifest 影响，不可能返回 6.x 谎报值
            Assert.True(OsInfo.BuildNumber >= 10240, $"build={OsInfo.BuildNumber}");
        }

        [Fact]
        public void Win11_flag_matches_build_number()
        {
            Assert.Equal(OsInfo.BuildNumber >= 22000, OsInfo.IsWin11OrNewer);
        }

        [Fact]
        public void Dwm_composition_enabled_on_desktop_session()
        {
            Assert.True(DwmWindow.IsCompositionEnabled());
        }
    }
}
