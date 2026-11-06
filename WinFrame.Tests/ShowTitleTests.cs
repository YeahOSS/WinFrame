using System;
using System.Windows;
using System.Windows.Controls;
using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>标题显隐 ShowTitle：SystemWindow=WTNCA 绘制抑制，ChromeWindow=中区内容槽显隐。</summary>
    public class ShowTitleTests
    {
        [Fact]
        public void ShowTitle_defaults_to_true()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                try
                {
                    Assert.True(window.ShowTitle);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Chrome_window_title_visibility_follows_show_title()
        {
            // ChromeWindow：ShowTitle 直接绑定界面可见性（中区内容槽）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var titleBar = FindVisual<TitleBar>(window, null);
                    Assert.NotNull(titleBar);
                    var presenter = FindVisual<ContentPresenter>(titleBar, null);
                    Assert.NotNull(presenter);
                    Assert.Equal(Visibility.Visible, presenter.Visibility);

                    window.ShowTitle = false;
                    Assert.Equal(Visibility.Collapsed, presenter.Visibility);

                    window.ShowTitle = true;
                    Assert.Equal(Visibility.Visible, presenter.Visibility);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void System_window_show_title_round_trip()
        {
            // SystemWindow：属性只写不可读回（uxtheme 无 GetWindowThemeAttribute
            // 导出），契约止于往返设置成功；显隐视觉人工验证
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200, Title = "ShowTitle" };
                window.Show();
                try
                {
                    window.ShowTitle = false;
                    Assert.False(window.ShowTitle);
                    window.ShowTitle = true;
                    Assert.True(window.ShowTitle);
                    window.ShowTitle = false;
                    Assert.False(window.ShowTitle);
                    Assert.NotEqual(IntPtr.Zero, window.Handle);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void System_window_show_title_applies_before_show()
        {
            // 显隐初始值在窗口显示前生效（句柄就绪即应用）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200, ShowTitle = false };
                window.Show();
                try
                {
                    Assert.False(window.ShowTitle);
                    Assert.NotEqual(IntPtr.Zero, window.Handle);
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
