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

        [Fact]
        public void Drag_leave_keeps_session_only_while_dragging_in_drop_zone()
        {
            // 窗口内切换接收区：左键仍按住（WPF OleDragOver 传真实键态）→ 保持
            Assert.True(ShellDropTarget.ShouldKeepDragLeaveSession(
                ShellDropTarget.CursorZone.DropTarget,
                DragDropKeyStates.LeftMouseButton));
            Assert.True(ShellDropTarget.ShouldKeepDragLeaveSession(
                ShellDropTarget.CursorZone.DropTarget,
                DragDropKeyStates.LeftMouseButton | DragDropKeyStates.ControlKey));

            // 禁止放下松手：OLE 不发 Drop 直接发 DragLeave，WPF OleDragLeave
            // 固定传 0 键态 → 必须结束会话（否则拖放窗口残留）
            Assert.False(ShellDropTarget.ShouldKeepDragLeaveSession(
                ShellDropTarget.CursorZone.DropTarget, DragDropKeyStates.None));
            Assert.False(ShellDropTarget.ShouldKeepDragLeaveSession(
                ShellDropTarget.CursorZone.DropTarget, DragDropKeyStates.ControlKey));

            // 不在接收区（窗口内非接收区 / 窗口外）→ 结束会话
            Assert.False(ShellDropTarget.ShouldKeepDragLeaveSession(
                ShellDropTarget.CursorZone.Inside, DragDropKeyStates.LeftMouseButton));
            Assert.False(ShellDropTarget.ShouldKeepDragLeaveSession(
                ShellDropTarget.CursorZone.Outside, DragDropKeyStates.LeftMouseButton));
        }
    }
}
