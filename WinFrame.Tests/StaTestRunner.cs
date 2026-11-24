using System;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;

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
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null)
                ExceptionDispatchInfo.Capture(error).Throw();
        }
    }
}
