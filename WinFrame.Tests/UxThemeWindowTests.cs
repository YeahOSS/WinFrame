using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>uxtheme 系统菜单深色：smoke（P/Invoke 签名运行不炸；1809+ 恒成功）。</summary>
    public class UxThemeWindowTests
    {
        private sealed class TestWindow : SystemWindow
        {
        }

        [Fact]
        public void Menu_dark_mode_toggle_does_not_throw()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    // 菜单深浅无读回 API，只能断言调用路径健康（返回值随系统版本）；
                    // 深浅效果靠 Demo 右键标题栏人工验证
                    bool turnedOn = UxThemeWindow.ApplyMenuDarkMode(window.Handle, true);
                    bool turnedOff = UxThemeWindow.ApplyMenuDarkMode(window.Handle, false);
                    Assert.True(turnedOn == turnedOff); // 同机同能力，结果一致
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
