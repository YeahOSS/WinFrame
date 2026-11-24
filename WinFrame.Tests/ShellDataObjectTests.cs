using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using WinFrame.Interop;
using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// Shell 数据对象：格式存储/往返、介质所有权（fRelease）、格式枚举、
    /// Dispose、WPF IDataObject 转换与双接口视图。
    /// </summary>
    public class ShellDataObjectTests
    {
        private static FORMATETC Format(string name)
        {
            return ComFormats.Create(name, TYMED.TYMED_HGLOBAL);
        }

        private static byte[] ReadBytes(ShellDataObject data, string format)
        {
            FORMATETC fetc = Format(format);
            STGMEDIUM medium;
            ((IDataObject)data).GetData(ref fetc, out medium);
            try
            {
                return ComMedium.GetBytes(ref medium);
            }
            finally
            {
                ComMedium.Release(ref medium);
            }
        }

        [Fact]
        public void Bytes_roundtrip_through_com()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                data.SetBytes("CustomFormat", new byte[] { 1, 2, 3, 4 });

                Assert.Equal(new byte[] { 1, 2, 3, 4 }, ReadBytes(data, "CustomFormat"));

                FORMATETC fetc = Format("CustomFormat");
                Assert.Equal(NativeConstants.S_OK, ((IDataObject)data).QueryGetData(ref fetc));
            });
        }

        [Fact]
        public void Text_uses_unicode_clipboard_format()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                data.SetText("hello");

                // "Text" 与 "UnicodeText" 都映射到 CF_UNICODETEXT，互相命中
                FORMATETC unicodeText = Format("UnicodeText");
                Assert.Equal(NativeConstants.S_OK,
                    ((IDataObject)data).QueryGetData(ref unicodeText));

                byte[] bytes = ReadBytes(data, "Text");
                Assert.Equal("hello\0", Encoding.Unicode.GetString(bytes));

                System.Windows.IDataObject view = data;
                Assert.Equal("hello", (string)view.GetData("UnicodeText"));
            });
        }

        [Fact]
        public void File_drop_encodes_dropfiles_header()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                data.SetFileDrop(new[] { @"C:\a.txt", @"C:\b.txt" });

                byte[] raw = ReadBytes(data, "FileDrop");
                Assert.Equal(20, BitConverter.ToInt32(raw, 0));   // pFiles=结构大小
                Assert.Equal(1, BitConverter.ToInt32(raw, 16));   // fWide=UTF-16
                Assert.Equal(@"C:\a.txt" + "\0" + @"C:\b.txt" + "\0\0",
                    Encoding.Unicode.GetString(raw, 20, raw.Length - 20));

                // WPF 视图把 CF_HDROP 解回文件数组
                System.Windows.IDataObject view = data;
                Assert.Equal(new[] { @"C:\a.txt", @"C:\b.txt" },
                    (string[])view.GetData("FileDrop"));
            });
        }

        [Fact]
        public void Missing_format_get_data_returns_empty_medium()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                data.SetBytes("Exists", new byte[] { 1 });

                FORMATETC missing = Format("Missing");
                // QueryGetData 严格报告不可用（int 返回，不经托管异常）
                Assert.Equal(NativeConstants.DV_E_FORMATETC,
                    ((IDataObject)data).QueryGetData(ref missing));

                // GetData 不抛托管异常：VS 调试器「首次异常」会反复中断，
                // 表现为拖放卡死；空介质（tymed=0）让目标端自行放弃
                STGMEDIUM medium;
                ((IDataObject)data).GetData(ref missing, out medium);
                Assert.Equal(0, (int)medium.tymed);
                Assert.Equal(IntPtr.Zero, medium.unionmember);
            });
        }

        [Fact]
        public void Set_data_clones_when_not_released()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                STGMEDIUM medium;
                Assert.True(ComMedium.TryCreateFromBytes(new byte[] { 7, 8, 9 }, out medium));

                FORMATETC fetc = Format("Cloned");
                ((IDataObject)data).SetData(ref fetc, ref medium, false);

                // fRelease=false：调用方释放原介质后数据仍在（对象持有拷贝）
                ComMedium.Release(ref medium);
                Assert.Equal(new byte[] { 7, 8, 9 }, ReadBytes(data, "Cloned"));
            });
        }

        [Fact]
        public void Set_data_takes_ownership_when_released()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                STGMEDIUM medium;
                Assert.True(ComMedium.TryCreateFromBytes(new byte[] { 4, 5 }, out medium));

                FORMATETC fetc = Format("Owned");
                // fRelease=true：介质所有权转移，调用方不再释放
                ((IDataObject)data).SetData(ref fetc, ref medium, true);

                Assert.Equal(new byte[] { 4, 5 }, ReadBytes(data, "Owned"));
                data.Dispose();   // 释放对象持有的介质
            });
        }

        [Fact]
        public void Enum_format_etc_lists_all_formats()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                data.SetBytes("Alpha", new byte[] { 1 });
                data.SetText("beta");

                IEnumFORMATETC enumerator =
                    ((IDataObject)data).EnumFormatEtc(DATADIR.DATADIR_GET);
                var formats = new FORMATETC[4];
                var fetched = new int[1];
                int hr = enumerator.Next(4, formats, fetched);

                // 只存了两个格式：请求 4 个得到 2 个 → S_FALSE
                Assert.Equal(NativeConstants.S_FALSE, hr);
                Assert.Equal(2, fetched[0]);
                Assert.Equal(ComFormats.FromName("Alpha"), formats[0].cfFormat);
            });
        }

        [Fact]
        public void Dispose_makes_formats_unavailable()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                data.SetBytes("Temp", new byte[] { 1 });
                data.Dispose();

                FORMATETC fetc = Format("Temp");
                Assert.Equal(NativeConstants.DV_E_FORMATETC,
                    ((IDataObject)data).QueryGetData(ref fetc));
            });
        }

        [Fact]
        public void Query_index_zero_matches_any_index_storage()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                data.SetBytes("DragImageBits", new byte[] { 1, 2, 3 });

                // 存储侧 lindex=-1（任意索引），Shell 目标端查询常传 0
                FORMATETC query = Format("DragImageBits");
                query.lindex = 0;

                Assert.Equal(NativeConstants.S_OK,
                    ((IDataObject)data).QueryGetData(ref query));

                STGMEDIUM medium;
                ((IDataObject)data).GetData(ref query, out medium);
                try
                {
                    Assert.Equal(new byte[] { 1, 2, 3 }, ComMedium.GetBytes(ref medium));
                }
                finally
                {
                    ComMedium.Release(ref medium);
                }
            });
        }

        [Fact]
        public void Query_any_index_matches_stored_index_zero()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                STGMEDIUM medium;
                Assert.True(ComMedium.TryCreateFromBytes(new byte[] { 9 }, out medium));

                FORMATETC stored = Format("Indexed");
                stored.lindex = 0;
                ((IDataObject)data).SetData(ref stored, ref medium, false);
                ComMedium.Release(ref medium);   // 对象持有的是拷贝

                // 查询侧 lindex=-1（任意索引）应接受索引 0 的存储项
                FORMATETC query = Format("Indexed");
                Assert.Equal(NativeConstants.S_OK,
                    ((IDataObject)data).QueryGetData(ref query));

                // 不同具体索引仍不匹配
                query.lindex = 1;
                Assert.Equal(NativeConstants.DV_E_FORMATETC,
                    ((IDataObject)data).QueryGetData(ref query));
            });
        }

        [Fact]
        public void Get_data_after_dispose_returns_empty_medium()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                data.SetBytes("Temp", new byte[] { 1 });
                data.Dispose();

                // 拖放结束后的延迟读取：空介质应答，不抛托管异常
                FORMATETC fetc = Format("Temp");
                STGMEDIUM medium;
                ((IDataObject)data).GetData(ref fetc, out medium);
                Assert.Equal(0, (int)medium.tymed);
            });
        }

        [Fact]
        public void Set_data_after_dispose_is_ignored()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                data.Dispose();

                STGMEDIUM medium;
                Assert.True(ComMedium.TryCreateFromBytes(new byte[] { 1 }, out medium));

                // 拖放结束后的延迟写入：静默忽略（不抛异常），
                // fRelease=true 的介质由对象即时释放
                FORMATETC fetc = Format("Late");
                ((IDataObject)data).SetData(ref fetc, ref medium, true);
            });
        }

        [Fact]
        public void From_data_object_converts_wpf_formats()
        {
            StaTestRunner.Run(() =>
            {
                var source = new System.Windows.DataObject();
                source.SetData("FileDrop", new[] { @"C:\a.txt" });
                source.SetData("Text", "hello");

                using (ShellDataObject shell = ShellDataObject.FromDataObject(source))
                {
                    System.Windows.IDataObject view = shell;
                    Assert.True(view.GetDataPresent("FileDrop"));
                    Assert.Equal(new[] { @"C:\a.txt" },
                        (string[])view.GetData("FileDrop"));
                    Assert.Equal("hello", (string)view.GetData("Text"));
                }
            });
        }

        [Fact]
        public void Wpf_view_reports_formats()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                data.SetText("hi");
                data.SetFileDrop(new[] { @"C:\a.txt" });

                System.Windows.IDataObject view = data;
                string[] formats = view.GetFormats();
                Assert.Contains("Text", formats);
                Assert.Contains("FileDrop", formats);
                Assert.True(view.GetDataPresent("UnicodeText"));
                Assert.False(view.GetDataPresent("Missing"));
            });
        }

        // ── ISTREAM 介质（IDragSourceHelper2 写入的 DragContext） ──

        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern int CreateStreamOnHGlobal(
            IntPtr hGlobal, bool fDeleteOnRelease, out IStream stream);

        private static STGMEDIUM CreateStreamMedium(byte[] content)
        {
            IntPtr hGlobal = Marshal.AllocHGlobal(content.Length);
            Marshal.Copy(content, 0, hGlobal, content.Length);
            IStream stream;
            Assert.Equal(0, CreateStreamOnHGlobal(hGlobal, true, out stream));

            return new STGMEDIUM
            {
                tymed = TYMED.TYMED_ISTREAM,
                unionmember = Marshal.GetIUnknownForObject(stream),
                pUnkForRelease = IntPtr.Zero,
            };
        }

        private static byte[] ReadStream(ref STGMEDIUM medium)
        {
            var stream = (IStream)Marshal.GetObjectForIUnknown(medium.unionmember);
            stream.Seek(0, 0, IntPtr.Zero);   // STREAM_SEEK_SET

            var result = new List<byte>();
            var chunk = new byte[256];
            IntPtr read = Marshal.AllocHGlobal(4);
            try
            {
                while (true)
                {
                    stream.Read(chunk, chunk.Length, read);
                    int count = Marshal.ReadInt32(read);
                    if (count <= 0) break;
                    for (int i = 0; i < count; i++) result.Add(chunk[i]);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(read);
            }
            return result.ToArray();
        }

        [Fact]
        public void Istream_medium_is_cloned_and_readable()
        {
            StaTestRunner.Run(() =>
            {
                // DragContext 是 TYMED_ISTREAM；克隆失败时 Shell 目标端
                // 读不到它，拖放窗口/图像不会显示
                STGMEDIUM source = CreateStreamMedium(new byte[] { 0x10, 0x20, 0x30 });
                try
                {
                    STGMEDIUM clone;
                    Assert.True(ComMedium.TryClone(ref source, out clone));
                    try
                    {
                        Assert.Equal(TYMED.TYMED_ISTREAM, clone.tymed);
                        Assert.NotEqual(IntPtr.Zero, clone.unionmember);
                        Assert.NotEqual(source.unionmember, clone.unionmember);
                        Assert.Equal(new byte[] { 0x10, 0x20, 0x30 }, ReadStream(ref clone));
                    }
                    finally
                    {
                        ComMedium.Release(ref clone);
                    }
                }
                finally
                {
                    ComMedium.Release(ref source);
                }
            });
        }

        [Fact]
        public void Set_data_keeps_istream_medium_readable()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                STGMEDIUM medium = CreateStreamMedium(new byte[] { 0xAB, 0xCD });

                // fRelease=true：数据对象接管介质（helper 写 DragContext 的路径）
                FORMATETC fetc = ComFormats.Create("DragContext", TYMED.TYMED_ISTREAM);
                ((IDataObject)data).SetData(ref fetc, ref medium, true);
                try
                {
                    STGMEDIUM clone;
                    ((IDataObject)data).GetData(ref fetc, out clone);
                    try
                    {
                        Assert.Equal(TYMED.TYMED_ISTREAM, clone.tymed);
                        Assert.Equal(new byte[] { 0xAB, 0xCD }, ReadStream(ref clone));
                    }
                    finally
                    {
                        ComMedium.Release(ref clone);
                    }
                }
                finally
                {
                    data.Dispose();
                }
            });
        }

        [Fact]
        public void Get_canonical_format_etc_reports_same_format()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                FORMATETC input = Format("Probe");
                input.lindex = 3;

                FORMATETC canonical;
                int hr = ((IDataObject)data).GetCanonicalFormatEtc(ref input, out canonical);

                // DATA_S_SAMEFORMATETC（S_FALSE 类成功码）：输出与输入相同，
                // ptd 置空——不是失败（E_NOTIMPL 会误导部分目标端）
                Assert.Equal(NativeConstants.DATA_S_SAMEFORMATETC, hr);
                Assert.Equal(input.cfFormat, canonical.cfFormat);
                Assert.Equal(input.tymed, canonical.tymed);
                Assert.Equal(input.dwAspect, canonical.dwAspect);
                Assert.Equal(input.lindex, canonical.lindex);
                Assert.Equal(IntPtr.Zero, canonical.ptd);
            });
        }
    }
}
