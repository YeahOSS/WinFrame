using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using WinFrame.Interop;
using WinFrame.Native;

namespace WinFrame.Tests
{
    /// <summary>窗口合成帧抓取（PrintWindow 全内容模式，走 DWM 合成路径）。</summary>
    internal static class PixelCapture
    {
        // PrintWindow 全内容模式（Win8.1+，走 DWM 合成路径才抓得到 WPF 内容；
        // 库自身不用它，测试本地声明）
        private const uint PW_RENDERFULLCONTENT = 0x00000002;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PrintWindow(nint hwnd, nint hdcBlt, uint nFlags);

        // 排一个 300ms 的 Dispatcher 帧：WPF 渲染与 DWM 合成落地（抓帧前/发消息后）
        internal static void PumpForRender()
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Normal,
                (s, e) => frame.Continue = false, Dispatcher.CurrentDispatcher);
            timer.Start();
            Dispatcher.PushFrame(frame);
            timer.Stop();
        }

        // 抓窗口合成帧（BGRA 字节，top-down）；失败返回空数组
        internal static byte[] Capture(nint hwnd, out int width)
        {
            NativeMethods.GetWindowRect(hwnd, out RECT rect);
            width = rect.right - rect.left;
            int height = rect.bottom - rect.top;
            if (width <= 0 || height <= 0) return Array.Empty<byte>();

            var info = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER)),
                biWidth = width,
                biHeight = -height, // 负值 = top-down，行序与屏幕一致
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0, // BI_RGB
            };
            nint hdc = NativeMethods.CreateCompatibleDC(0);
            nint hBitmap = NativeMethods.CreateDIBSection(hdc, ref info, 0, out nint bits, 0, 0);
            nint hOld = NativeMethods.SelectObject(hdc, hBitmap);
            try
            {
                if (hBitmap == 0 || !PrintWindow(hwnd, hdc, PW_RENDERFULLCONTENT))
                    return Array.Empty<byte>();
                var pixels = new byte[width * height * 4];
                Marshal.Copy(bits, pixels, 0, pixels.Length);
                return pixels;
            }
            finally
            {
                if (hOld != 0) NativeMethods.SelectObject(hdc, hOld);
                if (hBitmap != 0) NativeMethods.DeleteObject(hBitmap);
                NativeMethods.DeleteDC(hdc);
            }
        }
    }
}
