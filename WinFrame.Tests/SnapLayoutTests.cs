using System;
using System.Runtime.InteropServices;
using WinFrame.Interop;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// Snap 浮窗热区：WS_SYSMENU 剥除、WM_GETTITLEBARINFOEX 按钮
    /// 几何汇报（shell 悬停浮窗锚点）、UIPI 消息放行。
    /// </summary>
    public class SnapLayoutTests
    {
        [Fact]
        public void Get_title_bar_info_ex_reports_caption_buttons()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    TITLEBARINFOEX info = QueryTitleBarInfo(window);

                    Assert.True(info.rcTitleBar.right > info.rcTitleBar.left);
                    Assert.True(info.rcTitleBar.bottom > info.rcTitleBar.top);
                    // 三键槽位有矩形、正常态；最大化（rgrect[3]）是浮窗锚点
                    Assert.Equal(0, info.rgstate[3]);
                    Assert.True(info.rgrect[3].right > info.rgrect[3].left);
                    Assert.True(info.rgrect[3].bottom > info.rgrect[3].top);
                    // 横向顺序：最小化 < 最大化 < 关闭；关闭贴标题栏右缘
                    Assert.True(info.rgrect[2].right <= info.rgrect[3].left);
                    Assert.True(info.rgrect[3].right <= info.rgrect[5].left);
                    Assert.InRange(
                        Math.Abs(info.rgrect[5].right - info.rcTitleBar.right), 0, 1);
                    // 槽 0/1 为 MSDN 保留位、库不填（保持调用方初值）
                    Assert.Equal(0, info.rgstate[0]);
                    Assert.Equal(0, info.rgstate[1]);
                    // 自绘窗口无帮助按钮
                    Assert.Equal(NativeConstants.STATE_SYSTEM_INVISIBLE, info.rgstate[4]);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Tall_title_bar_maximize_rect_covers_full_height()
        {
            // 64 DIP 高标题栏：最大化按钮矩形覆盖全高——浮窗热区不按原生
            // 标题栏高度推断的机理数据（热区根治的汇报侧证据）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                var tallStyle = new System.Windows.Style(typeof(TitleBar));
                tallStyle.Setters.Add(new System.Windows.Setter(
                    System.Windows.FrameworkElement.HeightProperty, 64d));
                window.Resources.Add(typeof(TitleBar), tallStyle);
                window.Show();
                try
                {
                    TITLEBARINFOEX info = QueryTitleBarInfo(window);
                    uint dpi = NativeMethods.GetDpiForWindow(window.Handle);
                    int expected = (int)Math.Round(64.0 * dpi / 96.0);
                    int actual = info.rgrect[3].bottom - info.rgrect[3].top;
                    Assert.InRange(actual, expected - 2, expected + 2);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Collapsed_buttons_report_invisible()
        {
            // 模板显隐折叠的按钮槽位填 INVISIBLE（shell 无锚点可循）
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
                    TITLEBARINFOEX info = QueryTitleBarInfo(window);
                    Assert.Equal(NativeConstants.STATE_SYSTEM_INVISIBLE, info.rgstate[3]);
                    Assert.Equal(0, info.rgrect[3].left);
                    Assert.Equal(0, info.rgrect[3].right);

                    window.ResizeMode = System.Windows.ResizeMode.CanMinimize;
                    info = QueryTitleBarInfo(window);
                    // CanMinimize：最小化留、最大化折叠
                    Assert.Equal(0, info.rgstate[2]);
                    Assert.Equal(NativeConstants.STATE_SYSTEM_INVISIBLE, info.rgstate[3]);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void System_menu_style_stripped()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    long style = (long)NativeMethods.GetWindowLongPtr(
                        window.Handle, NativeConstants.GWL_STYLE);
                    Assert.Equal(0, style & NativeConstants.WS_SYSMENU);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Message_filter_exemption_call_succeeds()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    Assert.True(NativeMethods.ChangeWindowMessageFilterEx(
                        window.Handle, NativeConstants.WM_GETTITLEBARINFOEX,
                        NativeConstants.MSGFLT_ALLOW, 0));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // 发 WM_GETTITLEBARINFOEX 读回填充结果（cbSize 预填、返回值=TRUE）
        private static TITLEBARINFOEX QueryTitleBarInfo(ChromeWindow window)
        {
            int size = Marshal.SizeOf(typeof(TITLEBARINFOEX));
            var info = new TITLEBARINFOEX
            {
                cbSize = (uint)size,
                rgstate = new int[6],
                rgrect = new RECT[6],
            };
            nint ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(info, ptr, false);
                nint ret = NativeMethods.SendMessage(
                    window.Handle, NativeConstants.WM_GETTITLEBARINFOEX, 0, ptr);
                Assert.Equal((IntPtr)1, ret);
                return (TITLEBARINFOEX)Marshal.PtrToStructure(ptr, typeof(TITLEBARINFOEX));
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }
    }
}
