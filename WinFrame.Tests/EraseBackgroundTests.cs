using System.Windows.Media;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>纯色快路径取色：仅整体不透明的 SolidColorBrush 命中。</summary>
    public class EraseBackgroundTests
    {
        private static readonly Color Dark = Color.FromRgb(0x20, 0x20, 0x20);

        [Fact]
        public void Opaque_solid_brush_resolves()
        {
            var ok = WindowBase.TryResolveOpaqueColor(new SolidColorBrush(Dark), out var color);
            Assert.True(ok);
            Assert.Equal(Dark, color);
        }

        [Fact]
        public void Transparent_color_rejected()
        {
            Assert.False(WindowBase.TryResolveOpaqueColor(
                new SolidColorBrush(Color.FromArgb(0x7F, 0, 0, 0)), out _));
        }

        [Fact]
        public void Semi_transparent_brush_opacity_rejected()
        {
            Assert.False(WindowBase.TryResolveOpaqueColor(
                new SolidColorBrush(Dark) { Opacity = 0.5 }, out _));
        }

        [Fact]
        public void Non_solid_brush_falls_off_fast_path()
        {
            Assert.False(WindowBase.TryResolveOpaqueColor(new LinearGradientBrush(), out _));
        }
    }
}
