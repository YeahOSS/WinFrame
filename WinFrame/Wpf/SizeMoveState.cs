namespace WinFrame
{
    /// <summary>
    /// 交互式移动/调整循环状态（WM_ENTERSIZEMOVE / WM_EXITSIZEMOVE 界定），
    /// 类型由先行的 SC_MOVE / SC_SIZE 命令或 NCHITTEST 码推定。
    /// </summary>
    public enum SizeMoveState
    {
        /// <summary>无交互式移动/调整。</summary>
        None = 0,
        /// <summary>窗口拖拽移动中（标题栏拖动 / SC_MOVE）。</summary>
        Moving,
        /// <summary>边缘拖拽调整中（HT* 边缘命中 / SC_SIZE）。</summary>
        Resizing,
    }
}
