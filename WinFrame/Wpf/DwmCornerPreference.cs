namespace WinFrame
{
    /// <summary>
    /// DWM 窗口圆角偏好（Win11+）。Win10 上静默无效。
    /// </summary>
    public enum DwmCornerPreference
    {
        /// <summary>交给系统策略：按窗口类型/系统设置决定。</summary>
        Default = 0,

        /// <summary>强制直角。</summary>
        DoNotRound = 1,

        /// <summary>强制圆角（约 8px，随 DPI 缩放）。</summary>
        Round = 2,

        /// <summary>强制小圆角（约 4px，随 DPI 缩放）。</summary>
        RoundSmall = 3,
    }
}
