using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>DwmColor 三态语义、字符串转换、DWM 三色属性读回（Win11）。</summary>
    public class DwmColorTests
    {
        private sealed class TestWindow : SystemWindow
        {
        }

        [Fact]
        public void Three_states_map_to_special_raw_values()
        {
            Assert.Equal(DWMWA_COLOR_DEFAULT, DwmColor.Default.ToRaw());
            Assert.Equal(DWMWA_COLOR_NONE, DwmColor.None.ToRaw());
            // COLORREF = R | G<<8 | B<<16（红在低位）
            Assert.Equal(0x0000366E, DwmColor.FromColor(System.Windows.Media.Color.FromRgb(0x6E, 0x36, 0x00)).ToRaw());
        }

        [Fact]
        public void Equality_follows_kind_and_color()
        {
            Assert.Equal(DwmColor.Default, DwmColor.Default);
            Assert.NotEqual(DwmColor.Default, DwmColor.None);
            Assert.Equal(DwmColor.FromColor(System.Windows.Media.Colors.Red), DwmColor.FromColor(System.Windows.Media.Colors.Red));
            Assert.NotEqual(DwmColor.FromColor(System.Windows.Media.Colors.Red), DwmColor.FromColor(System.Windows.Media.Colors.Blue));
        }

        [Fact]
        public void Converter_parses_default_none_and_color()
        {
            var converter = new DwmColorConverter();
            Assert.True(converter.CanConvertFrom(null, typeof(string)));
            Assert.Equal(DwmColor.Default, converter.ConvertFrom(null, null, "Default"));
            Assert.Equal(DwmColor.None, converter.ConvertFrom(null, null, "none"));
            Assert.Equal(DwmColor.FromColor(System.Windows.Media.Colors.Red), converter.ConvertFrom(null, null, "Red"));
            Assert.Equal(DwmColor.FromColor(System.Windows.Media.Color.FromRgb(0x10, 0x20, 0x30)), converter.ConvertFrom(null, null, "#102030"));
        }

        [Fact]
        public void Alpha_is_dropped_and_to_string_omits_it()
        {
            // COLORREF 无 alpha 通道：透明度不支持——FromColor 拍平 A 位
            // （半透明与不透明版生效值相同即相等），ToString 输出 #RRGGBB
            var translucent = DwmColor.FromColor(System.Windows.Media.Color.FromArgb(0x40, 0x10, 0x20, 0x30));
            Assert.Equal(DwmColor.FromColor(System.Windows.Media.Color.FromRgb(0x10, 0x20, 0x30)), translucent);
            Assert.Equal("#102030", translucent.ToString());

            // round-trip：ToString 回读得到同一值
            var converter = new DwmColorConverter();
            Assert.Equal(translucent, converter.ConvertFrom(null, null, translucent.ToString()));

            Assert.Equal("Default", DwmColor.Default.ToString());
            Assert.Equal("None", DwmColor.None.ToString());
        }

        [Fact]
        public void Caption_color_round_trips_through_dwm()
        {
            StaTestRunner.Run(() =>
            {
                var window = new TestWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    if (!window.IsDwmEnabled) return;
                    int value = 0;
                    if (NativeMethods.DwmGetWindowAttribute(window.Handle, DWMWA_CAPTION_COLOR, ref value, sizeof(int)) < 0)
                        return; // 非 Win11：属性不存在，静默跳过路径

                    window.DwmCaptionColor = DwmColor.FromColor(System.Windows.Media.Color.FromRgb(0x40, 0x80, 0xC0));
                    Assert.True(NativeMethods.DwmGetWindowAttribute(window.Handle, DWMWA_CAPTION_COLOR, ref value, sizeof(int)) >= 0);
                    Assert.Equal(0x00C08040, value);

                    window.DwmBorderColor = DwmColor.None;
                    Assert.True(NativeMethods.DwmGetWindowAttribute(window.Handle, DWMWA_BORDER_COLOR, ref value, sizeof(int)) >= 0);
                    Assert.Equal(DWMWA_COLOR_NONE, value);

                    window.DwmTextColor = DwmColor.FromColor(System.Windows.Media.Colors.White);
                    Assert.True(NativeMethods.DwmGetWindowAttribute(window.Handle, DWMWA_TEXT_COLOR, ref value, sizeof(int)) >= 0);
                    Assert.Equal(0x00FFFFFF, value);
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
