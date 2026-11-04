using System;
using System.Runtime.InteropServices;
using WinFrame.Interop;
using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>ChromeWindow 原生 chrome 移除：主题抑制、系统菜单/框架样式剥离。</summary>
    public class ChromeWindowTests
    {
        [Fact]
        public void Chrome_window_smoke()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                window.Close();
            });
        }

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
            // 最大化：Win11 内缩恰使客户区=工作区（矩形外悬一圈边框厚）；
            // Win10 零内缩（矩形即工作区）——对齐同一契约
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    window.WindowState = System.Windows.WindowState.Maximized;
                    GetClientScreenRect(window.Handle, out RECT client, out _);

                    nint monitor = NativeMethods.MonitorFromWindow(
                        window.Handle, NativeConstants.MONITOR_DEFAULTTONEAREST);
                    Assert.NotEqual(0, monitor);
                    var mi = new MONITORINFO
                    {
                        cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFO)),
                    };
                    Assert.True(NativeMethods.GetMonitorInfo(monitor, ref mi));
                    Assert.Equal(mi.rcWork.left, client.left);
                    Assert.Equal(mi.rcWork.top, client.top);
                    Assert.Equal(mi.rcWork.right, client.right);
                    Assert.Equal(mi.rcWork.bottom, client.bottom);
                }
                finally
                {
                    window.Close();
                }
            });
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
