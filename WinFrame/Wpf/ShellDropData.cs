using System;
using System.IO;
using System.Windows;
using WinFrame.Native;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace WinFrame
{
    /// <summary>
    /// Shell 拖放数据对象解析：从拖放事件的 <see cref="IDataObject"/> 读取
    /// 被拖项（文件与 Shell 虚拟项）。WPF 只认 FileDrop；桌面回收站/此电脑、
    /// 开始菜单磁贴（控制面板等）只出现在 Shell IDList Array（CIDA/PIDL）
    /// 里，本类补齐读取。**只读解析**——不打开/执行任何项，不改变拖放的
    /// 接收判定（是否放行仍由调用方在 DragOver 里决定）；虚拟项的
    /// <see cref="ShellDropItem.FileSystemPath"/> 为 null，不伪装成 FileDrop。
    /// 格式优先级：FileDrop → Shell IDList Array → FileNameW；解析失败、
    /// 空数据或非 COM 数据对象返回空数组，不抛异常。
    /// </summary>
    public static class ShellDropData
    {
        /// <summary>
        /// 解析拖放数据对象里的被拖项；没有可解析项时返回空数组。
        /// </summary>
        public static ShellDropItem[] Read(IDataObject data)
        {
            if (data == null) return new ShellDropItem[0];
            try
            {
                if (data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] files = data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0)
                        return FromFiles(files);
                }

                ComDataObject com = data as ComDataObject;
                if (com == null) return new ShellDropItem[0];

                ShellDropItemInfo[] infos = ShellItemList.TryRead(com);
                if (infos.Length == 0) return new ShellDropItem[0];

                var items = new ShellDropItem[infos.Length];
                for (int i = 0; i < infos.Length; i++)
                {
                    ShellDropItemInfo info = infos[i];
                    items[i] = new ShellDropItem(
                        info.DisplayName, info.ParsingName, info.FileSystemPath);
                }
                return items;
            }
            catch (Exception)
            {
                return new ShellDropItem[0];
            }
        }

        private static ShellDropItem[] FromFiles(string[] files)
        {
            var items = new ShellDropItem[files.Length];
            for (int i = 0; i < files.Length; i++)
            {
                string file = files[i];
                items[i] = new ShellDropItem(FileNameFromPath(file), file, file);
            }
            return items;
        }

        private static string FileNameFromPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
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
