using System;
using System.Runtime.InteropServices;
using System.Windows;
using WinFrame.Interop;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>启动定位修正：物理像素级居中断言（工作区/owner 矩形）。</summary>
    public class StartupPositionTests
    {
        private static RECT GetWorkArea(nint hwnd)
        {
            var monitor = NativeMethods.MonitorFromWindow(hwnd, NativeConstants.MONITOR_DEFAULTTONEAREST);
            var info = new MONITORINFO { cbSize = (uint)Marshal.SizeOf(typeof(MONITORINFO)) };
            Assert.True(NativeMethods.GetMonitorInfo(monitor, ref info));
            return info.rcWork;
        }

        private static void AssertCentered(RECT container, RECT window, string because)
        {
            int expectedX = container.left + (container.right - container.left - (window.right - window.left)) / 2;
            int expectedY = container.top + (container.bottom - container.top - (window.bottom - window.top)) / 2;
            Assert.True(Math.Abs(window.left - expectedX) <= 2, $"X: {window.left} vs {expectedX}（{because}）");
            Assert.True(Math.Abs(window.top - expectedY) <= 2, $"Y: {window.top} vs {expectedY}（{because}）");
        }

        [Fact]
        public void CenterScreen_lands_centered_in_work_area()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow
                {
                    Width = 400,
                    Height = 300,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                };
                window.Show();
                try
                {
                    Assert.True(NativeMethods.GetWindowRect(window.Handle, out var rect));
                    AssertCentered(GetWorkArea(window.Handle), rect, "CenterScreen");
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void CenterOwner_lands_centered_in_owner()
        {
            StaTestRunner.Run(() =>
            {
                var owner = new SystemWindow
                {
                    Width = 800,
                    Height = 600,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = 120,
                    Top = 120,
                };
                owner.Show();
                var child = new SystemWindow
                {
                    Width = 400,
                    Height = 300,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Owner = owner,
                };
                child.Show();
                try
                {
                    Assert.True(NativeMethods.GetWindowRect(owner.Handle, out var ownerRect));
                    Assert.True(NativeMethods.GetWindowRect(child.Handle, out var childRect));
                    AssertCentered(ownerRect, childRect, "CenterOwner");
                }
                finally
                {
                    child.Close();
                    owner.Close();
                }
            });
        }

        // 类壳同修：定位在基座层，ChromeWindow 走同一路径（±2px 容差覆盖混 DPI 微移残余）
        [Fact]
        public void CenterScreen_lands_centered_for_chrome_window()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow
                {
                    Width = 400,
                    Height = 300,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                };
                window.Show();
                try
                {
                    Assert.True(NativeMethods.GetWindowRect(window.Handle, out var rect));
                    AssertCentered(GetWorkArea(window.Handle), rect, "ChromeWindow CenterScreen");
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
