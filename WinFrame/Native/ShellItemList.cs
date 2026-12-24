using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>
    /// Shell 拖放项（解析结果，Native 层值对象）。虚拟项（回收站、此电脑等
    /// Shell 命名空间项）没有文件系统路径：<see cref="FileSystemPath"/> 为
    /// null，不伪装成文件项。
    /// </summary>
    internal sealed class ShellDropItemInfo
    {
        internal ShellDropItemInfo(string displayName, string parsingName, string fileSystemPath)
        {
            DisplayName = displayName;
            ParsingName = parsingName;
            FileSystemPath = fileSystemPath;
        }

        internal string DisplayName { get; }
        internal string ParsingName { get; }
        internal string FileSystemPath { get; }
    }

    /// <summary>
    /// 从 Shell 拖放数据对象读取被拖项（只读解析）：依次尝试 Shell IDList
    /// Array（CIDA/PIDL，虚拟项与文件夹项的唯一来源）、FileNameW（UTF-16
    /// 多字符串）。CIDA 在前：SHCreateDataObject 的 FileNameW 只带首个
    /// 名字（实测两文件集也只给 a.txt 一项），CIDA 才是完整列表；虚拟项
    /// （回收站/此电脑/开始菜单磁贴）只给 CIDA，没有 FileNameW。
    /// 不打开、不执行任何项。
    /// </summary>
    internal static class ShellItemList
    {
        internal static ShellDropItemInfo[] TryRead(IDataObject dataObject)
        {
            if (dataObject == null) return new ShellDropItemInfo[0];

            byte[] bytes;
            if (TryGetFormatBytes(dataObject, NativeConstants.CFSTR_SHELLIDLIST, out bytes))
            {
                ShellDropItemInfo[] items = ParseCida(bytes);
                if (items.Length > 0) return items;
            }

            if (TryGetFormatBytes(dataObject, NativeConstants.CFSTR_FILENAMEW, out bytes))
            {
                ShellDropItemInfo[] items = ParseNameList(bytes, true);
                if (items.Length > 0) return items;
            }

            return new ShellDropItemInfo[0];
        }

        private static bool TryGetFormatBytes(
            IDataObject dataObject, string format, out byte[] bytes)
        {
            bytes = null;
            FORMATETC fetc = ComFormats.Create(format, TYMED.TYMED_HGLOBAL);
            STGMEDIUM medium;
            try
            {
                dataObject.GetData(ref fetc, out medium);
            }
            catch (Exception)
            {
                return false;
            }

            try
            {
                if (medium.tymed != TYMED.TYMED_HGLOBAL || medium.unionmember == IntPtr.Zero)
                    return false;
                bytes = ComMedium.GetBytes(ref medium);
                return bytes != null && bytes.Length > 0;
            }
            catch (Exception)
            {
                return false;
            }
            finally
            {
                ComMedium.Release(ref medium);
            }
        }

        /// <summary>
        /// 解析 Shell IDList Array（CIDA/HIDA）：cidl + aoffset[cidl+1] +
        /// 各 PIDL 数据。aoffset[0] 指向父 PIDL（0 表示无父、子项为绝对
        /// PIDL），aoffset[1..cidl] 指向子 PIDL。子 PIDL 可以是相对父的
        /// 片段，必须 ILCombine 成绝对 PIDL 再交给 SHGetNameFromIDList
        /// （直接解析相对 PIDL 会静默得到桌面下的同名路径）。畸形数据
        /// 返回空数组，不抛异常。
        /// </summary>
        internal static ShellDropItemInfo[] ParseCida(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 8 || !OsInfo.IsVistaOrNewer)
                return new ShellDropItemInfo[0];

            int cidl = BitConverter.ToInt32(bytes, 0);
            if (cidl <= 0 || cidl > 4096) return new ShellDropItemInfo[0];
            int tableLength = 4 + 4 * (cidl + 1);
            if (bytes.Length < tableLength + 2) return new ShellDropItemInfo[0];

            int parentOffset = BitConverter.ToInt32(bytes, 4);
            if (parentOffset != 0 && !IsPidlOffset(bytes, tableLength, parentOffset))
                return new ShellDropItemInfo[0];

            GCHandle pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                long basePtr = pin.AddrOfPinnedObject().ToInt64();
                nint parent = parentOffset == 0
                    ? 0
                    : new IntPtr(basePtr + parentOffset);

                var items = new List<ShellDropItemInfo>(cidl);
                for (int i = 0; i < cidl; i++)
                {
                    int childOffset = BitConverter.ToInt32(bytes, 8 + 4 * i);
                    if (!IsPidlOffset(bytes, tableLength, childOffset)) continue;

                    nint child = new IntPtr(basePtr + childOffset);
                    nint combined = 0;
                    try
                    {
                        nint pidl = child;
                        if (parent != 0)
                        {
                            combined = NativeMethods.ILCombine(parent, child);
                            if (combined != 0)
                            {
                                pidl = combined;
                            }
                            else if (!IsEmptyPidl(parent))
                            {
                                // 父非空又合并不了：不能直接解析相对子项
                                // （会静默错成桌面对应路径），跳过该项
                                continue;
                            }
                        }

                        ShellDropItemInfo item = Resolve(pidl);
                        if (item != null) items.Add(item);
                    }
                    finally
                    {
                        if (combined != 0) NativeMethods.ILFree(combined);
                    }
                }
                return items.ToArray();
            }
            catch (EntryPointNotFoundException)
            {
                return new ShellDropItemInfo[0];
            }
            catch (DllNotFoundException)
            {
                return new ShellDropItemInfo[0];
            }
            finally
            {
                pin.Free();
            }
        }

        /// <summary>
        /// 解析多字符串列表（FileNameW 等）：双 NUL 结尾。每个名字作为
        /// 一项：是根路径（IsPathRooted）给文件系统路径，否则按虚拟/
        /// 相对名处理（FileSystemPath 为 null）。
        /// </summary>
        internal static ShellDropItemInfo[] ParseNameList(byte[] bytes, bool unicode)
        {
            if (bytes == null || bytes.Length == 0) return new ShellDropItemInfo[0];

            var items = new List<ShellDropItemInfo>();
            if (unicode)
            {
                int i = 0;
                while (i + 1 < bytes.Length)
                {
                    int start = i;
                    while (i + 1 < bytes.Length && (bytes[i] != 0 || bytes[i + 1] != 0))
                        i += 2;
                    if (i <= start) break;
                    AddNameItem(items, Encoding.Unicode.GetString(bytes, start, i - start));
                    if (i + 1 >= bytes.Length) break;
                    i += 2;   // 跳过该字符串的 NUL；下一轮遇到双 NUL 的第二项即结束
                }
            }
            else
            {
                int i = 0;
                while (i < bytes.Length)
                {
                    int start = i;
                    while (i < bytes.Length && bytes[i] != 0) i++;
                    if (i <= start) break;
                    AddNameItem(items, Encoding.Default.GetString(bytes, start, i - start));
                    if (i >= bytes.Length) break;
                    i++;
                }
            }
            return items.ToArray();
        }

        private static void AddNameItem(List<ShellDropItemInfo> items, string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            string trimmed = name.TrimEnd('\0');
            if (trimmed.Length == 0) return;

            string path = null;
            try
            {
                if (Path.IsPathRooted(trimmed)) path = trimmed;
            }
            catch (ArgumentException)
            {
            }

            string display = path != null ? FileNameFromPath(path) : null;
            items.Add(new ShellDropItemInfo(display ?? trimmed, trimmed, path));
        }

        private static ShellDropItemInfo Resolve(nint pidl)
        {
            string display = GetName(pidl, NativeConstants.SIGDN_NORMALDISPLAY);
            string parsing = GetName(pidl, NativeConstants.SIGDN_DESKTOPABSOLUTEPARSING);
            string path = GetName(pidl, NativeConstants.SIGDN_FILESYSPATH);

            if (display == null && parsing == null && path == null) return null;
            if (parsing == null) parsing = path ?? display;
            if (display == null)
                display = path != null ? FileNameFromPath(path) : parsing;
            return new ShellDropItemInfo(display, parsing, path);
        }

        private static string GetName(nint pidl, int sigdn)
        {
            nint buffer;
            int hr;
            try
            {
                hr = NativeMethods.SHGetNameFromIDList(pidl, sigdn, out buffer);
            }
            catch (EntryPointNotFoundException)
            {
                return null;
            }
            if (hr < 0 || buffer == 0) return null;
            try
            {
                return Marshal.PtrToStringUni(buffer);
            }
            finally
            {
                NativeMethods.CoTaskMemFree(buffer);
            }
        }

        private static bool IsPidlOffset(byte[] bytes, int tableLength, int offset)
        {
            return offset >= tableLength && offset <= bytes.Length - 2;
        }

        // 空 PIDL（桌面根）只有 2 字节终止符
        private static bool IsEmptyPidl(nint pidl)
        {
            return Marshal.ReadInt16(pidl) == 0;
        }

        private static string FileNameFromPath(string path)
        {
            try
            {
                string trimmed = path.TrimEnd('\\', '/');
                if (trimmed.Length == 0) return path;
                string name = Path.GetFileName(trimmed);
                return string.IsNullOrEmpty(name) ? path : name;
            }
            catch (ArgumentException)
            {
                return path;
            }
        }
    }
}
