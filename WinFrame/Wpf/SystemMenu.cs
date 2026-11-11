using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace WinFrame
{
    /// <summary>
    /// 系统菜单配置聚合（挂 <see cref="WindowBase.SystemMenu"/>）：默认命令
    /// （<see cref="DefaultCommand"/>）+完整菜单模型（<see cref="Items"/>）。
    /// <b>未设置=窗口菜单域零接触（SystemWindow 纯原生，ChromeWindow 弹
    /// 纯默认项菜单）</b>；设置即接管（增强菜单）。
    /// <see cref="Items"/> 默认补齐原生七项（<see cref="IncludeNativeItems"/>
    /// =true）：缺失槽位按原生序穿插插入，已声明槽（同
    /// <see cref="SystemMenuItem.SystemCommand"/>）不重复；置 false=零预填，
    /// 原生项凭 SystemCommand 自行声明（文案/图标留空=库托管），其余项
    /// 走 Command/子菜单（纯 XAML 即可定义完整菜单）。
    /// </summary>
    [ContentProperty(nameof(Items))]
    public class SystemMenu : DependencyObject
    {
        // ── 内容 ──

        /// <summary>
        /// Items 是否包含原生菜单项（默认 true）：挂载时缺失的原生槽位
        /// （还原/移动/大小/最小化/最大化/分隔线/关闭）按原生序穿插补齐；
        /// false=零预填——原生项凭 <see cref="SystemMenuItem.SystemCommand"/>
        /// 声明（设 false 且不声明=菜单无原生命令，纯自定义菜单）。
        /// 运行时切换：true→补齐缺失槽位；false→摘除库补齐的项（用户
        /// 声明的 SystemCommand 项不动）。
        /// </summary>
        public bool IncludeNativeItems
        {
            get => (bool)GetValue(IncludeNativeItemsProperty);
            set => SetValue(IncludeNativeItemsProperty, value);
        }

        public static readonly DependencyProperty IncludeNativeItemsProperty =
            DependencyProperty.Register(nameof(IncludeNativeItems), typeof(bool), typeof(SystemMenu),
                new PropertyMetadata(true, OnIncludeNativeItemsChanged));

        /// <summary>
        /// 菜单默认项命令（加粗+图标双击执行），默认
        /// <see cref="SystemMenuCommand.Close"/>（原生同款）。项级
        /// <see cref="SystemMenuItem.IsDefault"/> 同设时项级优先。
        /// </summary>
        public SystemMenuCommand DefaultCommand
        {
            get => (SystemMenuCommand)GetValue(DefaultCommandProperty);
            set => SetValue(DefaultCommandProperty, value);
        }

        public static readonly DependencyProperty DefaultCommandProperty =
            DependencyProperty.Register(nameof(DefaultCommand), typeof(SystemMenuCommand), typeof(SystemMenu),
                new PropertyMetadata(SystemMenuCommand.Close, OnMenuPropertyChanged));

        /// <summary>
        /// 完整菜单模型：默认项（SystemCommand 非 None）+扩展项（Command/
        /// 子菜单）+分隔线。运行时增删/改属性，下次弹出生效（弹出前
        /// WM_INITMENU 重建）。
        /// </summary>
        public ObservableCollection<object> Items { get; }
            = new ObservableCollection<object>();

        // ── 挂载（单窗口；属性/集合变更转发宿主刷新）──

        // 宿主窗口（挂载时赋值/卸载清空；单一挂载）
        internal WindowBase Owner;

        // 属性/集合变更→宿主刷新句柄菜单
        internal event EventHandler Changed;

        // 库补齐的原生项（IncludeNativeItems=false 时摘除凭引用；用户
        // 声明的 SystemCommand 项不在列）
        private readonly List<object> _insertedNativeItems = new List<object>();

        public SystemMenu()
        {
            Items.CollectionChanged += (s, e) => RaiseChanged();
        }

        private static void OnMenuPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((SystemMenu)d).RaiseChanged();
        }

        private static void OnIncludeNativeItemsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            // 切换即补齐/摘除（内部 Items 变更自会转发 Changed）
            ((SystemMenu)d).SyncNativeItems();
        }

        private void RaiseChanged()
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// 原生项补齐/摘除（挂载与 IncludeNativeItems 切换时）：缺失槽位
        /// 按原生序穿插插入——已声明的同命令槽锚定后续插入位不重复，
        /// 分隔线槽在插入位已有分隔线（用户声明/上轮补齐）时同样跳过
        ///（幂等：摘挂往返/反复切换不增项）。
        /// </summary>
        internal void SyncNativeItems()
        {
            if (IncludeNativeItems)
            {
                int insertAt = 0;
                foreach (object entry in WindowBase.CreateDefaultSystemMenuItems())
                {
                    var item = entry as SystemMenuItem;
                    if (item != null)
                    {
                        int existing = IndexOfDefaultItem(item.SystemCommand);
                        if (existing >= 0)
                        {
                            insertAt = existing + 1;   // 已声明槽：锚点后移
                            continue;
                        }
                    }
                    else if (insertAt < Items.Count && Items[insertAt] is Separator)
                    {
                        insertAt++;   // 已有分隔线：不重复插
                        continue;
                    }
                    Items.Insert(insertAt, entry);
                    _insertedNativeItems.Add(entry);
                    insertAt++;
                }
            }
            else
            {
                foreach (object entry in _insertedNativeItems)
                    Items.Remove(entry);
                _insertedNativeItems.Clear();
            }
        }

        private int IndexOfDefaultItem(SystemMenuCommand command)
        {
            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i] is SystemMenuItem item && item.SystemCommand == command)
                    return i;
            }
            return -1;
        }
    }
}
