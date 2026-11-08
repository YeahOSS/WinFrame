using System;
using System.Runtime.InteropServices;

namespace WinFrame.Native
{
    /// <summary>
    /// ITaskbarList2::MarkFullscreenWindow——向 Shell 显式登记全屏窗口
    ///（Chromium FullscreenHandler 同款：样式剥离的启发式探测不可靠，
    /// 显式登记才保证任务栏退让）。
    /// </summary>
    internal static class TaskbarList
    {
        private static readonly Guid CLSID_TaskbarList = new Guid("56FDF344-FD6D-11D0-958A-006097C9A090");

        internal static void MarkFullscreenWindow(nint hwnd, bool fullscreen)
        {
            try
            {
                var list = Activator.CreateInstance(
                    Type.GetTypeFromCLSID(CLSID_TaskbarList)) as ITaskbarList2;
                if (list != null && list.HrInit() >= 0)
                    list.MarkFullscreenWindow(hwnd, fullscreen);
            }
            catch
            {
                // 登记失败不致命：Shell 回退启发式探测（无 caption/resize
                // 样式的满屏前台窗口）
            }
        }

        // vtable 顺序不可动：前三段是 ITaskbarList 基接口
        [ComImport]
        [Guid("602D4995-B13A-429B-A66E-1935E44F4317")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITaskbarList2
        {
            [PreserveSig]
            int HrInit();
            void AddTab(nint hwnd);
            void DeleteTab(nint hwnd);
            void ActivateTab(nint hwnd);
            void SetActiveAlt(nint hwnd);
            void MarkFullscreenWindow(nint hwnd, [MarshalAs(UnmanagedType.Bool)] bool fFullscreen);
        }
    }
}
