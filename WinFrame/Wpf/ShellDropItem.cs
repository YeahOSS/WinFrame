namespace WinFrame
{
    /// <summary>
    /// Shell 拖放项（<see cref="ShellDropData.Read"/> 的解析结果，只读值
    /// 对象）。虚拟项（回收站、此电脑等 Shell 命名空间项）没有文件系统
    /// 路径：<see cref="FileSystemPath"/> 为 null——不要把它当成
    /// <c>FileDrop</c>。
    /// </summary>
    public sealed class ShellDropItem
    {
        internal ShellDropItem(string displayName, string parsingName, string fileSystemPath)
        {
            DisplayName = displayName;
            ParsingName = parsingName;
            FileSystemPath = fileSystemPath;
        }

        /// <summary>系统本地化显示名（如「回收站」「此电脑」；文件项为文件名）。</summary>
        public string DisplayName { get; }

        /// <summary>
        /// 权威标识（Shell 解析名）：Shell 命名空间项形如
        /// <c>::{645FF040-5081-101B-9F08-00AA002F954E}</c>（回收站），
        /// 文件系统项为完整路径。
        /// </summary>
        public string ParsingName { get; }

        /// <summary>文件系统路径；虚拟项为 null。</summary>
        public string FileSystemPath { get; }
    }
}
