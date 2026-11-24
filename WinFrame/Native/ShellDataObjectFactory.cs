using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>
    /// 用 SHCreateDataObject 为文件集创建 Shell 数据对象：除 CF_HDROP 外
    /// 还带 FileNameW / Shell ID List Array 等完整语义（Outlook 附件、
    /// 资源管理器的复制/移动判定依赖它们）。
    /// 同父目录：父 PIDL = 共同父目录，child = 相对 PIDL；
    /// 跨目录：父 PIDL = 桌面文件夹，child = 绝对 PIDL（桌面 shell folder
    /// 是唯一接受绝对 child PIDL 的 folder，SHCreateDataObject 因此同样
    /// 支持跨目录）。Vista 以下或路径无效时返回 false，由调用方回退。
    /// </summary>
    internal static class ShellDataObjectFactory
    {
        private static readonly Guid IID_IDataObject = new Guid("0000010e-0000-0000-C000-000000000046");

        internal static bool TryCreateForFiles(string[] files, out IDataObject dataObject)
        {
            dataObject = null;
            if (files == null || files.Length == 0) return false;
            if (!OsInfo.IsVistaOrNewer) return false;

            var fullPidls = new nint[files.Length];
            nint folder = 0;
            try
            {
                for (int i = 0; i < files.Length; i++)
                {
                    fullPidls[i] = NativeMethods.ILCreateFromPath(files[i]);
                    if (fullPidls[i] == 0) return false;
                }

                // 父目录：克隆首项全路径 PIDL 后移除末项
                folder = NativeMethods.ILClone(fullPidls[0]);
                if (folder == 0) return false;
                if (!NativeMethods.ILRemoveLastID(folder)) return false;

                bool sameParent = true;
                for (int i = 1; i < files.Length; i++)
                {
                    nint other = NativeMethods.ILClone(fullPidls[i]);
                    if (other == 0) return false;
                    try
                    {
                        if (!NativeMethods.ILRemoveLastID(other) ||
                            !NativeMethods.ILIsEqual(folder, other))
                        {
                            sameParent = false;
                            break;
                        }
                    }
                    finally
                    {
                        NativeMethods.ILFree(other);
                    }
                }

                nint[] children;
                if (sameParent)
                {
                    // 相对子 PIDL：ILFindLastID 指向末项 ITEMID，父 PIDL 的
                    // 终止符恰好紧随其后，构成合法的相对 PIDL 区间
                    children = new nint[files.Length];
                    for (int i = 0; i < files.Length; i++)
                        children[i] = NativeMethods.ILFindLastID(fullPidls[i]);
                }
                else
                {
                    // 跨目录：改用桌面 PIDL 作父、绝对 PIDL 作 child。
                    // 不能沿用首项父目录：系统会把不在其下的项静默解析成
                    // 「该目录下的同名文件」，生成错误路径而不报错
                    NativeMethods.ILFree(folder);
                    folder = 0;
                    if (NativeMethods.SHGetSpecialFolderLocation(
                            0, NativeConstants.CSIDL_DESKTOP, out folder) < 0 ||
                        folder == 0)
                        return false;
                    children = fullPidls;
                }

                Guid riid = IID_IDataObject;
                nint unknown;
                int hr;
                try
                {
                    hr = NativeMethods.SHCreateDataObject(
                        folder, (uint)files.Length, children, null, ref riid, out unknown);
                }
                catch (EntryPointNotFoundException)
                {
                    return false;
                }
                if (hr < 0 || unknown == 0) return false;

                try
                {
                    dataObject = Marshal.GetObjectForIUnknown(unknown) as IDataObject;
                    return dataObject != null;
                }
                finally
                {
                    Marshal.Release(unknown);
                }
            }
            finally
            {
                for (int i = 0; i < fullPidls.Length; i++)
                {
                    if (fullPidls[i] != 0) NativeMethods.ILFree(fullPidls[i]);
                }
                if (folder != 0) NativeMethods.ILFree(folder);
            }
        }
    }
}
