using System.Runtime.InteropServices;
using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    /// <summary>
    /// 系统原生 chrome 窗口：标题栏/边框/caption 按钮全部保持系统渲染，
    /// 基座能力（状态管线、DWM 外观、深色一体开关）照常生效。
    /// ShowIcon 走 Win32 绘制抑制（见 ApplyShowIcon）。
    /// </summary>
    public class SystemWindow : WindowBase
    {
        // ShowIcon 的 Win32 抑制落地：WTNCA NODRAWICON+NOSYSMENU 同设同清
        //（单次调用 dwMask=0x6——两位须同设同清，分次清位顺序黏滞；隐图标
        // 须两位同开：NODRAWICON 只抑制绘制留占位，配 NOSYSMENU 标题前移
        // 占位消失）。同设同清自带触发重绘，显隐立即见效（单独设/清一位
        // 才不触发重绘、效果需重绘显形——探查实测，见文档）
        private protected override void ApplyShowIcon()
        {
            const uint flags = WTNCA_NODRAWICON | WTNCA_NOSYSMENU;
            var options = new WTA_OPTIONS
            {
                dwFlags = ShowIcon ? 0u : flags,
                dwMask = flags,
            };
            _ = NativeMethods.SetWindowThemeAttribute(
                Handle, WTA_NONCLIENT, ref options, Marshal.SizeOf(typeof(WTA_OPTIONS)));
        }
    }
}
