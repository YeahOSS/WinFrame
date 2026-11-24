using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>
    /// STGMEDIUM（OLE 介质）的创建/深拷贝/释放。文件列表与 Shell 格式
    /// 走 HGLOBAL；ISTREAM 只出现在 helper 写入的 DragContext（需支持
    /// 克隆，否则目标端读不到、拖放图像不显示）。
    /// </summary>
    internal static class ComMedium
    {
        /// <summary>
        /// 字节数组 → 拥有所有权的 HGLOBAL 介质。空数据也分配 1 字节：
        /// GlobalAlloc(0) 与 GlobalSize 在空块上的行为不可靠，介质保持非空。
        /// </summary>
        internal static bool TryCreateFromBytes(byte[] data, out STGMEDIUM medium)
        {
            medium = default(STGMEDIUM);
            int length = data == null ? 0 : data.Length;
            nint size = length == 0 ? 1 : length;

            nint handle = NativeMethods.GlobalAlloc(
                NativeConstants.GMEM_MOVEABLE | NativeConstants.GMEM_ZEROINIT, size);
            if (handle == 0) return false;

            if (length > 0)
            {
                nint buffer = NativeMethods.GlobalLock(handle);
                if (buffer == 0)
                {
                    NativeMethods.GlobalFree(handle);
                    return false;
                }
                try
                {
                    Marshal.Copy(data, 0, buffer, length);
                }
                finally
                {
                    NativeMethods.GlobalUnlock(handle);
                }
            }

            medium.tymed = TYMED.TYMED_HGLOBAL;
            medium.unionmember = handle;
            medium.pUnkForRelease = IntPtr.Zero;
            return true;
        }

        /// <summary>
        /// 深拷贝：GetData 须把数据副本交给调用方（调用方随后自行释放），
        /// 不能共享源介质。HGLOBAL 复制内容；ISTREAM 走 IStream::Clone
        /// （IDragSourceHelper2 写入的 DragContext 就是 ISTREAM，Shell
        /// 目标端读不到它时拖放窗口/图像不会显示）。
        /// </summary>
        internal static bool TryClone(ref STGMEDIUM source, out STGMEDIUM clone)
        {
            clone = default(STGMEDIUM);
            if (source.unionmember == IntPtr.Zero) return false;

            if (source.tymed == TYMED.TYMED_HGLOBAL)
            {
                byte[] bytes = GetBytes(ref source);
                if (bytes == null) return false;
                return TryCreateFromBytes(bytes, out clone);
            }

            if (source.tymed == TYMED.TYMED_ISTREAM)
            {
                try
                {
                    object streamObject = Marshal.GetObjectForIUnknown(source.unionmember);
                    IStream stream = streamObject as IStream;
                    if (stream == null) return false;

                    IStream cloned;
                    stream.Clone(out cloned);
                    clone.tymed = TYMED.TYMED_ISTREAM;
                    clone.unionmember = Marshal.GetComInterfaceForObject(
                        cloned, typeof(IStream));
                    clone.pUnkForRelease = IntPtr.Zero;
                    return clone.unionmember != IntPtr.Zero;
                }
                catch (Exception)
                {
                    clone = default(STGMEDIUM);
                    return false;
                }
            }

            return false;
        }

        /// <summary>读 HGLOBAL 介质内容；非 HGLOBAL 或加锁失败返回 null。</summary>
        internal static byte[] GetBytes(ref STGMEDIUM medium)
        {
            if (medium.tymed != TYMED.TYMED_HGLOBAL || medium.unionmember == IntPtr.Zero)
                return null;

            int size = (int)NativeMethods.GlobalSize(medium.unionmember);
            if (size <= 0) return new byte[0];

            byte[] bytes = new byte[size];
            nint buffer = NativeMethods.GlobalLock(medium.unionmember);
            if (buffer == 0) return null;
            try
            {
                Marshal.Copy(buffer, bytes, 0, size);
            }
            finally
            {
                NativeMethods.GlobalUnlock(medium.unionmember);
            }
            return bytes;
        }

        /// <summary>释放介质（ReleaseStgMedium），并把结构清零防双释放。</summary>
        internal static void Release(ref STGMEDIUM medium)
        {
            NativeMethods.ReleaseStgMedium(ref medium);
            medium = default(STGMEDIUM);
        }
    }
}
