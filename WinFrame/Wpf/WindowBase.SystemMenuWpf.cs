using System;
using System.Collections;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    // 系统菜单 WPF 呈现（UseWpfSystemMenu=true 或挂 SystemMenuStyle）：
    // 自建弹出点改 ContextMenu 弹出（可主题化）。呈现开关是窗口级独立
    // 轴（与 SystemMenu 聚合正交——只主题化不定制项也成立，未挂聚合
    // 即弹纯默认项 WPF 菜单）。库不内置样式——ContextMenu/MenuItem 走
    // WPF 默认样式/主题全局隐式样式（TargetType=ContextMenu 的资源弹出
    // 即生效），定制挂 SystemMenuStyle；菜单树构建（默认项+扩展项镜像，
    // 集合驱动，与 HMENU 路径共用条目枚举）在此分片，命令管线/灰显语义
    // 与原生 HMENU 路径完全共用（见 WindowBase.SystemMenu）。
    public abstract partial class WindowBase
    {
        // ── 呈现方式（原生 HMENU / WPF ContextMenu，窗口级独立开关）──

        /// <summary>
        /// WPF 呈现开关（默认 false=原生 HMENU，与原生像素同款）。true=
        /// 系统菜单弹出改 WPF ContextMenu（可主题化）。与
        /// <see cref="SystemMenu"/> 挂载正交：未挂聚合也接管弹出（弹纯
        /// 默认项七槽样式化菜单），已挂则呈现 <see cref="SystemMenu.Items"/>。
        /// </summary>
        public bool UseWpfSystemMenu
        {
            get => (bool)GetValue(UseWpfSystemMenuProperty);
            set => SetValue(UseWpfSystemMenuProperty, value);
        }

        public static readonly DependencyProperty UseWpfSystemMenuProperty =
            DependencyProperty.Register(nameof(UseWpfSystemMenu), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(false));

        /// <summary>
        /// WPF 呈现的 ContextMenu 样式（TargetType=ContextMenu）：null=
        /// 不设显式 Style（隐式样式/主题生效，库不内置样式，观感归
        /// 使用方）。<b>赋值即隐含 WPF 呈现</b>（原生 HMENU 无法主题化）。
        /// </summary>
        public Style SystemMenuStyle
        {
            get => (Style)GetValue(SystemMenuStyleProperty);
            set => SetValue(SystemMenuStyleProperty, value);
        }

        public static readonly DependencyProperty SystemMenuStyleProperty =
            DependencyProperty.Register(nameof(SystemMenuStyle), typeof(Style), typeof(WindowBase),
                new PropertyMetadata(null));

        /// <summary>
        /// WPF 呈现启用信号：显式开关或 Style 挂载——Style 仅对
        /// ContextMenu 有意义（原生 HMENU 无法主题化），赋值即隐含
        /// WPF 呈现，未定制也可主题化弹出。
        /// </summary>
        internal bool UseWpfPresentation =>
            UseWpfSystemMenu || SystemMenuStyle != null;

        // ── 图标字形（库内图标字体，与标题栏三键同款体系）──
        // 移动/大小无图标（原生 HBMMENU_* 同款分布）。PUA 码位不可见，
        // 统一码位转义写法（\u/\U，显式码位同 XAML 侧字符实体）。
        // 只覆盖原生命令项（系统能力镜像）；扩展项图标归使用方

        private const string RestoreGlyph = "\uEB95";      // 还原
        private const string MinimizeGlyph = "\U000F02B7"; // 最小化（增补平面，\U 八位）
        private const string MaximizeGlyph = "\uF533";     // 最大化
        private const string CloseGlyph = "\uF369";        // 关闭

        // 图标字体（延迟构造）：pack scheme 由 PackUriHelper 静态构造注册，
        // 静态字段初始化时机不可控（测试宿主等未启动 WPF 的上下文 Uri 构造
        // 即抛）。字体引用用双参构造（baseUri+相对 URI）——单字符串 pack
        // URI 形态在 .NET 8 WPF 的 family 解析链上回退 Arial，双参命中
        private static FontFamily _systemMenuIconFont;
        private static FontFamily SystemMenuIconFont
        {
            get
            {
                if (_systemMenuIconFont == null)
                {
                    _ = System.IO.Packaging.PackUriHelper.UriSchemePack;  // 注册 pack scheme
                    _systemMenuIconFont = new FontFamily(
                        new Uri("pack://application:,,,/WinFrame;component/Assets/Fonts/"),
                        "./TitleBarIcons.ttf#FluentSystemIcons-Regular");
                }
                return _systemMenuIconFont;
            }
        }

        // 菜单弹出期间第二击落在图标区（双击第二击）——钩子时点标记，
        // 由 Closed 消费（见 ShowWpfSystemMenuAt 挂点说明）
        private bool _sysMenuOutsideIconClick;
        private IntPtr _sysMenuMouseHook;
        private HookProc _sysMenuMouseHookProc;   // 钩子过程 delegate 持有防 GC

        // 当前弹出的 WPF 系统菜单（弹出生命周期观测点，Closed 复位）
        internal ContextMenu ActiveWpfSystemMenu { get; private set; }

        /// <summary>
        /// WPF 呈现弹出：ContextMenu 绝对坐标定位（物理像素转 DIP），
        /// 弹出记时戳；双击判定挂 WH_MOUSE 线程钩子——第二击被 Popup
        /// 吸收不回放窗口、Closed 异步派发时键早已抬起，消息出队时点
        /// 是唯一键态可用的观测点（钩子随弹出挂、随收起摘）。
        /// </summary>
        private void ShowWpfSystemMenuAt(int screenX, int screenY)
        {
            // 切换弹出（菜单开着时另一入口再弹）：显式收起旧弹出并摘
            // 旧钩子——钩子句柄随字段覆盖会泄漏旧钩子，旧委托被 GC 后
            // 原生仍回调（CallbackOnCollectedDelegate）
            if (ActiveWpfSystemMenu != null)
            {
                var old = ActiveWpfSystemMenu;
                ActiveWpfSystemMenu = null;
                old.Closed -= OnWpfSystemMenuClosed;
                old.IsOpen = false;
                _sysMenuPopupActive = false;
                UnhookSystemMenuMouse();
            }
            ContextMenu menu = BuildWpfSystemMenu();
            Point dip = DeviceToDip(screenX, screenY);
            menu.Placement = PlacementMode.AbsolutePoint;
            menu.HorizontalOffset = dip.X;
            menu.VerticalOffset = dip.Y;
            _sysMenuReleaseTick = Environment.TickCount;
            _sysMenuOutsideIconClick = false;
            _sysMenuPopupActive = true;   // 弹出期间穿透点击随吞击闩盖住
            _sysMenuMouseHookProc = OnSystemMenuMouseHook;
            _sysMenuMouseHook = NativeMethods.SetWindowsHookEx(
                WH_MOUSE, _sysMenuMouseHookProc, IntPtr.Zero, NativeMethods.GetCurrentThreadId());
            menu.Closed += OnWpfSystemMenuClosed;
            ActiveWpfSystemMenu = menu;
            menu.IsOpen = true;
        }

        /// <summary>
        /// WH_MOUSE 钩子（线程级，菜单弹出期间挂/摘）：左键按下光标在
        /// 图标区（显式坐标 NCHITTEST）=菜单收起于图标点击——打吞击点
        /// （重发点击只收起不重弹，同 HMENU 路径；Closed 异步派发不可
        /// 依赖打点，消息出队时点先于窗口 WndProc 必达）；距第一击释放在
        /// 双击窗内另置默认项标记待 Closed 消费。菜单内点击不落
        /// HTSYSMENU 自然排除，其余外部点击=普通收起。
        /// </summary>
        private IntPtr OnSystemMenuMouseHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && (uint)(long)wParam == WM_LBUTTONDOWN)
            {
                var info = (MOUSEHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MOUSEHOOKSTRUCT));
                long hitTest = (long)NativeMethods.SendMessage(
                    _hwnd, WM_NCHITTEST, IntPtr.Zero,
                    NativeMethods.MakeLParam(info.pt.X, info.pt.Y));
                if (hitTest == (int)HitTestCode.SystemMenu)
                {
                    MarkSystemMenuDismissedByIconClick();
                    if (unchecked(Environment.TickCount - _sysMenuReleaseTick)
                        <= NativeMethods.GetDoubleClickTime())
                        _sysMenuOutsideIconClick = true;
                }
            }
            return NativeMethods.CallNextHookEx(_sysMenuMouseHook, nCode, wParam, lParam);
        }

        private void OnWpfSystemMenuClosed(object sender, RoutedEventArgs e)
        {
            var menu = (ContextMenu)sender;
            menu.Closed -= OnWpfSystemMenuClosed;
            if (ActiveWpfSystemMenu == menu)
            {
                ActiveWpfSystemMenu = null;
                _sysMenuPopupActive = false;
            }
            UnhookSystemMenuMouse();
            if (_sysMenuOutsideIconClick)
            {
                // 双击判定状态一并消费（防重入，同原生路径）
                _sysMenuOutsideIconClick = false;
                ExecuteDefaultMenuItem();
            }
        }

        /// <summary>
        /// 摘 WH_MOUSE 钩子（收起/切换弹出/窗口关闭共用）。摘除成功才
        /// 释放委托：摘失败（罕见）保留委托字段，防钩子残链回调已回收
        /// 委托（CallbackOnCollectedDelegate）。
        /// </summary>
        private void UnhookSystemMenuMouse()
        {
            if (_sysMenuMouseHook == IntPtr.Zero)
                return;
            if (NativeMethods.UnhookWindowsHookEx(_sysMenuMouseHook))
                _sysMenuMouseHookProc = null;
            _sysMenuMouseHook = IntPtr.Zero;
        }

        // 屏幕物理像素→DIP（NC 消息坐标是物理像素，WPF 布局是 DIP）
        private Point DeviceToDip(int screenX, int screenY)
        {
            var source = PresentationSource.FromVisual(this);
            if (source != null && source.CompositionTarget != null)
                return source.CompositionTarget.TransformFromDevice
                    .Transform(new Point(screenX, screenY));
            return new Point(screenX, screenY);
        }

        /// <summary>
        /// 构建 WPF 菜单树（集合驱动：默认项+图标+默认加粗+扩展项镜像，
        /// 与 HMENU 路径共用条目枚举/灰显语义）：每次弹出重建=灰显/勾选
        /// 新鲜。助记恒转 '_'（功能保留，显隐由 WPF 按 Alt 键态自管，
        /// 见 <see cref="ParseNativeMenuText"/>）。
        /// </summary>
        internal ContextMenu BuildWpfSystemMenu()
        {
            var menu = new ContextMenu();
            // RTL：ContextMenu 挂在自己的 Popup 上、不在窗口视觉树内，
            // FlowDirection 无从继承，须显式传递（与 HMENU 路径的
            // TPM_LAYOUTRTL 对应）
            menu.FlowDirection = FlowDirection;
            if (SystemMenuStyle != null)
                menu.Style = SystemMenuStyle;
            AppendContextMenuItems(menu.Items, EffectiveMenuEntries, WindowState);
            return menu;
        }

        private void AppendContextMenuItems(IList items, IEnumerable entries, WindowState state)
        {
            foreach (object entry in EnumerateSystemMenuEntries(entries))
            {
                if (entry is Separator)
                {
                    items.Add(new Separator());
                    continue;
                }
                var item = entry as MenuItem;
                if (item == null)
                    continue;
                var systemItem = item as SystemMenuItem;
                if (systemItem != null && systemItem.SystemCommand != SystemMenuCommand.None)
                {
                    items.Add(CreateDefaultMenuItem(systemItem, state));
                    continue;
                }
                items.Add(CreateCustomMenuItem(item, state));
            }
        }

        // 默认项镜像：文案=用户 Header 覆盖（& 助记/手势归一），手势槽恒
        // 取系统文案（本地化跟随系统）；图标=用户 Icon 覆盖，留空=库字形；
        // 灰显=状态/能力闸合成 && 用户 IsEnabled 闸；点击回 WM_SYSCOMMAND
        // 管线（StateChanging/能力闸语义不变）
        private MenuItem CreateDefaultMenuItem(SystemMenuItem source, WindowState state)
        {
            int command = (int)source.SystemCommand;
            ParseNativeMenuText(GetSystemMenuItemText(command), out string systemHeader, out string gesture);
            string header;
            if (source.Header == null)
            {
                header = systemHeader;
            }
            else
            {
                string userText = source.Header as string ?? source.Header.ToString();
                ParseNativeMenuText(userText, out header, out _);
            }
            var item = new MenuItem
            {
                Header = header,
                IsEnabled = source.IsEnabled && IsDefaultCommandEnabled(
                    command, state, IsFullScreen,
                    WantMinimizeBox, WantMaximizeBox, ShowCloseButton, IsResizable),
            };
            if (gesture.Length > 0)
                item.InputGestureText = gesture;
            if (command == (int)EffectiveDefaultCommand || source.IsDefault)
                item.FontWeight = FontWeights.Bold;
            item.Icon = source.Icon ?? CreateSystemMenuGlyph(command);
            ApplyCheckMirror(item, source);
            int captured = command;
            item.Click += (s, e) => ExecuteSystemMenuCommand(captured);
            return item;
        }

        // 扩展项镜像：Header 文案走 ParseNativeMenuText 归一（& 助记两
        // 路径同款观感——HMENU 原生解析 &，WPF 助记是 _），命令项直挂源
        // Command（点击即源命令），子菜单递归（子菜单内默认项同样接管）
        private MenuItem CreateCustomMenuItem(MenuItem source, WindowState state)
        {
            object header = source.Header;
            string headerText = header as string ?? (header == null ? string.Empty : header.ToString());
            ParseNativeMenuText(headerText, out string headerParsed, out string gesture);
            var item = new MenuItem
            {
                Header = headerParsed,
                IsEnabled = source.IsEnabled,
            };
            if (gesture.Length > 0)
                item.InputGestureText = gesture;
            var systemSource = source as SystemMenuItem;
            if (systemSource != null)
            {
                ApplyCheckMirror(item, systemSource);
                if (systemSource.IsDefault)
                    item.FontWeight = FontWeights.Bold;
            }
            if (source.Items.Count > 0)
            {
                AppendContextMenuItems(item.Items, source.Items, state);
            }
            else
            {
                item.Command = source.Command;
                item.CommandParameter = source.CommandParameter;
            }
            return item;
        }

        // 勾选态只读呈现：IsCheckable 只对勾选项开（无标记项不占对勾
        // 槽位，同原生观感）；点击不回写源（源
        // Command 自管，下次弹出重建=新值）
        private static void ApplyCheckMirror(MenuItem item, SystemMenuItem source)
        {
            if (!source.IsChecked)
                return;
            item.IsCheckable = true;
            item.IsChecked = true;
        }

        // 系统菜单文案拆解：「&Close\tAlt+F4」→ Header/手势。&&=字面 &；
        // 单 & 恒转 '_'（WPF 助记语法，助记功能保留——剥了就用不了）。
        // 下划线显隐不归库：WPF AccessText 按 Alt 键态自管（与原生
        // 「按 Alt 显示下划线」同款），构建只做语义转换。internal 供
        // 测试直锁边界
        internal static void ParseNativeMenuText(string text, out string header, out string gesture)
        {
            gesture = string.Empty;
            string body = text ?? string.Empty;
            int tab = body.IndexOf('\t');
            if (tab >= 0)
            {
                gesture = body.Substring(tab + 1);
                body = body.Substring(0, tab);
            }
            var builder = new System.Text.StringBuilder(body.Length);
            for (int i = 0; i < body.Length; i++)
            {
                if (body[i] != '&')
                {
                    builder.Append(body[i]);
                    continue;
                }
                if (i + 1 < body.Length && body[i + 1] == '&')
                {
                    builder.Append('&');
                    i++;
                }
                else
                {
                    builder.Append('_');
                }
            }
            header = builder.ToString();
        }

        private static TextBlock CreateSystemMenuGlyph(int command)
        {
            string glyph;
            switch (command)
            {
                case SC_RESTORE: glyph = RestoreGlyph; break;
                case SC_MINIMIZE: glyph = MinimizeGlyph; break;
                case SC_MAXIMIZE: glyph = MaximizeGlyph; break;
                case SC_CLOSE: glyph = CloseGlyph; break;
                default: return null;
            }
            return new TextBlock
            {
                Text = glyph,
                FontFamily = SystemMenuIconFont,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
        }

    }
}