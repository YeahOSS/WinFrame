using System.Runtime.InteropServices;
using WinFrame.Interop;
using WinFrame.Native;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    // 窗口「即将生效」位置的记录，与按它取目标显示器的查询。
    //
    // WM_GETMINMAXINFO / WM_NCCALCSIZE 都在窗口移动**之前**到达，此刻按
    // 窗口句柄取显示器（MonitorFromWindow）拿到的还是旧屏：跨屏最大化时
    // 最大化矩形与客户区便按旧屏工作区算，窗口落不回目标屏（实测
    // Win+Shift 跨屏后客户区仍是原屏尺寸）。基座在 WM_WINDOWPOSCHANGING
    // 记下目标矩形，子类几何计算改按它取显示器即可。
    public abstract partial class WindowBase
    {
        private WINDOWPOS _pendingWindowPos;
        private bool _hasPendingWindowPos;

        /// <summary>
        /// WM_WINDOWPOSCHANGING 的可改写钩子（lParam=`WINDOWPOS*`）：子类在此
        /// 修正「即将生效」的目标矩形。默认不改。
        /// </summary>
        private protected virtual void OnWindowPosChanging(nint lParam)
        {
        }

        // WndProc 的 WM_WINDOWPOSCHANGING 分支调用
        private void RecordPendingWindowPos(nint lParam)
        {
            _pendingWindowPos = (WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(WINDOWPOS));
            _hasPendingWindowPos = true;
        }

        /// <summary>
        /// 窗口「即将生效」位置所在显示器的显示器矩形与工作区。给
        /// WM_GETMINMAXINFO / WM_NCCALCSIZE 这类**先于移动**到达的消息用。
        /// </summary>
        private protected bool TryGetTargetMonitorBounds(out RECT monitorBounds, out RECT workArea)
        {
            monitorBounds = default(RECT);
            workArea = default(RECT);
            if (_hwnd == 0)
                return false;
            return MonitorArea.TryGetBoundsAtRect(GetTargetWindowRect(), out monitorBounds, out workArea);
        }

        // 目标矩形：WINDOWPOS 的 x/y 受 SWP_NOMOVE、cx/cy 受 SWP_NOSIZE
        // 约束，置位的分量无意义，按窗口当前值补
        private RECT GetTargetWindowRect()
        {
            NativeMethods.GetWindowRect(_hwnd, out RECT current);
            if (!_hasPendingWindowPos)
                return current;

            uint flags = _pendingWindowPos.flags;
            int left = (flags & SWP_NOMOVE) == 0 ? _pendingWindowPos.x : current.left;
            int top = (flags & SWP_NOMOVE) == 0 ? _pendingWindowPos.y : current.top;
            int width = (flags & SWP_NOSIZE) == 0
                ? _pendingWindowPos.cx
                : current.right - current.left;
            int height = (flags & SWP_NOSIZE) == 0
                ? _pendingWindowPos.cy
                : current.bottom - current.top;

            return new RECT { left = left, top = top, right = left + width, bottom = top + height };
        }
    }
}
