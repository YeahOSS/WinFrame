using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WinFrame.Interop;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// 文件拖放热区（FileDropZone）：覆盖窗样式（接收 WM_DROPFILES、无
    /// OLE 目标、主窗 OLE 目标保留）、命中穿透 / 不激活、合成 WM_DROPFILES
    /// 的主窗客户区落点换算、元素布局跟随/隐藏、禁用让位、释放与关闭清理。
    /// </summary>
    public class FileDropZoneTests
    {
        private const uint GHND = 0x0042;
        private const long WS_VISIBLE = 0x10000000;
        private const uint GW_HWNDNEXT = 2;
        private const uint GW_OWNER = 4;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern nint GlobalAlloc(uint uFlags, nint dwBytes);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern nint GlobalLock(nint hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalUnlock(nint hMem);

        [StructLayout(LayoutKind.Sequential)]
        private struct DropFilesHeader
        {
            public uint pFiles;
            public int ptX;
            public int ptY;
            public int fNC;
            public int fWide;
        }

        private static nint CreateDropFiles(string[] files, int x, int y)
        {
            string payload = string.Join("\0", files) + "\0\0";
            byte[] text = Encoding.Unicode.GetBytes(payload);
            int headerSize = Marshal.SizeOf(typeof(DropFilesHeader));
            nint hGlobal = GlobalAlloc(GHND, (nint)(headerSize + text.Length));
            nint buffer = GlobalLock(hGlobal);
            try
            {
                var header = new DropFilesHeader
                {
                    pFiles = (uint)headerSize,
                    ptX = x,
                    ptY = y,
                    fNC = 0,
                    fWide = 1,
                };
                Marshal.StructureToPtr(header, buffer, false);
                Marshal.Copy(text, 0, (nint)((long)buffer + headerSize), text.Length);
            }
            finally
            {
                GlobalUnlock(hGlobal);
            }
            return hGlobal;
        }

        // 处理 Loaded / LayoutUpdated 等 Dispatcher 队列（Show 后覆盖窗初始化在 Loaded）
        private static void Pump()
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(
                DispatcherPriority.ApplicationIdle,
                new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }

        private static bool IsOverlayVisible(nint overlay)
        {
            long style = (long)NativeMethods.GetWindowLongPtr(overlay, NativeConstants.GWL_STYLE);
            return (style & WS_VISIBLE) != 0;
        }

        private static (SystemWindow window, Border target) CreateWindowWithTarget()
        {
            var target = new Border
            {
                Width = 120,
                Height = 60,
                Background = System.Windows.Media.Brushes.Transparent,
            };
            Canvas.SetLeft(target, 20);
            Canvas.SetTop(target, 30);
            var canvas = new Canvas
            {
                Background = System.Windows.Media.Brushes.Transparent,
            };
            canvas.Children.Add(target);
            var window = new SystemWindow
            {
                Width = 360,
                Height = 240,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = 80,
                Top = 80,
                Content = canvas,
            };
            return (window, target);
        }

        [Fact]
        public void Zone_creates_overlay_with_accept_files_and_no_ole_target()
        {
            StaTestRunner.Run(() =>
            {
                var (window, target) = CreateWindowWithTarget();
                var zone = new FileDropZone(window, target);
                window.Show();
                try
                {
                    window.UpdateLayout();
                    Pump();
                    nint overlay = zone.OverlayHandle;
                    Assert.NotEqual(0, overlay);

                    long exStyle = (long)NativeMethods.GetWindowLongPtr(
                        overlay, NativeConstants.GWL_EXSTYLE);
                    Assert.True((exStyle & NativeConstants.WS_EX_ACCEPTFILES) != 0);
                    Assert.True((exStyle & NativeConstants.WS_EX_LAYERED) != 0);
                    Assert.True((exStyle & NativeConstants.WS_EX_TOOLWINDOW) != 0);
                    // 不设 WS_EX_TRANSPARENT / NOACTIVATE：窗口本身可被拖动命中，
                    // 点击穿透与激活靠 WndProc 的 HTTRANSPARENT（同线程下层）
                    Assert.False((exStyle & NativeConstants.WS_EX_TRANSPARENT) != 0);
                    Assert.False((exStyle & NativeConstants.WS_EX_NOACTIVATE) != 0);

                    // 不设原生 owner：OLE 命中沿 GetParent/owner 链会命中有 OLE
                    // 目标的主窗，覆盖窗必须独立（Win11 26100 实测）
                    Assert.Equal((nint)0, NativeMethods.GetWindow(overlay, GW_OWNER));
                    // 显示时插到主窗紧邻上方（无 owner 关系，层级手动维护）
                    Assert.Equal(window.Handle, NativeMethods.GetWindow(overlay, GW_HWNDNEXT));

                    // 覆盖窗未注册 OLE 目标（RevokeDragDrop 返回 E_NOTREGISTERED
                    // 0x80040100，Win11 26100 实测）；主窗的 WPF OLE 目标仍在
                    Assert.Equal(
                        unchecked((int)0x80040100),
                        NativeMethods.RevokeDragDrop(overlay));
                    Assert.True(NativeMethods.RevokeDragDrop(window.Handle) >= 0);
                }
                finally
                {
                    zone.Dispose();
                    window.Close();
                }
            });
        }

        [Fact]
        public void Overlay_hit_test_is_transparent_and_does_not_empty_background()
        {
            StaTestRunner.Run(() =>
            {
                var (window, target) = CreateWindowWithTarget();
                var zone = new FileDropZone(window, target);
                window.Show();
                try
                {
                    window.UpdateLayout();
                    Pump();
                    nint overlay = zone.OverlayHandle;
                    Assert.NotEqual(0, overlay);

                    Assert.Equal(
                        (nint)NativeConstants.HTTRANSPARENT,
                        NativeMethods.SendMessage(overlay, NativeConstants.WM_NCHITTEST, 0, 0));
                    Assert.Equal((nint)1,
                        NativeMethods.SendMessage(overlay, NativeConstants.WM_ERASEBKGND, 0, 0));
                }
                finally
                {
                    zone.Dispose();
                    window.Close();
                }
            });
        }

        [Fact]
        public void Synthetic_drop_files_on_overlay_raises_zone_drop_with_main_client_coordinates()
        {
            StaTestRunner.Run(() =>
            {
                var (window, target) = CreateWindowWithTarget();
                var zone = new FileDropZone(window, target);
                FileDropEventArgs received = null;
                zone.Drop += (s, e) => received = e;
                window.Show();
                try
                {
                    window.UpdateLayout();
                    Pump();
                    nint overlay = zone.OverlayHandle;
                    Assert.NotEqual(0, overlay);

                    RECT overlayRect;
                    Assert.True(NativeMethods.GetWindowRect(overlay, out overlayRect));
                    POINT origin = new POINT();
                    Assert.True(NativeMethods.ClientToScreen(window.Handle, ref origin));

                    // 覆盖窗客户区落点 (10, 12) → 主窗客户区物理像素
                    nint hdrop = CreateDropFiles(new[] { @"C:\a.txt", @"C:\b.txt" }, 10, 12);
                    NativeMethods.SendMessage(
                        overlay, NativeConstants.WM_DROPFILES, hdrop, 0);

                    Assert.NotNull(received);
                    Assert.Equal(new[] { @"C:\a.txt", @"C:\b.txt" }, received.Files);
                    Assert.True(received.IsClientArea);

                    PresentationSource source = PresentationSource.FromVisual(window);
                    int physicalX = overlayRect.left + 10 - origin.X;
                    int physicalY = overlayRect.top + 12 - origin.Y;
                    Point expected = source.CompositionTarget.TransformFromDevice
                        .Transform(new Point(physicalX, physicalY));
                    Assert.Equal(expected.X, received.Position.X, 3);
                    Assert.Equal(expected.Y, received.Position.Y, 3);
                }
                finally
                {
                    zone.Dispose();
                    window.Close();
                }
            });
        }

        [Fact]
        public void Zone_follows_target_bounds_and_hides_with_target()
        {
            StaTestRunner.Run(() =>
            {
                var (window, target) = CreateWindowWithTarget();
                var zone = new FileDropZone(window, target);
                window.Show();
                try
                {
                    window.UpdateLayout();
                    Pump();
                    nint overlay = zone.OverlayHandle;
                    Assert.NotEqual(0, overlay);
                    Assert.True(IsOverlayVisible(overlay));

                    Point topLeft = target.PointToScreen(new Point(0, 0));
                    Point bottomRight = target.PointToScreen(
                        new Point(target.ActualWidth, target.ActualHeight));
                    RECT rect;
                    Assert.True(NativeMethods.GetWindowRect(overlay, out rect));
                    Assert.InRange(rect.left, (int)Math.Round(topLeft.X) - 1, (int)Math.Round(topLeft.X) + 1);
                    Assert.InRange(rect.top, (int)Math.Round(topLeft.Y) - 1, (int)Math.Round(topLeft.Y) + 1);
                    Assert.InRange(rect.right, (int)Math.Round(bottomRight.X) - 1, (int)Math.Round(bottomRight.X) + 1);
                    Assert.InRange(rect.bottom, (int)Math.Round(bottomRight.Y) - 1, (int)Math.Round(bottomRight.Y) + 1);

                    // 元素在布局内移动：覆盖窗跟随
                    Canvas.SetLeft(target, 90);
                    Canvas.SetTop(target, 70);
                    window.UpdateLayout();
                    Pump();
                    Point moved = target.PointToScreen(new Point(0, 0));
                    Assert.True(NativeMethods.GetWindowRect(overlay, out rect));
                    Assert.InRange(rect.left, (int)Math.Round(moved.X) - 1, (int)Math.Round(moved.X) + 1);
                    Assert.InRange(rect.top, (int)Math.Round(moved.Y) - 1, (int)Math.Round(moved.Y) + 1);

                    // 元素不可见：覆盖窗隐藏；恢复可见：重新显示
                    target.Visibility = Visibility.Collapsed;
                    window.UpdateLayout();
                    Pump();
                    Assert.False(IsOverlayVisible(overlay));
                    target.Visibility = Visibility.Visible;
                    window.UpdateLayout();
                    Pump();
                    Assert.True(IsOverlayVisible(overlay));
                }
                finally
                {
                    zone.Dispose();
                    window.Close();
                }
            });
        }

        [Fact]
        public void Zone_is_hidden_when_disabled_and_shown_again()
        {
            StaTestRunner.Run(() =>
            {
                var (window, target) = CreateWindowWithTarget();
                var zone = new FileDropZone(window, target);
                window.Show();
                try
                {
                    window.UpdateLayout();
                    Pump();
                    nint overlay = zone.OverlayHandle;
                    Assert.NotEqual(0, overlay);
                    Assert.True(IsOverlayVisible(overlay));

                    zone.IsEnabled = false;
                    Assert.False(IsOverlayVisible(overlay));
                    zone.IsEnabled = true;
                    Assert.True(IsOverlayVisible(overlay));
                }
                finally
                {
                    zone.Dispose();
                    window.Close();
                }
            });
        }

        [Fact]
        public void Full_window_zone_matches_client_area()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow
                {
                    Width = 300,
                    Height = 200,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = 80,
                    Top = 80,
                    Content = new Border(),
                };
                var zone = new FileDropZone(window);
                window.Show();
                try
                {
                    window.UpdateLayout();
                    Pump();
                    nint overlay = zone.OverlayHandle;
                    Assert.NotEqual(0, overlay);

                    RECT overlayRect;
                    RECT client;
                    Assert.True(NativeMethods.GetWindowRect(overlay, out overlayRect));
                    Assert.True(NativeMethods.GetClientRect(window.Handle, out client));
                    POINT origin = new POINT();
                    Assert.True(NativeMethods.ClientToScreen(window.Handle, ref origin));
                    Assert.InRange(overlayRect.left, origin.X - 1, origin.X + 1);
                    Assert.InRange(overlayRect.top, origin.Y - 1, origin.Y + 1);
                    Assert.InRange(overlayRect.right, origin.X + client.right - 1, origin.X + client.right + 1);
                    Assert.InRange(overlayRect.bottom, origin.Y + client.bottom - 1, origin.Y + client.bottom + 1);
                }
                finally
                {
                    zone.Dispose();
                    window.Close();
                }
            });
        }

        [Fact]
        public void Dispose_destroys_overlay_and_window_close_cleans_up()
        {
            StaTestRunner.Run(() =>
            {
                var (window, target) = CreateWindowWithTarget();
                var zone = new FileDropZone(window, target);
                window.Show();
                window.UpdateLayout();
                Pump();
                nint overlay = zone.OverlayHandle;
                Assert.NotEqual(0, overlay);

                zone.Dispose();
                Assert.False(NativeMethods.IsWindow(overlay));
                Assert.Equal(0, zone.OverlayHandle);
                // 重复 Dispose 幂等
                zone.Dispose();

                // 窗口直接关闭：热区自动销毁覆盖窗
                var zone2 = new FileDropZone(window, target);
                window.UpdateLayout();
                Pump();
                nint overlay2 = zone2.OverlayHandle;
                Assert.NotEqual(0, overlay2);
                window.Close();
                Pump();
                Assert.False(NativeMethods.IsWindow(overlay2));
                Assert.Equal(0, zone2.OverlayHandle);
            });
        }

        [Fact]
        public void Zone_recovers_after_owner_window_minimize_and_restore()
        {
            StaTestRunner.Run(() =>
            {
                var target = new Border
                {
                    Width = 120,
                    Height = 60,
                    Background = System.Windows.Media.Brushes.Transparent,
                };
                Canvas.SetLeft(target, 20);
                Canvas.SetTop(target, 30);
                var canvas = new Canvas
                {
                    Background = System.Windows.Media.Brushes.Transparent,
                };
                canvas.Children.Add(target);
                var owner = new SystemWindow
                {
                    Width = 360,
                    Height = 240,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = 80,
                    Top = 80,
                    Content = new Border(),
                };
                // 热区挂在 owned 子窗上：最小化 owner 时子窗被系统隐藏
                // （Owner 只能在 owner 显示后设置）
                var child = new SystemWindow
                {
                    Width = 320,
                    Height = 200,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = 120,
                    Top = 120,
                    Content = canvas,
                };
                var zone = new FileDropZone(child, target);
                owner.Show();
                child.Owner = owner;
                child.Show();
                try
                {
                    child.UpdateLayout();
                    Pump();
                    nint overlay = zone.OverlayHandle;
                    Assert.NotEqual(0, overlay);
                    Assert.True(IsOverlayVisible(overlay));

                    owner.WindowState = WindowState.Minimized;
                    Pump();
                    // 前提锚定：owner 最小化把 owned 子窗的 HWND 隐藏了
                    Assert.False(NativeMethods.IsWindowVisible(child.Handle));
                    Assert.False(IsOverlayVisible(overlay));

                    owner.WindowState = WindowState.Normal;
                    Pump();
                    Assert.True(NativeMethods.IsWindowVisible(child.Handle));
                    Assert.True(IsOverlayVisible(overlay));
                }
                finally
                {
                    zone.Dispose();
                    child.Close();
                    owner.Close();
                }
            });
        }

        [Fact]
        public void Allow_elevated_file_drop_defaults_to_true()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                var zone = new FileDropZone(window, new Border());
                Assert.True(zone.AllowElevatedFileDrop);
                zone.Dispose();
            });
        }

        [Fact]
        public void Null_window_or_target_is_rejected()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                Assert.Throws<ArgumentNullException>(
                    () => new FileDropZone((WindowBase)null));
                Assert.Throws<ArgumentNullException>(
                    () => new FileDropZone(window, null));
            });
        }
    }
}
