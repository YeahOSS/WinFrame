using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>
    /// COM 数据对象的格式换算：名称 ↔ FORMATETC.cfFormat（标准 CF_* 与
    /// RegisterClipboardFormat 自定义格式），以及 FORMATETC 匹配规则。
    /// </summary>
    internal static class ComFormats
    {
        private static readonly object _sync = new object();
        private static readonly Dictionary<string, short> _formatByName = new Dictionary<string, short>();
        private static readonly Dictionary<short, string> _nameByFormat = new Dictionary<short, string>();

        /// <summary>格式名 → cfFormat；未注册的名称经 RegisterClipboardFormat 注册。</summary>
        internal static short FromName(string format)
        {
            lock (_sync)
            {
                short cached;
                if (_formatByName.TryGetValue(format, out cached)) return cached;

                short value;
                switch (format)
                {
                    case "Text":
                    case "UnicodeText":
                    case "String":
                        value = NativeConstants.CF_UNICODETEXT;
                        break;
                    case "FileDrop":
                        value = NativeConstants.CF_HDROP;
                        break;
                    case "Dib":
                    case "Bitmap":
                        value = NativeConstants.CF_DIB;
                        break;
                    default:
                        value = unchecked((short)NativeMethods.RegisterClipboardFormat(format));
                        break;
                }

                _formatByName[format] = value;
                return value;
            }
        }

        /// <summary>
        /// cfFormat → 格式名（SetData 被 helper 反向写入时用）：先查本库
        /// 注册缓存，再向系统反查（helper 等外部组件注册的格式）。
        /// </summary>
        internal static bool TryGetName(short cfFormat, out string name)
        {
            lock (_sync)
            {
                if (_nameByFormat.TryGetValue(cfFormat, out name)) return true;

                switch (cfFormat)
                {
                    case NativeConstants.CF_UNICODETEXT:
                        name = "UnicodeText";
                        break;
                    case NativeConstants.CF_HDROP:
                        name = "FileDrop";
                        break;
                    case NativeConstants.CF_DIB:
                        name = "Bitmap";
                        break;
                    default:
                        var buffer = new StringBuilder(256);
                        int length = NativeMethods.GetClipboardFormatName(
                            unchecked((uint)(ushort)cfFormat), buffer, buffer.Capacity);
                        if (length == 0)
                        {
                            name = null;
                            return false;
                        }
                        name = buffer.ToString();
                        break;
                }

                _nameByFormat[cfFormat] = name;
                _formatByName[name] = cfFormat;
                return true;
            }
        }

        /// <summary>按格式名创建 HGLOBAL 介质查询描述。</summary>
        internal static FORMATETC Create(string format, TYMED tymed)
        {
            return new FORMATETC
            {
                cfFormat = FromName(format),
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                // -1 = 任意索引（数据无分页语义）
                lindex = -1,
                tymed = tymed,
                ptd = IntPtr.Zero,
            };
        }

        /// <summary>
        /// 存储项能否满足查询：格式相同、介质类型有交集、请求内容形态、
        /// 索引兼容。lindex 的 -1 表示「任意索引」，存储侧与查询侧都成立：
        /// 存储 lindex=-1 的数据可满足任何查询索引（数据无分页语义），
        /// 查询 lindex=-1 则接受任意存储索引。Shell 目标端读 DragImageBits
        /// 时常传 0，若按严格相等会全部失配（拖放无图像）。
        /// </summary>
        internal static bool Matches(ref FORMATETC stored, ref FORMATETC query)
        {
            if (stored.cfFormat != query.cfFormat) return false;
            if ((query.tymed & stored.tymed) == 0) return false;
            if ((query.dwAspect & DVASPECT.DVASPECT_CONTENT) == 0) return false;
            if (query.lindex != -1 && stored.lindex != -1 && query.lindex != stored.lindex)
                return false;
            return true;
        }
    }
}
