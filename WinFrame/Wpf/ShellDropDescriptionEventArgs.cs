using System;
using System.Windows;

namespace WinFrame
{
    /// <summary>
    /// 拖放描述请求参数：拖放经过目标时触发，订阅者设置 Message /
    /// Insert 自定义拖放窗口下方的文案（如「复制到 WinFrame」）；
    /// 不改则沿用系统默认。
    /// </summary>
    public sealed class ShellDropDescriptionEventArgs : EventArgs
    {
        internal ShellDropDescriptionEventArgs(IDataObject data,
            DragDropEffects effects, DependencyObject target)
        {
            Data = data;
            Effects = effects;
            Target = target;
        }

        /// <summary>发起拖放的数据对象（只读查询用）。</summary>
        public IDataObject Data { get; }

        /// <summary>
        /// 当前拖放命中的元素（局部拖放时按区域定制文案用；无命中为
        /// null）。窗口级接收时通常是窗口本身。
        /// </summary>
        public DependencyObject Target { get; }

        /// <summary>目标端当前 effect（可能是组合位；Scroll 已剔除）。</summary>
        public DragDropEffects Effects { get; }

        /// <summary>
        /// 主文案，**格式串**且以**高亮**渲染：`%1` 处由
        /// <see cref="Insert"/> 替换（替换进去的那段为普通字体）。系统
        /// 同款文案：「复制到 %1」「移动到 %1」「在 %1 创建链接」；
        /// null/空 = 系统默认。字面 % 写 %%。
        /// </summary>
        public string Message { get; set; }

        /// <summary>插入文案（替换 Message 里的 %1，普通字体）；可为 null。</summary>
        public string Insert { get; set; }
    }
}
