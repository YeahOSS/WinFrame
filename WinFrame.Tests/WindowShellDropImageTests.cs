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
        public void Defaults_to_show_image_without_touching_allow_drop()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();

                Assert.True(window.ShowShellDragImage);
                Assert.False(window.AllowDrop);   // 接收与否归用户

                window.ShowShellDragImage = false;
                Assert.False(window.ShowShellDragImage);
                Assert.False(window.AllowDrop);

                window.ShowShellDragImage = true;
                Assert.True(window.ShowShellDragImage);
            });
        }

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

        [Fact]
        public void Description_args_expose_hit_target()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                var args = new ShellDropDescriptionEventArgs(
                    null, DragDropEffects.Copy, window);

                Assert.Same(window, args.Target);
                Assert.Equal(DragDropEffects.Copy, args.Effects);
            });
        }
    }
}
