using System;
using System.Text;
using WinFrame.Interop;

namespace WinFrame.Native
{
    /// <summary>
    /// 标题栏按钮的本地化语义名（自绘按钮的 UIA Name 用）：读 MSAA 资源
    /// DLL oleaccrc.dll 的字符串表——与系统给原生标题栏按钮的 UIA 名同源，
    /// 随系统 MUI 语言（资源 id：142 最小化 / 143 最大化 / 144 上下文帮助 /
    /// 145 关闭 / 146 还原，实测与原生按钮名逐字一致）。读取失败（资源
    /// 缺失/被裁剪的系统）回落英文内建，不抛。
    ///
    /// 进程级一次读取：oleaccrc.dll 默认不在进程里（oleacc 按需加载），
    /// 以数据文件方式加载取完即卸。
    /// </summary>
    internal static class CaptionButtonTexts
    {
        // 字段 public 供模板 x:Static 取（类 internal：程序集外不可见，
        // 不增公开 API 面）
        public static readonly string Minimize;
        public static readonly string Maximize;
        public static readonly string Help;
        public static readonly string Close;
        public static readonly string Restore;

        // 资源 id 与回落文案一一对应
        private static readonly uint[] ResourceIds = { 142, 143, 144, 145, 146 };
        private static readonly string[] Fallbacks =
        {
            "Minimize", "Maximize", "Context Help", "Close", "Restore",
        };

        static CaptionButtonTexts()
        {
            string[] texts = ReadAll();
            Minimize = texts[0];
            Maximize = texts[1];
            Help = texts[2];
            Close = texts[3];
            Restore = texts[4];
        }

        private static string[] ReadAll()
        {
            var texts = (string[])Fallbacks.Clone();
            nint module = 0;
            try
            {
                module = NativeMethods.LoadLibraryEx(
                    Environment.SystemDirectory + "\\oleaccrc.dll",
                    0,
                    NativeConstants.LOAD_LIBRARY_AS_DATAFILE);
                if (module == 0)
                    return texts;

                var buffer = new StringBuilder(256);
                for (int i = 0; i < ResourceIds.Length; i++)
                {
                    buffer.Length = 0; // net30 无 StringBuilder.Clear
                    if (NativeMethods.LoadString(module, ResourceIds[i], buffer, buffer.Capacity) > 0)
                        texts[i] = buffer.ToString();
                }
            }
            catch
            {
                // 保持英文回落（类型初始化不得抛出：属性访问在窗口模板应用路径上）
            }
            finally
            {
                if (module != 0)
                    NativeMethods.FreeLibrary(module);
            }
            return texts;
        }
    }
}
