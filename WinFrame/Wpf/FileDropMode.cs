namespace WinFrame
{
    /// <summary>文件拖放的接收路径。</summary>
    public enum FileDropMode
    {
        /// <summary>OLE 拖放（WPF AllowDrop/Drop），默认；WPF 原生路径。</summary>
        Ole = 0,

        /// <summary>
        /// Win32 WM_DROPFILES：撤销窗口的 OLE 拖放目标后注册接收，
        /// 收到文件时触发 <see cref="WindowBase.FileDrop"/>。切回 Ole
        /// 时库恢复原生 OLE 目标（反射 WPF internal 注册方法）；恢复
        /// 不可用时保持撤销状态，需重建窗口。
        /// </summary>
        Win32 = 1,
    }
}
