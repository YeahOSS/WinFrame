using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// 提权状态查询：缓存值与实时查询一致（测试环境通常是非提权/提权均可，
    /// 不断言具体值，只验证查询路径与缓存语义）。
    /// </summary>
    public class ProcessElevationTests
    {
        [Fact]
        public void Cached_value_matches_direct_query()
        {
            Assert.Equal(ProcessElevation.IsElevated, ProcessElevation.QueryIsElevated());
        }
    }
}
