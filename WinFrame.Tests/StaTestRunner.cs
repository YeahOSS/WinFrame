using System;
using System.Runtime.ExceptionServices;
using System.Threading;

namespace WinFrame.Tests
{
    /// <summary>WPF 测试 STA 宿主：在独立 STA 线程执行测试体并回传异常。</summary>
    internal static class StaTestRunner
    {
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
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null)
                ExceptionDispatchInfo.Capture(error).Throw();
        }
    }
}
