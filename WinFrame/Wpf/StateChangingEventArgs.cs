using System.ComponentModel;
using System.Windows;

namespace WinFrame
{
    /// <summary><see cref="WindowBase.StateChanging"/> 的事件数据；置 <see cref="CancelEventArgs.Cancel"/> 取消切换。</summary>
    public class StateChangingEventArgs : CancelEventArgs
    {
        public StateChangingEventArgs(WindowState newState) => NewState = newState;

        /// <summary>即将切换到的状态。</summary>
        public WindowState NewState { get; }
    }
}
