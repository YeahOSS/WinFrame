using System.Windows;
using System.Windows.Controls;

namespace WinFrame.Demo
{
    /// <summary>模态对话框：ShowDialog 持有期间 owner 被 WS_DISABLED，演示禁用遮罩。</summary>
    internal class DialogWindow : SystemWindow
    {
        public DialogWindow()
        {
            Title = "模态对话框";
            Width = 400;
            Height = 240;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Content = new TextBlock
            {
                Text = "持有期间主窗口禁用，遮罩淡入",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }
    }
}
