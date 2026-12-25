using System.Text;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>
    /// Win32 文件拖放（WM_DROPFILES/HDROP）：撤销 OLE 目标、注册接收、
    /// 解析文件列表与落点。OLE 接收路径不经过这里。
    /// </summary>
    internal static class Win32FileDrop
    {
        // 提权接收需要放行的三条消息：WM_DROPFILES 本体、跨完整性传递
        // 全局内存的未公开 WM_COPYGLOBALDATA、Shell/拖放组件的数据块
        internal static readonly uint[] ElevatedMessages =
        {
            NativeConstants.WM_DROPFILES,
            NativeConstants.WM_COPYGLOBALDATA,
            NativeConstants.WM_COPYDATA,
        };

        /// <summary>
        /// 撤销 WPF 在 HwndSource 创建时无条件注册的 OLE 拖放目标。
        /// 撤销后该窗口的 OLE 拖放（含控件级）失效；切回 Ole 时由
        /// WindowBase 反射 WPF internal 注册方法重新注册原生目标。
        /// </summary>
        internal static bool RevokeOleDrop(nint hwnd)
        {
            return NativeMethods.RevokeDragDrop(hwnd) >= 0;
        }

        /// <summary>注册/注销 WM_DROPFILES 接收（WS_EX_ACCEPTFILES 随同置摘）。</summary>
        internal static void AcceptFiles(nint hwnd, bool accept)
        {
            NativeMethods.DragAcceptFiles(hwnd, accept);
        }

        /// <summary>HDROP 中的文件数（拖放源未带文件时为 0）。</summary>
        internal static int GetFileCount(nint hdrop)
        {
            return (int)NativeMethods.DragQueryFile(hdrop, 0xFFFFFFFF, null, 0);
        }

        /// <summary>按序号取文件路径；越界/失败返回 null。</summary>
        internal static string GetFile(nint hdrop, int index)
        {
            uint length = NativeMethods.DragQueryFile(hdrop, (uint)index, null, 0);
            if (length == 0) return null;

            var buffer = new StringBuilder((int)length + 1);
            return NativeMethods.DragQueryFile(hdrop, (uint)index, buffer, (uint)buffer.Capacity) == 0
                ? null
                : buffer.ToString();
        }

        /// <summary>
        /// 落点查询（须在 DragFinish 前调用）：返回 true=落点在客户区。
        /// point 恒为客户区物理像素，非客户区落点为负值/越界；
        /// 不需要再 ScreenToClient。
        /// </summary>
        internal static bool QueryPoint(nint hdrop, out POINT point)
        {
            return NativeMethods.DragQueryPoint(hdrop, out point);
        }

        /// <summary>释放 HDROP；每次 WM_DROPFILES 必须调用一次。</summary>
        internal static void Finish(nint hdrop)
        {
            NativeMethods.DragFinish(hdrop);
        }
    }
}
