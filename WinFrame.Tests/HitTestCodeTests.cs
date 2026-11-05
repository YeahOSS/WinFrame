using System;
using System.Linq;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>HitTestCode 公开枚举：码值与 Win32 HT* 一致、码表完整无缺。</summary>
    public class HitTestCodeTests
    {
        [Fact]
        public void Values_match_win32_ht_codes()
        {
            // 字面量即 Win32 值：命中分发直接把标注透传给 WM_NCHITTEST，
            // 值错位=命中语义整体漂移，此处锚定全表
            Assert.Equal(-1, (int)HitTestCode.Transparent);
            Assert.Equal(0, (int)HitTestCode.Nowhere);
            Assert.Equal(1, (int)HitTestCode.Client);
            Assert.Equal(2, (int)HitTestCode.Caption);
            Assert.Equal(3, (int)HitTestCode.SystemMenu);
            Assert.Equal(4, (int)HitTestCode.Size);
            Assert.Equal(5, (int)HitTestCode.Menu);
            Assert.Equal(6, (int)HitTestCode.HorizontalScroll);
            Assert.Equal(7, (int)HitTestCode.VerticalScroll);
            Assert.Equal(8, (int)HitTestCode.Minimize);
            Assert.Equal(9, (int)HitTestCode.Maximize);
            Assert.Equal(10, (int)HitTestCode.Left);
            Assert.Equal(11, (int)HitTestCode.Right);
            Assert.Equal(12, (int)HitTestCode.Top);
            Assert.Equal(13, (int)HitTestCode.TopLeft);
            Assert.Equal(14, (int)HitTestCode.TopRight);
            Assert.Equal(15, (int)HitTestCode.Bottom);
            Assert.Equal(16, (int)HitTestCode.BottomLeft);
            Assert.Equal(17, (int)HitTestCode.BottomRight);
            Assert.Equal(18, (int)HitTestCode.Border);
            Assert.Equal(19, (int)HitTestCode.Object);
            Assert.Equal(20, (int)HitTestCode.Close);
            Assert.Equal(21, (int)HitTestCode.Help);
        }

        [Fact]
        public void Code_table_covers_win32_range_without_gaps()
        {
            // 完整码表：-1–21 全覆盖、无重复值（HTERROR=-2 不作标注值收录）
            int[] values = (int[])Enum.GetValues(typeof(HitTestCode));
            Assert.Equal(23, values.Length);
            Assert.Equal(23, values.Distinct().Count());
            Assert.Equal(-1, values.Min());
            Assert.Equal(21, values.Max());
        }
    }
}
