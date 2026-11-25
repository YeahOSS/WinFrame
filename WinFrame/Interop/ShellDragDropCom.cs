using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace WinFrame.Interop
{
    // Shell 拖放辅助 COM 组件（shlobj_core.h 的 IDragSourceHelper2）。
    // WPF 无对应封装：由系统 DragDropHelper 把拖放图像（DragImageBits）
    // 与拖放窗口（DragWindow）写进源数据对象，目标端（Explorer/Shell）
    // 据此显示图像与「复制/移动」描述。

    // DragDropHelper 组件（CoCreateInstance 的类工厂）
    [ComImport]
    [Guid("4657278A-411B-11D2-839A-00C04FD918D0")]
    internal class DragDropHelper
    {
    }

    // 源端 v1（vtable：IUnknown → InitializeFromBitmap → InitializeFromWindow）
    [ComImport]
    [Guid("DE5BF786-477A-11D2-839D-00C04FD918D0")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDragSourceHelper
    {
        [PreserveSig]
        int InitializeFromBitmap(ref SHDRAGIMAGE psdi, IDataObject pdo);

        [PreserveSig]
        int InitializeFromWindow(nint hwnd, ref POINT ppt, IDataObject pdo);
    }

    // vtable：IUnknown → InitializeFromBitmap → InitializeFromWindow → SetFlags。
    // IDragSourceHelper2 继承 IDragSourceHelper，方法按继承顺序平铺声明
    // （COM interop 不展开接口继承，重声明 vtable 才逐位对齐）
    [ComImport]
    [Guid("83E07D0D-0C5F-4163-BF1A-60B274051E40")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDragSourceHelper2
    {
        // 以位图初始化拖放图像：psdi.hbmpDragImage 成功后所有权转移给
        // helper（勿再删除），psdi 其余字段描述尺寸/光标偏移/色键，pdo 即
        // 源数据对象（helper 往其中写 DragImageBits/IsShowingLayered/DragWindow）
        [PreserveSig]
        int InitializeFromBitmap(ref SHDRAGIMAGE psdi, IDataObject pdo);

        // 以窗口实时快照初始化（DRAGIMAGES 未使用；本库只走位图路径）
        [PreserveSig]
        int InitializeFromWindow(nint hwnd, ref POINT ppt, IDataObject pdo);

        // 在 InitializeFromBitmap 之前调用：DSH_ALLOWDROPDESCRIPTIONTEXT
        // 允许目标写 DropDescription 文本
        [PreserveSig]
        int SetFlags(uint dwFlags);
    }

    // 目标端 helper（vtable：DragEnter → DragLeave → DragOver → Drop → Show），
    // 由 DragDropHelper 同一组件的另一接口提供
    [ComImport]
    [Guid("4657278B-411B-11D2-839A-00C04FD918D0")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDropTargetHelper
    {
        [PreserveSig]
        int DragEnter(nint hwndTarget, IDataObject pdo, ref POINT ppt, int dwEffect);

        [PreserveSig]
        int DragLeave();

        [PreserveSig]
        int DragOver(ref POINT ppt, int dwEffect);

        [PreserveSig]
        int Drop(IDataObject pdo, ref POINT ppt, int dwEffect);

        [PreserveSig]
        int Show(bool fShow);
    }
}
