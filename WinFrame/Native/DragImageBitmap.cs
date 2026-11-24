using System;
using System.Runtime.InteropServices;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>拖放图像位图：BGRA 像素 → CreateDIBSection 的 32bpp DIB。</summary>
    internal static class DragImageBitmap
    {
        /// <summary>
        /// 创建 HBITMAP（失败返回 0）。成功返回的句柄交给
        /// IDragSourceHelper.InitializeFromBitmap 后所有权转移：helper
        /// 成功接管则不再删除，失败才由调用方 DeleteObject。
        /// </summary>
        internal static nint Create(int width, int height, byte[] bgraPixels)
        {
            if (width <= 0 || height <= 0 || bgraPixels == null) return 0;

            int required = width * 4 * height;
            if (required <= 0 || bgraPixels.Length < required) return 0;

            var header = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER)),
                biWidth = width,
                // 负高度 = 自上而下存储，与 WPF CopyPixels 的行序一致
                biHeight = -height,
                biPlanes = 1,
                biBitCount = 32,
                biCompression = NativeConstants.BI_RGB,
            };

            nint bits;
            nint hbmp = NativeMethods.CreateDIBSection(
                0, ref header, NativeConstants.DIB_RGB_COLORS, out bits, 0, 0);
            if (hbmp == 0) return 0;

            try
            {
                Marshal.Copy(bgraPixels, 0, bits, required);
                return hbmp;
            }
            catch (Exception)
            {
                NativeMethods.DeleteObject(hbmp);
                return 0;
            }
        }
    }
}
