using System;
using System.Windows;
using System.Windows.Interop;
using WinFrame.Native;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    /// <summary>
    /// 全部窗口类型的基座：统一 WndProc 管线与初始化时序契约。
    /// </summary>
    public abstract partial class WindowBase : Window
    {
        private nint _hwnd;
        private bool _isDwmEnabled;

        /// <summary>底层窗口句柄；<see cref="OnHandleReady"/> 之前为 0。</summary>
        protected internal nint Handle => _hwnd;

        /// <summary>
        /// DWM 合成是否启用。<see cref="OnHandleReady"/> 执行期间尚未赋值（恒 false），
        /// 其中的分支不得依赖本属性。
        /// </summary>
        protected internal bool IsDwmEnabled => _isDwmEnabled;

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            _hwnd = new WindowInteropHelper(this).Handle;
            if (_hwnd == 0) return;

            HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);

            // 时序契约：子类初始化（OnHandleReady）完成后基座才采集 DWM 状态。
            // 窗口刚创建时 DWM 框架状态未就绪，先采集会让子类拿到半成品状态做分支
            OnHandleReady();
            _isDwmEnabled = DwmWindow.IsCompositionEnabled();
            ApplyDwmAppearance();
        }

        /// <summary>HWND 就绪通知：子类在此做样式/DWM 初始化。</summary>
        protected virtual void OnHandleReady()
        {
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            switch ((uint)msg)
            {
                case WM_ENTERSIZEMOVE:
                    SetValue(SizeMoveStatePropertyKey, _pendingSizeMove);
                    break;

                case WM_EXITSIZEMOVE:
                    SetValue(SizeMoveStatePropertyKey, SizeMoveState.None);
                    break;

                case WM_ENABLE:
                    HandleEnable(wParam);
                    break;

                case WM_SYSCOMMAND:
                    HandleSysCommandSizeMove(wParam);
                    if (HandleSysCommandStateChanging(wParam))
                    {
                        handled = true;   // 消费者取消：吞掉命令
                        return IntPtr.Zero;
                    }
                    break;

                case WM_NCLBUTTONDOWN:
                    HandleNcLButtonDown(wParam);
                    break;
            }

            return OnWndProc(msg, wParam, lParam, ref handled);
        }

        /// <summary>子类消息钩子；handled 置 true 时返回值即消息结果。</summary>
        protected virtual IntPtr OnWndProc(int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
            => IntPtr.Zero;
    }
}
