namespace WinFrame
{
    /// <summary>
    /// 自绘 chrome 窗口：原生标题栏由自绘标题栏替代，非客户区命中与
    /// resize 帧经 WndProc 接管（不使用 WindowChrome）。能力分批落地：
    /// NC 接管层、自绘标题栏、全屏。
    /// 系统菜单走移除策略（原生系统菜单影响 Snap Layout 与标题栏材质），
    /// 后续支持菜单自定义：获取原生菜单文本与命令、插入新菜单项、
    /// 调用方主题自绘。
    /// </summary>
    public class ChromeWindow : WindowBase
    {
        private protected override bool HasNativeTitleBar => false;
    }
}
