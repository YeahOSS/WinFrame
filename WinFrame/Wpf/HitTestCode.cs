namespace WinFrame
{
    /// <summary>
    /// 非客户区命中测试码（WM_NCHITTEST 返回值），值与 Win32 HT* 码一致
    /// 的完整码表（HTERROR 为 DefWindowProc 错误哨兵、不作标注值收录，
    /// 同 WindowChrome 体系）。命中分发、NC 消息消费（三键/拖拽双击）与
    /// 后续特性包（帮助按钮/Snap Layout）共用一套码；方向成员命名同
    /// WindowChrome 体系（Top/Left/TopLeft/…）。
    /// </summary>
    public enum HitTestCode
    {
        /// <summary>鼠标消息穿透给同线程下层窗口（视同不在本窗口命中）。</summary>
        Transparent = -1,
        /// <summary>无预分类命中：消息层转 DefWindowProc 按窗口样式分类。</summary>
        Nowhere = 0,
        /// <summary>客户区：鼠标消息走 WPF 客户区路由。</summary>
        Client = 1,
        /// <summary>标题栏：拖动移动窗口，双击最大化/还原。</summary>
        Caption = 2,
        /// <summary>系统菜单按钮。</summary>
        SystemMenu = 3,
        /// <summary>尺寸调整手柄（Win32 别名 HTSIZE）。</summary>
        Size = 4,
        /// <summary>菜单区。</summary>
        Menu = 5,
        /// <summary>水平滚动条。</summary>
        HorizontalScroll = 6,
        /// <summary>垂直滚动条。</summary>
        VerticalScroll = 7,
        /// <summary>最小化按钮。</summary>
        Minimize = 8,
        /// <summary>最大化/还原按钮。</summary>
        Maximize = 9,
        /// <summary>拖动调整窗口宽度。</summary>
        Left = 10,
        /// <summary>拖动调整窗口宽度。</summary>
        Right = 11,
        /// <summary>拖动调整窗口高度。</summary>
        Top = 12,
        /// <summary>拖动同时调整窗口宽度与高度。</summary>
        TopLeft = 13,
        /// <summary>拖动同时调整窗口宽度与高度。</summary>
        TopRight = 14,
        /// <summary>拖动调整窗口高度。</summary>
        Bottom = 15,
        /// <summary>拖动同时调整窗口宽度与高度。</summary>
        BottomLeft = 16,
        /// <summary>拖动同时调整窗口宽度与高度。</summary>
        BottomRight = 17,
        /// <summary>不可调整大小窗口的单线边框。</summary>
        Border = 18,
        /// <summary>OLE 控件的非按钮区。</summary>
        Object = 19,
        /// <summary>关闭按钮。</summary>
        Close = 20,
        /// <summary>帮助按钮。</summary>
        Help = 21,
    }
}
