using System;
using System.Windows;
using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>窗口状态只读 DP：WM_ENABLE / SIZEMOVE 循环 / 拖拽类型推定。</summary>
    public class WindowStateTests
    {
        private sealed class TestWindow : SystemWindow
        {
            // 合成的 SC_MOVE/SC_SIZE / 边框 NCLBUTTONDOWN 若落到 DefWindowProc 会进入
            // 模态拖拽循环挂死测试——认领这三类，其余命令（如 SC_MAXIMIZE）放行
            protected override IntPtr OnWndProc(int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
            {
                if (msg == (int)WM_NCLBUTTONDOWN)
                {
                    handled = true;
                }
                else if (msg == (int)WM_SYSCOMMAND)
                {
                    long cmd = wParam.ToInt64() & SC_MASK;
                    if (cmd == SC_MOVE || cmd == SC_SIZE)
                        handled = true;
                }
                return IntPtr.Zero;
            }
        }

        [Fact]
        public void Enable_message_toggles_IsWin32Enabled()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    Assert.True(window.IsWin32Enabled);
                    NativeMethods.SendMessage(window.Handle, WM_ENABLE, 0, 0);
                    Assert.False(window.IsWin32Enabled);
                    NativeMethods.SendMessage(window.Handle, WM_ENABLE, 1, 0);
                    Assert.True(window.IsWin32Enabled);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Syscommand_sc_size_marks_resizing()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    Assert.Equal(SizeMoveState.None, window.SizeMoveState);
                    NativeMethods.SendMessage(window.Handle, WM_SYSCOMMAND, SC_SIZE, 0);
                    NativeMethods.SendMessage(window.Handle, WM_ENTERSIZEMOVE, 0, 0);
                    Assert.Equal(SizeMoveState.Resizing, window.SizeMoveState);
                    NativeMethods.SendMessage(window.Handle, WM_EXITSIZEMOVE, 0, 0);
                    Assert.Equal(SizeMoveState.None, window.SizeMoveState);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void StateChanging_fires_before_maximize_executes()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                WindowState? requested = null;
                bool wasNormalAtEvent = false;
                window.StateChanging += (s, e) =>
                {
                    requested = e.NewState;
                    wasNormalAtEvent = window.WindowState == WindowState.Normal;   // 事前：尚未切换
                };
                window.Show();
                try
                {
                    NativeMethods.SendMessage(window.Handle, WM_SYSCOMMAND, SC_MAXIMIZE, 0);
                    Assert.Equal(WindowState.Maximized, requested);
                    Assert.True(wasNormalAtEvent);
                    Assert.Equal(WindowState.Maximized, window.WindowState);   // 未取消，命令照常执行
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void StateChanging_cancel_swallows_command()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                window.StateChanging += (s, e) =>
                {
                    if (e.NewState == WindowState.Maximized) e.Cancel = true;
                };
                window.Show();
                try
                {
                    NativeMethods.SendMessage(window.Handle, WM_SYSCOMMAND, SC_MAXIMIZE, 0);
                    Assert.Equal(WindowState.Normal, window.WindowState);   // 已取消，保持原状
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Nc_hit_test_classifies_drag_kind()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    // 鼠标拖边框不经 WM_SYSCOMMAND，类型由 HT 码推定
                    NativeMethods.SendMessage(window.Handle, WM_NCLBUTTONDOWN, (nint)(int)HitTestCode.BottomRight, 0);
                    NativeMethods.SendMessage(window.Handle, WM_ENTERSIZEMOVE, 0, 0);
                    Assert.Equal(SizeMoveState.Resizing, window.SizeMoveState);
                    NativeMethods.SendMessage(window.Handle, WM_EXITSIZEMOVE, 0, 0);

                    NativeMethods.SendMessage(window.Handle, WM_NCLBUTTONDOWN, (nint)(int)HitTestCode.Caption, 0);
                    NativeMethods.SendMessage(window.Handle, WM_ENTERSIZEMOVE, 0, 0);
                    Assert.Equal(SizeMoveState.Moving, window.SizeMoveState);
                    NativeMethods.SendMessage(window.Handle, WM_EXITSIZEMOVE, 0, 0);
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
