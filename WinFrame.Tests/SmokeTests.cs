using System.Reflection;
using Xunit;

namespace WinFrame.Tests
{
    public class SmokeTests
    {
        [Fact]
        public void WinFrame_assembly_loads()
        {
            var assembly = Assembly.Load("WinFrame");
            Assert.Equal("WinFrame", assembly.GetName().Name);
        }
    }
}
