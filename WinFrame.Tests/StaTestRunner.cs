using System;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace WinFrame.Tests
{
    /// <summary>WPF 测试 STA 宿主：在独立 STA 线程执行测试体并回传异常。</summary>
    internal static class StaTestRunner
    {
        [DllImport("ole32.dll")]
        private static extern int CoGetApartmentType(out int aptType, out int aptQualifier);

        /// <summary>
        /// 公寓诊断：CLR 记录值 / COM 实际值（APTTYPE 0=STA 1=MTA 2=NA
        /// 3=MAINSTA）。两者不一致说明 CLR 的公寓初始化未落到 COM 层。
        /// </summary>
        internal static string Apartment()
        {
            string clr = Thread.CurrentThread.GetApartmentState().ToString();
            try
            {
                int hr = CoGetApartmentType(out int type, out int qualifier);
                return hr < 0
                    ? clr + "/COM=hr0x" + hr.ToString("X8")
                    : clr + "/COM=" + type + "(q" + qualifier + ")";
            }
            catch (Exception ex)
            {
                return clr + "/COM=" + ex.GetType().Name;
            }
        }

        internal static void Run(Action action)
        {
            Exception error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
                finally
                {
                    DrainPendingMessages();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null)
                ExceptionDispatchInfo.Capture(error).Throw();
        }

        // 窗口 Close 后的销毁消息是异步的：线程直接终止会让残留消息打到
        // 已结束线程的 HwndSubclass（NRE 崩测试主机）。退出前排空到空闲；
        // 纯逻辑测试没有 Dispatcher，直接跳过。
        private static void DrainPendingMessages()
        {
            Dispatcher dispatcher = Dispatcher.FromThread(Thread.CurrentThread);
            if (dispatcher == null) return;

            var frame = new DispatcherFrame();
            dispatcher.BeginInvoke(
                DispatcherPriority.ApplicationIdle,
                new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }
    }
}
