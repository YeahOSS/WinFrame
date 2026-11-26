using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using WinFrame.Interop;
using WinFrame.Native;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    // 系统菜单增强域：SystemMenu（聚合配置，见 SystemMenu 类）=完整菜单
    // 模型（Items）+默认命令（DefaultCommand）；项模型启用信号=SystemMenu
    // 非 null（null=菜单域零接触，原生行为逐字节不变），挂载即补齐原生
    // 槽位（IncludeNativeItems=false 零预填），纯 XAML 即可定义完整菜单。
    //
    // 弹出走引擎分派（CanDelegatePopupToDefWindowProc，见
    // DecideSystemMenuPopup）：放行=DefWindowProc 弹句柄（增强内容+原生
    // 定位/cues/命令回传）；拦截=自建弹出（TrackPopupMenu/ContextMenu，
    // 锚点修正/全屏补位）。图标交互（单击弹出/双击执行默认项/拖动转
    // 系统拖拽）、收起侧吞击闩、任务栏 WM_GETSYSMENU 自弹同在本分片。
    // 句柄改造（GetSystemMenu 返回增强菜单）服务壳层取菜单+按钮锚点；
    // ChromeWindow（SelfHostedSystemMenuPopup）恒自建、GetSystemMenu 恒
    // NULL。呈现方式（HMENU/WPF ContextMenu）是窗口级独立开关
    //（UseWpfSystemMenu/SystemMenuStyle，见 SystemMenuWpf 分片），与菜单
    // 模型正交；总阀 IsSystemMenuEnabled=false 禁一切弹出+句柄 Revert。
    /// <summary>系统菜单弹出命令分派决策（见 DecideSystemMenuPopup）。</summary>
    internal enum SystemMenuPopupAction
    {
        /// <summary>放行落 DefWindowProc（弹句柄/置菜单键盘激活态）。</summary>
        Delegate,
        /// <summary>吞掉不弹（总阀关 / WPF 呈现置态）。</summary>
        Swallow,
        /// <summary>拦截自建弹出（TrackPopupMenu/ContextMenu）。</summary>
        SelfHost,
    }

    public abstract partial class WindowBase
    {
        // ── SystemMenu（聚合配置=启用信号）──

        /// <summary>
        /// 系统菜单配置聚合（<see cref="WinFrame.SystemMenu"/>：Items 完整
        /// 菜单模型 + DefaultCommand 默认项）。
        /// <b>null（默认）=菜单模型零接触</b>：SystemWindow 纯原生逐字节
        /// 不变，ChromeWindow 弹纯默认项菜单；赋值即接管（增强菜单），
        /// 挂载时补齐原生槽位。取消定制=置回 null（Revert 原生模板）。
        /// 单实例单窗口（重复挂载抛异常）。
        /// </summary>
        public SystemMenu SystemMenu
        {
            get => (SystemMenu)GetValue(SystemMenuProperty);
            set => SetValue(SystemMenuProperty, value);
        }

        public static readonly DependencyProperty SystemMenuProperty =
            DependencyProperty.Register(nameof(SystemMenu), typeof(SystemMenu), typeof(WindowBase),
                new PropertyMetadata(null, OnSystemMenuReplaced));

        private static void OnSystemMenuReplaced(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var window = (WindowBase)d;
            window.DetachSystemMenu((SystemMenu)e.OldValue);
            window.AttachSystemMenu((SystemMenu)e.NewValue);
            window.ApplySystemMenuEnhancement(window.ShouldEnhanceSystemMenu);
        }

        // 挂载：记宿主+订阅配置变更；槽位补齐在订阅前（构造期插入不触发
        // 刷新，末尾统一 Apply）
        private void AttachSystemMenu(SystemMenu menu)
        {
            if (menu == null)
                return;
            if (menu.Owner != null)
                throw new InvalidOperationException(
                    "This SystemMenu instance is already attached to another window. " +
                    "Create one instance per window.");
            menu.Owner = this;
            menu.SyncNativeItems();
            menu.Changed += OnSystemMenuConfigChanged;
        }

        private void DetachSystemMenu(SystemMenu menu)
        {
            if (menu == null)
                return;
            menu.Owner = null;
            menu.Changed -= OnSystemMenuConfigChanged;
        }

        // 配置/集合变更→刷新句柄菜单（接管态下重建；弹出前 WM_INITMENU
        // 另有兜底，此处保句柄常新）
        private void OnSystemMenuConfigChanged(object sender, EventArgs e)
            => ApplySystemMenuEnhancement(SystemMenu != null);

        // ── 默认项清单（未配置窗口的菜单数据源/挂载补齐）──

        /// <summary>
        /// 构建全新默认项清单（还原/移动/大小/最小化/最大化/分隔线/关闭，
        /// <see cref="SystemMenuItem.SystemCommand"/> 绑定原生命令，文案/
        /// 图标留空=库托管）：SystemMenu 挂载补齐（见 SyncNativeItems）与
        /// 未配置窗口（SystemMenu=null，如 ChromeWindow 恒弹默认菜单）的
        /// 构建数据源。
        /// </summary>
        internal static IList<object> CreateDefaultSystemMenuItems()
        {
            return new List<object>
            {
                new SystemMenuItem { SystemCommand = SystemMenuCommand.Restore },
                new SystemMenuItem { SystemCommand = SystemMenuCommand.Move },
                new SystemMenuItem { SystemCommand = SystemMenuCommand.Size },
                new SystemMenuItem { SystemCommand = SystemMenuCommand.Minimize },
                new SystemMenuItem { SystemCommand = SystemMenuCommand.Maximize },
                new Separator(),
                new SystemMenuItem { SystemCommand = SystemMenuCommand.Close },
            };
        }

        // 菜单构建数据源：配置的 Items / 未配置=内置默认序列（每次新建，
        // 无状态——未配置就是纯默认）
        private IEnumerable EffectiveMenuEntries
            => SystemMenu?.Items ?? CreateDefaultSystemMenuItems();

        // 默认项命令：配置值 / 未配置=Close（原生同款）
        internal SystemMenuCommand EffectiveDefaultCommand
            => SystemMenu?.DefaultCommand ?? SystemMenuCommand.Close;

        // ── 扩展项命令 ID（避开 SC_* 命令区 0xF000+）──

        // 基址 0x8000、步长 16：WM_SYSCOMMAND 传递低 4 位被系统内部占用，
        // 16 字节对齐保证 (id & ~0xF) 精确还原索引
        internal const int CustomMenuItemIdBase = 0x8000;
        internal const int CustomMenuItemIdStep = 16;
        private readonly List<MenuItem> _pendingCustomItems = new List<MenuItem>();

        // ── 启用信号（任一即启用；SystemWindow 全无=原生逐字节不变）──

        /// <summary>
        /// 系统菜单总阀（默认 true=启用）。false=禁止一切系统菜单弹出：
        /// 接管入口不弹，原生入口（Alt+Space/图标单击/标题栏右键）同样
        /// 吞掉；已挂载的句柄改造 Revert 回原生模板。图标区
        /// 命中降级 Caption（保持可拖），翻转即时生效。
        /// </summary>
        public bool IsSystemMenuEnabled
        {
            get => (bool)GetValue(IsSystemMenuEnabledProperty);
            set => SetValue(IsSystemMenuEnabledProperty, value);
        }

        public static readonly DependencyProperty IsSystemMenuEnabledProperty =
            DependencyProperty.Register(nameof(IsSystemMenuEnabled), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(true, OnIsSystemMenuEnabledChanged));

        private static void OnIsSystemMenuEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var window = (WindowBase)d;
            window.ApplySystemMenuEnhancement(window.ShouldEnhanceSystemMenu);
        }

        // 句柄改造目标态：总阀开 + 已挂载（Revert/重建的唯一驱动）
        private bool ShouldEnhanceSystemMenu => IsSystemMenuEnabled && SystemMenu != null;

        // 菜单可弹状态：总阀开，且配置接管（SystemMenu 非 null）/ WPF 呈现
        // 开关（UseWpfPresentation，呈现开关自身即接管信号——未挂聚合只开
        // 呈现=接管弹出，弹纯默认项样式化菜单）/ 自建路径（ChromeWindow
        // 恒显——纯默认项菜单也弹，与原生窗口观感对齐）任一，加句柄就绪；
        // 全屏不拦（命令执行仍走全屏闸）。总阀关=两型未接管（SystemWindow
        // 纯原生；ChromeWindow 不弹，图标区降级 Caption 可拖）
        internal bool CanShowSystemMenu => _hwnd != 0 && IsSystemMenuEnabled
            && (SystemMenu != null || UseWpfPresentation || SelfHostedSystemMenuPopup);

        // 弹出闸=接管可弹 ∪ 全屏补位：全屏下未接管也自建弹出（纯默认项
        // 菜单）——DefWindowProc 的弹出定位落标题栏高度、灰显随窗口态
        //（移动/最大化亮），不符全屏惯例（所在屏左上角锚点+锁几何灰显）；总阀
        // 关仍禁弹，补位只补「未接管」不补「禁止」
        internal bool CanPopSystemMenu => CanShowSystemMenu
            || (IsSystemMenuEnabled && IsFullScreen && _hwnd != 0);

        // 弹出引擎分派：可放行 DefWindowProc 弹句柄（句柄=增强内容+按钮
        // 锚点外的 Items，弹出定位/cues/命令回传全原生同款——Alt/F10
        // 激活态的下划线粘滞随之与原生一致）。不满足任一即拦截自建
        // （TrackPopupMenu/ContextMenu）：WPF 呈现走 ContextMenu 树；
        // 自建路径（ChromeWindow 剥 WS_SYSMENU，DefWindowProc 无弹出面）；
        // 全屏补位（DefWindowProc 定位落标题栏高度，不符全屏惯例）；
        // 句柄含按钮锚点（弹出内容不纯，保「弹出菜单无锚点」契约）
        internal bool CanDelegatePopupToDefWindowProc =>
            !UseWpfPresentation && !SelfHostedSystemMenuPopup && !IsFullScreen
            && !_handleHasAnchorSlots;

        /// <summary>
        /// 弹出交互自建路径，派生自 HasNativeTitleBar（单一事实源：样式
        /// 事实决定弹出行为）——无原生标题栏的类型恒自建：自绘 chrome 的
        /// NCHITTEST 归自绘标注、WS_SYSMENU 恒剥，DefWindowProc 无原生
        /// 弹出路径可用。true=触发入口拦截+自建弹出（弹出仍用句柄改造后
        /// 的增强菜单，壳层取不到——见 OnHandleReady 恒剥说明）；false=落
        /// DefWindowProc 自动弹（SystemWindow 原生 chrome，系统菜单句柄
        /// 已改造）。菜单构造/命令分发两路径共用；未来行为需分离的类型
        /// 直接覆写本属性。
        /// </summary>
        internal virtual bool SelfHostedSystemMenuPopup => !HasNativeTitleBar;

        // 自建路径图标交互：按下捕获（单击/拖动分离），释放弹菜单
        private bool _sysMenuPressed;
        private POINT _sysMenuPressPoint;
        // 自建路径双击判定：第一击释放时刻（TrackPopupMenu 被第二击收起
        // 后按时间窗+光标位置判定=双击执行默认项）
        private int _sysMenuReleaseTick = int.MinValue;
        // 自动路径双击判定：最近一次图标按下（第二击按下即执行默认项）
        private int _sysMenuClickTick = int.MinValue;
        private int _sysMenuClickX;
        private int _sysMenuClickY;
        // 图标吞击（对齐原生「再单击=只收起不重弹」）：TrackPopupMenu
        // 期间的穿透点击盖嵌套派发时序；点击收起的重发点击盖返回后派发
        // 时序（打点），两闩任一命中即吞掉该次图标点击
        private bool _sysMenuPopupActive;
        private int _sysMenuDismissTick = int.MinValue;

        // ── 句柄改造（定制信号挂载/卸载 / 句柄就绪）──

        /// <summary>句柄就绪后应用（OnSourceInitialized 调）。</summary>
        internal void ApplySystemMenuIfReady()
        {
            ApplySystemMenuEnhancement(ShouldEnhanceSystemMenu);
        }

        /// <summary>
        /// 增强切换：开=改造系统菜单句柄为增强菜单（壳层经 GetSystemMenu
        /// 取菜单即得增强菜单——仅 WS_SYSMENU 未剥的窗口如 SystemWindow）；
        /// 关=Revert 恢复原生模板。不动窗口样式（ChromeWindow 恒剥
        /// WS_SYSMENU——补位会破坏 Snap 浮窗热区与半透明修复，壳层对
        /// ChromeWindow 取不到菜单与原生一致）。
        /// </summary>
        internal void ApplySystemMenuEnhancement(bool enable)
        {
            if (_hwnd == 0)
                return;
            if (enable)
            {
                nint systemMenu = NativeMethods.GetSystemMenu(_hwnd, false);
                if (systemMenu != 0)
                {
                    // 改造前抢读：此刻菜单还是原生模板。重建后再读会把库
                    // 写入的文本固化进进程级缓存——首次重建时逐项读的是
                    // 「刚建了一半的增强菜单」，前项英文回落被读回固化、
                    // 末项（关闭）恒 miss，呈现「除关闭外全英文」
                    EnsureSystemMenuTextsLoaded();
                    RebuildSystemMenu(systemMenu);
                }
            }
            else
            {
                // Revert：恢复系统默认模板（bRevert=true）
                NativeMethods.GetSystemMenu(_hwnd, true);
                // 模板已还原，本窗口重新成为合法文案读取源
                _systemMenuTextsSourceDirty = false;
            }
        }

        /// <summary>清空重建（弹出前刷新=灰显随状态/能力闸新鲜）。</summary>
        private void RebuildSystemMenu(nint menu)
        {
            // 库重建过的菜单文本不可信（miss 项=英文回落），禁作文案读取源
            _systemMenuTextsSourceDirty = true;
            // DeleteMenu（非 RemoveMenu）：本级子菜单句柄由重建新建、无
            // 复用方，随项销毁免累积泄漏——弹出前刷新（WM_INITMENUPOPUP）
            // 使重建成为每次弹出的常态，泄漏在此不可接受
            while (NativeMethods.GetMenuItemCount(menu) > 0)
                NativeMethods.DeleteMenu(menu, 0, MF_BYPOSITION);
            // 文本恒留 &（助记键系统原生匹配）；下划线显隐由菜单模态
            // 循环按唤起输入设备自控（鼠标不画/键盘画），库不掺和。
            // 补按钮锚点：标题栏按钮交互查询本句柄的 SC_* 槽位
            FillSystemMenu(menu, true);
        }

        /// <summary>
        /// 填充增强菜单（默认项+图标+默认加粗+扩展项，集合驱动）。入参=
        /// 任意 popup 菜单句柄：系统菜单句柄（改造，补按钮锚点）或自建
        /// 句柄（弹出/测试，纯 Items 语义）。
        /// </summary>
        private void FillSystemMenu(nint menu, bool includeButtonAnchors)
        {
            _pendingCustomItems.Clear();
            AppendSystemMenuEntries(menu, EffectiveMenuEntries, WindowState);
            _handleHasAnchorSlots = includeButtonAnchors && AppendButtonAnchorItems(menu);
        }

        // 句柄是否混入按钮锚点槽：纯 Items（false）=可放行 DefWindowProc
        // 弹句柄（弹出内容与自建同款）；含锚点（true）=弹出内容不纯，
        // 弹出保留自建（保「弹出菜单无锚点」契约）
        private bool _handleHasAnchorSlots;

        // ── 按钮锚点槽（句柄专用）──

        // 标题栏按钮交互依赖系统菜单 SC_* 槽位在场（user32 按钮点击使能
        // 查询 GetSystemMenu 句柄，缺槽=按钮失灵）——句柄重建
        // 恒补未声明的锚点四槽（还原/最小化/最大化/关闭；移动/大小无
        // 按钮不补）。只进句柄不进弹出菜单：菜单内容归 Items 语义
        //（IncludeNativeItems/Visibility），按钮显隐归 ShowXxxButton，两不相扰
        private static readonly int[] ButtonAnchorCommands =
        {
            SC_RESTORE, SC_MINIMIZE, SC_MAXIMIZE, SC_CLOSE,
        };

        // 返回是否补入了锚点槽（补了=句柄不纯，弹出保留自建）
        private bool AppendButtonAnchorItems(nint menu)
        {
            bool added = false;
            bool needSeparator = !IsMenuTrailingSeparator(menu);
            foreach (int command in ButtonAnchorCommands)
            {
                // 有可见声明的槽位归 Items（弹出菜单与句柄同一份内容）
                if (IsDefaultCommandPresent(EffectiveMenuEntries, (SystemMenuCommand)command))
                    continue;
                if (needSeparator)
                {
                    needSeparator = false;
                    NativeMethods.AppendMenu(menu, MF_SEPARATOR, 0, null);
                }
                AppendDefaultItem(menu, new SystemMenuItem
                {
                    SystemCommand = (SystemMenuCommand)command,
                }, WindowState);
                added = true;
            }
            return added;
        }

        // 末项已是分隔线则锚点区不重复补线（同 EnumerateSystemMenuEntries
        // 交界线「紧邻显式分隔线不重复」语义）
        private static bool IsMenuTrailingSeparator(nint menu)
        {
            int count = NativeMethods.GetMenuItemCount(menu);
            if (count <= 0)
                return true;   // 空菜单不补线
            var mii = new MENUITEMINFO();
            mii.cbSize = (uint)Marshal.SizeOf(typeof(MENUITEMINFO));
            mii.fMask = MIIM_FTYPE;
            return NativeMethods.GetMenuItemInfo(menu, (uint)(count - 1), true, ref mii)
                && (mii.fType & MFT_SEPARATOR) != 0;
        }

        /// <summary>自建菜单句柄填充（弹出/测试用：纯 Items 语义，无按钮锚点）。</summary>
        internal nint BuildSystemMenu()
        {
            nint menu = NativeMethods.CreatePopupMenu();
            if (menu != 0)
                FillSystemMenu(menu, false);
            return menu;
        }

        // ── 弹出前刷新（WM_INITMENU / WM_INITMENUPOPUP）──

        /// <summary>
        /// 系统菜单弹出前重建：灰显随窗口状态/能力闸刷新；壳层路径
        ///（任务栏缩略图等）经 GetSystemMenu 取句柄弹出前同样收到本消息，
        /// 改造内容在此兜底刷新（句柄改造本身是持久的，本入口主要保状态新鲜）。
        /// 仅菜单栏激活送达——无菜单栏窗口（WPF 窗口）的弹出不走此消息，
        /// 实际生效的刷新点是 <see cref="HandleInitMenuPopup"/>。
        /// </summary>
        private IntPtr HandleInitMenu(IntPtr wParam)
        {
            // net30 的 IntPtr 无 ==int 运算符，显式比 Zero（三档统一写法）
            if (SystemMenu == null || wParam == IntPtr.Zero)
                return IntPtr.Zero;
            nint systemMenu = NativeMethods.GetSystemMenu(_hwnd, false);
            if (systemMenu != IntPtr.Zero && wParam == systemMenu)
                RebuildSystemMenu(systemMenu);
            return IntPtr.Zero;
        }

        /// <summary>
        /// 弹出菜单即将显示：wParam=将被弹出的菜单句柄，本窗口系统菜单句柄
        /// 即重建（勾选/灰显随状态刷新）。TrackPopupMenu 家族（标题栏右键/
        /// Alt+Space/图标单击/任务栏缩略图，含放行给 DefWindowProc 的
        /// 委托弹出）全走本消息，故放行弹出的句柄刷新归此；子菜单弹出的
        /// wParam 是子菜单句柄（重建时新建，恒新鲜）不在此列。
        /// </summary>
        private void HandleInitMenuPopup(IntPtr wParam)
        {
            if (SystemMenu == null || wParam == IntPtr.Zero)
                return;
            nint systemMenu = NativeMethods.GetSystemMenu(_hwnd, false);
            if (systemMenu != IntPtr.Zero && wParam == systemMenu)
                RebuildSystemMenu(systemMenu);
        }

        // ── 菜单循环退出（WM_EXITMENULOOP）──

        /// <summary>
        /// DefWindowProc 弹出（放行路径）的收起侧：收起于图标点击打吞击
        /// 点（随后重发的图标点击只收起不重弹，对齐原生）；第二击在双击
        /// 阈值内=执行菜单默认项（原生图标双击硬编码 SC_CLOSE 的「执行
        /// 默认命令」语义接管）。自建弹出的收起侧归 TrackPopupMenu 返回/
        /// WPF Closed（打点与双击判定已有），不在此重复；未接管与自建
        /// 弹出（全屏补位/含锚点/WPF 呈现）各有归口，两判据一并挡下。
        /// </summary>
        private IntPtr HandleExitMenuLoop()
        {
            // 自建 TrackPopupMenu 的菜单循环退出也发本消息（仍在其模态
            // 内=弹出闸置位）：收起侧归其返回逻辑，勿双重打点/判定
            if (_sysMenuPopupActive || !CanShowSystemMenu
                || !CanDelegatePopupToDefWindowProc)
                return IntPtr.Zero;
            if (!IsIconClickRelease())
                return IntPtr.Zero;   // ESC/菜单点选收起：不打点不判定
            // 双击同款——不打点则执行默认项后重发点击又弹菜单
            MarkSystemMenuDismissedByIconClick();
            // 双击=距第一击（自动路径按下时间戳）阈值内；位置条件即
            // 光标图标区命中（IsIconClickRelease 的 hit==SystemMenu），
            // 免 SM_CXDOUBLECLK 容差
            if (_sysMenuClickTick != int.MinValue
                && unchecked(Environment.TickCount - _sysMenuClickTick)
                    <= NativeMethods.GetDoubleClickTime())
            {
                _sysMenuClickTick = int.MinValue;
                ExecuteDefaultMenuItem();
            }
            return IntPtr.Zero;
        }

        // ── 触发入口（自建路径拦截；自动路径落 DefWindowProc）──

        /// <summary>
        /// 任务栏菜单请求（未文档化 WM_GETSYSMENU：缩略图右键/Shift+
        /// 右键任务栏按钮时 shell 送达）：lParam=屏幕坐标，语义=应用在
        /// 该坐标自行弹出系统菜单（MFC 的默认处理即此；DefWindowProc 与
        /// WPF 均不处理——收到即无菜单是 WPF 窗口的既有缺口）。接管态
        /// 在坐标处自弹（呈现开关同样生效）；总阀关=吞掉（应答已处理，
        /// 防 shell 见无应答自取句柄弹原生菜单）；未接管透传（shell 取
        /// 句柄弹原生=逐字节原生行为）。与 GetSystemMenu 通道正交
        /// （user32 直读窗口数据，消息拦截不改变它）。
        /// </summary>
        private void HandleGetSysMenu(IntPtr lParam, ref bool handled)
        {
            var action = DecideTaskbarMenu();
            if (action == SystemMenuPopupAction.SelfHost)
            {
                handled = true;
                ShowSystemMenuAt(NativeMethods.GetXLParam(lParam),
                    NativeMethods.GetYLParam(lParam));
            }
            else if (action == SystemMenuPopupAction.Swallow)
                handled = true;   // 总阀关：吞掉不弹
        }

        /// <summary>
        /// 任务栏菜单请求分派决策（纯判据）：SelfHost=接管坐标处自弹；
        /// Swallow=总阀关吞掉；Delegate=未接管透传。
        /// </summary>
        internal SystemMenuPopupAction DecideTaskbarMenu()
        {
            if (!IsSystemMenuEnabled)
                return SystemMenuPopupAction.Swallow;
            return CanShowSystemMenu
                ? SystemMenuPopupAction.SelfHost
                : SystemMenuPopupAction.Delegate;
        }

        /// <summary>
        /// 系统菜单弹出命令（SC_KEYMENU 键盘激活 / SC_MOUSEMENU 图标单击）
        /// 分派决策（纯判据，弹出执行与契约测试共用）：Delegate=放行落
        /// DefWindowProc（弹句柄/置菜单键盘激活态，弹出归系统）；Swallow=
        /// 吞掉不弹（总阀关）；SelfHost=拦截自建弹出（锚点修正/全屏补位）。
        /// </summary>
        internal SystemMenuPopupAction DecideSystemMenuPopup(long command, long key)
        {
            if (command != SC_KEYMENU && command != SC_MOUSEMENU)
                return SystemMenuPopupAction.Delegate;   // 非弹出命令：不归本判据
            if (command == SC_KEYMENU && key != ' ' && key != 0
                && (key >> 16) == 0)
                return SystemMenuPopupAction.Delegate;   // Alt+字母等 scan code
            if (!IsSystemMenuEnabled)
                return SystemMenuPopupAction.Swallow;    // 总阀关：禁止弹出
            if (!CanPopSystemMenu)
                return SystemMenuPopupAction.Delegate;   // SC_MOUSEMENU 放行=默认弹出
            if (command == SC_KEYMENU && key == 0)
                // Alt 单独松开（F10 同一路径）：默认处理置「菜单键盘激活
                // 态」并进入系统菜单菜单循环（下划线 cues 粘滞载体；循环
                // 内单击图标由 USER32 直弹句柄，不发 NCLBUTTONDOWN/
                // SC_MOUSEMENU）。HMENU 呈现（放行/TrackPopupMenu 自建）
                // cues 查此态，放行置态；WPF 呈现 cues 归 AccessText（WPF
                // Alt 态）不查此态，吞掉防菜单循环劫持图标单击
                return UseWpfSystemMenu
                    ? SystemMenuPopupAction.Swallow
                    : SystemMenuPopupAction.Delegate;
            // SC_KEYMENU 鼠标坐标形态（高字=y，防御性判据）与 SC_MOUSEMENU
            // 同入弹出引擎分派
            return CanDelegatePopupToDefWindowProc
                ? SystemMenuPopupAction.Delegate   // 弹出归系统：弹句柄
                                                   //（增强内容+原生定位/cues）
                : SystemMenuPopupAction.SelfHost;
        }

        private bool HandleSysCommandMenuPopup(IntPtr wParam, IntPtr lParam)
        {
            long command = (long)wParam & SC_MASK;
            if (command != SC_KEYMENU && command != SC_MOUSEMENU)
                return false;
            var action = DecideSystemMenuPopup(command, (long)lParam);
            if (action == SystemMenuPopupAction.SelfHost)
            {
                // SelfHost 直达路径同过吞击闩：菜单开着再单击=只收起不重弹
                if (IsSystemMenuClickSwallowed)
                {
                    _sysMenuDismissTick = int.MinValue;   // 一击即消费
                    return true;
                }
                _sysMenuReleaseTick = Environment.TickCount;
                ShowSystemMenuAtAnchor();
            }
            return action != SystemMenuPopupAction.Delegate;
        }

        /// <summary>
        /// 标题栏右键（HTCAPTION/HTSYSMENU 释放）：可弹即拦截光标处自建
        /// 弹出（弹出内容全入口统一=Items 语义，不落 DefWindowProc 弹句柄
        /// ——句柄含按钮锚点槽，直接弹出菜单内容不纯）。未接管不拦（
        /// DefWindowProc 弹原生模板）；总阀关=吞掉不弹。
        /// </summary>
        private IntPtr HandleNcRButtonUp(IntPtr wParam, ref bool handled)
        {
            long hitTest = (long)wParam;
            bool titleBarHit = hitTest == (int)HitTestCode.Caption
                || hitTest == (int)HitTestCode.SystemMenu;
            if (!IsSystemMenuEnabled)
            {
                // 总阀关：标题栏右键不弹（吞掉，不落 DefWindowProc 弹原生）
                if (titleBarHit)
                    handled = true;
                return IntPtr.Zero;
            }
            if (CanPopSystemMenu && titleBarHit && !CanDelegatePopupToDefWindowProc)
            {
                // 拦截自建=光标处弹纯 Items；弹出归系统时放行落
                // DefWindowProc（同款光标处弹句柄，cues/命令回传原生）
                handled = true;
                if (NativeMethods.GetCursorPos(out POINT cursor))
                    ShowSystemMenuAt(cursor.X, cursor.Y);
            }
            return IntPtr.Zero;
        }

        /// <summary>
        /// 上下文菜单请求：右键 NC 的 DefWindowProc 后置翻译（带内坐标）。
        /// 仅标题栏带内弹系统菜单；键盘菜单键/Shift+F10（lParam=(-1,-1)）与
        /// 客户区右键属客户区上下文菜单语义，一律放行留给消费者 ContextMenu。
        /// 未接管不拦（落 DefWindowProc）；总阀关=标题栏带内右键吞掉不弹。
        /// </summary>
        private IntPtr HandleContextMenu(IntPtr lParam, ref bool handled)
        {
            int x = NativeMethods.GetXLParam(lParam);
            int y = NativeMethods.GetYLParam(lParam);
            if (x == -1 && y == -1)
                return IntPtr.Zero;   // 键盘触发：客户区上下文菜单语义，放行
            bool titleBarHit = TryGetTitleBarScreenRect(out RECT bounds)
                && x >= bounds.left && x < bounds.right
                && y >= bounds.top && y < bounds.bottom;
            if (!titleBarHit)
                return IntPtr.Zero;   // 客户区右键：留给消费者 ContextMenu，不抢
            if (!IsSystemMenuEnabled)
            {
                handled = true;       // 总阀关：标题栏带内右键吞掉不弹
                return IntPtr.Zero;
            }
            if (!CanPopSystemMenu || CanDelegatePopupToDefWindowProc)
                return IntPtr.Zero;   // 未接管/弹出归系统：落 DefWindowProc

            handled = true;
            ShowSystemMenuAt(x, y);
            return IntPtr.Zero;
        }

        // ── 图标（HTSYSMENU）交互 ──

        /// <summary>
        /// 图标按下。拦截态（弹出引擎不放行：WPF 呈现/ChromeWindow/全屏/
        /// 含锚点）接管：吞掉进捕获状态机（单击释放立即弹菜单、拖动超阈值
        /// 转系统拖拽，换图标按住可拖）；放行态：第二击在双击阈值内=执行
        /// 菜单默认项（吞掉），否则记录时间戳后放行（弹出归系统）。
        /// </summary>
        private bool HandleNcLButtonDownSystemMenu(IntPtr wParam, IntPtr lParam)
        {
            if (!CanShowSystemMenu || (long)wParam != (int)HitTestCode.SystemMenu)
                return false;

            // 图标吞击（两路径共用；对齐原生「菜单开着再单击=只收起」）：
            // 菜单弹出期间的穿透点击 / 点击收起重发到窗口的点击——吞掉
            // 整击（UP 不触发弹出），时间界=双击阈值（收起与重发间隔
            // 毫秒级）。吞击不参与双击判定——默认项执行归收起侧
            // （TrackPopupMenu 的 IsIconDoubleClkRelease / WPF Closed /
            // 放行路径的 HandleExitMenuLoop）
            if (IsSystemMenuClickSwallowed)
            {
                _sysMenuDismissTick = int.MinValue;   // 消费一击后复位
                return true;
            }

            if (!CanDelegatePopupToDefWindowProc)
            {
                _sysMenuPressed = true;
                NativeMethods.GetCursorPos(out _sysMenuPressPoint);
                NativeMethods.SetCapture(Handle);
                return true;
            }

            // 自动路径双击判定（即时，无延迟弹出）：阈值=GetDoubleClickTime
            // + SM_CXDOUBLECLK 位置容差（原生同款）
            int x = NativeMethods.GetXLParam(lParam);
            int y = NativeMethods.GetYLParam(lParam);
            int now = Environment.TickCount;
            bool isDoubleClick =
                _sysMenuClickTick != int.MinValue   // 哨兵不做差（回绕恒命中）
                && unchecked(now - _sysMenuClickTick) <= NativeMethods.GetDoubleClickTime()
                && Math.Abs(x - _sysMenuClickX) <= NativeMethods.GetSystemMetrics(SM_CXDOUBLECLK)
                && Math.Abs(y - _sysMenuClickY) <= NativeMethods.GetSystemMetrics(SM_CYDOUBLECLK);
            _sysMenuClickTick = now;
            _sysMenuClickX = x;
            _sysMenuClickY = y;
            if (isDoubleClick)
            {
                _sysMenuClickTick = int.MinValue;   // 消费后重置，防三击连发
                ExecuteDefaultMenuItem();
                return true;
            }
            return false;
        }

        /// <summary>
        /// 图标释放（自建路径捕获期 NC 族停发、正常走客户区 WM_LBUTTONUP；
        /// 本兜注入/未捕获路径）：释放在标题栏带内才算单击。
        /// </summary>
        private IntPtr HandleNcLButtonUpSystemMenu(IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (!_sysMenuPressed)
                return IntPtr.Zero;
            if ((long)wParam != (int)HitTestCode.SystemMenu)
            {
                // 释放在其他 NC 区：取消（不弹菜单）
                _sysMenuPressed = false;
                NativeMethods.ReleaseCapture();
                return IntPtr.Zero;
            }
            // NC 消息的 lParam=屏幕物理像素
            return HandleSystemMenuReleaseAt(new POINT
            {
                X = NativeMethods.GetXLParam(lParam),
                Y = NativeMethods.GetYLParam(lParam),
            }, ref handled);
        }

        /// <summary>
        /// 图标双击（窗口类带 CS_DBLCLKS 时的兜底入口）：执行菜单默认项
        /// （原生 DefWindowProc 硬编码 SC_CLOSE，「执行默认命令」语义接管）。
        /// </summary>
        private bool HandleNcLButtonDblClkSystemMenu(IntPtr wParam)
        {
            if (!CanShowSystemMenu || (long)wParam != (int)HitTestCode.SystemMenu)
                return false;
            _sysMenuPressed = false;
            NativeMethods.ReleaseCapture();
            _sysMenuClickTick = int.MinValue;
            ExecuteDefaultMenuItem();
            return true;
        }

        // 自建路径捕获期拖动（客户区消息）：位移超系统拖拽阈值即转系统
        // 拖拽——以 HTCAPTION 重发按下消息，DefWindowProc 进移动循环（图标
        // 区拖动=移动窗口的原生语义，拖拽循环内还原/吸附照常）
        private IntPtr HandleSystemMenuCapturedMove(IntPtr lParam)
        {
            if (!_sysMenuPressed)
                return IntPtr.Zero;
            POINT current = ClientToScreenPoint(lParam);
            if (Math.Abs(current.X - _sysMenuPressPoint.X) >= NativeMethods.GetSystemMetrics(SM_CXDRAG)
                || Math.Abs(current.Y - _sysMenuPressPoint.Y) >= NativeMethods.GetSystemMetrics(SM_CYDRAG))
            {
                _sysMenuPressed = false;
                NativeMethods.ReleaseCapture();
                NativeMethods.SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)(int)HitTestCode.Caption,
                    MakeLParam(current.X, current.Y));
            }
            return IntPtr.Zero;
        }

        // 自建路径捕获期释放（SetCapture 后必达，客户区消息）：转屏幕点走释放判定
        private IntPtr HandleSystemMenuCapturedLButtonUp(IntPtr lParam, ref bool handled)
        {
            if (!_sysMenuPressed)
                return IntPtr.Zero;
            return HandleSystemMenuReleaseAt(ClientToScreenPoint(lParam), ref handled);
        }

        // 释放收口：释放在标题栏带内才算单击——立即弹菜单（无延迟；双击的
        // 第二击收起菜单时在 ShowSystemMenuAt 判定执行默认项）
        private IntPtr HandleSystemMenuReleaseAt(POINT screenPoint, ref bool handled)
        {
            handled = true;
            _sysMenuPressed = false;
            NativeMethods.ReleaseCapture();
            if (TryGetTitleBarScreenRect(out RECT bounds)
                && screenPoint.X >= bounds.left && screenPoint.X < bounds.right
                && screenPoint.Y >= bounds.top && screenPoint.Y < bounds.bottom)
            {
                _sysMenuReleaseTick = Environment.TickCount;
                ShowSystemMenuAtAnchor();
            }
            return IntPtr.Zero;
        }

        private POINT ClientToScreenPoint(IntPtr lParam)
        {
            var point = new POINT
            {
                X = NativeMethods.GetXLParam(lParam),
                Y = NativeMethods.GetYLParam(lParam),
            };
            NativeMethods.ClientToScreen(Handle, ref point);
            return point;
        }

        // LPARAM 坐标组装（NC 消息的 lParam=屏幕物理像素打包）
        private static IntPtr MakeLParam(int x, int y)
            => (IntPtr)((y << 16) | (x & 0xFFFF));

        // ── 弹出与命令 ──

        /// <summary>
        /// 标题栏锚点弹出：图标单击/Alt+Space 共用。全屏→所在显示器
        /// 左上角（全屏菜单定位）；否则锚标题栏矩形**读向起点侧**下角，
        /// x 不越过客户区可视缘（GetWindowRect 含不可见 resize 边距，
        /// 溢出修正）——LTR 取左下（x 夹到客户区左缘），RTL 取右下
        /// （x 夹到客户区右缘）。注意 RTL 下 WPF 给 HWND 置了
        /// WS_EX_LAYOUTRTL，ClientToScreen(0,0) 给的是客户区**右**缘。
        /// </summary>
        private void ShowSystemMenuAtAnchor()
        {
            if (IsFullScreen)
            {
                // 全屏菜单定位=窗口所在显示器左上角（显示器矩形原点）——
                // 多屏下主屏 (0,0) 会弹到别的屏幕上
                RECT monitorBounds;
                if (MonitorArea.TryGetBounds(_hwnd, out monitorBounds, out _))
                {
                    ShowSystemMenuAt(monitorBounds.left, monitorBounds.top);
                    return;
                }
            }
            if (TryGetTitleBarScreenRect(out RECT bounds))
            {
                var origin = new POINT { X = 0, Y = 0 };
                NativeMethods.ClientToScreen(_hwnd, ref origin);
                ShowSystemMenuAt(
                    IsRightToLeft
                        ? Math.Min(bounds.right, origin.X)
                        : Math.Max(bounds.left, origin.X),
                    bounds.bottom);
            }
            else if (NativeMethods.GetCursorPos(out POINT cursor))
            {
                ShowSystemMenuAt(cursor.X, cursor.Y);
            }
        }

        private void ShowSystemMenuAt(int screenX, int screenY)
        {
            if (!CanPopSystemMenu)
                return;
            // 呈现分派：WPF 呈现=ContextMenu 弹出（可主题化，见
            // SystemMenuWpf 分片，助记恒转 _ 显隐 WPF 自管）；缺省=原生
            // HMENU + TrackPopupMenu（文本恒留 &，cues 不归库）
            if (UseWpfPresentation)
            {
                ShowWpfSystemMenuAt(screenX, screenY);
                return;
            }
            // 原生 HMENU + TrackPopupMenu 弹出
            nint menu = BuildSystemMenu();
            if (menu == 0)
                return;
            try
            {
                // 空菜单不弹（原生无此行为；清空定制的窗口弹空菜单只会
                // 闪现+连带双击判定误触默认项）
                if (NativeMethods.GetMenuItemCount(menu) == 0)
                    return;
                // MSDN 经典坑：弹前置前台，否则点击外部菜单不自动收起
                NativeMethods.SetForegroundWindow(_hwnd);
                // TrackPopupMenu 不看窗口 FlowDirection：RTL 需显式给
                // TPM_LAYOUTRTL 才按从右到左排版（项文本右对齐、快捷键
                // 右置、子菜单箭头在左）
                uint flags = TPM_RIGHTBUTTON | TPM_RETURNCMD;
                if (IsRightToLeft)
                    flags |= TPM_LAYOUTRTL;
                int command;
                _sysMenuPopupActive = true;   // 盖嵌套派发时序的穿透点击
                try
                {
                    command = NativeMethods.TrackPopupMenu(
                        menu, flags, screenX, screenY, 0, _hwnd, 0);
                }
                finally
                {
                    _sysMenuPopupActive = false;
                }
                if (command != 0)
                {
                    ExecuteSystemMenuCommand(command);
                }
                else if (IsIconClickRelease())
                {
                    // 点击收起：打吞击点（重发点击只收起不重弹，对齐原生；
                    // 双击同款——不打点则执行默认项后又弹菜单）
                    MarkSystemMenuDismissedByIconClick();
                    if (IsIconDoubleClkRelease())
                    {
                        // 双击图标=第一击弹菜单、第二击收起菜单——原生观感
                        //（双击先弹菜单）；按释放时间窗判定执行默认项
                        _sysMenuReleaseTick = int.MinValue;
                        ExecuteDefaultMenuItem();
                    }
                }
            }
            finally
            {
                // MF_POPUP 子菜单随父级销毁
                NativeMethods.DestroyMenu(menu);
            }
        }

        // 图标按下捕获状态机在途（按下吞入未释放；测试探针——GetCapture
        // 会被并行测试的捕获串扰，窗口私有状态不受影响）
        internal bool IsSystemMenuPressActive => _sysMenuPressed;

        // 收起于图标点击的吞击打点（HMENU 收起侧 / WPF 钩子同款入口）：
        // 随后重发到窗口的图标点击被吞击闩吞掉（只收起不重弹）
        internal void MarkSystemMenuDismissedByIconClick()
        {
            _sysMenuDismissTick = Environment.TickCount;
        }

        // 吞击闩命中判定（下一击图标点击被吞掉整击）：弹出闸置位（弹出
        // 期间穿透点击）或收起时间闩有效（收起重发，界=双击阈值）。一击
        // 即消费（时间闩复位），随后正常再击照常弹出
        internal bool IsSystemMenuClickSwallowed =>
            _sysMenuPopupActive
            || (_sysMenuDismissTick != int.MinValue
                && unchecked(Environment.TickCount - _sysMenuDismissTick)
                    <= NativeMethods.GetDoubleClickTime());

        // 收起于图标点击（双击判定与吞击打点的公共信号）：左键键态按下——
        // 点击收起的返回瞬间第二击仍按下；ESC/菜单点选收起左键未按。光标
        // 位置单独不够：图标单击弹出时光标本就在图标上，ESC 收起会误判
        private bool IsIconClickRelease()
        {
            if ((NativeMethods.GetAsyncKeyState(VK_LBUTTON) & 0x8000) == 0)
                return false;
            if (!NativeMethods.GetCursorPos(out POINT cursor))
                return false;
            long hitTest = (long)NativeMethods.SendMessage(
                _hwnd, WM_NCHITTEST, IntPtr.Zero, MakeLParam(cursor.X, cursor.Y));
            return hitTest == (int)HitTestCode.SystemMenu;
        }

        // 双击判定：收起于图标点击且距第一击释放在双击阈值内（哨兵值
        // 不做差——unchecked 减法遇 int.MinValue 回绕成大负数恒命中）
        private bool IsIconDoubleClkRelease()
        {
            return _sysMenuReleaseTick != int.MinValue
                && unchecked(Environment.TickCount - _sysMenuReleaseTick)
                    <= NativeMethods.GetDoubleClickTime()
                && IsIconClickRelease();
        }

        /// <summary>
        /// WM_SYSCOMMAND 扩展项命令判领（自动路径 DefWindowProc 原生弹出
        /// 点选扩展项经 WM_SYSCOMMAND 回窗）：id 属扩展项区段（基址+步长
        /// 对齐，掩 SC_MASK 低 4 位）即分发并消费，不进默认项管线；非扩
        /// 展项（SC_* 默认项等）落后续管线。
        /// </summary>
        private bool HandleSysCommandCustomItem(IntPtr wParam)
        {
            int command = (int)((long)wParam & SC_MASK);
            // 扩展项区=[基址, SC_SIZE)：SC_* 默认项（0xF000+，全 16 对齐
            // 会被步长校验误领）与其余 id 一律落后续管线
            if (command < CustomMenuItemIdBase || command >= SC_SIZE)
                return false;
            // 步长校验：非对齐 id 不是扩展项（防 (id-基址)/步长 误命中索引）
            if ((command - CustomMenuItemIdBase) % CustomMenuItemIdStep != 0)
                return false;
            ExecuteSystemMenuCommand(command);
            return true;
        }

        private void ExecuteSystemMenuCommand(int command)
        {
            // 默认项（SC_*，0xF000+ 段）优先判——SC_* 以命令表判领
            //（0xF000+ 不在扩展项区段判据内）
            if (Array.IndexOf(SystemMenuCommands, command) >= 0)
            {
                // 默认项回 WM_SYSCOMMAND 管线：StateChanging 可取消、能力闸/
                // 全屏闸语义不变（与标题栏按钮/原生菜单同一管线）
                NativeMethods.SendMessage(_hwnd, WM_SYSCOMMAND, (IntPtr)command, 0);
                return;
            }
            int index = (command - CustomMenuItemIdBase) / CustomMenuItemIdStep;
            if (index >= 0 && index < _pendingCustomItems.Count)
            {
                var item = _pendingCustomItems[index];
                var customCommand = item.Command;
                if (customCommand != null && customCommand.CanExecute(item.CommandParameter))
                    customCommand.Execute(item.CommandParameter);
            }
        }

        /// <summary>
        /// 执行菜单默认项（图标双击=原生「执行默认命令」语义）：项级
        /// <see cref="SystemMenuItem.IsDefault"/> 优先（递归子菜单，与菜单
        /// 构建的覆盖序一致），否则 <see cref="SystemMenu.DefaultCommand"/>
        /// （缺省=关闭）。默认项灰显/命令闸照常（走 ExecuteSystemMenuCommand）。
        /// </summary>
        private void ExecuteDefaultMenuItem()
        {
            // 双击判定状态一并消费：菜单收起判定（IsIconDoubleClkRelease）
            // 与 NCLBUTTONDOWN 时间戳判定的回放路径不会重复执行默认项
            _sysMenuReleaseTick = int.MinValue;
            _sysMenuClickTick = int.MinValue;
            SystemMenuItem item = FindDefaultItem(EffectiveMenuEntries);
            if (item != null)
            {
                var command = item.Command;
                if (command != null && command.CanExecute(item.CommandParameter))
                    command.Execute(item.CommandParameter);
                return;
            }
            SystemMenuCommand defaultCommand = EffectiveDefaultCommand;
            if (defaultCommand != SystemMenuCommand.None
                && IsDefaultCommandPresent(EffectiveMenuEntries, defaultCommand))
            {
                ExecuteSystemMenuCommand((int)defaultCommand);
            }
        }

        internal static SystemMenuItem FindDefaultItem(IEnumerable entries)
        {
            foreach (object entry in entries)
            {
                var item = entry as SystemMenuItem;
                if (item == null)
                    continue;
                // 隐藏项不在菜单=不参与默认项（同回落闸语义）
                if (item.Visibility != Visibility.Visible)
                    continue;
                if (item.IsDefault)
                    return item;
                SystemMenuItem nested = FindDefaultItem(item.Items);
                if (nested != null)
                    return nested;
            }
            return null;
        }

        // 回落闸：默认命令在菜单中可见在场才执行——对齐原生「默认项由
        // 菜单查询」语义（命令被删/隐藏时图标双击无动作，防空菜单窗口
        // 一击关窗）
        internal static bool IsDefaultCommandPresent(IEnumerable entries, SystemMenuCommand command)
        {
            foreach (object entry in EnumerateSystemMenuEntries(entries))
            {
                if (entry is SystemMenuItem item && item.SystemCommand == command)
                    return true;
            }
            return false;
        }

        // ── 菜单构建（集合→HMENU，与 WPF 路径共用条目枚举）──

        // 标准化条目枚举：Visibility 过滤 + 默认区→扩展区交界自动分隔线
        //（对齐原生观感；交界已有显式分隔线则不重复插）
        private static IEnumerable<object> EnumerateSystemMenuEntries(IEnumerable entries)
        {
            bool hasDefault = false;
            bool crossedToCustom = false;   // 交界分隔线只插一次
            bool lastSeparator = true;   // 集合开头视为分隔态（不插首线）
            foreach (object entry in entries)
            {
                var element = entry as UIElement;
                if (element != null && element.Visibility != Visibility.Visible)
                    continue;
                bool isSeparator = entry is Separator;
                var item = entry as MenuItem;
                var systemItem = entry as SystemMenuItem;
                bool isDefaultItem = systemItem != null
                    && systemItem.SystemCommand != SystemMenuCommand.None;
                // 默认区→扩展区交界补分隔线（只插一次；用户显式分隔线
                // 紧邻前置时不重复）
                if (item != null && !isDefaultItem && hasDefault
                    && !crossedToCustom && !lastSeparator)
                {
                    yield return new Separator();
                    crossedToCustom = true;
                }
                if (isDefaultItem)
                    hasDefault = true;
                lastSeparator = isSeparator;
                yield return entry;
            }
        }

        private void AppendSystemMenuEntries(
            nint menu, IEnumerable entries, WindowState state)
        {
            foreach (object entry in EnumerateSystemMenuEntries(entries))
            {
                if (entry is Separator)
                {
                    NativeMethods.AppendMenu(menu, MF_SEPARATOR, 0, null);
                    continue;
                }
                var item = entry as MenuItem;
                if (item == null)
                    continue;
                var systemItem = item as SystemMenuItem;
                if (systemItem != null && systemItem.SystemCommand != SystemMenuCommand.None)
                {
                    AppendDefaultItem(menu, systemItem, state);
                    continue;
                }
                AppendCustomItem(menu, item, state);
            }
        }

        private void AppendDefaultItem(
            nint menu, SystemMenuItem item, WindowState state)
        {
            int command = (int)item.SystemCommand;
            // Header=null=库托管系统文案；赋值即覆盖（& 助记原生语法直用）
            string text = item.Header == null
                ? GetSystemMenuItemText(command)
                : item.Header as string ?? item.Header.ToString();
            // 灰显=状态/全屏/能力闸合成 && 用户 IsEnabled 闸
            bool enabled = item.IsEnabled && IsDefaultCommandEnabled(
                command, state, IsFullScreen,
                WantMinimizeBox, WantMaximizeBox, ShowCloseButton, IsResizable);
            uint flags = MF_STRING | (enabled ? MF_ENABLED : MF_GRAYED);
            if (item.IsChecked)
                flags |= MF_CHECKED;
            if (item.IsRadioCheck)
                flags |= MFT_RADIOCHECK;
            NativeMethods.AppendMenu(menu, flags, (nint)command, text);
            if (command == (int)EffectiveDefaultCommand || item.IsDefault)
                NativeMethods.SetMenuDefaultItem(menu, (uint)command, MF_BYCOMMAND);
            SetDefaultItemBitmap(menu, command);
        }

        // 默认项图标：系统内置位图 HBMMENU_POPUP_*（user32 按 DPI 渲染，
        // 与原生系统菜单像素同款；移动/大小无图标同原生）。用户 Icon
        // 不透传——HMENU 自绘位图 DPI 糟糕
        private static void SetDefaultItemBitmap(nint menu, int command)
        {
            int bitmap;
            if (command == SC_RESTORE) bitmap = HBMMENU_POPUP_RESTORE;
            else if (command == SC_MINIMIZE) bitmap = HBMMENU_POPUP_MINIMIZE;
            else if (command == SC_MAXIMIZE) bitmap = HBMMENU_POPUP_MAXIMIZE;
            else if (command == SC_CLOSE) bitmap = HBMMENU_POPUP_CLOSE;
            else return;

            var mii = new MENUITEMINFO();
            mii.cbSize = (uint)Marshal.SizeOf(typeof(MENUITEMINFO));
            mii.fMask = MIIM_BITMAP;
            mii.hbmpItem = (nint)bitmap;
            NativeMethods.SetMenuItemInfo(menu, (uint)command, false, ref mii);
        }

        private void AppendCustomItem(nint menu, MenuItem item, WindowState state)
        {
            string text = item.Header == null
                ? string.Empty
                : item.Header as string ?? item.Header.ToString();
            if (item.Items.Count > 0)
            {
                // 子菜单：文本灰显只看 IsEnabled（无 Command 可查）
                nint subMenu = NativeMethods.CreatePopupMenu();
                AppendSystemMenuEntries(subMenu, item.Items, state);
                NativeMethods.AppendMenu(menu,
                    MF_POPUP | (item.IsEnabled ? MF_ENABLED : MF_GRAYED),
                    subMenu, text);
                return;
            }
            bool enabled = item.IsEnabled
                && (item.Command == null || item.Command.CanExecute(item.CommandParameter));
            int id = CustomMenuItemIdBase + _pendingCustomItems.Count * CustomMenuItemIdStep;
            _pendingCustomItems.Add(item);
            uint flags = MF_STRING | (enabled ? MF_ENABLED : MF_GRAYED);
            if (item.IsChecked)
                flags |= MF_CHECKED;
            var systemItem = item as SystemMenuItem;
            if (systemItem != null && systemItem.IsRadioCheck)
                flags |= MFT_RADIOCHECK;
            NativeMethods.AppendMenu(menu, flags, (nint)id, text);
            if (systemItem != null && systemItem.IsDefault)
                NativeMethods.SetMenuDefaultItem(menu, (uint)id, MF_BYCOMMAND);
        }

        // ── 默认项状态（纯函数，可测）──

        /// <summary>
        /// 默认项使能态：窗口状态、全屏与能力闸合成（每次弹出计算=随窗口
        /// 状态变化更新）。规则对齐原生系统菜单灰显 + 三键能力闸 + Chromium
        /// 全屏语义：能力闸（ShowXxxButton/ResizeMode 裁剪）与状态不适用一律
        /// 灰显（显示隐藏为后续能力，暂不裁剪项）；canXxx 参数=WPF 侧能力合成
        /// （WantMinimizeBox/WantMaximizeBox/IsResizable/ShowCloseButton），
        /// 与按钮显隐、WM_SYSCOMMAND 命令闸同一套语义。全屏锁几何：移动/
        /// 大小/最大化禁（拖动缩放破坏独占布局，Chromium 同款）、还原仅
        /// 最小化恢复态亮（从最小化回全屏是合法动作），最小化/关闭不受限。
        /// 用户 IsEnabled 闸在构建端另行合取（见 AppendDefaultItem/
        /// CreateDefaultMenuItem）。
        /// </summary>
        internal static bool IsDefaultCommandEnabled(
            int command, WindowState state, bool isFullScreen,
            bool canMinimize, bool canMaximize, bool canClose, bool canResize)
        {
            switch (command)
            {
                case SC_RESTORE:
                    // 全屏独占态无「还原」（除最小化恢复）；常规态：无事可
                    // 还原（Normal）或还原被能力闸拦（最大化态锁死）
                    if (isFullScreen)
                        return state == WindowState.Minimized;
                    return state != WindowState.Normal
                        && !(state == WindowState.Maximized && !canMaximize);
                case SC_MOVE:
                    // 全屏锁定位置（Chromium 同款）
                    return !isFullScreen && state != WindowState.Minimized;
                case SC_SIZE:
                    return !isFullScreen && state == WindowState.Normal && canResize;
                case SC_MINIMIZE:
                    return canMinimize && state != WindowState.Minimized;
                case SC_MAXIMIZE:
                    // 全屏已在最大几何（命令闸同拦，见 FullScreen 分片）
                    return !isFullScreen && canMaximize && state != WindowState.Maximized;
                case SC_CLOSE:
                    return canClose;
                default:
                    return false;
            }
        }

        // ── 默认项文本（系统菜单本地化文案，免维护国际化）──

        // 六项命令（槽位=下标）。文案随系统语言、进程内不变，进程级缓存。
        // 读自身系统菜单（GetSystemMenu 依赖 WS_SYSMENU，无该样式位返回
        // NULL，实测）——ChromeWindow 在剥位前抢读一次（见 OnHandleReady），
        // 之后缓存命中；缺项回落英文写法
        private static readonly int[] SystemMenuCommands =
            { SC_RESTORE, SC_MOVE, SC_SIZE, SC_MINIMIZE, SC_MAXIMIZE, SC_CLOSE };
        private static string[] _cachedSystemMenuTexts;
        private static readonly object _systemMenuTextLock = new object();
        // 本窗口菜单已被库重建过（文本可能含英文回落）——禁作文案读取源；
        // Revert 还原模板后复位（见 ApplySystemMenuEnhancement/RebuildSystemMenu）
        private bool _systemMenuTextsSourceDirty;

        internal string GetSystemMenuItemText(int command)
        {
            EnsureSystemMenuTextsLoaded();
            int index = Array.IndexOf(SystemMenuCommands, command);
            if (index >= 0 && _cachedSystemMenuTexts[index] != null)
                return _cachedSystemMenuTexts[index];
            return GetFallbackSystemMenuText(command);
        }

        /// <summary>
        /// 读自身系统菜单文案入进程级缓存。剥 WS_SYSMENU 之前必须先调
        /// （ChromeWindow 剥位后 GetSystemMenu 返回 NULL，读不到）。
        /// </summary>
        internal void EnsureSystemMenuTextsLoaded()
        {
            if (SystemMenuTextsComplete)
                return;
            lock (_systemMenuTextLock)
            {
                if (SystemMenuTextsComplete)
                    return;
                if (_cachedSystemMenuTexts == null)
                    _cachedSystemMenuTexts = new string[SystemMenuCommands.Length];
                if (_hwnd != 0 && !_systemMenuTextsSourceDirty)
                    ReadSystemMenuTexts(_hwnd, _cachedSystemMenuTexts);
            }
        }

        private static bool SystemMenuTextsComplete =>
            _cachedSystemMenuTexts != null &&
            Array.IndexOf(_cachedSystemMenuTexts, null) < 0;

        /// <summary>从指定窗口读系统菜单文案（逐项填 null 槽）。</summary>
        internal static void ReadSystemMenuTexts(nint hwnd, string[] texts)
        {
            nint systemMenu = NativeMethods.GetSystemMenu(hwnd, false);
            if (systemMenu == 0)
                return;
            for (int i = 0; i < texts.Length && i < SystemMenuCommands.Length; i++)
            {
                if (texts[i] != null)
                    continue;
                var text = new StringBuilder(256);
                if (NativeMethods.GetMenuString(
                    systemMenu, (uint)SystemMenuCommands[i], text, text.Capacity, MF_BYCOMMAND) > 0)
                {
                    texts[i] = text.ToString();
                }
            }
        }

        /// <summary>取系统文案失败的英文回落（与英文系统菜单同款写法）。</summary>
        internal static string GetFallbackSystemMenuText(int command)
        {
            switch (command)
            {
                case SC_RESTORE: return "&Restore";
                case SC_MOVE: return "&Move";
                case SC_SIZE: return "&Size";
                case SC_MINIMIZE: return "Mi&nimize";
                case SC_MAXIMIZE: return "Ma&ximize";
                case SC_CLOSE: return "&Close\tAlt+F4";
                default: return string.Empty;
            }
        }

        // ── 标题栏矩形（标题栏命中域/弹出锚点；窗口类型各自实现）──

        /// <summary>
        /// 标题栏屏幕矩形（物理像素）。基类默认=原生标题栏带（窗口顶到
        /// 客户区顶、全宽）；ChromeWindow 覆写=自绘标题栏元素矩形。
        /// </summary>
        internal virtual bool TryGetTitleBarScreenRect(out RECT bounds)
        {
            bounds = default(RECT);
            if (_hwnd == 0)
                return false;
            NativeMethods.GetWindowRect(_hwnd, out RECT windowRect);
            var clientOrigin = new POINT { X = 0, Y = 0 };
            NativeMethods.ClientToScreen(_hwnd, ref clientOrigin);
            // 带=窗口顶到客户区顶、**全宽**（right 不能取客户区左缘——那是
            // 窗口左边框内缘，标题栏命中判定会只剩一条窄边）
            bounds = new RECT
            {
                left = windowRect.left,
                top = windowRect.top,
                right = windowRect.right,
                bottom = clientOrigin.Y,
            };
            return bounds.bottom > bounds.top && bounds.right > bounds.left;
        }
    }
}
