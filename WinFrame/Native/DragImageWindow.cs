using System;
using System.Runtime.InteropServices;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>
    /// 拖放图像的 layered 顶层窗口：Shell 分层拖放窗口不可用时的顶替，
    /// 与 Shell 的拖放窗口同构——图像由独立窗口绘制、指针仍是系统光标，
    /// 两者不合成，光标的阴影/抗锯齿/热点全部由系统负责。
    /// 借用系统预定义窗口类 STATIC（不注册自有窗口类——拖放期间窗口
    /// 不需要处理任何消息）；扩展样式：NOACTIVATE 不抢焦点、TRANSPARENT
    /// 鼠标命中穿透（目标端判定不受图像遮挡）、TOOLWINDOW 不进 Alt+Tab、
    /// TOPMOST 置顶。
    /// </summary>
    internal sealed class DragImageWindow : IDisposable
    {
        // 系统预定义窗口类：WS_EX_LAYERED + UpdateLayeredWindow 与窗口类
        // 无关，任何窗口都能当 layered surface，无需自定义窗口过程
        private const string WindowClassName = "STATIC";

        private nint _hwnd;
        private nint _memDC;
        private nint _bitmap;
        private nint _oldBitmap;
        private int _width;
        private int _height;
        private byte _opacity;
        private bool _shown;

        private DragImageWindow()
        {
        }

        /// <summary>
        /// 创建并设置内容的图像窗口（隐藏）；失败返回 null（调用方退回
        /// 无图像、仅光标）。opacityPercent 是图像整体不透明度（系统
        /// 混合时再乘在 per-pixel alpha 上），箭头等系统光标不参与。
        /// </summary>
        internal static DragImageWindow TryCreate(int width, int height,
            byte[] bgraPixels, int opacityPercent)
        {
            if (width <= 0 || height <= 0 || bgraPixels == null) return null;
            int required = width * 4 * height;
            if (required <= 0 || bgraPixels.Length < required) return null;

            uint exStyle = unchecked((uint)(
                NativeConstants.WS_EX_LAYERED
                | NativeConstants.WS_EX_TOOLWINDOW
                | NativeConstants.WS_EX_NOACTIVATE
                | NativeConstants.WS_EX_TRANSPARENT
                | NativeConstants.WS_EX_TOPMOST));
            // 系统类窗口 hInstance 传 0；无父窗口、无菜单
            nint hwnd = NativeMethods.CreateWindowEx(exStyle, WindowClassName, null,
                unchecked((uint)NativeConstants.WS_POPUP),
                0, 0, 0, 0, 0, 0, 0, 0);
            if (hwnd == 0) return null;

            var window = new DragImageWindow { _hwnd = hwnd };
            if (!window.SetImage(width, height, bgraPixels, opacityPercent))
            {
                window.Dispose();
                return null;
            }
            return window;
        }

        /// <summary>
        /// 移动到屏幕坐标（物理像素，图像左上角）；首次调用时显示窗口并
        /// 进入顶层带。失败静默（图层未更新，下次重试）。
        /// </summary>
        internal void MoveTo(int x, int y)
        {
            if (_hwnd == 0 || _memDC == 0) return;

            var destination = new POINT { X = x, Y = y };
            var size = new SIZE { cx = _width, cy = _height };
            var source = new POINT { X = 0, Y = 0 };
            var blend = new BLENDFUNCTION
            {
                BlendOp = NativeConstants.AC_SRC_OVER,
                SourceConstantAlpha = _opacity,
                AlphaFormat = NativeConstants.AC_SRC_ALPHA,
            };
            bool updated = NativeMethods.UpdateLayeredWindow(_hwnd, 0,
                ref destination, ref size, _memDC, ref source, 0, ref blend,
                NativeConstants.ULW_ALPHA);
            if (!updated) return;

            if (!_shown)
            {
                NativeMethods.SetWindowPos(_hwnd, NativeConstants.HWND_TOPMOST,
                    x, y, 0, 0,
                    NativeConstants.SWP_NOSIZE | NativeConstants.SWP_NOACTIVATE
                        | NativeConstants.SWP_SHOWWINDOW);
                _shown = true;
            }
        }

        /// <summary>隐藏（Shell 图像恢复显示后不再需要兜底）。</summary>
        internal void Hide()
        {
            if (_hwnd == 0 || !_shown) return;
            NativeMethods.SetWindowPos(_hwnd, 0, 0, 0, 0, 0,
                NativeConstants.SWP_NOMOVE | NativeConstants.SWP_NOSIZE
                    | NativeConstants.SWP_NOZORDER | NativeConstants.SWP_NOACTIVATE
                    | NativeConstants.SWP_HIDEWINDOW);
            _shown = false;
        }

        public void Dispose()
        {
            if (_hwnd != 0)
            {
                NativeMethods.DestroyWindow(_hwnd);
                _hwnd = 0;
            }
            if (_memDC != 0)
            {
                if (_bitmap != 0) NativeMethods.SelectObject(_memDC, _oldBitmap);
                NativeMethods.DeleteDC(_memDC);
                _memDC = 0;
            }
            if (_bitmap != 0)
            {
                NativeMethods.DeleteObject(_bitmap);
                _bitmap = 0;
            }
        }

        private bool SetImage(int width, int height, byte[] bgraPixels, int opacityPercent)
        {
            if (opacityPercent < 0) opacityPercent = 0;
            if (opacityPercent > 100) opacityPercent = 100;
            _opacity = (byte)Math.Round(opacityPercent * 255.0 / 100.0);

            // UpdateLayeredWindow 的 AC_SRC_ALPHA 要求预乘 alpha
            int length = width * 4 * height;
            var premultiplied = new byte[length];
            for (int i = 0; i < length; i += 4)
            {
                int alpha = bgraPixels[i + 3];
                premultiplied[i + 3] = (byte)alpha;
                if (alpha == 0) continue;
                premultiplied[i] = (byte)(bgraPixels[i] * alpha / 255);
                premultiplied[i + 1] = (byte)(bgraPixels[i + 1] * alpha / 255);
                premultiplied[i + 2] = (byte)(bgraPixels[i + 2] * alpha / 255);
            }

            var header = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER)),
                biWidth = width,
                // 负高度 = 自上而下存储，与 DragImage 的行序一致
                biHeight = -height,
                biPlanes = 1,
                biBitCount = 32,
                biCompression = NativeConstants.BI_RGB,
            };

            nint bits;
            nint bitmap = NativeMethods.CreateDIBSection(
                0, ref header, NativeConstants.DIB_RGB_COLORS, out bits, 0, 0);
            if (bitmap == 0) return false;

            nint memDC = NativeMethods.CreateCompatibleDC(0);
            if (memDC == 0)
            {
                NativeMethods.DeleteObject(bitmap);
                return false;
            }

            nint oldBitmap = NativeMethods.SelectObject(memDC, bitmap);
            try
            {
                Marshal.Copy(premultiplied, 0, bits, length);
            }
            catch (Exception)
            {
                NativeMethods.SelectObject(memDC, oldBitmap);
                NativeMethods.DeleteDC(memDC);
                NativeMethods.DeleteObject(bitmap);
                return false;
            }

            _memDC = memDC;
            _bitmap = bitmap;
            _oldBitmap = oldBitmap;
            _width = width;
            _height = height;
            return true;
        }
    }
}
