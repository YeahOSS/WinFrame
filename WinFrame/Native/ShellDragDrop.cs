using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>
    /// Shell 拖放辅助组件（DragDropHelper）：创建源端 helper、读取数据
    /// 对象上的拖放状态格式、刷新 Shell 拖放窗口。
    /// </summary>
    internal static class ShellDragDrop
    {
        /// <summary>
        /// 创建源端 helper；组件不可用（极旧系统/注册缺失）返回 null，
        /// 调用方按「无拖放图像」继续。
        /// </summary>
        internal static IDragSourceHelper2 TryCreateDragSourceHelper()
        {
            // helper 是拖放图像的增强项：任何创建失败都降级为「无图像」，不让
            // 异常穿出库。CLR 对 [ComImport] 类的激活在临时 STA 线程上偶发
            // 失败（InvalidComObjectException / QI 的 InvalidCastException，
            // 进程级 RCW 缓存命中已销毁对象），故捕获范围取 Exception
            try
            {
                return (IDragSourceHelper2)new DragDropHelper();
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// 读数据对象上的 4 字节整数格式（DragWindow=窗口句柄、
        /// IsShowingLayered=是否分层等）；缺失/介质不是 HGLOBAL 返回 false。
        /// </summary>
        internal static bool TryGetIntFormat(IDataObject dataObject, string format, out int value)
        {
            value = 0;
            if (dataObject == null) return false;

            FORMATETC fetc = ComFormats.Create(format, TYMED.TYMED_HGLOBAL);
            // 先 QueryGetData 探测（返回 HRESULT，不抛托管异常）：原生
            // Shell 数据对象（SHCreateDataObject 的 RCW）对缺失格式的
            // GetData 会抛 COMException，而 GiveFeedback 每帧都探测
            // DragWindow/IsShowingLayered——直接 GetData 会让 VS 调试器
            // 按「首次异常」刷满输出窗口，且每帧异常构造有开销
            if (dataObject.QueryGetData(ref fetc) != NativeConstants.S_OK)
                return false;

            STGMEDIUM medium;
            try
            {
                dataObject.GetData(ref fetc, out medium);
            }
            catch (COMException)
            {
                return false;
            }

            try
            {
                byte[] bytes = ComMedium.GetBytes(ref medium);
                if (bytes == null || bytes.Length < 4) return false;
                value = BitConverter.ToInt32(bytes, 0);
                return true;
            }
            finally
            {
                ComMedium.Release(ref medium);
            }
        }

        /// <summary>
        /// 读数据对象上的布尔格式（IsShowingLayered 等）：helper 只在
        /// 该状态有效时写入——格式存在即视为真；介质内有 4 字节时按
        /// 实际值判断（helper 可写 0 暂时隐藏）。缺失返回 false。
        /// </summary>
        internal static bool TryGetFormatBoolean(IDataObject dataObject, string format)
        {
            if (dataObject == null) return false;

            FORMATETC fetc = ComFormats.Create(format, TYMED.TYMED_HGLOBAL);
            // 先 QueryGetData 探测，理由同 TryGetIntFormat
            if (dataObject.QueryGetData(ref fetc) != NativeConstants.S_OK)
                return false;

            STGMEDIUM medium;
            try
            {
                dataObject.GetData(ref fetc, out medium);
            }
            catch (COMException)
            {
                return false;
            }

            try
            {
                byte[] bytes = ComMedium.GetBytes(ref medium);
                if (bytes == null) return false;
                if (bytes.Length == 0) return true;
                if (bytes.Length >= 4) return BitConverter.ToInt32(bytes, 0) != 0;
                return bytes[0] != 0;
            }
            finally
            {
                ComMedium.Release(ref medium);
            }
        }

        /// <summary>
        /// Shell 是否在显示分层拖放窗口（helper 已建拖放窗口）。为 false
        /// 时拖放图像不可见，调用方应改用兜底图像窗口。
        /// </summary>
        internal static bool IsShowingLayered(IDataObject dataObject)
        {
            return TryGetFormatBoolean(
                dataObject, NativeConstants.CFSTR_ISSHOWINGLAYERED);
        }

        /// <summary>
        /// 读数据对象上的 DragWindow（拖放窗口句柄）：格式存在且句柄
        /// 仍是有效窗口才返回 true。
        /// </summary>
        internal static bool TryGetDragWindow(IDataObject dataObject, out nint hwnd)
        {
            hwnd = 0;
            int dragWindow;
            if (!TryGetIntFormat(dataObject, NativeConstants.CFSTR_DRAGWINDOW, out dragWindow))
                return false;

            nint handle = (nint)dragWindow;
            if (handle == 0 || !NativeMethods.IsWindow(handle)) return false;
            hwnd = handle;
            return true;
        }

        /// <summary>
        /// 刷新 Shell 拖放窗口：拖放过程中源窗口状态变化后调用，让 Shell
        /// 重新计算拖放图像与描述的位置（异步投递）。拖放窗口不存在或
        /// 投递失败返回 false。
        /// </summary>
        internal static bool TryRefreshDragWindow(IDataObject dataObject)
        {
            nint hwnd;
            if (!TryGetDragWindow(dataObject, out hwnd)) return false;
            return NativeMethods.PostMessage(hwnd, NativeConstants.DDWM_UPDATEWINDOW, 0, 0);
        }

        // ── 目标端效果/描述映射 ──

        /// <summary>
        /// 把 DragDropEffects 数值（组合位；Scroll 位由调用方剔除）归并为
        /// 单个 OLE DROPEFFECT（helper 只接受单值：COPY=1/MOVE=2/LINK=4），
        /// 优先级 Copy &gt; Move &gt; Link，None = 0。
        /// </summary>
        internal static int NormalizeDropEffect(int dropEffects)
        {
            const int DropEffectCopy = 1;
            const int DropEffectMove = 2;
            const int DropEffectLink = 4;
            if ((dropEffects & DropEffectCopy) != 0) return DropEffectCopy;
            if ((dropEffects & DropEffectMove) != 0) return DropEffectMove;
            if ((dropEffects & DropEffectLink) != 0) return DropEffectLink;
            return 0;
        }

        /// <summary>
        /// 单个 DROPEFFECT → DropDescription 的 DROPIMAGE_* 图标类型
        /// （None 对应 DROPIMAGE_INVALID，即清除描述）。
        /// </summary>
        internal static int ResolveDropImageType(int dropEffect)
        {
            switch (dropEffect)
            {
                case 1: return NativeConstants.DROPIMAGE_COPY;
                case 2: return NativeConstants.DROPIMAGE_MOVE;
                case 4: return NativeConstants.DROPIMAGE_LINK;
                default: return NativeConstants.DROPIMAGE_INVALID;
            }
        }
    }
}
