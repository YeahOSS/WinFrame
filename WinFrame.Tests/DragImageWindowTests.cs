using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// 拖放兜底图像：layered 图像窗口的创建、移动、隐藏与释放；
    /// 光标始终是 WPF/系统光标（Cursors.Arrow/No），不在这里构造。
    /// </summary>
    public class DragImageWindowTests
    {
        [Fact]
        public void Drag_image_window_shows_and_moves()
        {
            StaTestRunner.Run(() =>
            {
                using (DragImageWindow window =
                    DragImageWindow.TryCreate(8, 8, CreatePixels(8, 8), 75))
                {
                    Assert.NotNull(window);
                    window.MoveTo(10, 10);
                    window.MoveTo(20, 20);
                    window.Hide();
                }
            });
        }

        [Fact]
        public void Drag_image_window_rejects_degenerate_input()
        {
            Assert.Null(DragImageWindow.TryCreate(0, 8, new byte[0], 75));
            Assert.Null(DragImageWindow.TryCreate(8, 8, new byte[4], 75));
            Assert.Null(DragImageWindow.TryCreate(8, 8, null, 75));
        }

        private static byte[] CreatePixels(int width, int height)
        {
            var pixels = new byte[width * height * 4];
            for (int i = 0; i < pixels.Length; i += 4)
            {
                pixels[i] = 0x30;      // B
                pixels[i + 1] = 0x60;  // G
                pixels[i + 2] = 0xC0;  // R
                pixels[i + 3] = 0xFF;  // A
            }
            return pixels;
        }
    }
}
