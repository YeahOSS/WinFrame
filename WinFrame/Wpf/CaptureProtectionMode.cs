namespace WinFrame
{
    /// <summary>
    /// 捕获保护模式（SetWindowDisplayAffinity 的窗口显示亲和）。
    /// 枚举值与 Win32 WDA_* 常量一致，应用时直接强转。
    /// 生效门槛：WDA 是 Vista+ API；<see cref="ExcludeFromCapture"/> 需
    /// Win10 2004（build 19041+），更早系统本库降级为 <see cref="Monitor"/>。
    /// </summary>
    public enum CaptureProtectionMode
    {
        /// <summary>不保护（WDA_NONE）：正常参与屏幕捕获与窗口表面抓取。</summary>
        None = 0x00000000,

        /// <summary>
        /// 窗口只显示在物理显示器上，捕获中窗口本体为黑块（外侧透明边框
        /// 仍露出背景）（WDA_MONITOR）。Vista+；屏幕捕获与窗口表面抓取
        /// （PrintWindow）均被挡（实测）。
        /// </summary>
        Monitor = 0x00000001,

        /// <summary>
        /// 窗口从捕获中排除，屏幕捕获看到的是其下方内容而非黑块
        /// （WDA_EXCLUDEFROMCAPTURE）；窗口表面抓取（PrintWindow）仍是黑块。
        /// Win10 2004（build 19041+）；更早系统按官方语义视同 Monitor，本库
        /// 显式降级设置以便读回一致。
        /// </summary>
        ExcludeFromCapture = 0x00000011,
    }
}
