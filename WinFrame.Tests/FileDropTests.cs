using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using WinFrame.Interop;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// 文件拖放：默认值、Win32 路径注册（WS_EX_ACCEPTFILES）、
    /// 合成 DROPFILES 消息的文件/落点解析（含非客户区负坐标落点）、
    /// Ole 模式不触发、切回 Ole 恢复 WPF 原生拖放目标。
    /// </summary>
    public class FileDropTests
    {
        // GHND = GMEM_MOVEABLE | GMEM_ZEROINIT
        private const uint GHND = 0x0042;
        // DragAcceptFiles 自动置/摘该位；主库不读它，仅供测试读回验证
        private const long WS_EX_ACCEPTFILES = 0x00000010;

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

        // 合成 WM_DROPFILES 的 HDROP（接收方 DragFinish 负责释放）。
        // nonClient=true 模拟在非客户区松开：DragQueryPoint 返回 FALSE，
        // pt 与真实行为一致地给客户区坐标（非客户区落点为负值/越界）
        private static nint CreateDropFiles(string[] files, int x, int y, bool nonClient = false)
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
                    fNC = nonClient ? 1 : 0,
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

        private static bool HasAcceptFiles(WindowBase window)
        {
            long exStyle = (long)NativeMethods.GetWindowLongPtr(
                window.Handle, NativeConstants.GWL_EXSTYLE);
            return (exStyle & WS_EX_ACCEPTFILES) != 0;
        }

        // 构造自检：绕开窗口直接解析，隔离“合成数据”与“窗口路径”两类问题
        [Fact]
        public void Synthetic_drop_files_parses_directly()
        {
            nint hdrop = CreateDropFiles(new[] { @"C:\a.txt", @"C:\b.txt" }, 0, 0);
            try
            {
                Assert.Equal(2u, NativeMethods.DragQueryFile(hdrop, 0xFFFFFFFF, null, 0));
                Assert.Equal(8u, NativeMethods.DragQueryFile(hdrop, 0, null, 0));
                Assert.Equal(8u, NativeMethods.DragQueryFile(hdrop, 1, null, 0));

                // 读字符串：同时覆盖 StringBuilder 的 Unicode 封送
                var buffer = new StringBuilder(9);
                Assert.NotEqual(0u, NativeMethods.DragQueryFile(hdrop, 0, buffer, 9));
                Assert.Equal(@"C:\a.txt", buffer.ToString());
            }
            finally
            {
                NativeMethods.DragFinish(hdrop);
            }
        }

        [Fact]
        public void Defaults_are_ole_and_allow_elevated()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                Assert.Equal(FileDropMode.Ole, window.FileDropMode);
                Assert.True(window.AllowElevatedFileDrop);
            });
        }

        [Fact]
        public void Win32_mode_registers_accept_files()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow
                {
                    Width = 300,
                    Height = 200,
                    FileDropMode = FileDropMode.Win32,
                };
                window.Show();
                try
                {
                    Assert.True(HasAcceptFiles(window));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Win32_mode_raises_file_drop_with_paths_and_point()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow
                {
                    Width = 300,
                    Height = 200,
                    FileDropMode = FileDropMode.Win32,
                };
                FileDropEventArgs received = null;
                window.FileDrop += (s, e) => received = e;
                window.Show();
                try
                {
                    nint hdrop = CreateDropFiles(new[] { @"C:\a.txt", @"C:\b.txt" }, 40, 30);
                    NativeMethods.SendMessage(
                        window.Handle, NativeConstants.WM_DROPFILES, hdrop, 0);

                    Assert.NotNull(received);
                    Assert.Equal(new[] { @"C:\a.txt", @"C:\b.txt" }, received.Files);
                    Assert.True(received.IsClientArea);

                    var source = PresentationSource.FromVisual(window);
                    Point expected = source.CompositionTarget.TransformFromDevice
                        .Transform(new Point(40, 30));
                    Assert.Equal(expected.X, received.Position.X, 3);
                    Assert.Equal(expected.Y, received.Position.Y, 3);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Non_client_drop_point_is_already_client_coordinates()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow
                {
                    Width = 300,
                    Height = 200,
                    FileDropMode = FileDropMode.Win32,
                };
                FileDropEventArgs received = null;
                window.FileDrop += (s, e) => received = e;
                window.Show();
                try
                {
                    // 真实拖动实测（Win11 26100）：非客户区落点 DragQueryPoint
                    // 返回 FALSE，但 pt 仍是客户区坐标（负值/越界），
                    // 并非 MSDN 所述的屏幕坐标；库不做 ScreenToClient，
                    // 直接把 pt 按 DPI 转 DIP
                    nint hdrop = CreateDropFiles(
                        new[] { @"C:\a.txt" }, -8, -31, nonClient: true);
                    NativeMethods.SendMessage(
                        window.Handle, NativeConstants.WM_DROPFILES, hdrop, 0);

                    Assert.NotNull(received);
                    Assert.False(received.IsClientArea);

                    var source = PresentationSource.FromVisual(window);
                    Point expected = source.CompositionTarget.TransformFromDevice
                        .Transform(new Point(-8, -31));
                    Assert.Equal(expected.X, received.Position.X, 3);
                    Assert.Equal(expected.Y, received.Position.Y, 3);

                    // 非客户区落点落在客户区原点左上方
                    Assert.True(received.Position.X < 0);
                    Assert.True(received.Position.Y < 0);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Switching_back_to_ole_restores_wpf_drop_target()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow
                {
                    Width = 300,
                    Height = 200,
                    FileDropMode = FileDropMode.Win32,
                };
                window.Show();
                try
                {
                    Assert.True(HasAcceptFiles(window));

                    // Win32 接管时已撤销 WPF 的 OLE 目标
                    window.FileDropMode = FileDropMode.Ole;
                    Assert.False(HasAcceptFiles(window));

                    // 切回 Win32 时库先 RevokeDragDrop：只有 OLE 目标
                    // 已被恢复，撤销才会成功并重新接管（置接收位）
                    window.FileDropMode = FileDropMode.Win32;
                    Assert.True(HasAcceptFiles(window));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Ole_mode_does_not_raise_file_drop()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                FileDropEventArgs received = null;
                window.FileDrop += (s, e) => received = e;
                window.Show();
                try
                {
                    Assert.False(HasAcceptFiles(window));

                    nint hdrop = CreateDropFiles(new[] { @"C:\a.txt" }, 10, 10);
                    NativeMethods.SendMessage(
                        window.Handle, NativeConstants.WM_DROPFILES, hdrop, 0);

                    Assert.Null(received);
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
