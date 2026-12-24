using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using WinFrame.Interop;
using WinFrame.Native;
using Xunit;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace WinFrame.Tests
{
    /// <summary>
    /// Shell 拖放数据解析：Shell IDList Array（CIDA/PIDL，回收站/此电脑等
    /// 虚拟项与相对子 PIDL）、FileNameW 多字符串、FileDrop 优先级与
    /// 空/畸形数据兜底。
    /// </summary>
    public class ShellDropDataTests
    {
        private const int CSIDL_BITBUCKET = 0x000a;
        private const int CSIDL_DRIVES = 0x0011;

        private static string CreateTempDirectory()
        {
            string path = Path.Combine(
                Path.GetTempPath(), "WinFrameTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void WriteInt32(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
            buffer[offset + 2] = (byte)(value >> 16);
            buffer[offset + 3] = (byte)(value >> 24);
        }

        // PIDL 字节：逐个 ITEMID 按 cb 前进，直到 0 字终止符（含）
        private static byte[] CopyPidl(IntPtr pidl)
        {
            int size = 0;
            while (true)
            {
                short cb = Marshal.ReadInt16(pidl, size);
                if (cb == 0)
                {
                    size += 2;
                    break;
                }
                size += cb;
            }
            byte[] bytes = new byte[size];
            Marshal.Copy(pidl, bytes, 0, size);
            return bytes;
        }

        private static byte[] GetSpecialFolderPidlBytes(int csidl)
        {
            IntPtr pidl;
            Assert.Equal(NativeConstants.S_OK,
                NativeMethods.SHGetSpecialFolderLocation(0, csidl, out pidl));
            try
            {
                return CopyPidl(pidl);
            }
            finally
            {
                NativeMethods.ILFree(pidl);
            }
        }

        // CIDA 布局：cidl + aoffset[cidl+1]（相对数据起点；[0]=父，[1..]=子）
        private static byte[] BuildCida(byte[] parentPidl, params byte[][] childPidls)
        {
            int cidl = childPidls.Length;
            int table = 4 + 4 * (cidl + 1);
            int total = table + parentPidl.Length;
            for (int i = 0; i < cidl; i++) total += childPidls[i].Length;

            byte[] buffer = new byte[total];
            WriteInt32(buffer, 0, cidl);
            int offset = table;
            WriteInt32(buffer, 4, offset);
            Buffer.BlockCopy(parentPidl, 0, buffer, offset, parentPidl.Length);
            offset += parentPidl.Length;
            for (int i = 0; i < cidl; i++)
            {
                WriteInt32(buffer, 8 + 4 * i, offset);
                Buffer.BlockCopy(childPidls[i], 0, buffer, offset, childPidls[i].Length);
                offset += childPidls[i].Length;
            }
            return buffer;
        }

        private static DataObject WrapComDataObject(ComDataObject com)
        {
            ConstructorInfo constructor = typeof(DataObject).GetConstructor(
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { typeof(ComDataObject) },
                null);
            Assert.NotNull(constructor);
            return (DataObject)constructor.Invoke(new object[] { com });
        }

        [Fact]
        public void Virtual_folder_cida_resolves_shell_parsing_names()
        {
            StaTestRunner.Run(() =>
            {
                // Explorer 拖桌面回收站/此电脑的 CIDA：父为空 PIDL（桌面根）、
                // 子为绝对 PIDL；没有文件系统路径，只有 Shell 解析名
                byte[] recycle = GetSpecialFolderPidlBytes(CSIDL_BITBUCKET);
                byte[] computer = GetSpecialFolderPidlBytes(CSIDL_DRIVES);

                ShellDropItemInfo[] recycleItems = ShellItemList.ParseCida(
                    BuildCida(new byte[] { 0, 0 }, recycle));
                Assert.Single(recycleItems);
                Assert.Equal("::{645FF040-5081-101B-9F08-00AA002F954E}",
                    recycleItems[0].ParsingName);
                Assert.Null(recycleItems[0].FileSystemPath);
                Assert.False(string.IsNullOrEmpty(recycleItems[0].DisplayName));

                ShellDropItemInfo[] computerItems = ShellItemList.ParseCida(
                    BuildCida(new byte[] { 0, 0 }, computer));
                Assert.Single(computerItems);
                Assert.Equal("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}",
                    computerItems[0].ParsingName);
                Assert.Null(computerItems[0].FileSystemPath);
            });
        }

        [Fact]
        public void Relative_child_pidl_combines_with_parent()
        {
            StaTestRunner.Run(() =>
            {
                string dir = CreateTempDirectory();
                try
                {
                    string file = Path.Combine(dir, "a.txt");
                    File.WriteAllText(file, "a");

                    IntPtr full = NativeMethods.ILCreateFromPath(file);
                    Assert.NotEqual(IntPtr.Zero, full);
                    IntPtr folder = NativeMethods.ILClone(full);
                    Assert.NotEqual(IntPtr.Zero, folder);
                    try
                    {
                        Assert.True(NativeMethods.ILRemoveLastID(folder));
                        // 相对子 PIDL：末项 ITEMID 指针（借用 full 内存）
                        byte[] parentBytes = CopyPidl(folder);
                        byte[] childBytes = CopyPidl(NativeMethods.ILFindLastID(full));
                        ShellDropItemInfo[] items = ShellItemList.ParseCida(
                            BuildCida(parentBytes, childBytes));
                        Assert.Single(items);
                        Assert.Equal(file, items[0].FileSystemPath);
                        Assert.Equal(file, items[0].ParsingName);
                        Assert.Equal("a.txt", items[0].DisplayName);
                    }
                    finally
                    {
                        NativeMethods.ILFree(full);
                        NativeMethods.ILFree(folder);
                    }
                }
                finally
                {
                    Directory.Delete(dir, true);
                }
            });
        }

        [Fact]
        public void Name_list_reads_utf16_multistring()
        {
            byte[] bytes = Encoding.Unicode.GetBytes("C:\\dir\\a.txt\0b.txt\0\0");
            ShellDropItemInfo[] items = ShellItemList.ParseNameList(bytes, true);
            Assert.Equal(2, items.Length);
            Assert.Equal("C:\\dir\\a.txt", items[0].FileSystemPath);
            Assert.Equal("a.txt", items[0].DisplayName);
            // 非根路径名按虚拟/相对名处理，不伪造文件系统路径
            Assert.Null(items[1].FileSystemPath);
            Assert.Equal("b.txt", items[1].ParsingName);
            Assert.Equal("b.txt", items[1].DisplayName);
        }

        [Fact]
        public void Malformed_cida_returns_empty()
        {
            Assert.Empty(ShellItemList.ParseCida(null));
            Assert.Empty(ShellItemList.ParseCida(new byte[0]));
            Assert.Empty(ShellItemList.ParseCida(new byte[] { 1, 0, 0, 0 }));

            byte[] negative = new byte[16];
            WriteInt32(negative, 0, -1);
            Assert.Empty(ShellItemList.ParseCida(negative));

            byte[] badOffset = new byte[48];
            WriteInt32(badOffset, 0, 1);
            WriteInt32(badOffset, 4, 0);
            WriteInt32(badOffset, 8, 4096);   // 子 PIDL 偏移越界
            Assert.Empty(ShellItemList.ParseCida(badOffset));
        }

        [Fact]
        public void Factory_file_set_reads_through_shell_formats()
        {
            StaTestRunner.Run(() =>
            {
                string dir = CreateTempDirectory();
                try
                {
                    string a = Path.Combine(dir, "a.txt");
                    string b = Path.Combine(dir, "b.txt");
                    File.WriteAllText(a, "a");
                    File.WriteAllText(b, "b");

                    ComDataObject data;
                    Assert.True(ShellDataObjectFactory.TryCreateForFiles(
                        new[] { a, b }, out data));
                    try
                    {
                        ShellDropItemInfo[] items = ShellItemList.TryRead(data);
                        Assert.Equal(2, items.Length);
                        Assert.Equal(a, items[0].FileSystemPath);
                        Assert.Equal("a.txt", items[0].DisplayName);
                        Assert.Equal(b, items[1].FileSystemPath);
                        Assert.Equal("b.txt", items[1].DisplayName);
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(data);
                    }
                }
                finally
                {
                    Directory.Delete(dir, true);
                }
            });
        }

        [Fact]
        public void Wpf_read_prefers_file_drop()
        {
            StaTestRunner.Run(() =>
            {
                var data = new DataObject();
                data.SetData(DataFormats.FileDrop, new[] { @"C:\dir\a.txt" });

                ShellDropItem[] items = ShellDropData.Read(data);
                Assert.Single(items);
                Assert.Equal(@"C:\dir\a.txt", items[0].FileSystemPath);
                Assert.Equal(@"C:\dir\a.txt", items[0].ParsingName);
                Assert.Equal("a.txt", items[0].DisplayName);
            });
        }

        [Fact]
        public void Wpf_read_parses_shell_id_list_array()
        {
            StaTestRunner.Run(() =>
            {
                byte[] cida = BuildCida(
                    new byte[] { 0, 0 }, GetSpecialFolderPidlBytes(CSIDL_BITBUCKET));
                using (var shell = new ShellDataObject())
                {
                    // 与真实拖放同形：COM 数据对象只有 Shell IDList Array，
                    // 没有 FileDrop；经 WPF DataObject 的 COM 视图读取
                    shell.SetBytes("Shell IDList Array", cida);
                    DataObject wpf = WrapComDataObject(shell);
                    ShellDropItem[] items = ShellDropData.Read(wpf);
                    Assert.Single(items);
                    Assert.Equal("::{645FF040-5081-101B-9F08-00AA002F954E}",
                        items[0].ParsingName);
                    Assert.Null(items[0].FileSystemPath);
                    Assert.False(string.IsNullOrEmpty(items[0].DisplayName));
                }
            });
        }

        [Fact]
        public void Wpf_read_returns_empty_for_missing_or_unusable_data()
        {
            Assert.Empty(ShellDropData.Read(null));
            StaTestRunner.Run(() =>
            {
                Assert.Empty(ShellDropData.Read(new DataObject()));
            });
        }
    }
}
