using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinFrame
{
    /// <summary>
    /// 拖放图像的物理像素快照：ImageSource 按源窗口 DPI 渲染为
    /// 非预乘 Bgra32（Shell 的 DragImageBits 要求 32bpp 非预乘）。
    /// </summary>
    internal sealed class DragImage
    {
        internal int PixelWidth { get; private set; }
        internal int PixelHeight { get; private set; }
        internal byte[] BgraPixels { get; private set; }
        // 物理像素 / DIP：偏移与默认位置换算用（拖放开始时刻固定，
        // 拖放过程中跨 DPI 显示器不重算——Shell 按图像像素尺寸显示）
        internal double ScaleX { get; private set; }
        internal double ScaleY { get; private set; }

        /// <summary>
        /// 渲染快照；source 无有效尺寸或结果越界返回 null（拖放无图像）。
        /// </summary>
        internal static DragImage FromImageSource(ImageSource source, PresentationSource presentationSource)
        {
            if (source == null) return null;
            if (source.Width <= 0 || source.Height <= 0) return null;

            double scaleX = 1.0;
            double scaleY = 1.0;
            if (presentationSource != null && presentationSource.CompositionTarget != null)
            {
                Matrix toDevice = presentationSource.CompositionTarget.TransformToDevice;
                if (toDevice.M11 > 0) scaleX = toDevice.M11;
                if (toDevice.M22 > 0) scaleY = toDevice.M22;
            }

            int pixelWidth = Math.Max(1, (int)Math.Round(source.Width * scaleX));
            int pixelHeight = Math.Max(1, (int)Math.Round(source.Height * scaleY));
            // 异常尺寸防呆（大于 4096 像素的图像不适合做拖放图标）
            if (pixelWidth > 4096 || pixelHeight > 4096) return null;

            var visual = new DrawingVisual();
            using (DrawingContext context = visual.RenderOpen())
            {
                // 直接画满像素画布：DIP 尺寸 × 屏幕缩放 = 物理像素，1:1
                context.DrawImage(source, new Rect(0, 0, pixelWidth, pixelHeight));
            }

            var bitmap = new RenderTargetBitmap(
                pixelWidth, pixelHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);

            byte[] pixels = new byte[pixelWidth * 4 * pixelHeight];
            // Pbgra32 → Bgra32：预乘输入在这里反算回非预乘
            var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
            converted.CopyPixels(pixels, pixelWidth * 4, 0);

            return new DragImage
            {
                PixelWidth = pixelWidth,
                PixelHeight = pixelHeight,
                BgraPixels = pixels,
                ScaleX = scaleX,
                ScaleY = scaleY,
            };
        }
    }
}
