using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using WinFrame.Interop;
using WinFrame.Native;
using WpfIDataObject = System.Windows.IDataObject;

namespace WinFrame
{
    /// <summary>
    /// Shell 拖放数据对象：自实现 COM IDataObject（格式可控、介质所有权
    /// 明确），供 IDragSourceHelper 写入拖放图像（DragImageBits 等）、
    /// 作为 DragDrop.DoDragDrop 的数据源；同时提供 WPF IDataObject 视图。
    /// 介质：HGLOBAL 读写；ISTREAM 仅拷贝（helper 写入的 DragContext）。
    /// 值类型：string / byte[] / string[]（文件）。
    /// </summary>
    public sealed class ShellDataObject : IDataObject, WpfIDataObject, IDisposable
    {
        private sealed class Entry
        {
            internal string Name;
            internal FORMATETC Format;
            internal STGMEDIUM Medium;
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly object _sync = new object();
        private bool _disposed;

        public ShellDataObject()
        {
        }

        /// <summary>
        /// 把任意 WPF 数据对象转成 Shell 数据对象：逐个格式取托管值后
        /// 重新存储。转换不了的格式跳过（尽力而为）。
        /// </summary>
        public static ShellDataObject FromDataObject(WpfIDataObject source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));

            var result = new ShellDataObject();
            string[] formats = source.GetFormats();
            if (formats != null)
            {
                foreach (string format in formats)
                {
                    try
                    {
                        object value = source.GetData(format);
                        if (value != null) result.SetData(format, value);
                    }
                    catch (Exception)
                    {
                        // 单个格式取值/转换失败不影响其它格式
                    }
                }
            }
            return result;
        }

        /// <summary>存 Unicode 文本（CF_UNICODETEXT）。</summary>
        public void SetText(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            SetText("Text", text);
        }

        /// <summary>存文件拖放（CF_HDROP，Unicode 多字符串）。</summary>
        public void SetFileDrop(string[] files)
        {
            if (files == null) throw new ArgumentNullException(nameof(files));
            ThrowIfDisposed();

            int headerSize = Marshal.SizeOf(typeof(DROPFILES));
            string payload = string.Join("\0", files) + "\0\0";
            byte[] text = Encoding.Unicode.GetBytes(payload);

            byte[] data = new byte[headerSize + text.Length];
            // DROPFILES 头按字段顺序小端写入（Pack=1）：
            // pFiles=结构大小、pt=(0,0)、fNC=0、fWide=1
            WriteInt32(data, 0, headerSize);
            WriteInt32(data, 4, 0);
            WriteInt32(data, 8, 0);
            WriteInt32(data, 12, 0);
            WriteInt32(data, 16, 1);
            Buffer.BlockCopy(text, 0, data, headerSize, text.Length);

            SetBytes("FileDrop", data);
        }

        /// <summary>存任意字节（自定义 Shell 格式用，如 Shell IDList Array）。</summary>
        public void SetBytes(string format, byte[] data)
        {
            if (format == null) throw new ArgumentNullException(nameof(format));
            if (data == null) throw new ArgumentNullException(nameof(data));
            ThrowIfDisposed();

            FORMATETC fetc = ComFormats.Create(format, TYMED.TYMED_HGLOBAL);
            STGMEDIUM medium;
            if (!ComMedium.TryCreateFromBytes(data, out medium))
                throw new InvalidOperationException(
                    "Failed to allocate a global memory medium.");

            ReplaceEntry(format, ref fetc, ref medium);
        }

        /// <summary>
        /// 按格式存托管值：string[]=文件列表（CF_HDROP）、string=文本、
        /// byte[]/Stream=字节；其它类型抛 ArgumentException。
        /// </summary>
        public void SetData(string format, object value)
        {
            if (format == null) throw new ArgumentNullException(nameof(format));
            ThrowIfDisposed();
            if (value == null)
            {
                RemoveFormat(format);
                return;
            }

            var files = value as string[];
            if (files != null)
            {
                SetFileDrop(files);
                return;
            }

            var text = value as string;
            if (text != null)
            {
                SetText(format, text);
                return;
            }

            var bytes = value as byte[];
            if (bytes != null)
            {
                SetBytes(format, bytes);
                return;
            }

            var stream = value as Stream;
            if (stream != null)
            {
                SetBytes(format, ReadAllBytes(stream));
                return;
            }

            throw new ArgumentException(
                "Only string, byte[], string[] and Stream are supported; got " +
                value.GetType().FullName + ".", nameof(value));
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                for (int i = 0; i < _entries.Count; i++)
                {
                    STGMEDIUM medium = _entries[i].Medium;
                    ComMedium.Release(ref medium);
                }
                _entries.Clear();
            }
        }

        // ── 内部助手 ──

        private void SetText(string format, string text)
        {
            // CF_UNICODETEXT 语义：单个结尾 NUL
            SetBytes(format, Encoding.Unicode.GetBytes(text + "\0"));
        }

        private void ReplaceEntry(string name, ref FORMATETC format, ref STGMEDIUM medium)
        {
            lock (_sync)
            {
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (_entries[i].Format.cfFormat != format.cfFormat) continue;
                    STGMEDIUM old = _entries[i].Medium;
                    ComMedium.Release(ref old);
                    _entries[i].Name = name;
                    _entries[i].Format = format;
                    _entries[i].Medium = medium;
                    return;
                }
                _entries.Add(new Entry { Name = name, Format = format, Medium = medium });
            }
        }

        private void RemoveFormat(string format)
        {
            short cfFormat = ComFormats.FromName(format);
            lock (_sync)
            {
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (_entries[i].Format.cfFormat != cfFormat) continue;
                    STGMEDIUM old = _entries[i].Medium;
                    ComMedium.Release(ref old);
                    _entries.RemoveAt(i);
                    return;
                }
            }
        }

        private Entry FindEntry(ref FORMATETC query)
        {
            lock (_sync)
            {
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (ComFormats.Matches(ref _entries[i].Format, ref query))
                        return _entries[i];
                }
            }
            return null;
        }

        private string[] GetFormatNames()
        {
            lock (_sync)
            {
                var names = new string[_entries.Count];
                for (int i = 0; i < _entries.Count; i++) names[i] = _entries[i].Name;
                return names;
            }
        }

        private object GetManagedValue(string format)
        {
            if (format == null) return null;
            FORMATETC query = ComFormats.Create(format, TYMED.TYMED_HGLOBAL);
            Entry entry = FindEntry(ref query);
            if (entry == null) return null;

            byte[] bytes = ComMedium.GetBytes(ref entry.Medium);
            if (bytes == null) return null;
            if (entry.Format.cfFormat == NativeConstants.CF_HDROP)
                return ParseFileDrop(bytes);
            if (entry.Format.cfFormat == NativeConstants.CF_UNICODETEXT)
                return ParseUnicodeText(bytes);
            return bytes;
        }

        private bool HasFormat(string format)
        {
            if (format == null) return false;
            FORMATETC query = ComFormats.Create(format, TYMED.TYMED_HGLOBAL);
            return FindEntry(ref query) != null;
        }

        private static string[] ParseFileDrop(byte[] data)
        {
            // DROPFILES 头：pFiles=文件名区偏移（字节），fWide=是否 UTF-16
            if (data == null || data.Length < 20) return new string[0];

            int offset = BitConverter.ToInt32(data, 0);
            int wide = BitConverter.ToInt32(data, 16);
            if (offset < 20 || offset > data.Length) return new string[0];

            string text = wide != 0
                ? Encoding.Unicode.GetString(data, offset, data.Length - offset)
                : Encoding.Default.GetString(data, offset, data.Length - offset);
            return text.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
        }

        private static string ParseUnicodeText(byte[] data)
        {
            if (data == null || data.Length == 0) return string.Empty;
            int length = data.Length - (data.Length % 2);
            return Encoding.Unicode.GetString(data, 0, length).TrimEnd('\0');
        }

        private static byte[] ReadAllBytes(Stream stream)
        {
            var buffer = new MemoryStream();
            var chunk = new byte[8192];
            int read;
            while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
                buffer.Write(chunk, 0, read);
            return buffer.ToArray();
        }

        private static void WriteInt32(byte[] data, int offset, int value)
        {
            byte[] bytes = BitConverter.GetBytes(value);
            Buffer.BlockCopy(bytes, 0, data, offset, 4);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ShellDataObject));
        }

        // ── COM IDataObject ──

        void IDataObject.GetData(ref FORMATETC format, out STGMEDIUM medium)
        {
            // COM 接口实现不抛托管异常：拖放目标会探测大量不存在的格式
            // （DragWindow / IsComputingImage / Shell ID List Array 等），
            // 抛 COMException 虽是规范应答，但 VS 调试器按「首次异常」
            // 反复中断，表现为拖放卡死。缺格式/已释放一律返回空介质
            // （S_OK，tymed=0），与 WPF / WinForms DataObject 一致。
            medium = default(STGMEDIUM);
            if (_disposed) return;

            Entry entry = FindEntry(ref format);
            if (entry != null) ComMedium.TryClone(ref entry.Medium, out medium);
        }

        void IDataObject.GetDataHere(ref FORMATETC format, ref STGMEDIUM medium)
        {
            // 拖放目标不做 in-place 读取；静默返回（不抛，见 GetData 注释）
        }

        int IDataObject.QueryGetData(ref FORMATETC format)
        {
            if (_disposed) return NativeConstants.DV_E_FORMATETC;
            return FindEntry(ref format) != null
                ? NativeConstants.S_OK
                : NativeConstants.DV_E_FORMATETC;
        }

        int IDataObject.GetCanonicalFormatEtc(ref FORMATETC formatIn, out FORMATETC formatOut)
        {
            // 没有不同的规范形式：输出与输入相同、ptd 置空。
            // DATA_S_SAMEFORMATETC 是 S_FALSE 类成功码（WPF/WinForms
            // DataObject 同款应答）；E_NOTIMPL 会让部分目标端按失败处理
            formatOut = formatIn;
            formatOut.ptd = IntPtr.Zero;
            return NativeConstants.DATA_S_SAMEFORMATETC;
        }

        void IDataObject.SetData(ref FORMATETC formatIn, ref STGMEDIUM medium, bool release)
        {
            // 拖放结束（DoDragDrop 返回）后 OLE/helper 仍可能有延迟写入，
            // 此时静默忽略；若调用方把介质交给我们（fRelease），先释放
            if (_disposed)
            {
                if (release) ComMedium.Release(ref medium);
                return;
            }

            STGMEDIUM owned;
            if (release)
            {
                // fRelease=true：调用方把介质所有权交给我们
                owned = medium;
            }
            else if (!ComMedium.TryClone(ref medium, out owned))
            {
                // 介质类型不支持：静默忽略（不抛，见 GetData 注释）
                return;
            }

            string name;
            if (!ComFormats.TryGetName(formatIn.cfFormat, out name))
            {
                name = "ClipboardFormat" +
                    formatIn.cfFormat.ToString(CultureInfo.InvariantCulture);
            }
            ReplaceEntry(name, ref formatIn, ref owned);
        }

        IEnumFORMATETC IDataObject.EnumFormatEtc(DATADIR direction)
        {
            // 只支持 DATADIR_GET；其它方向给空枚举器（不抛，见 GetData 注释）
            if (direction != DATADIR.DATADIR_GET || _disposed)
                return new ManagedFormatEnumerator(new FORMATETC[0]);

            FORMATETC[] formats;
            lock (_sync)
            {
                formats = new FORMATETC[_entries.Count];
                for (int i = 0; i < _entries.Count; i++) formats[i] = _entries[i].Format;
            }

            // 始终用受管枚举器：与 WPF DataObject 同路，由 CLR 提供跨进程
            // 封送；urlmon CreateFormatEnumerator 返回原生对象，其代理/封送
            // 注册不可控，OLE 拖放目标进程枚举时可能挂起或失败
            return new ManagedFormatEnumerator(formats);
        }

        int IDataObject.DAdvise(
            ref FORMATETC format, ADVF advf, IAdviseSink adviseSink, out int connection)
        {
            connection = 0;
            return NativeConstants.OLE_E_ADVISENOTSUPPORTED;
        }

        void IDataObject.DUnadvise(int connection)
        {
            // 无连接可撤；静默返回（不抛，见 GetData 注释）
        }

        int IDataObject.EnumDAdvise(out IEnumSTATDATA enumAdvise)
        {
            enumAdvise = null;
            return NativeConstants.OLE_E_ADVISENOTSUPPORTED;
        }

        // ── WPF IDataObject 视图 ──

        object WpfIDataObject.GetData(string format)
        {
            return GetManagedValue(format);
        }

        object WpfIDataObject.GetData(Type format)
        {
            return format == null ? null : GetManagedValue(format.FullName);
        }

        object WpfIDataObject.GetData(string format, bool autoConvert)
        {
            return GetManagedValue(format);
        }

        bool WpfIDataObject.GetDataPresent(string format)
        {
            return HasFormat(format);
        }

        bool WpfIDataObject.GetDataPresent(Type format)
        {
            return format != null && HasFormat(format.FullName);
        }

        bool WpfIDataObject.GetDataPresent(string format, bool autoConvert)
        {
            return HasFormat(format);
        }

        string[] WpfIDataObject.GetFormats()
        {
            return GetFormatNames();
        }

        string[] WpfIDataObject.GetFormats(bool autoConvert)
        {
            return GetFormatNames();
        }

        void WpfIDataObject.SetData(object data)
        {
            if (data == null) return;
            var files = data as string[];
            if (files != null)
            {
                SetFileDrop(files);
                return;
            }
            var text = data as string;
            if (text != null)
            {
                SetText(text);
                return;
            }
            SetData(data.GetType().FullName, data);
        }

        void WpfIDataObject.SetData(string format, object data)
        {
            SetData(format, data);
        }

        void WpfIDataObject.SetData(Type format, object data)
        {
            if (format == null) throw new ArgumentNullException(nameof(format));
            SetData(format.FullName, data);
        }

        void WpfIDataObject.SetData(string format, object data, bool autoConvert)
        {
            SetData(format, data);
        }

        // ── 受管 IEnumFORMATETC（urlmon 枚举器不可用时的降级） ──

        private sealed class ManagedFormatEnumerator : IEnumFORMATETC
        {
            private readonly FORMATETC[] _formats;
            private int _index;

            internal ManagedFormatEnumerator(FORMATETC[] formats)
            {
                _formats = formats ?? new FORMATETC[0];
            }

            public int Next(int celt, FORMATETC[] rgelt, int[] pceltFetched)
            {
                int count = 0;
                if (rgelt != null)
                {
                    while (count < celt && _index < _formats.Length)
                    {
                        rgelt[count] = _formats[_index];
                        count++;
                        _index++;
                    }
                }
                if (pceltFetched != null && pceltFetched.Length > 0)
                    pceltFetched[0] = count;
                return count == celt
                    ? NativeConstants.S_OK
                    : NativeConstants.S_FALSE;
            }

            public int Skip(int celt)
            {
                _index = Math.Min(_formats.Length, _index + celt);
                return _index < _formats.Length
                    ? NativeConstants.S_OK
                    : NativeConstants.S_FALSE;
            }

            public int Reset()
            {
                _index = 0;
                return NativeConstants.S_OK;
            }

            public void Clone(out IEnumFORMATETC newEnum)
            {
                var clone = new ManagedFormatEnumerator(_formats);
                clone._index = _index;
                newEnum = clone;
            }
        }
    }
}
