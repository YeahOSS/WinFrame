using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    /// <summary>
    /// 系统菜单原生命令（值=Win32 SC_*，默认项标记）：
    /// <see cref="SystemMenuItem.SystemCommand"/> 非 None 的项=默认项——
    /// 接管对应原生命令的本地化文案/状态灰显/命令管线（点击回
    /// WM_SYSCOMMAND，StateChanging/能力闸语义不变）；文案（Header）与
    /// 图标（Icon）留空=库托管（系统本地化文案/图标字体字形），赋值即
    /// 覆盖。<see cref="SystemMenu.DefaultCommand"/> 指定菜单默认项
    /// （加粗+图标双击执行）。
    /// </summary>
    public enum SystemMenuCommand
    {
        /// <summary>非原生命令（扩展项）。</summary>
        None = 0,

        /// <summary>还原（SC_RESTORE）。</summary>
        Restore = SC_RESTORE,

        /// <summary>移动（SC_MOVE）。</summary>
        Move = SC_MOVE,

        /// <summary>大小（SC_SIZE）。</summary>
        Size = SC_SIZE,

        /// <summary>最小化（SC_MINIMIZE）。</summary>
        Minimize = SC_MINIMIZE,

        /// <summary>最大化（SC_MAXIMIZE）。</summary>
        Maximize = SC_MAXIMIZE,

        /// <summary>关闭（SC_CLOSE）。</summary>
        Close = SC_CLOSE,
    }
}
