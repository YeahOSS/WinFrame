using System;
using System.Windows;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// Shell 拖放落点：构造自动 AllowDrop、helper 可用性、参数校验与
    /// 释放幂等。真实拖放（图像/描述显示）需要 OLE 拖动，由 Demo 手工
    /// 验证。
    /// </summary>
    public class ShellDropTargetTests
    {
        [Fact]
        public void Constructor_keeps_allow_drop_and_disposes_idempotently()
        {
            StaTestRunner.Run(() =>
            {
                var window = new Window();
                var target = new ShellDropTarget(window);

                Assert.False(window.AllowDrop);   // 库不耦合 AllowDrop
                // helper 创建在临时 STA 线程上偶发失败（CLR 的 RCW 缓存命中
                // 已销毁对象），属测试环境问题：失败时重跑即可
                Assert.True(target.IsSupported,
                    "drop target helper 未创建；公寓=" + StaTestRunner.Apartment());
                Assert.True(target.ShowDragImage);

                target.Dispose();
                target.Dispose();
            });
        }

        [Fact]
        public void Constructor_rejects_null()
        {
            Assert.Throws<ArgumentNullException>(
                () => { new ShellDropTarget(null); });
        }

        [Fact]
        public void Key_state_effect_follows_system_convention()
        {
            const DragDropEffects all = DragDropEffects.Copy
                | DragDropEffects.Move | DragDropEffects.Link;

            Assert.Equal(DragDropEffects.Copy, ShellDropTarget.GetKeyStateEffect(
                DragDropKeyStates.ControlKey, all));
            Assert.Equal(DragDropEffects.Move, ShellDropTarget.GetKeyStateEffect(
                DragDropKeyStates.ShiftKey, all));
            Assert.Equal(DragDropEffects.Link, ShellDropTarget.GetKeyStateEffect(
                DragDropKeyStates.ControlKey | DragDropKeyStates.ShiftKey, all));
            Assert.Equal(DragDropEffects.Link, ShellDropTarget.GetKeyStateEffect(
                DragDropKeyStates.AltKey, all));

            // 无修饰键：源端允许效果里的默认（Copy > Move > Link）
            Assert.Equal(DragDropEffects.Copy, ShellDropTarget.GetKeyStateEffect(
                DragDropKeyStates.None, all));

            // 修饰键要求的效果不被源端允许 → None（禁止放下）
            Assert.Equal(DragDropEffects.None, ShellDropTarget.GetKeyStateEffect(
                DragDropKeyStates.ShiftKey, DragDropEffects.Copy));
        }
    }
}
