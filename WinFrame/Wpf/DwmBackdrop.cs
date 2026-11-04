namespace WinFrame
{
    /// <summary>
    /// DWM 系统背景材质（Win11 22H2+）。更早系统静默无效。
    /// 材质渲染跟随深色模式：DwmUseDarkMode 应先于材质生效。
    /// </summary>
    public enum DwmBackdrop
    {
        /// <summary>交给系统策略决定（通常无材质）。</summary>
        Auto = 0,

        /// <summary>无材质，纯色底。</summary>
        None = 1,

        /// <summary>Mica：主窗口材质（取自桌面壁纸，静态、低功耗）。</summary>
        Mica = 2,

        /// <summary>Acrylic：临时窗口材质（实时模糊背景，开销较高）。</summary>
        Acrylic = 3,

        /// <summary>Mica Alt：标签窗口材质（与 Mica 色调不同的壁纸变体）。</summary>
        MicaAlt = 4,
    }
}
