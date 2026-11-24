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
            Assert.True(OsInfo.IsWin10OrNewer, $"build={OsInfo.BuildNumber}");
        }

        [Fact]
        public void Win11_flag_matches_build_number()
        {
            Assert.Equal(OsInfo.BuildNumber >= OsInfo.Win11Build, OsInfo.IsWin11OrNewer);
        }

        [Fact]
        public void Build_thresholds_are_ordered()
        {
            // 分界表按时间递增，防止新增/改动时写反
            Assert.True(OsInfo.VistaBuild < OsInfo.Win7Build);
            Assert.True(OsInfo.Win7Build < OsInfo.Win8Build);
            Assert.True(OsInfo.Win8Build < OsInfo.Win10Build);
            Assert.True(OsInfo.Win10Build < OsInfo.Win10_1809Build);
            Assert.True(OsInfo.Win10_1809Build < OsInfo.Win10_1903Build);
            Assert.True(OsInfo.Win10_1903Build < OsInfo.Win10_2004Build);
            Assert.True(OsInfo.Win10_2004Build < OsInfo.Win11Build);
            Assert.True(OsInfo.Win11Build < OsInfo.Win11_22H2Build);
        }

        [Fact]
        public void Dwm_composition_enabled_on_desktop_session()
        {
            Assert.True(DwmWindow.IsCompositionEnabled());
        }
    }
}
