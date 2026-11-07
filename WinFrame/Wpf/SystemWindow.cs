using System.Runtime.InteropServices;
using System.Windows;
using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    /// <summary>
    /// 系统原生 chrome 窗口：标题栏/边框/caption 按钮全部保持系统渲染，
    /// 基座能力（状态管线、DWM 外观、深色一体开关）照常生效。
    /// ShowIcon/ShowTitle 走 Win32 绘制抑制（见 ApplyWtnca）。
    /// </summary>
    public class SystemWindow : WindowBase
    {
        static SystemWindow()
        {
            // 默认模板走 Themes/Generic.xaml（客户区 + 禁用遮罩；原生 chrome
            // 不经 WPF 模板）。子类经 metadata 默认值继承，同样命中
            DefaultStyleKeyProperty.OverrideMetadata(
                typeof(SystemWindow),
                new FrameworkPropertyMetadata(typeof(SystemWindow)));
        }

        // WTNCA 绘制抑制落点：flags=本属性掌管的位（恒作 dwMask，
        // ShowIcon/ShowTitle 各管各的位）；show=是否绘制（显示清抑制位、
        // 隐藏设抑制位）
        private void ApplyWtnca(int flags, bool show)
        {
            var options = new WTA_OPTIONS
            {
                dwFlags = show ? 0u : (uint)flags,
                dwMask = (uint)flags,
            };
            _ = NativeMethods.SetWindowThemeAttribute(
                Handle, WTA_NONCLIENT, ref options, Marshal.SizeOf(typeof(WTA_OPTIONS)));
        }

        // ShowIcon：NODRAWICON+NOSYSMENU 同设同清（dwMask=0x6 单次调用，
        // 分次清位顺序黏滞；隐图标须两位同开——NODRAWICON 留占位，配
        // NOSYSMENU 标题前移）。同设同清自带触发重绘，显隐立即见效
        private protected override void ApplyShowIcon()
            => ApplyWtnca(WTNCA_NODRAWICON | WTNCA_NOSYSMENU, ShowIcon);

        // ShowTitle：NODRAWCAPTION 单独一位（纯绘制抑制无连带，与
        // NODRAWICON/NOSYSMENU 无关）
        private protected override void ApplyShowTitle()
            => ApplyWtnca(WTNCA_NODRAWCAPTION, ShowTitle);

        // ShowHelpButton：WS_EX_CONTEXTHELP 样式位（实测写入即重绘，无需
        // FRAMECHANGED 补偿）。Win32 只在 min/max 按钮都缺席时才渲染帮助
        // 按钮（互斥不干预，见属性注释）；点击走 SC_CONTEXTHELP
        private protected override void ApplyShowHelp()
            => ModifyWindowLong(
                GWL_EXSTYLE, WS_EX_CONTEXTHELP, ShowHelpButton ? WS_EX_CONTEXTHELP : 0);
    }
}
