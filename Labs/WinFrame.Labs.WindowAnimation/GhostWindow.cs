using System;

namespace WinFrame.Labs.WindowAnimation
{
    /// <summary>
    /// 幽灵窗：承载源窗口 DWM 缩略图的顶层分层窗，过渡期间代替真实窗口呈现。
    /// 每次设帧只改缩略图属性，像素一概不碰；源窗口以 cloaking 退出合成。
    ///
    /// 之所以不用位图（PrintWindow/WM_PRINTCLIENT）：WPF 客户区为 D3D 渲染，
    /// 位图路线取不到内容；缩略图取源在 DWM 合成器层面，材质、圆角、阴影都在。
    /// </summary>
    internal sealed class GhostWindow : IDisposable
    {
        private nint _hwnd;
        private nint _thumbnail;
        private nint _source;
        private bool _sourceCloaked;
        private NativeApi.RECT _sourceRect;

        private GhostWindow()
        {
        }

        internal int Width { get; private set; }

        internal int Height { get; private set; }

        /// <summary>建幽灵窗并注册缩略图（不上屏）。失败返回 null。</summary>
        internal static GhostWindow Attach(nint source)
        {
            NativeApi.RECT windowRect;
            if (source == 0 || !NativeApi.GetWindowRect(source, out windowRect))
                return null;

            // GetWindowRect 多含一圈不可见调整边框：几何取视觉边界，缩略图源
            // 再按两矩形偏移裁掉那圈（不裁则动画终态比真实窗口大一圈）
            NativeApi.RECT frameRect = windowRect;
            if (!NativeApi.TryGetExtendedFrameBounds(source, out frameRect))
                frameRect = windowRect;

            int width = frameRect.right - frameRect.left;
            int height = frameRect.bottom - frameRect.top;
            if (width <= 0 || height <= 0)
                return null;

            nint hwnd = NativeApi.CreateWindowExW(
                NativeApi.WS_EX_LAYERED | NativeApi.WS_EX_TOOLWINDOW | NativeApi.WS_EX_TOPMOST |
                NativeApi.WS_EX_NOACTIVATE | NativeApi.WS_EX_NOREDIRECTIONBITMAP,
                "STATIC", null, NativeApi.WS_POPUP,
                frameRect.left, frameRect.top, width, height,
                0, 0, 0, 0);
            if (hwnd == 0)
                return null;

            // 去系统阴影：Win 给顶层窗口统一画矩形阴影，幽灵窗承载的是圆角内容
            int policy = NativeApi.DWMNCRP_DISABLED;
            _ = NativeApi.DwmSetWindowAttribute(hwnd, NativeApi.DWMWA_NCRENDERING_POLICY, ref policy, sizeof(int));

            var margins = new NativeApi.MARGINS
            {
                cxLeftWidth = -1,
                cyTopHeight = -1,
                cxRightWidth = -1,
                cyBottomHeight = -1,
            };
            _ = NativeApi.DwmExtendFrameIntoClientArea(hwnd, ref margins);

            nint thumbnail;
            if (NativeApi.DwmRegisterThumbnail(hwnd, source, out thumbnail) < 0)
            {
                NativeApi.DestroyWindow(hwnd);
                return null;
            }

            return new GhostWindow
            {
                _hwnd = hwnd,
                _thumbnail = thumbnail,
                _source = source,
                Width = width,
                Height = height,
                _sourceRect = new NativeApi.RECT
                {
                    left = frameRect.left - windowRect.left,
                    top = frameRect.top - windowRect.top,
                    right = frameRect.right - windowRect.left,
                    bottom = frameRect.bottom - windowRect.top,
                },
            };
        }

        internal void Show()
        {
            if (_hwnd != 0)
                NativeApi.ShowWindow(_hwnd, NativeApi.SW_SHOWNOACTIVATE);
        }

        internal void SetFrame(byte opacity, NativeApi.RECT destination)
        {
            if (_hwnd == 0)
                return;

            var props = new NativeApi.DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = NativeApi.DWM_TNP_VISIBLE | NativeApi.DWM_TNP_OPACITY |
                          NativeApi.DWM_TNP_RECTDESTINATION | NativeApi.DWM_TNP_RECTSOURCE,
                fVisible = 1,
                opacity = opacity,
                rcSource = _sourceRect,
                rcDestination = destination,
            };

            _ = NativeApi.DwmUpdateThumbnailProperties(_thumbnail, ref props);
        }

        internal void CloakSource()
        {
            if (_source != 0 && !_sourceCloaked)
                _sourceCloaked = NativeApi.SetCloak(_source, true);
        }

        internal void UncloakSource()
        {
            if (_source != 0 && _sourceCloaked)
            {
                NativeApi.SetCloak(_source, false);
                _sourceCloaked = false;
            }
        }

        public void Dispose()
        {
            if (_thumbnail != 0)
            {
                _ = NativeApi.DwmUnregisterThumbnail(_thumbnail);
                _thumbnail = 0;
            }

            if (_hwnd != 0)
            {
                NativeApi.DestroyWindow(_hwnd);
                _hwnd = 0;
            }

            _source = 0;
        }
    }
}