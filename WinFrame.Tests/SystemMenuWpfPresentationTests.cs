using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinFrame.Interop;
using Xunit;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame.Tests
{
    /// <summary>
    /// WPF 呈现（窗口级 UseWpfSystemMenu/SystemMenuStyle，与 SystemMenu
    /// 挂载正交）：呈现开关缺省语义、ContextMenu 菜单树构建（默认项
    /// 槽位/扩展项镜像/图标字形/默认项覆盖）、系统文案拆解（助记归一
    /// 随唤起方式/手势拆分）。
    /// </summary>
    public class SystemMenuWpfPresentationTests
    {
        // ── 呈现与样式面（缺省=隐式样式/主题生效的前提）──

        [Fact]
        public void Wpf_presentation_defaults_to_off()
        {
            // false=原生 HMENU（缺省，与原生像素同款）；呈现开关是窗口级
            // DP，与 SystemMenu 挂载正交——两者全缺省呈现信号恒 false
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    Assert.Null(window.SystemMenu);
                    Assert.False(window.UseWpfPresentation);
                    Assert.False((bool)WindowBase.UseWpfSystemMenuProperty
                        .GetMetadata(typeof(WindowBase)).DefaultValue);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Style_defaults_to_null_for_implicit_styles()
        {
            // null=不显式设 Style——全局隐式样式（TargetType=ContextMenu）
            // 弹出即生效（库不内置样式，观感归使用方/主题）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    Assert.Null(window.SystemMenuStyle);
                    Assert.Null(window.BuildWpfSystemMenu().Style);
                    // 挂聚合不隐含显式样式（呈现/项模型两轴独立）
                    window.SystemMenu = new SystemMenu();
                    Assert.Null(window.BuildWpfSystemMenu().Style);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Explicit_style_is_applied_to_context_menu()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    var style = new Style(typeof(ContextMenu));
                    window.SystemMenuStyle = style;
                    Assert.Same(style, window.BuildWpfSystemMenu().Style);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 启用信号（未定制也可主题化；ChromeWindow 恒显）──

        [Fact]
        public void Style_assignment_enables_wpf_presentation_without_customization()
        {
            // 用户语义：菜单项未定制但赋值菜单主题=应用主题——Style 隐含
            // WPF 呈现（原生 HMENU 无法主题化），弹出即挂 Style；接管与
            // SystemMenu 挂载正交（不挂聚合=纯默认项七槽）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    // 裸窗口（未配置）：不接管，原生行为逐字节不变
                    Assert.False(window.CanShowSystemMenu);
                    Assert.False(window.UseWpfPresentation);
                    var style = new Style(typeof(ContextMenu));
                    window.SystemMenuStyle = style;
                    Assert.Null(window.SystemMenu);
                    Assert.True(window.UseWpfPresentation);
                    Assert.True(window.CanShowSystemMenu);
                    Assert.Same(style, window.BuildWpfSystemMenu().Style);
                    Assert.Equal(7, window.BuildWpfSystemMenu().Items.Count);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Wpf_presentation_without_customization_enables_menu()
        {
            // 仅开呈现开关（未挂 SystemMenu）即接管：弹纯默认项七槽
            // 样式化菜单——呈现与项模型两轴正交的直锁
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    window.UseWpfSystemMenu = true;
                    Assert.Null(window.SystemMenu);
                    Assert.True(window.UseWpfPresentation);
                    Assert.True(window.CanShowSystemMenu);
                    Assert.Equal(7, window.BuildWpfSystemMenu().Items.Count);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void ChromeWindow_shows_default_menu_without_customization()
        {
            // ChromeWindow 恒自建路径：未配置也弹纯默认项菜单（与原生
            // 窗口「图标单击/Alt+Space/标题栏右键出菜单」观感对齐）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    Assert.True(window.CanShowSystemMenu);
                    Assert.Equal(7, window.BuildWpfSystemMenu().Items.Count);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Icon_press_held_in_capture_state_when_delegation_blocked()
        {
            // WPF 呈现=弹出引擎拦截态：图标按下吞进捕获状态机，不落
            // DefWindowProc（呈现必须自建弹出），按下吞入保图标按住可拖
            //（释放才弹）。回归锁：勿把拦截态图标按下放回自动路径
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    window.UseWpfSystemMenu = true;
                    NativeMethods.SendMessage(window.Handle, WM_NCLBUTTONDOWN,
                        (IntPtr)(int)HitTestCode.SystemMenu, MakeLParam(5, 5));
                    Assert.True(window.IsSystemMenuPressActive);  // 按下被吞进状态机
                    Assert.Null(window.ActiveWpfSystemMenu);      // 按下不弹，释放才弹
                }
                finally
                {
                    NativeMethods.ReleaseCapture();
                    window.Close();
                }
            });
        }

        // LPARAM 坐标打包（NC 消息屏幕物理像素）
        private static IntPtr MakeLParam(int x, int y)
            => (IntPtr)((y << 16) | (x & 0xFFFF));

        // 图标单击模拟（拦截态形态）：按下吞入捕获状态机，释放在标题栏
        // 带内（窗口顶+5）弹出菜单
        private static void ClickIcon(WindowBase window)
        {
            NativeMethods.SendMessage(window.Handle, WM_NCLBUTTONDOWN,
                (IntPtr)(int)HitTestCode.SystemMenu, MakeLParam(5, 5));
            NativeMethods.GetWindowRect(window.Handle, out RECT rect);
            NativeMethods.SendMessage(window.Handle, WM_NCLBUTTONUP,
                (IntPtr)(int)HitTestCode.SystemMenu,
                MakeLParam(rect.left + 5, rect.top + 5));
        }

        // ── 弹出拦截与吞击统一（Alt 松开、图标再单击）──

        [Fact]
        public void Key_menu_zero_swallowed_under_wpf_presentation()
        {
            // Alt 单独松开（SC_KEYMENU(0)）的默认处理=置菜单键盘激活态
            // 并进系统菜单菜单循环——循环内单击图标由 USER32 直弹句柄
            // （Win32 样式，绕过弹出引擎）。WPF 呈现 cues 归 AccessText
            // （WPF Alt 态）不依赖此态：吞掉不进循环，图标单击走正常
            // 弹出引擎分派。回归锁：WPF 呈现勿放行 SC_KEYMENU(0)
            //（置态后单击出 Win32 菜单的根因）。判据直查（置态消息实发
            // 会进菜单循环挂起，无泵测试线程不可发）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200, UseWpfSystemMenu = true };
                window.Show();
                try
                {
                    Assert.Equal(SystemMenuPopupAction.Swallow,
                        window.DecideSystemMenuPopup(SC_KEYMENU, 0));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Key_menu_space_trigger_pops_presentation()
        {
            // Alt+Space（SC_KEYMENU lParam=' '）：键盘弹出入口（拦截进
            // WPF 呈现）——与 SC_KEYMENU(0) 的放行置态分支对照锁
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200, UseWpfSystemMenu = true };
                window.Show();
                try
                {
                    NativeMethods.SendMessage(window.Handle, WM_SYSCOMMAND,
                        (IntPtr)SC_KEYMENU, (IntPtr)' ');
                    Assert.NotNull(window.ActiveWpfSystemMenu);
                    Assert.True(window.ActiveWpfSystemMenu.IsOpen);
                }
                finally
                {
                    if (window.ActiveWpfSystemMenu != null)
                        window.ActiveWpfSystemMenu.IsOpen = false;
                    window.Close();
                }
            });
        }

        [Fact]
        public void Key_menu_mouse_coordinate_enters_popup_engine()
        {
            // 置态（Alt/F10）后单击图标=SC_KEYMENU 坐标形态（lParam=鼠标
            // 坐标，高字=y，不经 NCLBUTTONDOWN/SC_MOUSEMENU）——进弹出
            // 引擎分派（WPF 呈现拦截自建）；对照 scan code（Alt+字母）
            // 恒放行不弹。回归锁：坐标形态混进「其余 lParam」放行=置态后
            // 单击出 Win32 样式菜单
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200, UseWpfSystemMenu = true };
                window.Show();
                try
                {
                    Assert.Equal(SystemMenuPopupAction.SelfHost,
                        window.DecideSystemMenuPopup(SC_KEYMENU, MakeLParam(100, 300)));
                    Assert.Equal(SystemMenuPopupAction.Delegate,
                        window.DecideSystemMenuPopup(SC_KEYMENU, 0x21));   // scan code
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Key_menu_mouse_coordinate_trigger_pops_presentation()
        {
            // SC_KEYMENU 坐标形态实发=WPF 呈现弹出（置态后单击图标的真身，
            // 非模态 ContextMenu 可实发）——对照 Key_menu_space_trigger 同款
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200, UseWpfSystemMenu = true };
                window.Show();
                try
                {
                    NativeMethods.SendMessage(window.Handle, WM_SYSCOMMAND,
                        (IntPtr)SC_KEYMENU, MakeLParam(100, 300));
                    Assert.NotNull(window.ActiveWpfSystemMenu);
                    Assert.True(window.ActiveWpfSystemMenu.IsOpen);
                }
                finally
                {
                    if (window.ActiveWpfSystemMenu != null)
                        window.ActiveWpfSystemMenu.IsOpen = false;
                    window.Close();
                }
            });
        }

        [Fact]
        public void Icon_reclick_during_popup_swallowed()
        {
            // 菜单开着再单击图标=只收起不重弹（对齐原生）：弹出期间的
            // 图标按下被吞击闩吞掉（两路径共用）。回归锁：勿把吞击闩
            // 限在自建路径
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200, UseWpfSystemMenu = true };
                window.Show();
                try
                {
                    ClickIcon(window);
                    var first = window.ActiveWpfSystemMenu;
                    Assert.NotNull(first);   // 首击弹出
                    NativeMethods.SendMessage(window.Handle, WM_NCLBUTTONDOWN,
                        (IntPtr)(int)HitTestCode.SystemMenu, MakeLParam(5, 5));
                    Assert.Same(first, window.ActiveWpfSystemMenu);   // 再击被吞，未重弹
                }
                finally
                {
                    if (window.ActiveWpfSystemMenu != null)
                        window.ActiveWpfSystemMenu.IsOpen = false;   // 收起弹出，防并行测试焦点串扰
                    NativeMethods.ReleaseCapture();
                    window.Close();
                }
            });
        }

        [Fact]
        public void Icon_reclick_after_dismiss_swallowed()
        {
            // 收起于图标点击后重发的点击只收起不重弹（双击窗内外同款）
            // ——吞击闩一击即消费，随后正常再击照常弹出（对照锁）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200, UseWpfSystemMenu = true };
                window.Show();
                try
                {
                    window.MarkSystemMenuDismissedByIconClick();
                    NativeMethods.SendMessage(window.Handle, WM_NCLBUTTONDOWN,
                        (IntPtr)(int)HitTestCode.SystemMenu, MakeLParam(5, 5));
                    Assert.Null(window.ActiveWpfSystemMenu);   // 收起重发击被吞
                    ClickIcon(window);
                    Assert.NotNull(window.ActiveWpfSystemMenu);   // 消费后正常弹出
                }
                finally
                {
                    if (window.ActiveWpfSystemMenu != null)
                        window.ActiveWpfSystemMenu.IsOpen = false;
                    NativeMethods.ReleaseCapture();
                    window.Close();
                }
            });
        }

        [Fact]
        public void Taskbar_get_sys_menu_pops_presentation()
        {
            // WM_GETSYSMENU（0x0313，未文档化）：任务栏缩略图右键/
            // Shift+右键任务栏按钮的 shell 请求——语义=应用在 lParam 坐标
            // 自弹系统菜单（DefWindowProc/WPF 均不处理）。接管态坐标处
            // 自弹（呈现开关同样生效）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200, UseWpfSystemMenu = true };
                window.Show();
                try
                {
                    NativeMethods.SendMessage(window.Handle, WM_GETSYSMENU,
                        IntPtr.Zero, MakeLParam(120, 340));
                    Assert.NotNull(window.ActiveWpfSystemMenu);
                    Assert.True(window.ActiveWpfSystemMenu.IsOpen);
                }
                finally
                {
                    if (window.ActiveWpfSystemMenu != null)
                        window.ActiveWpfSystemMenu.IsOpen = false;
                    window.Close();
                }
            });
        }

        // ── 菜单树构建（默认项槽位与呈现）──

        [Fact]
        public void Context_menu_tree_has_default_item_slots()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    var menu = window.BuildWpfSystemMenu();
                    // 七槽（默认项镜像）：还原/移动/大小/最小化/最大化/分隔线/关闭
                    Assert.Equal(7, menu.Items.Count);
                    var restore = (MenuItem)menu.Items[0];
                    var move = (MenuItem)menu.Items[1];
                    var size = (MenuItem)menu.Items[2];
                    var minimize = (MenuItem)menu.Items[3];
                    var maximize = (MenuItem)menu.Items[4];
                    Assert.IsType<Separator>(menu.Items[5]);
                    var close = (MenuItem)menu.Items[6];
                    // 灰显语义上树（Normal 态：还原灰，其余随能力亮）
                    Assert.False(restore.IsEnabled);
                    Assert.True(move.IsEnabled);
                    // 图标槽：图标字体字形（TextBlock），引用不脱轨 pack 路径
                    var glyph = Assert.IsType<TextBlock>(restore.Icon);
                    Assert.Contains("TitleBarIcons.ttf", glyph.FontFamily.Source);
                    Assert.IsType<TextBlock>(minimize.Icon);
                    Assert.IsType<TextBlock>(maximize.Icon);
                    Assert.IsType<TextBlock>(close.Icon);
                    // 移动/大小无图标（原生 HBMMENU_* 同款分布）
                    Assert.Null(move.Icon);
                    Assert.Null(size.Icon);
                    // 默认项（DefaultCommand=Close）加粗
                    Assert.Equal(FontWeights.Bold, close.FontWeight);
                    Assert.NotEqual(FontWeights.Bold, move.FontWeight);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 默认项定制镜像（Header/Icon/IsEnabled 覆盖库托管值）──

        [Fact]
        public void Default_item_header_and_icon_mirror_user_values()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    var config = new SystemMenu();
                    window.SystemMenu = config;
                    var close = (SystemMenuItem)config.Items[6];
                    close.Header = "退出(&X)";
                    close.Icon = new TextBlock { Text = "Q" };

                    var menu = window.BuildWpfSystemMenu();
                    var mirror = (MenuItem)menu.Items[6];
                    // Header 覆盖：& 助记归一为 _（两路径同款观感）
                    Assert.Equal("退出(_X)", mirror.Header);
                    // Icon 覆盖：用户值优先（库字形让位）
                    Assert.Same(close.Icon, mirror.Icon);
                    // 手势槽恒取系统文案（本地化跟随系统，Header 覆盖不影响）
                    Assert.False(string.IsNullOrEmpty(mirror.InputGestureText));

                    // 未覆盖项（移动）仍库托管：系统文案（& 同样归一 _）、无图标
                    var move = (MenuItem)menu.Items[1];
                    Assert.Null(move.Icon);
                    var moveHeader = move.Header as string ?? string.Empty;
                    Assert.NotEqual(string.Empty, moveHeader);
                    Assert.DoesNotContain("&", moveHeader);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Default_item_user_gate_combines_with_capability_gate()
        {
            // 灰显=状态/能力闸合成 && 用户 IsEnabled 闸
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    var config = new SystemMenu();
                    window.SystemMenu = config;
                    ((SystemMenuItem)config.Items[6]).IsEnabled = false;
                    var menu = window.BuildWpfSystemMenu();
                    Assert.False(((MenuItem)menu.Items[6]).IsEnabled);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Default_item_visibility_drops_slot()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    var config = new SystemMenu();
                    window.SystemMenu = config;
                    ((SystemMenuItem)config.Items[1]).Visibility =
                        Visibility.Collapsed;   // 隐藏「移动」
                    var menu = window.BuildWpfSystemMenu();
                    Assert.Equal(6, menu.Items.Count);
                    // 剩余槽位顺移：[1]=「大小」（无手势拆分干扰的普通项）
                    var size = (MenuItem)menu.Items[1];
                    var header = size.Header as string ?? string.Empty;
                    Assert.NotEqual(string.Empty, header);
                    Assert.DoesNotContain("\t", header);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 扩展项镜像 ──

        [Fact]
        public void Custom_items_mirror_headers_checks_and_submenus()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    var config = new SystemMenu();
                    window.SystemMenu = config;
                    config.Items.Add(new SystemMenuItem { Header = "Top(&T)" });
                    config.Items.Add(new Separator());
                    config.Items.Add(new SystemMenuItem
                    {
                        Header = "Checked",
                        IsChecked = true,
                        IsRadioCheck = true,
                    });
                    config.Items.Add(new SystemMenuItem
                    {
                        Header = "Hidden",
                        Visibility = Visibility.Collapsed,
                    });
                    var submenu = new SystemMenuItem { Header = "Sub" };
                    submenu.Items.Add(new SystemMenuItem { Header = "Leaf", IsDefault = true });
                    config.Items.Add(submenu);

                    var menu = window.BuildWpfSystemMenu();
                    // 7 默认槽 + 交界自动分隔 + Top/分隔/Checked/Sub（Hidden 过滤）
                    Assert.Equal(12, menu.Items.Count);
                    Assert.IsType<Separator>(menu.Items[7]);   // 交界自动分隔线
                    // 助记归一：HMENU 的 & 语法 → WPF 的 _ 语法（两路径同款观感）
                    var top = (MenuItem)menu.Items[8];
                    Assert.Equal("Top(_T)", top.Header);
                    Assert.IsType<Separator>(menu.Items[9]);
                    // 勾选态只读呈现：IsCheckable 只对勾选项开（IsRadioCheck
                    // 不再由库配图标——WPF 呈现无系统单选，观感归使用方）
                    var checkedMirror = (MenuItem)menu.Items[10];
                    Assert.True(checkedMirror.IsCheckable);
                    Assert.True(checkedMirror.IsChecked);
                    Assert.Null(checkedMirror.Icon);
                    // 子菜单递归镜像：IsDefault 加粗传递
                    var subMirror = (MenuItem)menu.Items[11];
                    var leafMirror = Assert.IsType<System.Windows.Controls.MenuItem>(Assert.Single(subMirror.Items));
                    Assert.Equal(FontWeights.Bold, leafMirror.FontWeight);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Unchecked_custom_item_has_no_check_slot()
        {
            // 无标记项不占对勾槽位（IsCheckable 不开——同原生观感）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    var config = new SystemMenu();
                    window.SystemMenu = config;
                    config.Items.Add(new SystemMenuItem { Header = "Plain" });
                    var menu = window.BuildWpfSystemMenu();
                    var mirror = (MenuItem)menu.Items[8];
                    Assert.False(mirror.IsCheckable);
                    Assert.False(mirror.IsChecked);
                    Assert.Null(mirror.Icon);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 系统文案拆解（两呈现路径共用归一语义）──

        [Theory]
        // 恒转 '_'（WPF 助记语法，助记功能保留）：&&=字面 &；\t 拆手势
        [InlineData("&Close\tAlt+F4", "_Close", "Alt+F4")]
        [InlineData("Move &Here", "Move _Here", "")]
        [InlineData("关闭(&X)", "关闭(_X)", "")]
        [InlineData("&&Rocks", "&Rocks", "")]
        [InlineData("Plain", "Plain", "")]
        [InlineData("", "", "")]
        public void Native_menu_text_parses_mnemonic_and_gesture(
            string text, string expectedHeader, string expectedGesture)
        {
            WindowBase.ParseNativeMenuText(text, out string header, out string gesture);
            Assert.Equal(expectedHeader, header);
            Assert.Equal(expectedGesture, gesture);
        }

        [Fact]
        public void Mnemonic_preserved_as_wpf_access_key()
        {
            // 助记恒转 '_' 保功能（剥了字母键导航就用不了）；下划线显隐
            // 由 WPF 按 Alt 键态自管（与原生同款），库不按唤起方式分流
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    var config = new SystemMenu();
                    window.SystemMenu = config;
                    config.Items.Add(new SystemMenuItem { Header = "置顶(&T)" });

                    var menu = window.BuildWpfSystemMenu();
                    var top = (MenuItem)menu.Items[8];
                    Assert.Equal("置顶(_T)", top.Header);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Default_item_gestures_split_into_input_gesture_text()
        {
            // 「Close\tAlt+F4」→ Header 与 InputGestureText 分列（WPF 观感）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    var menu = window.BuildWpfSystemMenu();
                    var close = (MenuItem)menu.Items[6];
                    // 文案取自系统菜单（本地化）：拆解后 Header 无 \t、手势槽独立
                    var header = close.Header as string ?? string.Empty;
                    Assert.DoesNotContain("\t", header);
                    Assert.False(string.IsNullOrEmpty(close.InputGestureText));
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
