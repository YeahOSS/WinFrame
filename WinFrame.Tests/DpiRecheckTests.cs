using System;
using System.Runtime.InteropServices;
using WinFrame.Interop;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// DPI 复查回归。实测两点：库原挂在 WM_DPICHANGED 上的图标重解析从未
    /// 执行过（WPF 在 HwndSource 调 hook 之前就消费了该消息——同窗口发
    /// 自定义消息能到 hook、SendMessage 模拟的 WM_DPICHANGED 到不了），
    /// 故改在 WM_WINDOWPOSCHANGED 里按句柄复查。
    ///
    /// 库不提供公开的 DPI 变化事件：net6/net8 用 WPF 原生的
    /// Window.DpiChanged；net30 的 WPF 是 DPI unaware（per-monitor 支持要
    /// .NET Framework 4.6.2+），DPI 恒为系统值、事件永不触发。
    ///
    /// 真实 DPI 变化无法在测试里模拟，直接注入 DPI 验证「比较 + 去重 + 状态
    /// 更新」这段逻辑。
    /// </summary>
    public class DpiRecheckTests
    {
        [Fact]
        public void Dpi_change_updates_state_and_deduplicates()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 300, Title = "dpi" };
                window.Show();
                try
                {
                    uint initial = window.LastDpi;
                    Assert.NotEqual(0u, initial);

                    window.ApplyDpiIfChanged(144);
                    Assert.Equal(144u, window.LastDpi);

                    // 同值不重复生效
                    window.ApplyDpiIfChanged(144);
                    Assert.Equal(144u, window.LastDpi);

                    // 0（GetDpiForWindow 失败）忽略
                    window.ApplyDpiIfChanged(0);
                    Assert.Equal(144u, window.LastDpi);

                    // 再次变化照常生效
                    window.ApplyDpiIfChanged(192);
                    Assert.Equal(192u, window.LastDpi);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void System_window_rechecks_dpi_too()
        {
            // 复查在基座：原生 chrome 窗口同样可用
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 400, Height = 300, Title = "dpi" };
                window.Show();
                try
                {
                    Assert.NotEqual(0u, window.LastDpi);
                    window.ApplyDpiIfChanged(144);
                    Assert.Equal(144u, window.LastDpi);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Window_pos_changed_reevaluates_dpi()
        {
            // 生产路径：WndProc 的 WM_WINDOWPOSCHANGED 分支 → CheckDpiChanged。
            // 真实 DPI 变化无法模拟：先把基线改成假值，让消息把基线拉回
            // 真实 DPI——删掉该分支则基线停在假值，本用例即红。
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 300 };
                window.Show();
                try
                {
                    uint real = window.LastDpi;
                    Assert.NotEqual(0u, real);
                    uint fake = real == 144u ? 192u : 144u;
                    window.ApplyDpiIfChanged(fake);
                    Assert.Equal(fake, window.LastDpi);

                    var pos = new WINDOWPOS
                    {
                        flags = NativeConstants.SWP_NOMOVE | NativeConstants.SWP_NOSIZE,
                    };
                    IntPtr buffer = Marshal.AllocHGlobal(
                        Marshal.SizeOf(typeof(WINDOWPOS)));
                    try
                    {
                        Marshal.StructureToPtr(pos, buffer, false);
                        NativeMethods.SendMessage(
                            window.Handle,
                            NativeConstants.WM_WINDOWPOSCHANGED,
                            0,
                            buffer);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buffer);
                    }

                    Assert.Equal(real, window.LastDpi);
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
