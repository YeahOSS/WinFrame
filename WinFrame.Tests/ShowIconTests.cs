using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>图标支持：ShowIcon 显隐（两类窗口两种落地）+ EffectiveIcon 生效图标解析链。</summary>
    public class ShowIconTests
    {
        [Fact]
        public void ShowIcon_defaults_to_true()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                try
                {
                    Assert.True(window.ShowIcon);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void EffectiveIcon_prefers_window_icon()
        {
            // Icon 非空：生效图标即 Icon 本身（不做转换）
            StaTestRunner.Run(() =>
            {
                var icon = new DrawingImage();
                icon.Freeze();
                var window = new ChromeWindow { Width = 300, Height = 200, Icon = icon };
                window.Show();
                try
                {
                    Assert.Same(icon, window.EffectiveIcon);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void EffectiveIcon_falls_back_to_native_icon()
        {
            // Icon 为空：按官方链解析原生图标（WM_GETICON → 类图标 →
            // 系统默认应用图标兜底），自绘标题栏总有图标可显示
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    Assert.Null(window.Icon);
                    Assert.NotNull(window.EffectiveIcon);
                    Assert.True(window.EffectiveIcon.IsFrozen);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void EffectiveIcon_follows_icon_changes()
        {
            // Icon 变更驱动生效图标刷新（两个方向）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    var native = window.EffectiveIcon;
                    Assert.NotNull(native);

                    var icon = new DrawingImage();
                    icon.Freeze();
                    window.Icon = icon;
                    Assert.Same(icon, window.EffectiveIcon);

                    window.Icon = null;
                    Assert.NotSame(icon, window.EffectiveIcon);
                    Assert.NotNull(window.EffectiveIcon);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Chrome_window_icon_visibility_follows_show_icon()
        {
            // ChromeWindow：ShowIcon 直接绑定界面可见性（自绘标题栏图标元素）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var icon = FindVisual<FrameworkElement>(
                        window, e => ChromeWindow.GetHitTest(e) == HitTestCode.SystemMenu);
                    Assert.NotNull(icon);
                    Assert.Equal(Visibility.Visible, icon.Visibility);

                    window.ShowIcon = false;
                    Assert.Equal(Visibility.Collapsed, icon.Visibility);

                    window.ShowIcon = true;
                    Assert.Equal(Visibility.Visible, icon.Visibility);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void System_window_show_icon_round_trip()
        {
            // SystemWindow：Win32 绘制抑制（WTNCA NODRAWICON+NOSYSMENU 同设
            // 同清）。属性只写不可读回（uxtheme 无 GetWindowThemeAttribute
            // 导出），契约验证止于往返设置成功、窗口无异常；显隐视觉人工验证
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200, Title = "ShowIcon" };
                window.Show();
                try
                {
                    window.ShowIcon = false;
                    Assert.False(window.ShowIcon);
                    window.ShowIcon = true;
                    Assert.True(window.ShowIcon);
                    window.ShowIcon = false;
                    Assert.False(window.ShowIcon);
                    Assert.NotEqual(IntPtr.Zero, window.Handle);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void System_window_show_icon_applies_before_show()
        {
            // 显隐初始值在窗口显示前生效（句柄就绪即应用）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200, ShowIcon = false };
                window.Show();
                try
                {
                    Assert.False(window.ShowIcon);
                    Assert.NotEqual(IntPtr.Zero, window.Handle);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Native_icon_chain_resolves()
        {
            // 解析链可调不炸；DPI 查询参数两档都走（WM_GETICON 的 lParam=
            // 被取图标的 DPI）。链的逐级返回值因窗口而异，此处止于调用契约
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    nint h96 = WindowIcon.GetIconHandle(window.Handle, 96);
                    nint h144 = WindowIcon.GetIconHandle(window.Handle, 144);
                    _ = h96;
                    _ = h144;

                    // 系统默认应用图标（兜底）恒可用
                    Assert.NotEqual(0, (long)WindowIcon.GetDefaultAppIcon());
                }
                finally
                {
                    window.Close();
                }
            });
        }

        private static T FindVisual<T>(DependencyObject root, Func<T, bool> predicate)
            where T : DependencyObject
        {
            return Walk(root);

            T Walk(DependencyObject parent)
            {
                T hit = parent as T;
                if (hit != null && (predicate == null || predicate(hit)))
                    return hit;
                int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);
                for (int i = 0; i < n; i++)
                {
                    T child = Walk(System.Windows.Media.VisualTreeHelper.GetChild(parent, i));
                    if (child != null)
                        return child;
                }
                return null;
            }
        }
    }
}
