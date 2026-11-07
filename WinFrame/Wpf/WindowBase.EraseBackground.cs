using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    // 启动白屏闪：HWND 创建到 WPF 首帧落地之间，系统按类背景把客户区刷白——
    // 深色/图像背景下这帧白闪最刺眼。拦截 WM_ERASEBKGND 改用窗口背景擦除即无感：
    // 不透明纯色走 FillRect 快路径；其余不透明 Brush（渐变/图像）渲染成缓存
    // 位图后回贴。半透明背景不干预。
    // resize 期间擦除同样参与：新增条带必须画（否则露白）；但全客户区擦除
    // 请求认领不画——真画会让整窗闪一次背景色，旧帧本可留到 WPF 新帧落地。
    // resize 边缘的其余闪烁是 DWM 帧同步问题，不属本处理。
    public abstract partial class WindowBase
    {
        /// <summary>
        /// 启动/擦除期填充刷。为 null 时使用 <see cref="Window.Background"/>；
        /// 刷子半透明时不干预擦除。
        /// </summary>
        public static readonly DependencyProperty EraseBackgroundBrushProperty =
            DependencyProperty.Register(
                nameof(EraseBackgroundBrush),
                typeof(Brush),
                typeof(WindowBase),
                new PropertyMetadata(null));

        public Brush EraseBackgroundBrush
        {
            get => (Brush)GetValue(EraseBackgroundBrushProperty);
            set => SetValue(EraseBackgroundBrushProperty, value);
        }

        private nint _eraseBitmap;        // 非纯色路径的缓存位图
        private int _eraseBitmapWidth;
        private int _eraseBitmapHeight;
        private Brush _eraseBitmapSource; // 位图对应的 Brush 实例，变更即重渲染

        private IntPtr HandleEraseBkgnd(IntPtr wParam, ref bool handled)
        {
            var brush = EraseBackgroundBrush ?? Background;
            if (brush == null || brush.Opacity < 1.0)
                return IntPtr.Zero;

            RECT clip = GetClipOrClientRect(wParam);

            // 拖拽期间的全客户区擦除请求：认领但不画。旧帧内容仍在，
            // 真画上去会让整个窗口闪一次背景色（GDI 绘制被 DWM 合成呈现）；
            // 只绘制新增的边缘条带（部分区域 clip）。拖拽之外（启动等）
            // 全量擦除必须真画——那时表面还是类背景刷的白
            // 拖拽中=SizeMoveState 非 None（单一状态源，不另存标志位）
            if (SizeMoveState != SizeMoveState.None && CoversClientArea(in clip))
            {
                handled = true;
                return (IntPtr)1;
            }

            bool erased = TryResolveOpaqueColor(brush, out var color)
                ? FillEraseRect(wParam, in clip, color)
                : BlitEraseBitmap(wParam, brush, in clip);
            if (!erased)
                return IntPtr.Zero;
            handled = true;
            return (IntPtr)1;
        }

        // clip 覆盖整个客户区即视为全窗口擦除
        private bool CoversClientArea(in RECT clip)
        {
            RECT cr = GetClientRect();
            return clip.left <= cr.left && clip.top <= cr.top
                && clip.right >= cr.right && clip.bottom >= cr.bottom;
        }

        // 纯色快路径取色（internal 供测试）：仅整体不透明的 SolidColorBrush
        internal static bool TryResolveOpaqueColor(Brush brush, out Color color)
        {
            if (brush is SolidColorBrush solid
                && solid.Opacity >= 1.0
                && solid.Color.A == byte.MaxValue)
            {
                color = solid.Color;
                return true;
            }
            color = default;
            return false;
        }

        private bool FillEraseRect(IntPtr hdc, in RECT clip, Color color)
        {
            var hBrush = NativeMethods.CreateSolidBrush(ToColorRef(color));
            if (hBrush == 0)
                return false;
            NativeMethods.FillRect(hdc, in clip, hBrush);
            NativeMethods.DeleteObject(hBrush);
            return true;
        }

        // 非纯色路径：把 Brush 渲染为 GDI 位图缓存后回贴。缓存键含客户区尺寸，
        // 但拖拽期间尺寸逐帧变化——逐帧重渲染太贵，先 StretchBlt 旧位图过渡，
        // 拖拽结束后的首个擦除再渲染精确尺寸
        private bool BlitEraseBitmap(IntPtr hdc, Brush brush, in RECT clip)
        {
            NativeMethods.GetClientRect(_hwnd, out RECT cr);
            int width = cr.right - cr.left;
            int height = cr.bottom - cr.top;
            if (width <= 0 || height <= 0)
                return false;

            bool sameSource = _eraseBitmap != 0 && ReferenceEquals(_eraseBitmapSource, brush);
            bool exact = sameSource && _eraseBitmapWidth == width && _eraseBitmapHeight == height;
            bool stretch = !exact && sameSource && SizeMoveState != SizeMoveState.None;

            if (!exact && !stretch)
            {
                ReleaseEraseBitmap();
                _eraseBitmap = CreateEraseBitmap(brush, width, height);
                if (_eraseBitmap == 0)
                    return false;
                _eraseBitmapWidth = width;
                _eraseBitmapHeight = height;
                _eraseBitmapSource = brush;
            }

            int clipW = clip.right - clip.left;
            int clipH = clip.bottom - clip.top;
            if (clipW <= 0 || clipH <= 0)
                return true;

            var memDC = NativeMethods.CreateCompatibleDC(hdc);
            if (memDC == 0)
                return false;
            var old = NativeMethods.SelectObject(memDC, _eraseBitmap);
            if (exact)
            {
                NativeMethods.BitBlt(hdc, clip.left, clip.top, clipW, clipH,
                    memDC, clip.left, clip.top, SRCCOPY);
            }
            else
            {
                // 拉伸过渡：默认 BLACKONWHITE 会抖动，COLORONCOLOR 直接丢行
                NativeMethods.SetStretchBltMode(hdc, COLORONCOLOR);
                NativeMethods.StretchBlt(hdc, clip.left, clip.top, clipW, clipH, memDC,
                    clip.left * _eraseBitmapWidth / width,
                    clip.top * _eraseBitmapHeight / height,
                    clipW * _eraseBitmapWidth / width,
                    clipH * _eraseBitmapHeight / height,
                    SRCCOPY);
            }
            NativeMethods.SelectObject(memDC, old);
            NativeMethods.DeleteDC(memDC);
            return true;
        }

        // 只擦更新区域：resize 时更新区域只是一条薄边，全客户区填充/回贴是浪费
        private RECT GetClipOrClientRect(IntPtr hdc)
        {
            return NativeMethods.GetClipBox(hdc, out RECT clip) != 0
                ? clip
                : GetClientRect();
        }

        private RECT GetClientRect()
        {
            NativeMethods.GetClientRect(_hwnd, out RECT cr);
            return cr;
        }

        // 把 Brush 按客户区物理像素渲染为 GDI 位图：画刷按 DIP 绘制，
        // 经 TransformToDevice 换算，保证渐变/图像与 WPF 首帧同刻度
        private nint CreateEraseBitmap(Brush brush, int width, int height)
        {
            var toDevice = HwndSource.FromHwnd(_hwnd)?.CompositionTarget?.TransformToDevice
                ?? Matrix.Identity;

            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
                dc.DrawRectangle(brush, null,
                    new Rect(0, 0, width / toDevice.M11, height / toDevice.M22));

            var rtb = new RenderTargetBitmap(
                width, height, 96 * toDevice.M11, 96 * toDevice.M22, PixelFormats.Pbgra32);
            rtb.Render(visual);

            int stride = width * 4;
            var pixels = new byte[stride * height];
            rtb.CopyPixels(pixels, stride, 0);

            var bih = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER)),
                biWidth = width,
                biHeight = -height, // 负值 = 自上而下，与 CopyPixels 行序一致
                biPlanes = 1,
                biBitCount = 32,
                biCompression = BI_RGB,
            };
            var hBitmap = NativeMethods.CreateDIBSection(
                IntPtr.Zero, ref bih, DIB_RGB_COLORS, out var bits, IntPtr.Zero, 0);
            if (hBitmap == 0)
                return 0;
            Marshal.Copy(pixels, 0, bits, pixels.Length);
            return hBitmap;
        }

        private void ReleaseEraseBitmap()
        {
            if (_eraseBitmap != 0)
            {
                NativeMethods.DeleteObject(_eraseBitmap);
                _eraseBitmap = 0;
            }
            _eraseBitmapSource = null;
        }

        private protected static uint ToColorRef(Color c) => (uint)(c.B << 16 | c.G << 8 | c.R);
    }
}
