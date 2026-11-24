using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using WinFrame.Interop;
using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// SHCreateDataObject 文件数据对象：同父目录（相对子 PIDL）与跨目录
    /// （桌面 PIDL + 绝对子 PIDL）都创建成功，且都带完整 Shell 格式
    /// （FileDrop/FileNameW/Shell ID List Array），路径保持正确。
    /// </summary>
    public class ShellDataObjectFactoryTests
    {
        private static string CreateTempDirectory()
        {
            string path = Path.Combine(
                Path.GetTempPath(), "WinFrameTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static FORMATETC Format(string name)
        {
            return ComFormats.Create(name, TYMED.TYMED_HGLOBAL);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHGetPathFromIDListW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SHGetPathFromIDList(IntPtr pidl, StringBuilder path);

        // Shell IDList Array（HIDA/IDA）：cidl + aoffset[]（相对数据起点），
        // 每个 child PIDL 以桌面为父即绝对 PIDL，可直接解析成路径
        private static string[] ReadShellIdListPaths(IDataObject data)
        {
            FORMATETC fmt = Format("Shell IDList Array");
            STGMEDIUM medium;
            data.GetData(ref fmt, out medium);
            try
            {
                byte[] bytes = ComMedium.GetBytes(ref medium);
                int cidl = BitConverter.ToInt32(bytes, 0);
                var paths = new string[cidl];
                GCHandle pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                try
                {
                    long basePtr = pin.AddrOfPinnedObject().ToInt64();
                    for (int i = 0; i < cidl; i++)
                    {
                        int offset = BitConverter.ToInt32(bytes, 4 + 4 * (i + 1));
                        var sb = new StringBuilder(260);
                        paths[i] = SHGetPathFromIDList(new IntPtr(basePtr + offset), sb)
                            ? sb.ToString()
                            : null;
                    }
                }
                finally
                {
                    pin.Free();
                }
                return paths;
            }
            finally
            {
                ComMedium.Release(ref medium);
            }
        }

        [Fact]
        public void Same_folder_files_expose_shell_formats()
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

                    IDataObject data;
                    Assert.True(ShellDataObjectFactory.TryCreateForFiles(
                        new[] { a, b }, out data));
                    try
                    {
                        FORMATETC fileDrop = Format("FileDrop");
                        FORMATETC fileNameW = Format("FileNameW");
                        FORMATETC idList = Format("Shell IDList Array");
                        Assert.Equal(NativeConstants.S_OK, data.QueryGetData(ref fileDrop));
                        Assert.Equal(NativeConstants.S_OK, data.QueryGetData(ref fileNameW));
                        Assert.Equal(NativeConstants.S_OK, data.QueryGetData(ref idList));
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
        public void Cross_folder_files_expose_correct_file_drop()
        {
            StaTestRunner.Run(() =>
            {
                string dir1 = CreateTempDirectory();
                string dir2 = CreateTempDirectory();
                try
                {
                    string a = Path.Combine(dir1, "a.txt");
                    string b = Path.Combine(dir2, "b.txt");
                    File.WriteAllText(a, "a");
                    File.WriteAllText(b, "b");

                    IDataObject data;
                    Assert.True(ShellDataObjectFactory.TryCreateForFiles(
                        new[] { a, b }, out data));
                    try
                    {
                        FORMATETC fileDrop = Format("FileDrop");
                        FORMATETC idList = Format("Shell IDList Array");
                        Assert.Equal(NativeConstants.S_OK, data.QueryGetData(ref fileDrop));
                        Assert.Equal(NativeConstants.S_OK, data.QueryGetData(ref idList));

                        // 桌面 PIDL + 绝对子 PIDL：两个路径都必须保持原样
                        // （旧方式用首项父目录会让第二项静默变成 dir1\b.txt）
                        STGMEDIUM medium;
                        data.GetData(ref fileDrop, out medium);
                        try
                        {
                            byte[] bytes = ComMedium.GetBytes(ref medium);
                            int offset = BitConverter.ToInt32(bytes, 0);
                            string[] paths = Encoding.Unicode
                                .GetString(bytes, offset, bytes.Length - offset)
                                .Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
                            Assert.Equal(new[] { a, b }, paths);
                        }
                        finally
                        {
                            ComMedium.Release(ref medium);
                        }

                        // Shell IDList Array 同样指向两个真实路径
                        Assert.Equal(new[] { a, b }, ReadShellIdListPaths(data));
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(data);
                    }
                }
                finally
                {
                    Directory.Delete(dir1, true);
                    Directory.Delete(dir2, true);
                }
            });
        }
    }
}
