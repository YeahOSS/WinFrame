using System;
using System.Reflection;
using System.Windows;
using WinFrame.Interop;
using WinFrame.Native;

namespace WinFrame
{
    // 文件拖放接收：Ole（默认，WPF 原生 AllowDrop/Drop）与 Win32（WM_DROPFILES）。
    // 提权时仅 Win32 路径放行 UIPI 拖放消息（默认 true）——Ole 跨完整性
    // 卡在 COM 代理，消息放行无效，不放行也不扩大攻击面。
    public abstract partial class WindowBase
    {
        // Win32 路径提权接收需要放行的三条消息（WM_COPYGLOBALDATA 是
        // 跨完整性传递全局内存的未公开消息）
        private static readonly uint[] ElevatedFileDropMessages =
        {
            NativeConstants.WM_DROPFILES,
            NativeConstants.WM_COPYGLOBALDATA,
            NativeConstants.WM_COPYDATA,
        };

        // WPF 的 OLE 拖放注册是无状态的：DragDrop.RegisterDropTarget(IntPtr)
        // （internal）每次都新建 OleDropTarget 并 RegisterDragDrop，与
        // HwndSource 构造时同一路径。反射缓存该方法用于 Win32 → Ole 恢复；
        // 旧运行时缺该方法时缓存为 null（降级为不可恢复）
        private static readonly MethodInfo WpfRegisterDropTargetMethod = typeof(DragDrop)
            .GetMethod(
                "RegisterDropTarget",
                BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new[] { typeof(IntPtr) },
                null);

        public static readonly DependencyProperty FileDropModeProperty =
            DependencyProperty.Register(nameof(FileDropMode), typeof(FileDropMode), typeof(WindowBase),
                new PropertyMetadata(FileDropMode.Ole, OnFileDropModeChanged));

        /// <summary>
        /// 文件拖放接收路径，默认 Ole。Ole 走 WPF 原生 AllowDrop/Drop；
        /// Win32 在句柄就绪时撤销窗口的 OLE 拖放目标并注册 WM_DROPFILES，
        /// 收到文件时触发 <see cref="FileDrop"/>。切回 Ole 时库摘除 Win32
        /// 接收并反射调用 WPF internal 的 DragDrop.RegisterDropTarget 恢复
        /// 原生 OLE 目标（含控件级拖放）；该方法不可用或调用失败时退回
        /// 撤销后的状态（不可恢复，需重建窗口）。OLE 模式下库不自动设置
        /// AllowDrop。
        /// </summary>
        public FileDropMode FileDropMode
        {
            get => (FileDropMode)GetValue(FileDropModeProperty);
            set => SetValue(FileDropModeProperty, value);
        }

        public static readonly DependencyProperty AllowElevatedFileDropProperty =
            DependencyProperty.Register(nameof(AllowElevatedFileDrop), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(true, OnAllowElevatedFileDropChanged));

        /// <summary>
        /// 提权进程是否放行 Win32 拖放消息（WM_DROPFILES / WM_COPYGLOBALDATA /
        /// WM_COPYDATA），默认 true。仅 Win32 路径已接管且当前进程提权时生效：
        /// Ole 模式不放行（OLE 跨完整性被 COM 代理拦截，放行也收不到），
        /// 非提权不加过滤面。置 false 会按消息撤销放行；系统无调用方引用
        /// 计数，同窗口同消息若还有别的放行者会一并移除（方向是功能退化，
        /// 不是安全放松）。放行只影响消息投递，不改变 COM/文件系统权限边界。
        /// </summary>
        public bool AllowElevatedFileDrop
        {
            get => (bool)GetValue(AllowElevatedFileDropProperty);
            set => SetValue(AllowElevatedFileDropProperty, value);
        }

        /// <summary>Win32 模式收到 WM_DROPFILES 时触发（HDROP 释放后触发）。</summary>
        public event EventHandler<FileDropEventArgs> FileDrop;

        // Win32 路径是否已成功接管（RevokeDragDrop 成功 + DragAcceptFiles）
        private bool _win32FileDropActive;
        // 本窗口是否已放行拖放三消息（撤销只针对本库放行过的窗口）
        private bool _elevatedFileDropAllowed;

        private static void OnFileDropModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var w = (WindowBase)d;
            if (w._hwnd != 0)
                w.ApplyFileDrop();
        }

        private static void OnAllowElevatedFileDropChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var w = (WindowBase)d;
            if (w._hwnd != 0)
                w.ApplyElevatedFileDropFilter();
        }

        // 基座在句柄就绪序列里调用一次；属性变更回调同路径。
        // 先接管 Win32（置 _win32FileDropActive），过滤放行再按接管状态决定
        private void ApplyFileDrop()
        {
            ApplyFileDropMode();
            ApplyElevatedFileDropFilter();
        }

        // 只有提权进程才可能被 UIPI 过滤；非提权不加过滤面。
        // 仅 Win32 路径需要放行：Ole 路径的瓶颈是跨完整性 COM 代理，
        // 窗口消息放行无效，不放行以缩小提权窗口的攻击面。
        private void ApplyElevatedFileDropFilter()
        {
            bool shouldAllow = _win32FileDropActive && AllowElevatedFileDrop;

            if (shouldAllow)
            {
                if (!ProcessElevation.IsElevated || _elevatedFileDropAllowed) return;
                if (WindowMessageFilter.AllowAll(_hwnd, ElevatedFileDropMessages))
                    _elevatedFileDropAllowed = true;
                return;
            }

            // 只撤销本库放行过的窗口：系统无引用计数，对未放行窗口
            // 调 RevokeAll 会误伤其他组件的放行位
            if (!_elevatedFileDropAllowed) return;
            WindowMessageFilter.RevokeAll(_hwnd, ElevatedFileDropMessages);
            _elevatedFileDropAllowed = false;
        }

        private void ApplyFileDropMode()
        {
            if (FileDropMode == FileDropMode.Win32)
            {
                if (_win32FileDropActive) return;

                // 先撤销 WPF 无条件的 OLE 目标；失败则不接管（避免双注册）
                if (!Win32FileDrop.RevokeOleDrop(_hwnd)) return;

                Win32FileDrop.AcceptFiles(_hwnd, true);
                _win32FileDropActive = true;
                return;
            }

            // 切回 Ole：摘除 Win32 接收并恢复 WPF 原生 OLE 目标。
            // 恢复走 WPF internal 注册方法（撤销后的空注册位才可重注册）；
            // 不可用时保持撤销状态，即退回「不可恢复」语义。
            if (!_win32FileDropActive) return;
            Win32FileDrop.AcceptFiles(_hwnd, false);
            _win32FileDropActive = false;
            TryRestoreWpfDropTarget(_hwnd);
        }

        // 切回 Ole 时重新注册 WPF 原生 OLE 目标（命中测试 / AllowDrop /
        // Drop 路由与控件级拖放一并恢复）。反射方法不可用或调用失败时
        // 返回 false，库保持撤销状态（窗口需重建才能恢复 OLE 拖放）
        private static bool TryRestoreWpfDropTarget(IntPtr hwnd)
        {
            if (WpfRegisterDropTargetMethod == null || hwnd == IntPtr.Zero) return false;
            try
            {
                WpfRegisterDropTargetMethod.Invoke(null, new object[] { hwnd });
                return true;
            }
            catch
            {
                return false;
            }
        }

        // WM_DROPFILES：无论模式都 DragFinish 一次；事件在 HDROP 释放后触发
        private IntPtr HandleDropFiles(IntPtr hdrop, ref bool handled)
        {
            handled = true;

            int count = Win32FileDrop.GetFileCount(hdrop);
            var files = count > 0 ? new string[count] : new string[0];
            for (int i = 0; i < count; i++)
                files[i] = Win32FileDrop.GetFile(hdrop, i) ?? string.Empty;

            bool isClientArea = Win32FileDrop.QueryPoint(hdrop, out POINT point);
            Win32FileDrop.Finish(hdrop);

            // Ole 模式收到（通常不会发生）：只释放，不触发事件
            if (!_win32FileDropActive) return IntPtr.Zero;

            // pt 恒为客户区物理像素：非客户区落点为负值或越界（实测
            // Win11 26100；MSDN 所述「非客户区返回屏幕坐标」不成立），
            // 直接按客户区坐标转 DIP，不做 ScreenToClient
            int dropX = point.X;
            // RTL 下 WPF 给 HWND 置 WS_EX_LAYOUTRTL：客户区 x 自右缘起算，
            // 而 FileDropEventArgs 的落点是 WPF 客户区坐标（自左缘），翻转
            if (IsRightToLeft && NativeMethods.GetClientRect(_hwnd, out RECT client))
                dropX = client.right - point.X;
            FileDrop?.Invoke(this, new FileDropEventArgs(
                files, DeviceToDip(dropX, point.Y), isClientArea));
            return IntPtr.Zero;
        }

        // 窗口关闭：摘除 WM_DROPFILES 接收（窗口销毁时系统清理 OLE 目标与放行位）
        private void ReleaseFileDrop()
        {
            if (_hwnd != 0 && _win32FileDropActive)
            {
                Win32FileDrop.AcceptFiles(_hwnd, false);
                _win32FileDropActive = false;
            }
            _elevatedFileDropAllowed = false;
        }
    }
}
