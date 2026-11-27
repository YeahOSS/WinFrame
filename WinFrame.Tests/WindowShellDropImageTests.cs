using System.Windows;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// WindowBase 内置的 Shell 拖放图像落点：默认开关、不耦合 AllowDrop、
    /// 开关切换。真实拖放（图像/描述显示）与事件转发需 OLE 拖动，由
    /// Demo 手工验证。
    /// </summary>
    public class WindowShellDropImageTests
    {
        [Fact]
        public void Cursor_zone_is_outside_for_invalid_window()
        {
            Assert.Equal(ShellDropTarget.CursorZone.Outside,
                ShellDropTarget.GetCursorZone(0));
        }

        [Fact]
        public void Target_resolves_to_the_allow_drop_element()
        {
            StaTestRunner.Run(() =>
            {
                // 接收区内的子元素（TextBlock）命中时，语义接收者仍是该区
                var zone = new System.Windows.Controls.Border { AllowDrop = true };
                var text = new System.Windows.Controls.TextBlock();
                zone.Child = text;

                Assert.Same(zone, ShellDropTarget.ResolveDropTarget(text));
                Assert.Same(zone, ShellDropTarget.ResolveDropTarget(zone));

                // 无 AllowDrop 祖先时退回命中元素本身
                var loose = new System.Windows.Controls.TextBlock();
                Assert.Same(loose, ShellDropTarget.ResolveDropTarget(loose));
            });
        }
    }
}
