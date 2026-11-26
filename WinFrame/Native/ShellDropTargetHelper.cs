using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>
    /// 目标端 Shell 拖放辅助（IDropTargetHelper）：接收拖放时显示 Shell
    /// 拖放图像与描述。所有方法静默失败（捕获一切异常 + 返回值检查）——
    /// helper 不可用或调用出错不得影响拖放本身，也不得让异常穿出 OLE
    /// 拖放的 COM 边界（异常穿过 COM 边界会终止进程）；坐标一律为屏幕
    /// 物理像素。
    /// </summary>
    internal sealed class ShellDropTargetHelper
    {
        private readonly IDropTargetHelper _helper;

        private ShellDropTargetHelper(IDropTargetHelper helper)
        {
            _helper = helper;
        }

        /// <summary>创建 helper；组件缺失（极旧系统/注册缺失）返回 null。</summary>
        internal static ShellDropTargetHelper TryCreate()
        {
            try
            {
                return new ShellDropTargetHelper(
                    DragDropHelperFactory.Create<IDropTargetHelper>());
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// 开始跟踪拖放：hwndTarget 为目标窗口句柄，xy 为屏幕物理像素，
        /// dropEffect 为归并后的单值 DROPEFFECT。
        /// </summary>
        internal bool DragEnter(nint hwndTarget, IDataObject dataObject,
            int x, int y, int dropEffect)
        {
            var point = new POINT { X = x, Y = y };
            try
            {
                return _helper.DragEnter(hwndTarget, dataObject, ref point,
                    dropEffect) >= 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        internal bool DragOver(int x, int y, int dropEffect)
        {
            var point = new POINT { X = x, Y = y };
            try
            {
                return _helper.DragOver(ref point, dropEffect) >= 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        internal void DragLeave()
        {
            try
            {
                _helper.DragLeave();
            }
            catch (Exception)
            {
            }
        }

        internal bool Drop(IDataObject dataObject, int x, int y, int dropEffect)
        {
            var point = new POINT { X = x, Y = y };
            try
            {
                return _helper.Drop(dataObject, ref point, dropEffect) >= 0;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
