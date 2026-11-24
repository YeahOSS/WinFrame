using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// 拖放图像快照：Bgra32 非预乘输出、预乘输入反算、源窗口 DPI 缩放。
    /// </summary>
    public class DragImageTests
    {
        [Fact]
        public void Renders_bitmap_1_to_1_without_presentation_source()
        {
            StaTestRunner.Run(() =>
            {
                byte[] pixels =
                {
                    10, 20, 30, 255,
                    40, 50, 60, 255,
                    70, 80, 90, 255,
                    100, 110, 120, 255,
                };
                var bitmap = BitmapSource.Create(
                    2, 2, 96, 96, PixelFormats.Bgra32, null, pixels, 8);

                DragImage image = DragImage.FromImageSource(bitmap, null);

                Assert.NotNull(image);
                Assert.Equal(2, image.PixelWidth);
                Assert.Equal(2, image.PixelHeight);
                Assert.Equal(1.0, image.ScaleX, 3);
                Assert.Equal(1.0, image.ScaleY, 3);
                // 不透明像素经 Pbgra32 往返应无变化
                Assert.Equal(pixels, image.BgraPixels);
            });
        }

        [Fact]
        public void Converts_premultiplied_alpha_to_straight()
        {
            StaTestRunner.Run(() =>
            {
                // Pbgra32：约 50% 透明度的红色（预乘值 128 ≈ 0.5 × 255）
                byte[] pixels = { 0, 0, 128, 128 };
                var bitmap = BitmapSource.Create(
                    1, 1, 96, 96, PixelFormats.Pbgra32, null, pixels, 4);

                DragImage image = DragImage.FromImageSource(bitmap, null);

                byte[] bgra = image.BgraPixels;
                Assert.Equal(128, bgra[3]);          // alpha 保留
                Assert.InRange(bgra[2], 250, 255);   // 红通道反算回 255
                Assert.Equal(0, bgra[0]);
                Assert.Equal(0, bgra[1]);
            });
        }

        [Fact]
        public void Applies_presentation_source_dpi_scale()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 120, Height = 120 };
                window.Show();
                try
                {
                    PresentationSource source = PresentationSource.FromVisual(window);
                    Assert.NotNull(source);
                    Matrix toDevice = source.CompositionTarget.TransformToDevice;

                    var visual = new DrawingVisual();
                    using (DrawingContext context = visual.RenderOpen())
                    {
                        context.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 4, 4));
                    }
                    var image = new DrawingImage(visual.Drawing);
                    image.Freeze();

                    DragImage dragImage = DragImage.FromImageSource(image, source);

                    Assert.NotNull(dragImage);
                    Assert.Equal((int)Math.Round(4 * toDevice.M11), dragImage.PixelWidth);
                    Assert.Equal((int)Math.Round(4 * toDevice.M22), dragImage.PixelHeight);
                    Assert.Equal(toDevice.M11, dragImage.ScaleX, 3);
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
