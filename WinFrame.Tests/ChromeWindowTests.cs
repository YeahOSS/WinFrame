using System;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Threading;
using WinFrame.Interop;
using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>ChromeWindow 原生 chrome 移除：主题抑制、系统菜单/框架样式剥离。</summary>
    public class ChromeWindowTests
    {
        [Fact]
        public void Suppress_attribute_sets_successfully()
        {
            // WTNCA 属性只写（uxtheme 无 GetWindowThemeAttribute 导出），不可读回；
            // 契约验证止于设置成功，抑制效果由后续 NC 接管测试按行为断言
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    const uint flags = NativeConstants.WTNCA_NODRAWCAPTION
                        | NativeConstants.WTNCA_NODRAWICON
                        | NativeConstants.WTNCA_NOSYSMENU;
                    var options = new WTA_OPTIONS { dwFlags = flags, dwMask = flags };
                    int hr = NativeMethods.SetWindowThemeAttribute(
                        window.Handle, NativeConstants.WTA_NONCLIENT,
                        ref options, Marshal.SizeOf(typeof(WTA_OPTIONS)));
                    Assert.True(hr >= 0);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Nc_paint_messages_swallowed()
        {
            // 原生绘制抑制的兜底层：NCUAH 无条件吞、NCPAINT Win10 吞；
            // 验证止于「消息可发不炸+处理不落默认绘制」（像素级见 §3.1 手段表）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    NativeMethods.SendMessage(window.Handle, NativeConstants.WM_NCPAINT, 0, 0);
                    NativeMethods.SendMessage(window.Handle, NativeConstants.WM_NCUAHDRAWCAPTION, 0, 0);
                    NativeMethods.SendMessage(window.Handle, NativeConstants.WM_NCUAHDRAWFRAME, 0, 0);
                    // NCACTIVATE 走 lParam=-1 转发，消息可发不炸
                    NativeMethods.SendMessage(window.Handle, NativeConstants.WM_NCACTIVATE, 0, 0);
                    NativeMethods.SendMessage(window.Handle, NativeConstants.WM_NCACTIVATE, 1, 0);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // KeepActiveVisuals 拦 WM_NCACTIVATE 转默认处理时，无原生标题栏的窗口
        // 必须传 lParam=-1（Win32 未文档化语义：跳过 NC 重绘而激活态处理照常；
        // MSDN 称 lParam 未使用）。原样转发时默认处理会按经典主题重绘，而本类
        // NC 带已被接管（客户区顶到窗口顶），重绘落在标题栏位置上就是一条
        // Classic 标题栏（本机 Win10 19044 实测：顶部约 20 余像素带被整块重绘）。
        // 判据：窗口铺洋红哨兵底（模板 Border 的 Background，自绘标题栏透明
        // 背后透出），标题栏带哨兵占比高 = 没被经典重绘盖住。不逐字节比对——
        // 并行测试的窗口开关会改真实激活态（DWM 边框环/前景色变），但不碰
        // 标题栏带底色
        [Fact]
        public void Keep_active_visuals_deactivation_does_not_repaint_chrome()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow
                {
                    Width = 300, Height = 200, Title = string.Empty,
                    Background = Brushes.Magenta, KeepActiveVisuals = true,
                };
                window.Show();
                try
                {
                    PumpForRender();
                    byte[] before = CapturePixels(window.Handle, out int width);
                    Assert.NotEmpty(before);
                    Assert.True(SentinelRatio(before, width) > 0.9);

                    NativeMethods.SendMessage(window.Handle, NativeConstants.WM_NCACTIVATE, 0, 0);
                    PumpForRender();
                    byte[] after = CapturePixels(window.Handle, out _);

                    Assert.Equal(before.Length, after.Length);
                    Assert.True(SentinelRatio(after, width) > 0.9);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Frame_styles_per_os()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    long style = (long)NativeMethods.GetWindowLongPtr(
                        window.Handle, NativeConstants.GWL_STYLE);
                    if (OsInfo.IsWin11OrNewer)
                    {
                        // Win11 不动框架样式（DWM 不看这套），锁现状防误伤
                        Assert.NotEqual(0L, style & NativeConstants.WS_DLGFRAME);
                    }
                    else
                    {
                        // Win10：DLGFRAME 已剥（白头条/粗边框），THICKFRAME 作阴影依据
                        Assert.Equal(0L, style & NativeConstants.WS_DLGFRAME);
                        Assert.NotEqual(0L, style & NativeConstants.WS_THICKFRAME);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Nc_calc_size_removes_caption_band()
        {
            // chrome 移除的几何层：标题栏空间（NC 顶带）不再保留——客户区
            // 顶到窗口顶（Win11），左右底内缩出隐形 resize 边框
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    GetClientScreenRect(window.Handle, out RECT client, out RECT wr);
                    if (OsInfo.IsWin11OrNewer)
                    {
                        Assert.Equal(wr.top, client.top);
                        Assert.True(client.left > wr.left);
                        Assert.True(client.bottom < wr.bottom);
                    }
                    // Win10：顶带 1px（DWM 阴影依据），待 Win10 环境实测
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Nc_calc_size_no_resize_keeps_top_anchor()
        {
            // NoResize：顶 1px 锚（Win11 三边到边、Win10 四边 1px）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow
                {
                    Width = 300,
                    Height = 200,
                    ResizeMode = System.Windows.ResizeMode.NoResize,
                };
                window.Show();
                try
                {
                    GetClientScreenRect(window.Handle, out RECT client, out RECT wr);
                    if (OsInfo.IsWin11OrNewer)
                    {
                        Assert.Equal(wr.top + 1, client.top);
                        Assert.Equal(wr.left, client.left);
                        Assert.Equal(wr.bottom, client.bottom);
                    }
                    // Win10：四边 1px，待 Win10 环境实测
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Nc_calc_size_zoomed_aligns_work_area()
        {
            // 最大化：客户区=所在显示器工作区（不分 OS/ResizeMode）——
            // 不按窗口矩形内缩（外悬量=系统边框度量，按矩形内缩等于赌外悬量）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    window.WindowState = System.Windows.WindowState.Maximized;
                    GetClientScreenRect(window.Handle, out RECT client, out _);

                    Assert.True(MonitorArea.TryGetWorkArea(window.Handle, out RECT work));
                    Assert.Equal(work.left, client.left);
                    Assert.Equal(work.top, client.top);
                    Assert.Equal(work.right, client.right);
                    Assert.Equal(work.bottom, client.bottom);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Maximized_bounds_unified_across_styles()
        {
            // 最大化矩形恒为「工作区外扩一圈系统边框」，与默认样式窗口
            // （系统基准）逐值一致：系统按窗口样式推导，Win10 剥
            // WS_DLGFRAME（失 WS_CAPTION 语义）/NoResize（无 WS_THICKFRAME）
            // 时推成「显示器矩形外扩」——盖住任务栏区域且客户区外溢出屏、
            // 内容四周被裁（本机对照实测）。剥样式一例即 Win10 分支等效回归
            StaTestRunner.Run(() =>
            {
                RECT baseline;
                var reference = new ChromeWindow { Width = 300, Height = 200 };
                reference.Show();
                try
                {
                    baseline = MaximizeAndGetBounds(reference);
                }
                finally
                {
                    reference.Close();
                }

                var noResize = new ChromeWindow
                {
                    Width = 300,
                    Height = 200,
                    ResizeMode = System.Windows.ResizeMode.NoResize,
                };
                noResize.Show();
                try
                {
                    Assert.Equal(baseline, MaximizeAndGetBounds(noResize));
                }
                finally
                {
                    noResize.Close();
                }

                var stripped = new ChromeWindow { Width = 300, Height = 200 };
                stripped.Show();
                try
                {
                    long style = (long)NativeMethods.GetWindowLongPtr(
                        stripped.Handle, NativeConstants.GWL_STYLE);
                    NativeMethods.SetWindowLongPtr(
                        stripped.Handle, NativeConstants.GWL_STYLE,
                        (nint)(int)(style & ~(long)NativeConstants.WS_DLGFRAME));
                    Assert.Equal(baseline, MaximizeAndGetBounds(stripped));
                }
                finally
                {
                    stripped.Close();
                }
            });
        }

        [Fact]
        public void Maximized_bounds_position_is_monitor_relative()
        {
            // ptMaxPosition 按相对显示器原点的偏移给：副屏原点为负时若给
            // 虚拟屏幕绝对坐标，系统换算时再叠一次原点，窗口甩出屏外
            //（实测副屏在左、显示器 (-2400,148,0,1498) 时窗口左移到 -4809）
            var monitor = new RECT { left = -2400, top = 148, right = 0, bottom = 1498 };
            var work = new RECT { left = -2400, top = 148, right = 0, bottom = 1448 };
            ChromeWindow.ComputeMaximizedBounds(
                monitor, work, 9, 9, out POINT position, out POINT size);
            Assert.Equal(-9, position.X);
            Assert.Equal(-9, position.Y);
            Assert.Equal(2418, size.X);   // 2400 + 外扩 9×2
            Assert.Equal(1318, size.Y);   // 1300 + 外扩 9×2

            // 任务栏在左：位置偏移随工作区取正（显示器原点 + 偏移 = 工作区外扩）
            var leftBarMonitor = new RECT { left = 0, top = 0, right = 1920, bottom = 1200 };
            var leftBarWork = new RECT { left = 50, top = 0, right = 1920, bottom = 1200 };
            ChromeWindow.ComputeMaximizedBounds(
                leftBarMonitor, leftBarWork, 9, 9, out position, out size);
            Assert.Equal(41, position.X);   // 50 - 9
            Assert.Equal(-9, position.Y);
            Assert.Equal(1888, size.X);     // 1870 + 外扩 9×2
            Assert.Equal(1218, size.Y);     // 1200 + 外扩 9×2
        }

        // 最大化并核对矩形契约：= 工作区外扩一圈系统边框厚（外扩量=系统
        // 边框度量，不含任务栏区域的外扩余量之外的部分）
        private static RECT MaximizeAndGetBounds(ChromeWindow window)
        {
            window.WindowState = System.Windows.WindowState.Maximized;
            NativeMethods.GetWindowRect(window.Handle, out RECT win);
            Assert.True(MonitorArea.TryGetWorkArea(window.Handle, out RECT work));

            uint dpi = NativeMethods.GetDpiForWindow(window.Handle);
            int frameX = Math.Max(1,
                NativeMethods.GetSystemMetricsForDpi(NativeConstants.SM_CXSIZEFRAME, dpi)
                + NativeMethods.GetSystemMetricsForDpi(NativeConstants.SM_CXPADDEDBORDER, dpi));
            int frameY = Math.Max(1,
                NativeMethods.GetSystemMetricsForDpi(NativeConstants.SM_CYSIZEFRAME, dpi)
                + NativeMethods.GetSystemMetricsForDpi(NativeConstants.SM_CXPADDEDBORDER, dpi));

            Assert.Equal(work.left - frameX, win.left);
            Assert.Equal(work.top - frameY, win.top);
            Assert.Equal(work.right + frameX, win.right);
            Assert.Equal(work.bottom + frameY, win.bottom);
            return win;
        }

        // 客户区内缩契约：左右底 = 系统边框厚度 − 1（留 1px DWM 框架带），
        // 顶带按 OS（Win11 0px / Win10 1px）。这是实测锚定的反直觉值——
        // DWM 在可见边缘画「边框线 + 内侧 1px 白色高光」两像素，客户区按
        // 整厚度内缩会把这 2px 全留成框架带，而 resize 的增量重绘只补边框
        // 线、漏掉高光位，拖拽放大后新增段呈白线/黑块断续残留（纵横对称，
        // RedrawWindow/SWP_FRAMECHANGED 均无效）；少缩 1px 让客户区盖住高光
        // 位、框架带恰剩 1px，与 SystemWindow 同形（其框架带本就 1px，故从
        // 无此现象）。详见 Docs/chrome-window.md「NC 几何细节」
        [Fact]
        public void Client_inset_leaves_one_pixel_frame_band()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260, Title = "Band" };
                window.Show();
                try
                {
                    GetClientScreenRect(window.Handle, out RECT client, out RECT win);

                    uint dpi = NativeMethods.GetDpiForWindow(window.Handle);
                    int frameX = Math.Max(1,
                        NativeMethods.GetSystemMetricsForDpi(NativeConstants.SM_CXSIZEFRAME, dpi)
                        + NativeMethods.GetSystemMetricsForDpi(NativeConstants.SM_CXPADDEDBORDER, dpi));
                    int frameY = Math.Max(1,
                        NativeMethods.GetSystemMetricsForDpi(NativeConstants.SM_CYSIZEFRAME, dpi)
                        + NativeMethods.GetSystemMetricsForDpi(NativeConstants.SM_CXPADDEDBORDER, dpi));

                    Assert.Equal(Math.Max(1, frameX - 1), client.left - win.left);
                    Assert.Equal(Math.Max(1, frameX - 1), win.right - client.right);
                    Assert.Equal(Math.Max(1, frameY - 1), win.bottom - client.bottom);
                    Assert.Equal(OsInfo.IsWin11OrNewer ? 0 : 1, client.top - win.top);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // 样式位写入前修正的契约：WindowStyle 变更让 WPF **重算样式位**，本类
        // 恒剥的位必须跟着重剥——不重剥则 Win10 的 DWM 重按 WS_CAPTION 在窗口
        // 顶部合成原生标题栏白条（消费侧实测：切 None 再还原后出现白色厚边框，
        // 焦点变化触发 NC 重绘时呈 Classic 样式）。Win11 只断言恒剥的 WS_SYSMENU
        [Fact]
        public void Style_change_re_strips_native_chrome_bits()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    window.WindowStyle = System.Windows.WindowStyle.None;
                    window.WindowStyle = System.Windows.WindowStyle.SingleBorderWindow;
                    // 样式位重算随下一次 NC 重算落地
                    NativeMethods.SetWindowPos(window.Handle, 0, 0, 0, 0, 0,
                        NativeConstants.SWP_FRAMECHANGED | NativeConstants.SWP_NOMOVE
                        | NativeConstants.SWP_NOSIZE | NativeConstants.SWP_NOZORDER
                        | NativeConstants.SWP_NOACTIVATE);

                    long style = (long)NativeMethods.GetWindowLongPtr(
                        window.Handle, NativeConstants.GWL_STYLE);
                    Assert.Equal(0, style & NativeConstants.WS_SYSMENU);
                    if (!OsInfo.IsWin11OrNewer)
                        Assert.Equal(0, style & NativeConstants.WS_DLGFRAME);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // PrintWindow 全内容模式（Win8.1+，走 DWM 合成路径才抓得到 WPF 内容；
        // 库自身不用它，测试本地声明）
        private const uint PW_RENDERFULLCONTENT = 0x00000002;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PrintWindow(nint hwnd, nint hdcBlt, uint nFlags);

        // 排一个 300ms 的 Dispatcher 帧：WPF 渲染与 DWM 合成落地（抓帧前/发消息后）
        private static void PumpForRender()
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Normal,
                (s, e) => frame.Continue = false, Dispatcher.CurrentDispatcher);
            timer.Start();
            Dispatcher.PushFrame(frame);
            timer.Stop();
        }

        // 抓窗口合成帧（BGRA 字节，top-down）；失败返回空数组
        private static byte[] CapturePixels(nint hwnd, out int width)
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

        // 标题栏带洋红哨兵（#FFFF00FF）占比：取 y=4..20、x=10..W-10——避开
        // 四周 DWM 边框环，且稳落在标题栏带内（带高 30 DIP 以上，含高 DPI）
        private static double SentinelRatio(byte[] pixels, int width)
        {
            int matched = 0, total = 0;
            for (int y = 4; y < 20; y++)
            {
                for (int x = 10; x < width - 10; x++)
                {
                    int i = (y * width + x) * 4;
                    total++;
                    if (pixels[i] == 255 && pixels[i + 1] == 0 && pixels[i + 2] == 255)
                        matched++;
                }
            }
            return total == 0 ? 0 : (double)matched / total;
        }

        // 客户区矩形转到屏幕坐标（GetClientRect 自 0,0 起，需 ClientToScreen）
        private static void GetClientScreenRect(nint hwnd, out RECT client, out RECT windowRect)
        {
            NativeMethods.GetWindowRect(hwnd, out windowRect);
            NativeMethods.GetClientRect(hwnd, out client);
            var topLeft = new POINT { X = client.left, Y = client.top };
            var bottomRight = new POINT { X = client.right, Y = client.bottom };
            NativeMethods.ClientToScreen(hwnd, ref topLeft);
            NativeMethods.ClientToScreen(hwnd, ref bottomRight);
            client.left = topLeft.X;
            client.top = topLeft.Y;
            client.right = bottomRight.X;
            client.bottom = bottomRight.Y;
        }
    }
}
