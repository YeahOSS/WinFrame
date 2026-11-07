using System;

namespace WinFrame
{
    /// <summary>
    /// <see cref="WindowBase.HelpRequested"/> 的事件参数。
    /// <see cref="Topic"/> = 命中元素沿树向上最近的
    /// <see cref="WindowBase.HelpTopicProperty"/> 继承值，无标注为
    /// <see langword="null"/>。
    /// </summary>
    public class HelpRequestedEventArgs : EventArgs
    {
        public HelpRequestedEventArgs(object topic)
        {
            Topic = topic;
        }

        /// <summary>帮助主题令牌（HelpTopic 附加属性值），可为 null。</summary>
        public object Topic { get; }
    }
}
