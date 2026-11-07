using System.Threading;
using System.Windows;

namespace WinFrame.Labs.WhiteFlash
{
    // 延时压测：一次性同步阻塞模拟耗时操作（不做每布局连环阻塞——那会拖累
    // 拖拽/悬停等日常布局）。两场景共用 DelayMs：
    // - 启动显示：Loaded（Show 后、首帧渲染前）阻塞 → 内容上屏大延迟
    // - 最大化：StateChanged（最大化/还原转换）阻塞 → 瞬时重算耗时
    internal static class Latency
    {
        public static int DelayMs;

        public static void Attach(Window window)
        {
            window.Loaded += (s, e) => Block();
            window.StateChanged += (s, e) =>
            {
                // 只在最大化/还原转换时阻塞：最小化不重算布局，不掺入
                if (window.WindowState != WindowState.Minimized)
                    Block();
            };
        }

        private static void Block()
        {
            if (DelayMs > 0) Thread.Sleep(DelayMs);
        }
    }
}
