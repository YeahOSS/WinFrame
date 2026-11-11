using System;
using System.Windows;
using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>系统菜单增强：SystemMenu 聚合模型（挂载补齐/IncludeNativeItems/单挂载）、默认项状态矩阵、文案回落、扩展项、图标命中。</summary>
    public class SystemMenuTests
    {
        // ── 默认项使能（纯函数矩阵）──

        private static bool Enabled(int command, WindowState state,
            bool isFullScreen = false,
            bool canMinimize = true, bool canMaximize = true,
            bool canClose = true, bool canResize = true)
            => WindowBase.IsDefaultCommandEnabled(
                command, state, isFullScreen, canMinimize, canMaximize, canClose, canResize);

        [Fact]
        public void Normal_state_disables_restore_only()
        {
            // Normal：还原灰（无事可还原），其余按能力全亮
            Assert.False(Enabled(SC_RESTORE, WindowState.Normal));
            Assert.True(Enabled(SC_MOVE, WindowState.Normal));
            Assert.True(Enabled(SC_SIZE, WindowState.Normal));
            Assert.True(Enabled(SC_MINIMIZE, WindowState.Normal));
            Assert.True(Enabled(SC_MAXIMIZE, WindowState.Normal));
            Assert.True(Enabled(SC_CLOSE, WindowState.Normal));
        }

        [Fact]
        public void Maximized_state_disables_size_and_maximize()
        {
            // Maximized：还原/最小化/关闭亮、大小/最大化灰（移动原生可用）
            Assert.True(Enabled(SC_RESTORE, WindowState.Maximized));
            Assert.True(Enabled(SC_MOVE, WindowState.Maximized));
            Assert.False(Enabled(SC_SIZE, WindowState.Maximized));
            Assert.True(Enabled(SC_MINIMIZE, WindowState.Maximized));
            Assert.False(Enabled(SC_MAXIMIZE, WindowState.Maximized));
            Assert.True(Enabled(SC_CLOSE, WindowState.Maximized));
        }

        [Fact]
        public void Minimized_state_disables_move_size_minimize()
        {
            // Minimized：移动/大小/最小化灰，还原/最大化/关闭亮
            //（最大化亮=原生可从最小化直接最大化，Chromium 复刻同款）
            Assert.True(Enabled(SC_RESTORE, WindowState.Minimized));
            Assert.False(Enabled(SC_MOVE, WindowState.Minimized));
            Assert.False(Enabled(SC_SIZE, WindowState.Minimized));
            Assert.False(Enabled(SC_MINIMIZE, WindowState.Minimized));
            Assert.True(Enabled(SC_MAXIMIZE, WindowState.Minimized));
            Assert.True(Enabled(SC_CLOSE, WindowState.Minimized));
        }

        [Fact]
        public void Full_screen_locks_geometry_like_chromium()
        {
            // 全屏锁几何（Chromium 同款）：移动/大小/最大化灰、还原仅
            // 最小化恢复亮，最小化/关闭不受限（命令闸拦同款集合，
            // 见 HandleSysCommandFullScreenGate）
            Assert.False(Enabled(SC_RESTORE, WindowState.Normal, isFullScreen: true));
            Assert.False(Enabled(SC_MOVE, WindowState.Normal, isFullScreen: true));
            Assert.False(Enabled(SC_SIZE, WindowState.Normal, isFullScreen: true));
            Assert.True(Enabled(SC_MINIMIZE, WindowState.Normal, isFullScreen: true));
            Assert.False(Enabled(SC_MAXIMIZE, WindowState.Normal, isFullScreen: true));
            Assert.True(Enabled(SC_CLOSE, WindowState.Normal, isFullScreen: true));
            // 从最大化进全屏（WindowState 保持进入前值）：还原仍灰
            Assert.False(Enabled(SC_RESTORE, WindowState.Maximized, isFullScreen: true));
            // 最小化后的全屏（任务栏恢复路径）：还原亮
            Assert.True(Enabled(SC_RESTORE, WindowState.Minimized, isFullScreen: true));
            Assert.True(Enabled(SC_CLOSE, WindowState.Minimized, isFullScreen: true));
        }

        [Fact]
        public void Capability_gates_gray_matching_commands()
        {
            // 能力闸（ShowXxxButton/ResizeMode 合成）：对应命令灰显，
            // 与三键按钮显隐、WM_SYSCOMMAND 命令闸同一套语义
            Assert.False(Enabled(SC_MINIMIZE, WindowState.Normal, canMinimize: false));
            Assert.False(Enabled(SC_MAXIMIZE, WindowState.Normal, canMaximize: false));
            Assert.False(Enabled(SC_CLOSE, WindowState.Normal, canClose: false));
            Assert.False(Enabled(SC_SIZE, WindowState.Normal, canResize: false));
            // NoResize 不影响移动（原生语义）
            Assert.True(Enabled(SC_MOVE, WindowState.Normal, canResize: false));
        }

        [Fact]
        public void Maximize_lockout_grays_restore_too()
        {
            // 最大化态锁死（无最大化按钮）：还原同被命令闸拦（SC_RESTORE
            // 闸=IsZoomed && !WantMaximizeBox），灰显一致
            Assert.False(Enabled(SC_RESTORE, WindowState.Maximized, canMaximize: false));
        }

        // ── 文案回落 ──

        [Fact]
        public void Fallback_texts_cover_default_commands()
        {
            // 系统文案读取失败的英文回落：六项齐、关闭带快捷键
            int[] commands = { SC_RESTORE, SC_MOVE, SC_SIZE, SC_MINIMIZE, SC_MAXIMIZE, SC_CLOSE };
            for (int i = 0; i < commands.Length; i++)
                Assert.False(string.IsNullOrEmpty(WindowBase.GetFallbackSystemMenuText(commands[i])));
            Assert.Contains("Alt+F4", WindowBase.GetFallbackSystemMenuText(SC_CLOSE));
            Assert.Equal(string.Empty, WindowBase.GetFallbackSystemMenuText(0x1234));
        }

        // ── 标题栏矩形（弹出锚点/命中判定的几何语义）──

        [Fact]
        public void Title_bar_rect_covers_full_width_above_client_area()
        {
            StaTestRunner.Run(() =>
            {
                // 基类矩形=原生标题栏带：窗口顶→客户区顶、**全宽**——
                // right 误取客户区左缘会只剩一条窄边，标题栏右键/图标
                // 单击全判「带外」落原生菜单（回归锁）
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    window.UpdateLayout();
                    Assert.True(window.TryGetTitleBarScreenRect(out RECT bounds));
                    NativeMethods.GetWindowRect(window.Handle, out RECT windowRect);
                    var clientOrigin = new Point(0, 0);
                    var screenOrigin = window.PointToScreen(clientOrigin);

                    Assert.Equal(windowRect.left, bounds.left);
                    Assert.Equal(windowRect.right, bounds.right);   // 全宽
                    Assert.Equal(windowRect.top, bounds.top);
                    Assert.Equal((int)screenOrigin.Y, bounds.bottom); // 客户区顶
                    // 标题栏中点在带内（右键弹出判定的关键点）
                    int midX = (windowRect.left + windowRect.right) / 2;
                    int midY = (bounds.top + bounds.bottom) / 2;
                    Assert.True(midX >= bounds.left && midX < bounds.right);
                    Assert.True(midY >= bounds.top && midY < bounds.bottom);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 系统文案剥前预读（WS_SYSMENU 剥除后 GetSystemMenu 为空）──

        [Fact]
        public void Stripped_window_reads_texts_from_preload_cache()
        {
            StaTestRunner.Run(() =>
            {
                // ChromeWindow 在剥 WS_SYSMENU 前抢读自身（OnHandleReady →
                // EnsureSystemMenuTextsLoaded）：剥位后 GetSystemMenu 为 NULL，
                // 文案只能来自预读缓存——应与未剥窗口直读同一份（不回落英文）
                var chrome = new ChromeWindow { Width = 300, Height = 200 };
                chrome.Show();
                try
                {
                    Assert.Equal(0, NativeMethods.GetSystemMenu(chrome.Handle, false)); // 恒剥
                    var system = new SystemWindow { Width = 300, Height = 200 };
                    system.Show();
                    try
                    {
                        var direct = new string[6];
                        WindowBase.ReadSystemMenuTexts(system.Handle, direct);
                        int[] commands = { SC_RESTORE, SC_MOVE, SC_SIZE, SC_MINIMIZE, SC_MAXIMIZE, SC_CLOSE };
                        for (int i = 0; i < 6; i++)
                        {
                            Assert.False(string.IsNullOrEmpty(direct[i]));
                            Assert.Equal(direct[i], chrome.GetSystemMenuItemText(commands[i]));
                        }
                    }
                    finally
                    {
                        system.Close();
                    }
                }
                finally
                {
                    chrome.Close();
                }
            });
        }

        [Fact]
        public void Rebuilt_menu_texts_stay_localized()
        {
            StaTestRunner.Run(() =>
            {
                // 回归锁（「除关闭外全英文」）：句柄改造=清空重建，重建中
                // 读文案会把库写入的英文回落固化进缓存（前项固化、关闭项
                // 恒 miss）——改造前抢读后，增强菜单默认项文本须与未改造
                // 窗口直读一致
                var system = new SystemWindow { Width = 300, Height = 200 };
                system.Show();
                try
                {
                    var direct = new string[6];
                    WindowBase.ReadSystemMenuTexts(system.Handle, direct);
                    AttachMenu(system, new SystemMenuItem { Header = "X" });
                    nint menu = NativeMethods.GetSystemMenu(system.Handle, false);
                    Assert.NotEqual(0, menu);
                    int[] commands = { SC_RESTORE, SC_MOVE, SC_SIZE, SC_MINIMIZE, SC_MAXIMIZE, SC_CLOSE };
                    for (int i = 0; i < 6; i++)
                    {
                        Assert.False(string.IsNullOrEmpty(direct[i]));
                        var text = new System.Text.StringBuilder(256);
                        Assert.True(NativeMethods.GetMenuString(
                            menu, (uint)commands[i], text, 256, MF_BYCOMMAND) > 0);
                        Assert.Equal(direct[i], text.ToString());
                    }
                }
                finally
                {
                    system.Close();
                }
            });
        }

        // ── 总阀（IsSystemMenuEnabled，默认启用）──

        [Fact]
        public void Master_switch_defaults_on_and_off_blocks_both_types()
        {
            StaTestRunner.Run(() =>
            {
                // 默认启用：SystemWindow 未配置仍原生（无接管信号）；
                // ChromeWindow 未配置恒弹（自建路径）。总阀关=两型皆不可弹
                var system = new SystemWindow { Width = 300, Height = 200 };
                var chrome = new ChromeWindow { Width = 300, Height = 200 };
                system.Show();
                chrome.Show();
                try
                {
                    Assert.True(system.IsSystemMenuEnabled);
                    Assert.True(chrome.IsSystemMenuEnabled);
                    Assert.False(system.CanShowSystemMenu);
                    Assert.True(chrome.CanShowSystemMenu);

                    system.IsSystemMenuEnabled = false;
                    chrome.IsSystemMenuEnabled = false;
                    Assert.False(system.CanShowSystemMenu);
                    Assert.False(chrome.CanShowSystemMenu);
                }
                finally
                {
                    system.Close();
                    chrome.Close();
                }
            });
        }

        [Fact]
        public void Master_switch_off_reverts_and_on_rebuilds_handle()
        {
            StaTestRunner.Run(() =>
            {
                // 已挂载 SystemWindow：总阀关=Revert 原生模板（扩展项消失）；
                // 回开=重建增强菜单（挂载对象不动，扩展项回来）
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    AttachMenu(window, new SystemMenuItem { Header = "Extra(&E)" });
                    nint enhanced = NativeMethods.GetSystemMenu(window.Handle, false);
                    var text = new System.Text.StringBuilder(32);
                    Assert.True(NativeMethods.GetMenuString(enhanced,
                        (uint)WindowBase.CustomMenuItemIdBase, text, 32, MF_BYCOMMAND) > 0);

                    window.IsSystemMenuEnabled = false;
                    nint reverted = NativeMethods.GetSystemMenu(window.Handle, false);
                    Assert.Equal(0, NativeMethods.GetMenuString(reverted,
                        (uint)WindowBase.CustomMenuItemIdBase, text, 32, MF_BYCOMMAND));

                    window.IsSystemMenuEnabled = true;
                    nint rebuilt = NativeMethods.GetSystemMenu(window.Handle, false);
                    Assert.True(NativeMethods.GetMenuString(rebuilt,
                        (uint)WindowBase.CustomMenuItemIdBase, text, 32, MF_BYCOMMAND) > 0);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Master_switch_off_demotes_icon_hit_to_caption()
        {
            StaTestRunner.Run(() =>
            {
                // ChromeWindow 图标命中随总阀降级：开=SystemMenu（恒显语义
                // 不变）；关=Caption（图标区保持标题栏可拖，不弹菜单）
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    window.ApplyTemplate();
                    window.UpdateLayout();
                    Point iconCenter = window.PointToScreen(new Point(16, 16));
                    IntPtr lParam = MakeLParam((int)iconCenter.X, (int)iconCenter.Y);
                    Assert.Equal(HitTestCode.SystemMenu, (HitTestCode)NativeMethods.SendMessage(
                        window.Handle, NativeConstants.WM_NCHITTEST, IntPtr.Zero, lParam));

                    window.IsSystemMenuEnabled = false;
                    Assert.Equal(HitTestCode.Caption, (HitTestCode)NativeMethods.SendMessage(
                        window.Handle, NativeConstants.WM_NCHITTEST, IntPtr.Zero, lParam));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 挂载模型（SystemMenu=接管：Items 补齐原生槽，纯 XAML 定义完整菜单）──

        // 测试惯用：构造 SystemMenu（先填扩展项）挂窗口——挂载时库补齐
        // 原生七项在扩展项之前
        private static SystemMenu AttachMenu(WindowBase window, params object[] items)
        {
            var menu = new SystemMenu();
            foreach (object item in items)
                menu.Items.Add(item);
            window.SystemMenu = menu;
            return menu;
        }

        [Fact]
        public void Attach_fills_native_slots_before_custom_items()
        {
            // 挂载补齐七槽在扩展项之前：还原/移动/大小/最小化/最大化/
            // 分隔线/关闭+扩展项，库托管项文案/图标留空
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    var menu = AttachMenu(window, new SystemMenuItem { Header = "X" });
                    Assert.Equal(8, menu.Items.Count);
                    Assert.Equal(SystemMenuCommand.Restore,
                        ((SystemMenuItem)menu.Items[0]).SystemCommand);
                    Assert.Equal(SystemMenuCommand.Move,
                        ((SystemMenuItem)menu.Items[1]).SystemCommand);
                    Assert.Equal(SystemMenuCommand.Size,
                        ((SystemMenuItem)menu.Items[2]).SystemCommand);
                    Assert.Equal(SystemMenuCommand.Minimize,
                        ((SystemMenuItem)menu.Items[3]).SystemCommand);
                    Assert.Equal(SystemMenuCommand.Maximize,
                        ((SystemMenuItem)menu.Items[4]).SystemCommand);
                    Assert.IsType<System.Windows.Controls.Separator>(menu.Items[5]);
                    Assert.Equal(SystemMenuCommand.Close,
                        ((SystemMenuItem)menu.Items[6]).SystemCommand);
                    Assert.Equal("X", ((SystemMenuItem)menu.Items[7]).Header);
                    // 库托管：文案/图标留空（构建时取系统文案/库字形）
                    var close = (SystemMenuItem)menu.Items[6];
                    Assert.Null(close.Header);
                    Assert.Null(close.Icon);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Attach_honors_declared_native_slots()
        {
            // 已声明的原生槽（同 SystemCommand）不重复：缺失项按原生序
            // 穿插补齐（声明槽锚定后续插入位）——Items 只声明关闭时，
            // 还原~分隔线插在其前，保持原生相对序
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    var menu = new SystemMenu();
                    menu.Items.Add(new SystemMenuItem
                    {
                        SystemCommand = SystemMenuCommand.Close,
                        Header = "退出(&X)",
                    });
                    window.SystemMenu = menu;

                    Assert.Equal(7, menu.Items.Count);
                    Assert.Equal(SystemMenuCommand.Restore,
                        ((SystemMenuItem)menu.Items[0]).SystemCommand);
                    Assert.IsType<System.Windows.Controls.Separator>(menu.Items[5]);
                    // 声明槽保持用户定制（Header 不被库覆盖）
                    Assert.Equal("退出(&X)", ((SystemMenuItem)menu.Items[6]).Header);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void IncludeNativeItems_false_skips_prefill_and_toggle_roundtrips()
        {
            // false=零预填（声明式：原生项凭 SystemCommand 自行声明）；
            // 切换 true→补齐缺失槽、false→摘库补齐项（声明槽不动）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    var declared = new SystemMenuItem
                    {
                        SystemCommand = SystemMenuCommand.Close,
                        Header = "退出(&X)",
                    };
                    var menu = new SystemMenu { IncludeNativeItems = false };
                    menu.Items.Add(declared);
                    menu.Items.Add(new SystemMenuItem { Header = "X" });
                    window.SystemMenu = menu;

                    // false：零预填，Items 原样
                    Assert.Equal(2, menu.Items.Count);
                    Assert.Same(declared, menu.Items[0]);

                    // true：补缺失六槽（声明槽 Close 不动，其余插前）
                    menu.IncludeNativeItems = true;
                    Assert.Equal(8, menu.Items.Count);
                    Assert.Same(declared, menu.Items[6]);
                    Assert.Equal(SystemMenuCommand.Restore,
                        ((SystemMenuItem)menu.Items[0]).SystemCommand);
                    Assert.Equal("X", ((SystemMenuItem)menu.Items[7]).Header);

                    // 再 false：摘库补齐的六项+分隔线，声明槽保留
                    menu.IncludeNativeItems = false;
                    Assert.Equal(2, menu.Items.Count);
                    Assert.Same(declared, menu.Items[0]);
                    Assert.Equal("X", ((SystemMenuItem)menu.Items[1]).Header);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Detach_and_reattach_keeps_items_stable()
        {
            // 摘挂往返：Items 不动（库补齐项随对象走，重挂不重复补）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    var menu = AttachMenu(window, new SystemMenuItem { Header = "X" });
                    Assert.Equal(8, menu.Items.Count);
                    window.SystemMenu = null;
                    Assert.Equal(8, menu.Items.Count);   // 摘挂不动集合
                    window.SystemMenu = menu;
                    Assert.Equal(8, menu.Items.Count);   // 重挂不重复补齐
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Menu_instance_refuses_second_window()
        {
            // 单实例单窗口：重复挂载抛异常（配置变更回连宿主，双宿主歧义）
            StaTestRunner.Run(() =>
            {
                var first = new SystemWindow();
                var second = new SystemWindow();
                try
                {
                    var menu = AttachMenu(first);
                    Assert.Throws<InvalidOperationException>(
                        () => second.SystemMenu = menu);
                }
                finally
                {
                    first.Close();
                    second.Close();
                }
            });
        }

        [Fact]
        public void Factory_returns_fresh_instances()
        {
            // 默认序列工厂（挂载补齐与未配置窗口的数据源）：每次全新实例
            StaTestRunner.Run(() =>
            {
                var fresh = WindowBase.CreateDefaultSystemMenuItems();
                Assert.Equal(7, fresh.Count);
                var again = WindowBase.CreateDefaultSystemMenuItems();
                Assert.NotSame(fresh[0], again[0]);
                Assert.Equal(SystemMenuCommand.Close,
                    ((SystemMenuItem)fresh[6]).SystemCommand);
            });
        }

        [Fact]
        public void Unconfigured_system_window_stays_native()
        {
            // SystemMenu=null（默认）：无接管信号=原生行为逐字节不变
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    Assert.Null(window.SystemMenu);
                    Assert.False(window.CanShowSystemMenu);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Attached_menu_enables_and_null_disables()
        {
            // 接管信号=SystemMenu 非 null（挂载/摘除即时切换）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    var menu = AttachMenu(window);
                    Assert.True(window.CanShowSystemMenu);
                    window.SystemMenu = null;
                    Assert.False(window.CanShowSystemMenu);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Default_item_header_overrides_native_text()
        {
            // Header 留空=系统文案（本地化）；赋值即覆盖（HMENU 同步）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    var menu = AttachMenu(window);
                    ((SystemMenuItem)menu.Items[6]).Header = "退出(&X)";
                    nint built = window.BuildSystemMenu();
                    try
                    {
                        var text = new System.Text.StringBuilder(32);
                        Assert.True(NativeMethods.GetMenuString(built,
                            (uint)SC_CLOSE, text, 32, MF_BYCOMMAND) > 0);
                        Assert.Equal("退出(&X)", text.ToString());
                        // 未覆盖项仍系统文案（非空且非用户串）
                        text.Clear();
                        Assert.True(NativeMethods.GetMenuString(built,
                            (uint)SC_MOVE, text, 32, MF_BYCOMMAND) > 0);
                        Assert.NotEqual("退出(&X)", text.ToString());
                    }
                    finally
                    {
                        NativeMethods.DestroyMenu(built);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Menu_text_keeps_mnemonics_for_system_matching()
        {
            // 文本恒留 &：助记键系统原生匹配（弹出后按字母键执行）；
            // 下划线显隐系统按唤起输入设备自控，库不掺和
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    var menu = AttachMenu(window);
                    ((SystemMenuItem)menu.Items[6]).Header = "退出(&X)";
                    nint built = window.BuildSystemMenu();
                    try
                    {
                        var text = new System.Text.StringBuilder(64);
                        Assert.True(NativeMethods.GetMenuString(built,
                            (uint)SC_CLOSE, text, 64, MF_BYCOMMAND) > 0);
                        Assert.Equal("退出(&X)", text.ToString());
                        // 库托管系统文案同样留 &（原生模板即带）
                        text.Clear();
                        Assert.True(NativeMethods.GetMenuString(built,
                            (uint)SC_MOVE, text, 64, MF_BYCOMMAND) > 0);
                        Assert.Contains("&", text.ToString());
                    }
                    finally
                    {
                        NativeMethods.DestroyMenu(built);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Default_item_visibility_removes_command_slot()
        {
            // Visibility=Collapsed：HMENU 中该命令槽消失（GetMenuState=-1）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    var menu = AttachMenu(window);
                    ((SystemMenuItem)menu.Items[1]).Visibility =
                        Visibility.Collapsed;   // 隐藏「移动」
                    nint built = window.BuildSystemMenu();
                    try
                    {
                        Assert.Equal(-1, NativeMethods.GetMenuState(built,
                            (uint)SC_MOVE, MF_BYCOMMAND));
                    }
                    finally
                    {
                        NativeMethods.DestroyMenu(built);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Custom_zone_gets_leading_separator()
        {
            // 默认区→扩展区交界自动分隔线（库补齐尾部分隔线后不重复）：
            // 6 默认项+补齐分隔+交界自动分隔+1 扩展=9
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    AttachMenu(window, new SystemMenuItem { Header = "X" });
                    nint built = window.BuildSystemMenu();
                    try
                    {
                        Assert.Equal(9, NativeMethods.GetMenuItemCount(built));
                    }
                    finally
                    {
                        NativeMethods.DestroyMenu(built);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 扩展项模型（XAML 配置面的代码等价）──

        [Fact]
        public void Xaml_aggregate_syntax_populates_menu_items()
        {
            StaTestRunner.Run(() =>
            {
                // XAML 聚合语法（SystemMenu 属性元素+Items 内容）：命令项/
                // 分隔线/子菜单进集合，挂载补齐原生七项在前
                string xaml =
                    "<wf:ChromeWindow xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
                    "xmlns:wf=\"clr-namespace:WinFrame;assembly=WinFrame\">" +
                    "<wf:ChromeWindow.SystemMenu>" +
                    "<wf:SystemMenu>" +
                    "<wf:SystemMenuItem Header=\"A\" />" +
                    "<Separator />" +
                    "<wf:SystemMenuItem Header=\"B\">" +
                    "<wf:SystemMenuItem Header=\"C\" />" +
                    "</wf:SystemMenuItem>" +
                    "</wf:SystemMenu>" +
                    "</wf:ChromeWindow.SystemMenu>" +
                    "</wf:ChromeWindow>";
                var window = (ChromeWindow)System.Windows.Markup.XamlReader.Parse(xaml);
                try
                {
                    var items = window.SystemMenu.Items;
                    Assert.Equal(10, items.Count);   // 补齐 7+声明 3
                    Assert.IsType<SystemMenuItem>(items[7]);   // A
                    Assert.IsType<System.Windows.Controls.Separator>(items[8]);
                    var submenu = (SystemMenuItem)items[9];    // B
                    Assert.Single(submenu.Items);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Baml_aggregate_syntax_populates_menu_items()
        {
            StaTestRunner.Run(() =>
            {
                // XAML 编译（BAML）路径与松散 XAML 同等：Demo 主窗即此路径
                var window = new SystemMenuXamlProbeWindow();
                try
                {
                    var items = window.SystemMenu.Items;
                    Assert.Equal(10, items.Count);   // 补齐 7+声明 3
                    Assert.IsType<SystemMenuItem>(items[7]);   // A
                    Assert.IsType<System.Windows.Controls.Separator>(items[8]);
                    var submenu = (SystemMenuItem)items[9];    // B
                    Assert.Single(submenu.Items);
                    // x:Name 元素实例化（Demo 代码侧挂 Command 的前提）——
                    // 聚合对象与项都注册 NameScope
                    Assert.NotNull(window.ProbeMenu);
                    Assert.NotNull(window.ProbeCommandItem);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Menu_items_accept_command_separator_and_submenu()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow();
                try
                {
                    var commandItem = new SystemMenuItem { Header = "Test(&T)" };
                    var submenu = new SystemMenuItem { Header = "Theme" };
                    submenu.Items.Add(new SystemMenuItem { Header = "Light" });
                    submenu.Items.Add(new System.Windows.Controls.Separator());
                    var menu = AttachMenu(window, commandItem,
                        new System.Windows.Controls.Separator(), submenu);

                    Assert.Equal(10, menu.Items.Count);   // 补齐 7+声明 3
                    Assert.Same(commandItem, menu.Items[7]);
                    Assert.IsType<System.Windows.Controls.Separator>(menu.Items[8]);
                    Assert.Same(submenu, menu.Items[9]);
                    Assert.Equal(2, submenu.Items.Count); // 命令项+分隔线
                    Assert.Equal("Test(&T)", commandItem.Header);
                    Assert.True(commandItem.IsEnabled);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 默认项（MFT_DEFAULT：加粗）──

        [Fact]
        public void Default_zone_marks_close_as_default_item()
        {
            StaTestRunner.Run(() =>
            {
                // 原生同款：默认区默认项=关闭（加粗）。未配置（SystemMenu=
                // null，内置默认序列）与配置（DefaultCommand 缺省）一致；
                // GetMenuDefaultItem 是菜单句柄上的可测事实（弹出与否无关）
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    nint built = window.BuildSystemMenu();
                    try
                    {
                        Assert.Equal(SC_CLOSE, NativeMethods.GetMenuDefaultItem(built, 0, 0));
                    }
                    finally
                    {
                        NativeMethods.DestroyMenu(built);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Custom_default_item_overrides_default_zone()
        {
            StaTestRunner.Run(() =>
            {
                // 扩展项标 IsDefault：后构建覆盖默认区设置（唯一槽位）
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    var first = new SystemMenuItem { Header = "Plain" };
                    var marked = new SystemMenuItem { Header = "Default(&D)", IsDefault = true };
                    AttachMenu(window, first, marked);

                    nint built = window.BuildSystemMenu();
                    try
                    {
                        Assert.Equal(
                            WindowBase.CustomMenuItemIdBase + WindowBase.CustomMenuItemIdStep,
                            NativeMethods.GetMenuDefaultItem(built, 0, 0));
                    }
                    finally
                    {
                        NativeMethods.DestroyMenu(built);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void None_default_command_means_no_default_item()
        {
            StaTestRunner.Run(() =>
            {
                // None：默认区不设默认（返回 -1）
                var window = new SystemWindow
                {
                    Width = 300,
                    Height = 200,
                    SystemMenu = new SystemMenu { DefaultCommand = SystemMenuCommand.None },
                };
                window.Show();
                try
                {
                    nint built = window.BuildSystemMenu();
                    try
                    {
                        Assert.Equal(-1, NativeMethods.GetMenuDefaultItem(built, 0, 0));
                    }
                    finally
                    {
                        NativeMethods.DestroyMenu(built);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void IsDefault_flag_defaults_to_false()
        {
            // SystemMenuItem 继承 MenuItem（FrameworkElement）：构造要 STA
            StaTestRunner.Run(() =>
            {
                var item = new SystemMenuItem { Header = "X" };
                Assert.False(item.IsDefault);
                item.IsDefault = true;
                Assert.True(item.IsDefault);
            });
        }

        // ── 菜单图标（HBMMENU_* 系统内置位图，与原生像素同款）──

        [Fact]
        public void Default_items_carry_system_menu_bitmaps()
        {
            StaTestRunner.Run(() =>
            {
                // 还原/最小化/最大化/关闭挂 HBMMENU_POPUP_*，移动/大小无
                // 图标——与原生系统菜单模板实测同款（回归锁）
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    nint built = window.BuildSystemMenu();
                    try
                    {
                        Assert.Equal(HBMMENU_POPUP_RESTORE, GetItemBitmap(built, SC_RESTORE));
                        Assert.Equal(0, GetItemBitmap(built, SC_MOVE));
                        Assert.Equal(0, GetItemBitmap(built, SC_SIZE));
                        Assert.Equal(HBMMENU_POPUP_MINIMIZE, GetItemBitmap(built, SC_MINIMIZE));
                        Assert.Equal(HBMMENU_POPUP_MAXIMIZE, GetItemBitmap(built, SC_MAXIMIZE));
                        Assert.Equal(HBMMENU_POPUP_CLOSE, GetItemBitmap(built, SC_CLOSE));
                    }
                    finally
                    {
                        NativeMethods.DestroyMenu(built);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        private static long GetItemBitmap(nint menu, int command)
        {
            var mii = new MENUITEMINFO();
            mii.cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(
                typeof(MENUITEMINFO));
            mii.fMask = MIIM_BITMAP;
            NativeMethods.GetMenuItemInfo(menu, (uint)command, false, ref mii);
            return mii.hbmpItem.ToInt64();
        }

        // ── 勾选 / 复选（MF_CHECKED 对勾、MFT_RADIOCHECK 系统圆点）──

        [Fact]
        public void Checked_and_radio_items_set_menu_flags()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    AttachMenu(window,
                        new SystemMenuItem { Header = "Checked", IsChecked = true },
                        new SystemMenuItem { Header = "Radio", IsChecked = true, IsRadioCheck = true },
                        new SystemMenuItem { Header = "Plain" });

                    nint built = window.BuildSystemMenu();
                    try
                    {
                        // 勾选态（fState 的 MF_CHECKED 位）
                        int state = NativeMethods.GetMenuState(built,
                            (uint)WindowBase.CustomMenuItemIdBase, MF_BYCOMMAND);
                        Assert.NotEqual(-1, state);
                        Assert.Equal(unchecked((int)MF_CHECKED), state & unchecked((int)MF_CHECKED));

                        // 圆点（fType 的 MFT_RADIOCHECK 位——系统行为透传）
                        var mii = new MENUITEMINFO();
                        mii.cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(
                            typeof(MENUITEMINFO));
                        mii.fMask = 0x00000100; // MIIM_FTYPE
                        NativeMethods.GetMenuItemInfo(built,
                            (uint)(WindowBase.CustomMenuItemIdBase + WindowBase.CustomMenuItemIdStep), false, ref mii);
                        Assert.NotEqual(0u, mii.fType & MFT_RADIOCHECK);

                        // 无标记项不带勾选
                        state = NativeMethods.GetMenuState(built,
                            (uint)(WindowBase.CustomMenuItemIdBase + 2 * WindowBase.CustomMenuItemIdStep), MF_BYCOMMAND);
                        Assert.NotEqual(-1, state);
                        Assert.Equal(0, state & unchecked((int)MF_CHECKED));
                    }
                    finally
                    {
                        NativeMethods.DestroyMenu(built);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 可见性（Visibility=Collapsed 不入菜单，不挤占命令 ID）──

        [Fact]
        public void Invisible_item_skipped_and_ids_stay_dense()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    AttachMenu(window,
                        new SystemMenuItem { Header = "A" },
                        new SystemMenuItem { Header = "Hidden", Visibility = Visibility.Collapsed },
                        new SystemMenuItem { Header = "B" });

                    nint built = window.BuildSystemMenu();
                    try
                    {
                        // ID 稠密：A=基址+0、B=基址+16（步长 16，隐藏项不占号）
                        var text = new System.Text.StringBuilder(32);
                        Assert.True(NativeMethods.GetMenuString(built,
                            (uint)WindowBase.CustomMenuItemIdBase, text, 32, MF_BYCOMMAND) > 0);
                        Assert.Equal("A", text.ToString());
                        text.Clear();
                        Assert.True(NativeMethods.GetMenuString(built,
                            (uint)(WindowBase.CustomMenuItemIdBase + WindowBase.CustomMenuItemIdStep), text, 32, MF_BYCOMMAND) > 0);
                        Assert.Equal("B", text.ToString());
                        // 隐藏项无此 ID
                        text.Clear();
                        Assert.Equal(0, NativeMethods.GetMenuString(built,
                            (uint)(WindowBase.CustomMenuItemIdBase + 2 * WindowBase.CustomMenuItemIdStep), text, 32, MF_BYCOMMAND));
                    }
                    finally
                    {
                        NativeMethods.DestroyMenu(built);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 全屏照弹（弹出不受全屏影响，命令执行仍走全屏闸）──

        [Fact]
        public void Fullscreen_does_not_block_menu_popup()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow
                {
                    Width = 300,
                    Height = 200,
                };
                AttachMenu(window, new SystemMenuItem { Header = "X" });
                window.Show();
                try
                {
                    window.IsFullScreen = true;
                    Assert.True(window.CanShowSystemMenu);
                    window.IsFullScreen = false;
                    Assert.True(window.CanShowSystemMenu);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 全屏补位（未接管也自建弹出：(0,0) 锚点+锁几何灰显）──

        [Fact]
        public void Fullscreen_unmanaged_pops_via_self_host()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    // 未接管（SystemMenu=null）：非全屏=纯原生放行
                    Assert.False(window.CanShowSystemMenu);
                    Assert.False(window.CanPopSystemMenu);
                    // 全屏补位：拦截自建弹出（(0,0) 锚点+锁几何灰显）
                    window.IsFullScreen = true;
                    Assert.False(window.CanShowSystemMenu);
                    Assert.True(window.CanPopSystemMenu);
                    // 总阀关=禁一切弹出，补位只补「未接管」不补「禁止」
                    window.IsSystemMenuEnabled = false;
                    Assert.False(window.CanPopSystemMenu);
                    window.IsSystemMenuEnabled = true;
                    window.IsFullScreen = false;
                    Assert.False(window.CanPopSystemMenu);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Fullscreen_unmanaged_menu_grays_move_and_maximize()
        {
            StaTestRunner.Run(() =>
            {
                // 未接管全屏弹出=纯默认项菜单（库托管系统文案），锁几何
                // 灰显（修复前 DefWindowProc 原生弹出随窗口态亮起移动/
                // 最大化）：移动/大小/最大化/还原灰，最小化/关闭亮
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    window.IsFullScreen = true;
                    nint built = window.BuildSystemMenu();
                    try
                    {
                        AssertGrayed(built, SC_MOVE);
                        AssertGrayed(built, SC_SIZE);
                        AssertGrayed(built, SC_MAXIMIZE);
                        AssertGrayed(built, SC_RESTORE);
                        AssertEnabled(built, SC_MINIMIZE);
                        AssertEnabled(built, SC_CLOSE);
                    }
                    finally
                    {
                        NativeMethods.DestroyMenu(built);
                    }
                    window.IsFullScreen = false;
                }
                finally
                {
                    window.Close();
                }
            });
        }

        private static void AssertGrayed(nint menu, int command)
        {
            int state = NativeMethods.GetMenuState(menu, (uint)command, MF_BYCOMMAND);
            Assert.NotEqual(-1, state);
            Assert.NotEqual(0, state & unchecked((int)MF_GRAYED));
        }

        private static void AssertEnabled(nint menu, int command)
        {
            int state = NativeMethods.GetMenuState(menu, (uint)command, MF_BYCOMMAND);
            Assert.NotEqual(-1, state);
            Assert.Equal(0, state & unchecked((int)MF_GRAYED));
        }

        // ── 图标双击=执行默认项（FindDefaultItem 优先级语义）──

        [Fact]
        public void Find_default_item_prefers_custom_and_recurses()
        {
            // SystemMenuItem 继承 MenuItem（FrameworkElement）：构造要 STA
            StaTestRunner.Run(() =>
            {
                var marked = new SystemMenuItem { Header = "D", IsDefault = true };
                var submenu = new SystemMenuItem { Header = "Sub" };
                submenu.Items.Add(marked);
                var entries = new System.Collections.Generic.List<SystemMenuItem>
                {
                    new SystemMenuItem { Header = "Plain" },
                    submenu,
                };
                // 子菜单里的 IsDefault 也能命中（递归）
                Assert.Same(marked, WindowBase.FindDefaultItem(entries));

                // 隐藏的 IsDefault 不参与（不在菜单=双击不执行）
                marked.Visibility = Visibility.Collapsed;
                Assert.Null(WindowBase.FindDefaultItem(entries));
                marked.Visibility = Visibility.Visible;
                Assert.Same(marked, WindowBase.FindDefaultItem(entries));

                // 无扩展默认项=无（调用方回落 DefaultCommand）
                marked.IsDefault = false;
                Assert.Null(WindowBase.FindDefaultItem(entries));
            });
        }

        [Fact]
        public void Default_command_fallback_requires_visible_presence()
        {
            // 回落闸：默认命令被删/隐藏=图标双击无动作（对齐原生「默认项
            // 由菜单查询」语义，防空菜单窗口双击误触关窗）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    var menu = AttachMenu(window);
                    // 补齐在场
                    Assert.True(WindowBase.IsDefaultCommandPresent(
                        menu.Items, SystemMenuCommand.Close));
                    // 隐藏=不在场
                    ((SystemMenuItem)menu.Items[6]).Visibility =
                        Visibility.Collapsed;
                    Assert.False(WindowBase.IsDefaultCommandPresent(
                        menu.Items, SystemMenuCommand.Close));
                    // 清空=不在场
                    menu.Items.Clear();
                    Assert.False(WindowBase.IsDefaultCommandPresent(
                        menu.Items, SystemMenuCommand.Close));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 句柄改造（GetSystemMenu 返回增强菜单）──

        [Fact]
        public void Attach_rewrites_system_menu_handle_and_null_reverts()
        {
            StaTestRunner.Run(() =>
            {
                // 「GetSystemMenu 返回的就是增强菜单」：挂载即就地改造
                //（清空重建），置 null Revert 恢复原生模板
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    var text = new System.Text.StringBuilder(32);
                    nint sysMenu = NativeMethods.GetSystemMenu(window.Handle, false);
                    Assert.NotEqual(0, sysMenu);
                    // 挂载前：原生模板无扩展项
                    Assert.Equal(0, NativeMethods.GetMenuString(sysMenu,
                        (uint)WindowBase.CustomMenuItemIdBase, text, 32, MF_BYCOMMAND));

                    var menu = AttachMenu(window, new SystemMenuItem { Header = "Extra(&E)" });
                    nint enhanced = NativeMethods.GetSystemMenu(window.Handle, false);
                    // 就地改造（同句柄）：默认项+扩展项齐
                    Assert.Equal(sysMenu, enhanced);
                    Assert.Equal(SC_CLOSE, NativeMethods.GetMenuDefaultItem(enhanced, 0, 0));
                    text.Clear();
                    Assert.True(NativeMethods.GetMenuString(enhanced,
                        (uint)WindowBase.CustomMenuItemIdBase, text, 32, MF_BYCOMMAND) > 0);
                    Assert.Equal("Extra(&E)", text.ToString());

                    // 清空 Items（含库补齐项）≠Revert：接管保持（弹出
                    // 空菜单不弹闸兜底；句柄保按钮锚点四槽——标题栏按钮
                    // 交互不随菜单内容连坐）
                    menu.Items.Clear();
                    nint cleared = NativeMethods.GetSystemMenu(window.Handle, false);
                    Assert.Equal(sysMenu, cleared);
                    Assert.Equal(4, NativeMethods.GetMenuItemCount(cleared));

                    // 置 null=Revert：回原生模板（扩展项消失、默认项回到
                    // 原生关闭、接管信号全清）
                    window.SystemMenu = null;
                    Assert.False(window.CanShowSystemMenu);
                    nint reverted = NativeMethods.GetSystemMenu(window.Handle, false);
                    text.Clear();
                    Assert.Equal(0, NativeMethods.GetMenuString(reverted,
                        (uint)WindowBase.CustomMenuItemIdBase, text, 32, MF_BYCOMMAND));
                    // 原生模板无显式默认标志（GetMenuDefaultItem=-1；增强
                    // 菜单的加粗默认是库显式设置的）
                    Assert.Equal(-1, NativeMethods.GetMenuDefaultItem(reverted, 0, 0));
                    Assert.True(NativeMethods.GetMenuItemCount(reverted) > 0);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Chrome_window_keeps_sysmenu_style_stripped()
        {
            StaTestRunner.Run(() =>
            {
                // 恒剥定案：WS_SYSMENU 补位会破坏 Snap 浮窗热区与半透明
                // 修复——挂载/置 null 都不补位，GetSystemMenu
                // 恒取不到（user32 直读窗口数据，与消息拦截无关）；弹出
                // 走自建路径（BuildSystemMenu 自建句柄，不依赖该位）
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    Assert.Equal(0, NativeMethods.GetSystemMenu(window.Handle, false));

                    var menu = AttachMenu(window, new SystemMenuItem { Header = "Extra(&E)" });
                    Assert.Equal(0, NativeMethods.GetSystemMenu(window.Handle, false));

                    window.SystemMenu = null;
                    Assert.Equal(0, NativeMethods.GetSystemMenu(window.Handle, false));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Init_menu_rebuild_reflects_late_changes()
        {
            StaTestRunner.Run(() =>
            {
                // 挂载即句柄改造（清空重建）；WM_INITMENU（wParam=系统
                // 菜单句柄）弹出前再重建——项属性变化（IsChecked 等）
                // 在下一次弹出生效
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    var item = new SystemMenuItem { Header = "Late(&L)" };
                    AttachMenu(window, item);
                    nint sysMenu = NativeMethods.GetSystemMenu(window.Handle, false);
                    var text = new System.Text.StringBuilder(32);
                    Assert.True(NativeMethods.GetMenuString(sysMenu,
                        (uint)WindowBase.CustomMenuItemIdBase, text, 32, MF_BYCOMMAND) > 0);
                    Assert.Equal("Late(&L)", text.ToString());
                    int state = NativeMethods.GetMenuState(sysMenu,
                        (uint)WindowBase.CustomMenuItemIdBase, MF_BYCOMMAND);
                    Assert.Equal(0, state & unchecked((int)MF_CHECKED));

                    // 项属性变化（不再即时重建）→ WM_INITMENU 弹出前刷新
                    item.IsChecked = true;
                    NativeMethods.SendMessage(window.Handle, WM_INITMENU, sysMenu, 0);
                    state = NativeMethods.GetMenuState(sysMenu,
                        (uint)WindowBase.CustomMenuItemIdBase, MF_BYCOMMAND);
                    Assert.Equal(unchecked((int)MF_CHECKED), state & unchecked((int)MF_CHECKED));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Init_menu_popup_rebuild_reflects_late_changes()
        {
            StaTestRunner.Run(() =>
            {
                // 无菜单栏窗口（WPF 窗口）的弹出（标题栏右键/Alt+Space/图标
                // 单击）走 TrackPopupMenu 家族，系统发 WM_INITMENUPOPUP
                //（wParam=被弹菜单句柄）而非 WM_INITMENU——放行 DefWindowProc
                // 弹句柄的刷新实际归此：缺它则句柄停留挂载快照，弹出勾选不随
                // 状态变化（回归锁）
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    var item = new SystemMenuItem { Header = "Late(&L)" };
                    var sub = new SystemMenuItem { Header = "Sub(&S)" };
                    sub.Items.Add(new SystemMenuItem { Header = "Leaf(&F)" });
                    AttachMenu(window, item, sub);
                    nint sysMenu = NativeMethods.GetSystemMenu(window.Handle, false);
                    Assert.NotEqual(0, sysMenu);
                    int state = NativeMethods.GetMenuState(sysMenu,
                        (uint)WindowBase.CustomMenuItemIdBase, MF_BYCOMMAND);
                    Assert.Equal(0, state & unchecked((int)MF_CHECKED));
                    Assert.NotEqual(0, FindSubMenu(sysMenu));

                    // 项属性变化（不再即时重建）→ WM_INITMENUPOPUP 弹出前刷新
                    item.IsChecked = true;
                    NativeMethods.SendMessage(window.Handle, WM_INITMENUPOPUP, sysMenu, 0);
                    state = NativeMethods.GetMenuState(sysMenu,
                        (uint)WindowBase.CustomMenuItemIdBase, MF_BYCOMMAND);
                    Assert.Equal(unchecked((int)MF_CHECKED), state & unchecked((int)MF_CHECKED));

                    // 重建销毁旧子菜单句柄（DeleteMenu 而非 RemoveMenu）后
                    // 新建：子菜单仍在且内容完整（免逐次弹出的句柄累积泄漏）
                    nint subAfter = FindSubMenu(sysMenu);
                    Assert.NotEqual(0, subAfter);
                    Assert.Equal(1, NativeMethods.GetMenuItemCount(subAfter));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // 首个带子菜单的项的子菜单句柄（重建后句柄换新，按位置扫描）
        private static nint FindSubMenu(nint menu)
        {
            int count = NativeMethods.GetMenuItemCount(menu);
            for (int i = 0; i < count; i++)
            {
                var mii = new MENUITEMINFO();
                mii.cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(
                    typeof(MENUITEMINFO));
                mii.fMask = 0x00000004;   // MIIM_SUBMENU
                if (NativeMethods.GetMenuItemInfo(menu, (uint)i, true, ref mii)
                    && mii.hSubMenu != 0)
                    return mii.hSubMenu;
            }
            return 0;
        }

        [Fact]
        public void Init_menu_popup_ignores_foreign_menu_handle()
        {
            StaTestRunner.Run(() =>
            {
                // wParam 非本窗口系统菜单句柄（会话中途的子菜单弹出/别的
                // 弹出菜单）不重建：重建会打断正展开的菜单
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    var item = new SystemMenuItem { Header = "Late(&L)" };
                    AttachMenu(window, item);
                    nint sysMenu = NativeMethods.GetSystemMenu(window.Handle, false);

                    item.IsChecked = true;
                    nint foreign = NativeMethods.CreatePopupMenu();
                    try
                    {
                        NativeMethods.SendMessage(window.Handle, WM_INITMENUPOPUP, foreign, 0);
                        int state = NativeMethods.GetMenuState(sysMenu,
                            (uint)WindowBase.CustomMenuItemIdBase, MF_BYCOMMAND);
                        Assert.Equal(0, state & unchecked((int)MF_CHECKED));
                    }
                    finally
                    {
                        NativeMethods.DestroyMenu(foreign);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 按钮锚点槽（句柄专用：标题栏按钮交互查询落点）──

        [Fact]
        public void Button_anchors_keep_handle_queryable_when_items_pure_custom()
        {
            // IncludeNativeItems=false 连坐回归锁：菜单内容归 Items（弹出
            // 纯 Items），按钮交互归句柄锚点槽（user32 查 SC_* 使能态，
            // 缺槽=三键失灵）——两不相扰
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    var menu = new SystemMenu { IncludeNativeItems = false };
                    menu.Items.Add(new SystemMenuItem { Header = "X" });
                    window.SystemMenu = menu;

                    nint sysMenu = NativeMethods.GetSystemMenu(window.Handle, false);
                    // 句柄=Items 一条+锚点区分隔线+按钮锚点四槽（未声明的
                    // 还原/最小化/最大化/关闭），使能态同弹出矩阵
                    Assert.Equal(6, NativeMethods.GetMenuItemCount(sysMenu));
                    AssertGrayed(sysMenu, SC_RESTORE);      // Normal 态还原灰
                    AssertEnabled(sysMenu, SC_MINIMIZE);
                    AssertEnabled(sysMenu, SC_MAXIMIZE);
                    AssertEnabled(sysMenu, SC_CLOSE);

                    // 弹出=纯 Items 语义（锚点不入弹出菜单）
                    nint built = window.BuildSystemMenu();
                    try
                    {
                        Assert.Equal(1, NativeMethods.GetMenuItemCount(built));
                        Assert.Equal(-1, NativeMethods.GetMenuState(built,
                            (uint)SC_CLOSE, MF_BYCOMMAND));
                    }
                    finally
                    {
                        NativeMethods.DestroyMenu(built);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Hidden_or_removed_items_do_not_drop_button_anchors()
        {
            // 隐藏/删除=菜单语义（弹出无此项、默认项在场闸不认），不连坐
            // 按钮（锚点补齐在场，按钮显隐归 ShowXxxButton）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    var menu = new SystemMenu { IncludeNativeItems = false };
                    menu.Items.Add(new SystemMenuItem
                    {
                        SystemCommand = SystemMenuCommand.Close,
                        Visibility = Visibility.Hidden,
                    });
                    window.SystemMenu = menu;

                    nint built = window.BuildSystemMenu();
                    try
                    {
                        Assert.Equal(0, NativeMethods.GetMenuItemCount(built));
                    }
                    finally
                    {
                        NativeMethods.DestroyMenu(built);
                    }
                    // 图标双击默认项在场闸：隐藏=不认
                    Assert.False(WindowBase.IsDefaultCommandPresent(
                        menu.Items, SystemMenuCommand.Close));
                    // 句柄锚点补齐：按钮不随菜单隐藏连坐
                    AssertEnabled(NativeMethods.GetSystemMenu(window.Handle, false), SC_CLOSE);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Visibility_hidden_excludes_item_like_collapsed()
        {
            // Hidden 与 Collapsed 同效：不入菜单、不参与默认项
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow();
                try
                {
                    var menu = new SystemMenu { IncludeNativeItems = false };
                    menu.Items.Add(new SystemMenuItem
                    {
                        Header = "H",
                        IsDefault = true,
                        Visibility = Visibility.Hidden,
                    });
                    menu.Items.Add(new SystemMenuItem
                    {
                        Header = "C",
                        Visibility = Visibility.Collapsed,
                    });
                    menu.Items.Add(new SystemMenuItem { Header = "V" });
                    window.SystemMenu = menu;

                    nint built = window.BuildSystemMenu();
                    try
                    {
                        // 只有 V 入菜单
                        Assert.Equal(1, NativeMethods.GetMenuItemCount(built));
                        var text = new System.Text.StringBuilder(16);
                        Assert.True(NativeMethods.GetMenuString(built,
                            (uint)WindowBase.CustomMenuItemIdBase, text, 16, MF_BYCOMMAND) > 0);
                        Assert.Equal("V", text.ToString());
                    }
                    finally
                    {
                        NativeMethods.DestroyMenu(built);
                    }
                    // Hidden 的默认项不参与图标双击（同回落闸语义）
                    Assert.Null(WindowBase.FindDefaultItem(menu.Items));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Declared_slots_suppress_duplicate_anchors()
        {
            // 七槽全在场（IncludeNativeItems 补齐）：锚点不补，句柄无重复
            // 槽——Items 八项+默认区→扩展区交界线=9
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    AttachMenu(window, new SystemMenuItem { Header = "X" });
                    nint sysMenu = NativeMethods.GetSystemMenu(window.Handle, false);
                    Assert.Equal(9, NativeMethods.GetMenuItemCount(sysMenu));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Button_anchor_enable_state_follows_capability_gate()
        {
            // 锚点使能态随能力闸（ShowMinimizeButton=false→SC_MINIMIZE 灰），
            // 与弹出矩阵同款
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    var menu = new SystemMenu { IncludeNativeItems = false };
                    menu.Items.Add(new SystemMenuItem { Header = "X" });
                    window.SystemMenu = menu;

                    window.ShowMinimizeButton = false;
                    nint sysMenu = NativeMethods.GetSystemMenu(window.Handle, false);
                    NativeMethods.SendMessage(window.Handle, WM_INITMENU, sysMenu, 0);
                    AssertGrayed(sysMenu, SC_MINIMIZE);
                    AssertEnabled(sysMenu, SC_MAXIMIZE);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 图标双击（WM_NCLBUTTONDBLCLK）=执行默认项 ──

        private sealed class CountingCommand : System.Windows.Input.ICommand
        {
            public int Executions;
            public event EventHandler CanExecuteChanged { add { } remove { } }
            public bool CanExecute(object parameter) => true;
            public void Execute(object parameter) => Executions++;
        }

        [Fact]
        public void Icon_double_click_executes_custom_default_item()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow
                {
                    Width = 300,
                    Height = 200,
                };
                var command = new CountingCommand();
                AttachMenu(window, new SystemMenuItem
                {
                    Header = "Default(&D)",
                    IsDefault = true,
                    Command = command,
                });
                window.Show();
                try
                {
                    // 图标双击（HTSYSMENU）=执行扩展默认项（非硬编码关闭）
                    NativeMethods.SendMessage(window.Handle, WM_NCLBUTTONDBLCLK,
                        (IntPtr)(int)HitTestCode.SystemMenu, IntPtr.Zero);
                    Assert.Equal(1, command.Executions);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Icon_double_click_falls_back_to_default_command()
        {
            StaTestRunner.Run(() =>
            {
                // 无扩展默认项：回落 DefaultCommand（缺省=SC_CLOSE）
                var window = new ChromeWindow
                {
                    Width = 300,
                    Height = 200,
                };
                AttachMenu(window, new SystemMenuItem { Header = "Plain" });
                bool closingRaised = false;
                window.Closing += (s, e) =>
                {
                    if (closingRaised)
                        return;          // finally 的 Close 放行真关，防窗口泄漏
                    closingRaised = true;
                    e.Cancel = true;   // 保窗口：只验命令到达
                };
                window.Show();
                try
                {
                    NativeMethods.SendMessage(window.Handle, WM_NCLBUTTONDBLCLK,
                        (IntPtr)(int)HitTestCode.SystemMenu, IntPtr.Zero);
                    Assert.True(closingRaised);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 烟测与图标命中降级 ──

        [Fact]
        public void Attached_menu_windows_smoke_both_types()
        {
            StaTestRunner.Run(() =>
            {
                var chrome = new ChromeWindow { Width = 300, Height = 200 };
                var system = new SystemWindow { Width = 300, Height = 200 };
                AttachMenu(chrome, new SystemMenuItem { Header = "X" });
                AttachMenu(system, new SystemMenuItem { Header = "X" });
                chrome.Show();
                system.Show();
                chrome.Close();
                system.Close();
            });
        }

        [Fact]
        public void Icon_hit_test_follows_menu_gate()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    window.ApplyTemplate();
                    window.UpdateLayout();
                    // 图标中心（TitleBar 默认布局：Padding 8 + 图标 16px 中心）
                    Point iconCenter = window.PointToScreen(new Point(16, 16));
                    IntPtr lParam = MakeLParam((int)iconCenter.X, (int)iconCenter.Y);

                    // 恒显：未配置图标区也是 SystemMenu（纯默认项菜单，
                    // 与原生窗口图标单击观感对齐）
                    var hitTest = (HitTestCode)NativeMethods.SendMessage(
                        window.Handle, NativeConstants.WM_NCHITTEST, IntPtr.Zero, lParam);
                    Assert.Equal(HitTestCode.SystemMenu, hitTest);

                    // 挂载后不变（恒显，无降级场景）
                    AttachMenu(window, new SystemMenuItem { Header = "X" });
                    hitTest = (HitTestCode)NativeMethods.SendMessage(
                        window.Handle, NativeConstants.WM_NCHITTEST, IntPtr.Zero, lParam);
                    Assert.Equal(HitTestCode.SystemMenu, hitTest);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── 弹出路径分派（两型归属）──

        [Fact]
        public void popup_path_dispatch_matches_window_type()
        {
            StaTestRunner.Run(() =>
            {
                var system = new SystemWindow { Width = 300, Height = 200 };
                var chrome = new ChromeWindow { Width = 300, Height = 200 };
                system.Show();
                chrome.Show();
                try
                {
                    // SystemWindow（原生 chrome）=自动路径：DefWindowProc 弹
                    // 增强菜单（句柄已改造）；ChromeWindow（自绘 chrome）=
                    // 自建路径：触发入口拦截+TrackPopupMenu（见 SystemMenu 分片）
                    Assert.False(system.SelfHostedSystemMenuPopup);
                    Assert.True(chrome.SelfHostedSystemMenuPopup);
                }
                finally
                {
                    system.Close();
                    chrome.Close();
                }
            });
        }

        // ── 弹出引擎分派（放行 DefWindowProc 弹句柄 / 拦截自建）──

        [Fact]
        public void popup_delegation_matrix_follows_presentation_and_shape()
        {
            // 弹出归系统=DefWindowProc 弹句柄（cues/定位/命令回传原生
            // 同款）；WPF 呈现 / 全屏补位 / ChromeWindow（WS_SYSMENU
            // 恒剥）任一命中即拦截自建
            StaTestRunner.Run(() =>
            {
                var system = new SystemWindow { Width = 300, Height = 200 };
                system.Show();
                try
                {
                    // 未挂载（原生入口放行原生）与挂载默认 Items
                    //（IncludeNativeItems=true 七项齐=不补锚点=纯）均放行
                    Assert.True(system.CanDelegatePopupToDefWindowProc);
                    AttachMenu(system, new SystemMenuItem { Header = "Extra(&E)" });
                    Assert.True(system.CanDelegatePopupToDefWindowProc);

                    system.UseWpfSystemMenu = true;   // WPF 呈现=ContextMenu 树
                    Assert.False(system.CanDelegatePopupToDefWindowProc);
                    system.UseWpfSystemMenu = false;

                    system.IsFullScreen = true;       // 全屏补位：定位归自建
                    Assert.False(system.CanDelegatePopupToDefWindowProc);
                    system.IsFullScreen = false;

                    Assert.True(system.CanDelegatePopupToDefWindowProc);
                }
                finally
                {
                    system.Close();
                }

                var chrome = new ChromeWindow { Width = 300, Height = 200 };
                chrome.Show();
                try
                {
                    Assert.False(chrome.CanDelegatePopupToDefWindowProc);
                }
                finally
                {
                    chrome.Close();
                }
            });
        }

        [Fact]
        public void anchor_slots_block_delegation_to_keep_popup_pure()
        {
            // 锚点纯度：IncludeNativeItems=false 纯扩展项=句柄补按钮锚点
            // →弹出保留自建（保「弹出菜单无锚点」契约）；Items 可见声明
            // 的槽不补——锚点四槽全声明=不补=纯=放行
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    var menu = new SystemMenu { IncludeNativeItems = false };
                    menu.Items.Add(new SystemMenuItem { Header = "Extra(&E)" });
                    window.SystemMenu = menu;
                    Assert.False(window.CanDelegatePopupToDefWindowProc);

                    menu.Items.Add(new SystemMenuItem { SystemCommand = SystemMenuCommand.Restore });
                    menu.Items.Add(new SystemMenuItem { SystemCommand = SystemMenuCommand.Minimize });
                    menu.Items.Add(new SystemMenuItem { SystemCommand = SystemMenuCommand.Maximize });
                    menu.Items.Add(new SystemMenuItem { SystemCommand = SystemMenuCommand.Close });
                    Assert.True(window.CanDelegatePopupToDefWindowProc);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void icon_click_swallow_gate_marks_and_consumes_one_shot()
        {
            // 吞击闩：收起打点后下一击图标点击整击吞掉（只收起不重弹），
            // 一击即消费复位，随后正常再击照常
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    AttachMenu(window, new SystemMenuItem { Header = "Extra(&E)" });
                    Assert.False(window.IsSystemMenuClickSwallowed);
                    window.MarkSystemMenuDismissedByIconClick();
                    Assert.True(window.IsSystemMenuClickSwallowed);
                    NativeMethods.SendMessage(window.Handle, WM_NCLBUTTONDOWN,
                        (IntPtr)(int)HitTestCode.SystemMenu, MakeLParam(10, 10));
                    Assert.False(window.IsSystemMenuClickSwallowed);

                    window.MarkSystemMenuDismissedByIconClick();
                    Assert.True(window.IsSystemMenuClickSwallowed);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void key_menu_zero_delegates_without_self_hosted_popup()
        {
            // Alt 单独松开（SC_KEYMENU(0)）落 DefWindowProc 置「菜单键盘
            // 激活态」+进菜单循环（下划线 cues 粘滞载体）：HMENU 呈现
            // cues 查此态保持放行（WPF 呈现另吞，见呈现测试），库侧也不
            // 得进自建弹出——「按一下 Alt 就弹」回归锁。判据直查（置态
            // 消息实发会进菜单循环挂起，无泵测试线程不可发）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    AttachMenu(window, new SystemMenuItem { Header = "Extra(&E)" });
                    Assert.True(window.CanDelegatePopupToDefWindowProc);
                    Assert.Equal(SystemMenuPopupAction.Delegate,
                        window.DecideSystemMenuPopup(SC_KEYMENU, 0));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void key_menu_zero_delegates_even_self_hosted()
        {
            // 拦截自建场景（ChromeWindow 恒自建）SC_KEYMENU(0) 同款放行
            // 置态不弹（cues 载体）——回归锁「拦截态也放行」
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    AttachMenu(window, new SystemMenuItem { Header = "Extra(&E)" });
                    Assert.False(window.CanDelegatePopupToDefWindowProc);
                    Assert.Equal(SystemMenuPopupAction.Delegate,
                        window.DecideSystemMenuPopup(SC_KEYMENU, 0));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void taskbar_get_sys_menu_passthrough_when_not_taken_over()
        {
            // WM_GETSYSMENU 未接管（SystemMenu=null 且无呈现开关）=透传
            // （shell 见无应答自取句柄弹原生菜单=逐字节原生行为）——
            // WPF 窗口原生收到即无菜单的缺口由接管态补齐，未接管不掺和。
            // 只查判据、不真发消息：前台窗口下 DefWindowProc 会照原样在
            // 坐标处弹模态菜单，SendMessage 阻塞在菜单循环（vstest 挂起），
            // 而透传语义=库不插手，无消息可断言
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.Show();
                try
                {
                    Assert.False(window.CanShowSystemMenu);
                    Assert.Equal(SystemMenuPopupAction.Delegate,
                        window.DecideTaskbarMenu());
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void taskbar_get_sys_menu_blocked_by_master_switch()
        {
            // 总阀关：任务栏路径同禁——吞掉（应答已处理），防 shell
            // 见无应答自取句柄弹原生菜单（总阀被绕过）
            StaTestRunner.Run(() =>
            {
                var window = new SystemWindow { Width = 300, Height = 200 };
                window.IsSystemMenuEnabled = false;
                window.Show();
                try
                {
                    AttachMenu(window, new SystemMenuItem { Header = "Extra(&E)" });
                    Assert.Equal(SystemMenuPopupAction.Swallow,
                        window.DecideTaskbarMenu());
                    NativeMethods.SendMessage(window.Handle, WM_GETSYSMENU,
                        IntPtr.Zero, MakeLParam(120, 340));   // 秒回=吞掉不弹
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // LPARAM 坐标打包（NC 消息屏幕物理像素）
        private static IntPtr MakeLParam(int x, int y)
            => (IntPtr)((y << 16) | (x & 0xFFFF));
    }
}
