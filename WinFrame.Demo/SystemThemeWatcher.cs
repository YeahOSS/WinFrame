using System;
using Microsoft.Win32;

namespace WinFrame.Demo
{
    /// <summary>
    /// 系统应用主题（深/浅）感知：进程级静态事件示例，可整文件拷走。
    /// 不进库的原因：正确形态是全局事件（无窗口也要能收），与窗口实例无关，
    /// 主题感知不属窗口库职责（见 Docs/system-theme.md）。
    /// </summary>
    internal static class SystemThemeWatcher
    {
        private static bool _lastDark;
        private static bool _started;

        /// <summary>系统应用主题是否深色（AppsUseLightTheme=0）。</summary>
        internal static bool IsDark
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    return key != null && key.GetValue("AppsUseLightTheme") is int light && light == 0;
                }
            }
        }

        /// <summary>系统应用主题变更（UI 线程触发，可直改 UI）。参数 = 是否深色。</summary>
        internal static event Action<bool> IsDarkChanged;

        /// <summary>启动监听（幂等；订阅须在 UI 线程——回调随订阅线程的泵派发）。</summary>
        internal static void Start()
        {
            if (_started) return;
            _started = true;
            _lastDark = IsDark;
            // BCL 全局静态事件：底层是系统代建的隐藏广播窗口（顶层，能收
            // WM_SETTINGCHANGE）+ 分派器，免自建窗口。通知粒度粗（各类偏好
            // 变化都来，深浅切换走 General 类别），靠重读注册表比对过滤
            SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        }

        private static void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            bool dark = IsDark;
            if (dark == _lastDark) return;
            _lastDark = dark;
            IsDarkChanged?.Invoke(dark);
        }
    }
}
