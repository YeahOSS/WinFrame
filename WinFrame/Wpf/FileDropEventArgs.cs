using System;
using System.Windows;

namespace WinFrame
{
    /// <summary>Win32 文件拖放（WM_DROPFILES）事件参数。</summary>
    public sealed class FileDropEventArgs : EventArgs
    {
        internal FileDropEventArgs(string[] files, Point position, bool isClientArea)
        {
            Files = files;
            Position = position;
            IsClientArea = isClientArea;
        }

        /// <summary>拖入的文件路径；空数组合法（拖放源未带文件）。</summary>
        public string[] Files { get; }

        /// <summary>
        /// 落点（客户区 DIP）。拖放落点始终以客户区为原点（含落在
        /// 标题栏/边框等非客户区时），此时坐标可为负或超出客户区范围
        /// （如标题栏落点 y 为负）。
        /// </summary>
        public Point Position { get; }

        /// <summary>落点是否在客户区（DragQueryPoint 的 fNC 取反）。</summary>
        public bool IsClientArea { get; }
    }
}
