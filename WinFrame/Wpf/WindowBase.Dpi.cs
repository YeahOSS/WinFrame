using WinFrame.Interop;

namespace WinFrame
{
    // DPI 变化域：基线 _lastDpi + 子类钩子 OnDpiChanged + 统一复查入口
    // ApplyDpiIfChanged（基线去重，多条消息路径共用）。WM_DPICHANGED 会被
    // WPF 在 hook 之前消费（实测到不了 WndProc 主干），故复查另挂
    // WM_WINDOWPOSCHANGED——跨屏移动/缩放必过那条消息。
    public abstract partial class WindowBase
    {
        // 最近一次 DPI（物理，96=100%）：DPI 复查的基线
        private uint _lastDpi;

        /// <summary>
        /// DPI 变化钩子：子类在此更新按 DPI 缓存的值（先于图标重解析）。
        /// 默认无操作。
        ///
        /// 库**不提供**公开的 DPI 变化事件：net6/net8 的 WPF 自带
        /// <c>Window.DpiChanged</c>（.NET 4.6.2 起）；net30 的 WPF 是
        /// DPI unaware（per-monitor 支持要 .NET Framework 4.6.2+），窗口
        /// DPI 在生命周期内恒为系统值、`WM_DPICHANGED` 不会到达——补一个
        /// 也永不触发。
        /// </summary>
        private protected virtual void OnDpiChanged()
        {
        }

        /// <summary>
        /// DPI 复查：与 <see cref="_lastDpi"/> 比较，变化才执行子类钩子并
        /// 重解析图标（多条消息路径都会复查，靠此去重）。internal 供测试
        /// 直接注入 DPI（真实 DPI 变化无法在测试里模拟）。
        /// </summary>
        internal void ApplyDpiIfChanged(uint dpi)
        {
            if (dpi == 0 || dpi == _lastDpi)
                return;

            _lastDpi = dpi;
            OnDpiChanged();
            // 图标按新 DPI 重解析（原挂在 WM_DPICHANGED 分支，但那条消息
            // 多数情况下到不了 hook——见主文件 WndProc 的说明）
            UpdateEffectiveIcon();
        }

        /// <summary>最近一次 DPI（internal 供测试断言去重逻辑）。</summary>
        internal uint LastDpi => _lastDpi;

        private void CheckDpiChanged()
        {
            if (_hwnd != 0)
                ApplyDpiIfChanged(NativeMethods.GetDpiForWindow(_hwnd));
        }
    }
}
