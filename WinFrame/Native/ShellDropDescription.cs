using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>
    /// 拖放描述写入：把 DROPDESCRIPTION（图标类型 + 主文案 + 插入文案）
    /// 写进源数据对象的 "DropDescription" 格式，Shell 目标端 helper 据此
    /// 在拖放窗口下方渲染「复制到 …」。源端只有设置了
    /// DSH_ALLOWDROPDESCRIPTIONTEXT 才允许目标端写；拒绝时静默失败，
    /// 不影响拖放本身。
    /// </summary>
    internal static class ShellDropDescription
    {
        /// <summary>文案上限（DROPDESCRIPTION 定长 260，含结尾 NUL）。</summary>
        internal const int MaxTextLength = 259;

        /// <summary>
        /// 写描述：imageType = DROPIMAGE_*；失败（源端只读/E_NOTIMPL/
        /// 已释放）返回 false。
        /// </summary>
        internal static bool TryWrite(IDataObject dataObject, int imageType,
            string message, string insert)
        {
            if (dataObject == null) return false;

            var description = new DROPDESCRIPTION
            {
                type = imageType,
                szMessage = Truncate(message),
                szInsert = Truncate(insert),
            };

            // 先序列化为字节（与读回测试同一路径），再构造 HGLOBAL 介质
            int size = Marshal.SizeOf(typeof(DROPDESCRIPTION));
            byte[] bytes = new byte[size];
            GCHandle pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                Marshal.StructureToPtr(description,
                    pinned.AddrOfPinnedObject(), false);
            }
            finally
            {
                pinned.Free();
            }

            STGMEDIUM medium;
            if (!ComMedium.TryCreateFromBytes(bytes, out medium)) return false;

            FORMATETC format = ComFormats.Create(
                NativeConstants.CFSTR_DROPDESCRIPTION, TYMED.TYMED_HGLOBAL);
            bool success = false;
            try
            {
                // fRelease=true：成功后介质所有权归数据对象（原生 Shell
                // 数据对象只接受这种语义——目标端写描述是它实现的既定
                // 协议，fRelease=false 会因需要自行复制而被拒）；失败时
                // 所有权仍在本方，由下面的 finally 释放
                dataObject.SetData(ref format, ref medium, true);
                success = true;
            }
            catch (Exception)
            {
                // 源端不接受描述（只读/非 COM 视图等）静默：描述保持
                // 系统默认，不影响拖放本身
            }
            finally
            {
                if (!success) ComMedium.Release(ref medium);
            }
            return success;
        }

        private static string Truncate(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Length <= MaxTextLength
                ? value
                : value.Substring(0, MaxTextLength);
        }
    }
}
