using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace WinFrame.Demo
{
    public partial class MainWindow
    {
        public MainWindow()
        {
            InitializeComponent();
            Loaded += (s, e) =>
                StatusText.Text = $"Handle=0x{Handle:X}  DWM={(IsDwmEnabled ? "on" : "off")}";
            // 模态对话框：ShowDialog 持有期间 owner 被 WS_DISABLED，演示禁用遮罩
            OpenDialogButton.Click += (s, e) =>
            {
                var dialog = new SystemWindow
                {
                    Owner = this,
                    Title = "模态对话框",
                    Width = 460,
                    Height = 300,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    // CloseOnEscape 演示：勾选后 Esc=取消（有取消按钮时走按钮路径）
                    CloseOnEscape = CloseOnEscapeCheck.IsChecked == true,
                };

                // 正交演示：本窗 IsModal 恒 true；再从本窗开一层模态，本窗也被
                // 禁用——IsWin32Enabled 转 false 而 IsModal 不动（WPF 模态禁用
                // 同线程全部顶层窗口，与 owner 链无关，故外层模态同样被禁）
                var status = new System.Windows.Controls.TextBlock { TextAlignment = TextAlignment.Center };
                status.SetBinding(System.Windows.Controls.TextBlock.TextProperty, new MultiBinding
                {
                    StringFormat = "IsModal={0}  |  IsWin32Enabled={1}",
                    Bindings =
                    {
                        // nameof 取本类继承自 WindowBase 的属性名
                        new Binding(nameof(IsModal)) { Source = dialog },
                        new Binding(nameof(IsWin32Enabled)) { Source = dialog },
                    },
                });

                var nestedButton = new System.Windows.Controls.Button
                {
                    Content = "再开一层模态（本窗随之禁用）",
                    Padding = new Thickness(12, 4, 12, 4),
                    Margin = new Thickness(0, 16, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Center,
                };
                nestedButton.Click += (s2, e2) =>
                {
                    var inner = new SystemWindow
                    {
                        Owner = dialog,
                        Title = "内层模态",
                        Width = 320,
                        Height = 160,
                        WindowStartupLocation = WindowStartupLocation.CenterOwner,
                        Content = new System.Windows.Controls.TextBlock
                        {
                            Text = "外层对话框此刻 IsWin32Enabled=False",
                            TextAlignment = TextAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                        },
                        // 无取消按钮：Esc 由 CloseOnEscape 兜底关闭（对照外层对话框
                        // 的取消按钮优先路径）
                        CloseOnEscape = dialog.CloseOnEscape,
                    };
                    BindSampleFromMain(inner);
                    inner.ShowDialog();
                };

                // CloseOnEscape 演示：取消按钮（IsCancel）在场时 Esc 走按钮路径
                //（按钮优先让位），Click 即关窗；取消开关时按钮仍可点击关闭
                var cancelButton = new System.Windows.Controls.Button
                {
                    Content = "取消（IsCancel）",
                    IsCancel = true,
                    Padding = new Thickness(12, 4, 12, 4),
                    Margin = new Thickness(0, 16, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Center,
                };
                cancelButton.Click += (s2, e2) => dialog.Close();

                dialog.Content = new System.Windows.Controls.StackPanel
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new System.Windows.Controls.TextBlock
                        {
                            Text = "持有期间主窗口禁用，遮罩淡入",
                            Margin = new Thickness(0, 0, 0, 12),
                        },
                        status,
                        nestedButton,
                        cancelButton,
                    },
                };
                // 主题跟随（背景/前景随应用主题）：不接入则落回
                // SystemColors.WindowBrush 跟随系统暗色——暗色系统下纯黑底
                // 叠 TextBlock 默认黑字，黑字黑底不可读（实测 Win10 暗色）
                BindSampleFromMain(dialog);
                dialog.ShowDialog();
            };
            ProgrammaticMaximizeButton.Click += (s, e) => WindowState = WindowState.Maximized;
            // 基础样式：主窗即演示体（WindowStyle/ResizeMode），示例窗经绑定同步
            foreach (Enum v in Enum.GetValues(typeof(WindowStyle)))
                WindowStyleBox.Items.Add(v);
            foreach (Enum v in Enum.GetValues(typeof(ResizeMode)))
                ResizeModeBox.Items.Add(v);
            WindowStyleBox.SelectedItem = WindowStyle.SingleBorderWindow;
            ResizeModeBox.SelectedItem = ResizeMode.CanResize;
            WindowStyleBox.SelectionChanged += (s, e) => WindowStyle = (WindowStyle)WindowStyleBox.SelectedItem;
            ResizeModeBox.SelectionChanged += (s, e) => ResizeMode = (ResizeMode)ResizeModeBox.SelectedItem;
            ShowIconCheck.Click += (s, e) => ShowIcon = ShowIconCheck.IsChecked == true;
            ShowTitleCheck.Click += (s, e) => ShowTitle = ShowTitleCheck.IsChecked == true;
            ShowInAltTabCheck.Click += (s, e) => ShowInAltTab = ShowInAltTabCheck.IsChecked == true;
            // RTL 布局：主窗即演示体；示例窗经 BindSampleFromMain 绑定跟随
            RtlCheck.Click += (s, e) => FlowDirection = RtlCheck.IsChecked == true
                ? System.Windows.FlowDirection.RightToLeft
                : System.Windows.FlowDirection.LeftToRight;
            // 隐藏/捕获保护演示：作用于示例窗（主窗自身不隐藏，否则无法再
            // 操作开关）；之后打开的示例窗按当前开关值初始化
            foreach (var mode in Enum.GetValues(typeof(CaptureProtectionMode)))
                CaptureProtectionBox.Items.Add(mode);
            CaptureProtectionBox.SelectedItem = CaptureProtectionMode.None;
            HideCloakCheck.Click += (s, e) => ApplyHideDemoToSamples();
            CaptureProtectionBox.SelectionChanged += (s, e) => ApplyHideDemoToSamples();
            // 文件拖放演示：主窗两项只作为新建示例窗的初始值（不随
            // BindSampleFromMain 绑定）；示例窗内可对已打开窗口实时切换
            // 模式（含切回 Ole 恢复原生目标）与提权放行
            foreach (var mode in Enum.GetValues(typeof(FileDropMode)))
                FileDropModeBox.Items.Add(mode);
            FileDropModeBox.SelectedItem = FileDropMode.Ole;
            // 提权放行只对 Win32 路径生效（Ole 下库不放行），Ole 时禁用开关
            FileDropModeBox.SelectionChanged += (s, e) =>
                AllowElevatedFileDropCheck.IsEnabled =
                    FileDropModeBox.SelectedItem is FileDropMode selected
                    && selected == FileDropMode.Win32;
            AllowElevatedFileDropCheck.IsEnabled = false;
            OpenFileDropSampleButton.Click += (s, e) => OpenFileDropSample();
            OpenShellDragImageSampleButton.Click += (s, e) => OpenShellDragImageSample();
            OpenShellDropTargetSampleButton.Click += (s, e) => OpenShellDropTargetSample();
            OpenShellDropZoneSampleButton.Click += (s, e) => OpenShellDropZoneSample();
            ShowMinimizeButtonCheck.Click += (s, e) => ShowMinimizeButton = ShowMinimizeButtonCheck.IsChecked == true;
            ShowMaximizeButtonCheck.Click += (s, e) => ShowMaximizeButton = ShowMaximizeButtonCheck.IsChecked == true;
            ShowCloseButtonCheck.Click += (s, e) => ShowCloseButton = ShowCloseButtonCheck.IsChecked == true;
            ShowHelpButtonCheck.Click += (s, e) => ShowHelpButton = ShowHelpButtonCheck.IsChecked == true;
            // 全屏演示：主窗即演示体（IsFullScreen）；F11 切换 / Esc 退出=
            // 命令内置、手势外置（InputBinding 挂 F11/Esc）；勾选框随 IsFullScreen
            // 回写（F11/Esc/程序化切换同步）
            FullScreenCheck.Click += (s, e) => IsFullScreen = FullScreenCheck.IsChecked == true;
            DependencyPropertyDescriptor
                .FromProperty(IsFullScreenProperty, typeof(WindowBase))
                .AddValueChanged(this, (s, e) => FullScreenCheck.IsChecked = IsFullScreen);
            AttachFullScreenDemo(this);
            // 增强系统菜单演示：勾选=挂载 SystemMenu（示例窗同批挂/摘）；
            // XAML 的 MainMenu 只配扩展项（Header/分隔线/子菜单），挂载时
            // 库自动补齐原生七项在前，Command 代码侧挂
            SystemMenuCheck.Click += OnSystemMenuCheck;
            // WPF 呈现切换：窗口级独立开关（与 SystemMenu 挂载正交）——
            // false=原生 HMENU（缺省）；true=ContextMenu（全局隐式样式/
            // 主题生效，见 App.xaml 演示样式）。仅勾本开关（未挂 SystemMenu）
            // =纯默认项样式化菜单；示例窗经 DP 绑定自动跟随
            WpfMenuCheck.Click += (s, e) => UseWpfSystemMenu = WpfMenuCheck.IsChecked == true;

            // 系统菜单总阀演示：取消勾选=禁止一切系统菜单弹出（接管入口
            // 不弹，原生 Alt+Space/图标单击/标题栏右键同吞；示例窗
            // 经 BindSampleFromMain 绑定同步）
            MasterSwitchCheck.Click += (s, e) => IsSystemMenuEnabled = MasterSwitchCheck.IsChecked == true;

            // 默认项定制演示：挂载补齐的默认项直接改（隐藏「移动」+「关闭」
            // 覆盖文案/图标——Header/Icon 留空=库托管，赋值即覆盖）；取消=
            // 还原改动（回库托管）
            CustomizeDefaultCheck.Click += (s, e) =>
            {
                if (CustomizeDefaultCheck.IsChecked == true)
                {
                    var move = FindSystemMenuItem(SystemMenuCommand.Move);
                    if (move != null)
                        move.Visibility = Visibility.Collapsed;
                    var close = FindSystemMenuItem(SystemMenuCommand.Close);
                    if (close != null)
                    {
                        close.Header = "退出(&X)";
                        close.Icon = new System.Windows.Controls.TextBlock
                        {
                            Text = "✕", FontSize = 12,
                        };
                    }
                }
                else
                {
                    var move = FindSystemMenuItem(SystemMenuCommand.Move);
                    if (move != null)
                        move.Visibility = Visibility.Visible;
                    var close = FindSystemMenuItem(SystemMenuCommand.Close);
                    if (close != null)
                    {
                        close.Header = null;
                        close.Icon = null;
                    }
                }
            };
            DefaultItemCheck.Click += (s, e) => TopmostMenuItem.IsDefault = DefaultItemCheck.IsChecked == true;
            HideThemeCheck.Click += (s, e) => ThemeSubMenuItem.Visibility =
                HideThemeCheck.IsChecked != true ? Visibility.Visible : Visibility.Collapsed;
            DisableThemeCheck.Click += (s, e) => ThemeSubMenuItem.IsEnabled = DisableThemeCheck.IsChecked != true;
            // 勾选（IsChecked）：置顶切换的勾选态=置顶中；界面复选同款
            // 联动（SyncTopmost 统一入口：窗口置顶/菜单项对勾/界面复选
            // 三方恒一致）
            TopmostMenuItem.Command = new DelegateCommand(() => SyncTopmost(!Topmost));
            TopmostCheck.Click += (s, e) => SyncTopmost(TopmostCheck.IsChecked == true);
            // 复选（IsRadioCheck）：三态单选互斥，菜单项↔界面 Radio 双向联动
            //（SelectTheme 统一入口，勾选态收敛 SyncThemeSelection）
            ThemeLightItem.Command = new DelegateCommand(() => SelectTheme("light"));
            ThemeDarkItem.Command = new DelegateCommand(() => SelectTheme("dark"));
            ThemeFollowItem.Command = new DelegateCommand(() => SelectTheme("follow"));
            // 默认关=回原生：SystemMenu 置 null（XAML 已挂载 MainMenu，摘下
            // 即窗口菜单域零接触；MainMenu 对象保留，勾选时重新挂载）
            if (SystemMenuCheck.IsChecked != true)
                SystemMenu = null;
            // 帮助请求演示：HelpRequested 通知恒触发（未绑 HelpCommand）；
            // 「模态对话框」按钮标注 HelpTopic，演示上下文令牌（F1 焦点求助/
            // 帮助模式点击同路由）
            HelpRequested += OnHelpRequested;
            WindowBase.SetHelpTopic(OpenDialogButton, "模态对话框按钮");
            // 两类窗口对照：原生 chrome 与自绘标题栏，样式/能力全量同步主窗
            OpenSystemWindowButton.Click += (s, e) =>
            {
                var contentPanel = new System.Windows.Controls.StackPanel { Margin = new Thickness(16) };
                contentPanel.Children.Add(new System.Windows.Controls.TextBlock
                {
                    Text = "系统原生 chrome：标题栏/边框/caption 按钮全部系统渲染，样式与能力实时同步主窗口。",
                    TextWrapping = TextWrapping.Wrap,
                });
                var w = new SystemWindow
                {
                    Owner = this,
                    Title = "SystemWindow",
                    Width = 420,
                    Height = 260,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Content = contentPanel,
                };
                contentPanel.Children.Add(MakeFullScreenButton(w));
                // 增强系统菜单（与 ChromeWindow 示例窗同款）：SystemMenu 代码侧
                // 构建（Items 只配扩展项，挂载自动补齐原生七项）；挂载随主窗
                // 勾选；原生 chrome 走 DefWindowProc 弹出
                var note = (System.Windows.Controls.TextBlock)contentPanel.Children[0];
                var menu = new SystemMenu();
                menu.Items.Add(new SystemMenuItem
                {
                    Header = "示例命令(&E)",
                    Command = new DelegateCommand(() =>
                        note.Text = "示例命令已执行 " + DateTime.Now.ToLongTimeString()),
                });
                menu.Items.Add(new System.Windows.Controls.Separator());
                var submenu = new SystemMenuItem { Header = "子菜单(&S)" };
                submenu.Items.Add(new SystemMenuItem { Header = "子项 1" });
                submenu.Items.Add(new SystemMenuItem { Header = "子项 2" });
                menu.Items.Add(submenu);
                RegisterSystemMenu(w, menu);
                BindSampleFromMain(w);
                ApplyHideDemoState(w);
                w.Show();
            };
            OpenChromeWindowButton.Click += (s, e) =>
            {
                // 标题栏高度滑块（Snap 热区验证）：拖动实时改 TitleBar 高度，
                // 悬停最大化按钮看浮窗热区是否覆盖整个按钮（原生标题栏高度
                // 推断不再限制触发区域）。本地值覆盖模板默认（Style Setter
                // 30），初值须与之一致，否则示例窗起手就不是默认高度
                var heightSlider = new System.Windows.Controls.Slider
                {
                    Minimum = 24,
                    Maximum = 96,
                    Value = 30,
                    Margin = new Thickness(0, 4, 0, 0),
                };
                var w = new ChromeWindow
                {
                    Owner = this,
                    Title = "ChromeWindow",
                    Width = 520,
                    Height = 320,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Content = new System.Windows.Controls.StackPanel
                    {
                        Margin = new Thickness(16),
                        Children =
                        {
                            new System.Windows.Controls.TextBlock
                            {
                                Text = "自绘标题栏：样式与能力实时同步主窗口（WindowStyle/ResizeMode/深浅/三色/材质/失活观感）。失活验证 = 点主窗口，标题与按钮前景转灰。悬停最大化按钮弹 Snap Layout 浮窗；拖滑块调标题栏高度验热区覆盖。",
                                TextWrapping = TextWrapping.Wrap,
                            },
                            new System.Windows.Controls.TextBlock
                            {
                                Text = "标题栏高度",
                                Margin = new Thickness(0, 12, 0, 0),
                            },
                            heightSlider,
                        },
                    },
                };
                heightSlider.ValueChanged += (s2, e2) => ApplyTitleBarHeight(w, e2.NewValue);
                w.Loaded += (s2, e2) => ApplyTitleBarHeight(w, heightSlider.Value);
                var panel = (System.Windows.Controls.StackPanel)w.Content;
                panel.Children.Add(MakeFullScreenButton(w));
                // 增强系统菜单扩展项（代码侧构建，主窗演示 XAML 配置同款模型）：
                // 挂载随主窗勾选（非空即启用），弹出锚点随标题栏高度滑块
                //（自绘标题栏高度=菜单纵坐标，不回落原生）
                var menuNote = new System.Windows.Controls.TextBlock
                {
                    Text = "增强系统菜单（主窗勾选启用）：右键标题栏/图标单击/Alt+Space 弹出，图标双击关窗；拖标题栏高度滑块后 Alt+Space 验证锚点跟随自绘高度。",
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 8, 0, 0),
                };
                panel.Children.Add(menuNote);
                // 增强系统菜单（代码侧构建，主窗演示 XAML 配置同款模型）：
                // 挂载随主窗勾选，弹出锚点随标题栏高度滑块（自绘标题栏
                // 高度=菜单纵坐标，不回落原生）
                var menu = new SystemMenu();
                menu.Items.Add(new SystemMenuItem
                {
                    Header = "示例命令(&E)",
                    Command = new DelegateCommand(() =>
                        menuNote.Text = "示例命令已执行 " + DateTime.Now.ToLongTimeString()),
                });
                menu.Items.Add(new System.Windows.Controls.Separator());
                var submenu = new SystemMenuItem { Header = "子菜单(&S)" };
                submenu.Items.Add(new SystemMenuItem { Header = "子项 1" });
                submenu.Items.Add(new SystemMenuItem { Header = "子项 2" });
                menu.Items.Add(submenu);
                RegisterSystemMenu(w, menu);
                BindSampleFromMain(w);
                ApplyHideDemoState(w);
                w.Show();
            };
            OpenSizeToContentButton.Click += (s, e) => OpenSizeToContentSample();
            StateChanging += OnStateChanging;
            DarkModeCheck.Click += (s, e) => DwmUseDarkMode = DarkModeCheck.IsChecked == true;
            // 应用主题三态：浅/深直接应用；跟随系统 = 订阅感知（SystemThemeWatcher，
            // 可拷走的示例）+ 按当前值应用，切到其他档退订
            SystemThemeWatcher.Start();
            ThemeLightRadio.Checked += (s, e) => SelectTheme("light");
            ThemeDarkRadio.Checked += (s, e) => SelectTheme("dark");
            ThemeFollowRadio.Checked += (s, e) => SelectTheme("follow");
            foreach (var pref in Enum.GetValues(typeof(DwmCornerPreference)))
                CornerBox.Items.Add(pref);
            CornerBox.SelectedItem = DwmCornerPreference.Default;
            CornerBox.SelectionChanged += (s, e) => DwmCorner = (DwmCornerPreference)CornerBox.SelectedItem;
            // DWM 三色预设：文字色不放 None（官方未定义该态）
            Color rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
            var presets = new[]
            {
                DwmColor.Default,
                DwmColor.None,
                DwmColor.FromColor(rgb(0x20, 0x20, 0x20)),
                DwmColor.FromColor(rgb(0xC2, 0x3B, 0x3B)),
                DwmColor.FromColor(rgb(0x3B, 0x6E, 0xC2)),
            };
            var textPresets = new[]
            {
                DwmColor.Default,
                DwmColor.FromColor(rgb(0x20, 0x20, 0x20)),
                DwmColor.FromColor(rgb(0xE8, 0xE8, 0xE8)),
                DwmColor.FromColor(rgb(0xC2, 0x3B, 0x3B)),
            };
            foreach (var c in presets)
            {
                BorderColorBox.Items.Add(c);
                CaptionColorBox.Items.Add(c);
            }
            foreach (var c in textPresets)
                TextColorBox.Items.Add(c);
            BorderColorBox.SelectionChanged += (s, e) => DwmBorderColor = (DwmColor)BorderColorBox.SelectedItem;
            CaptionColorBox.SelectionChanged += (s, e) => DwmCaptionColor = (DwmColor)CaptionColorBox.SelectedItem;
            TextColorBox.SelectionChanged += (s, e) => DwmTextColor = (DwmColor)TextColorBox.SelectedItem;
            foreach (var backdrop in Enum.GetValues(typeof(DwmBackdrop)))
                BackdropBox.Items.Add(backdrop);
            // 材质档才谈扩帧与背景透明：Auto/None 下两者无意义（库侧纯色档
            // 恒不扩展），扩展开关禁用且窗口保持不透明底色
            BackdropBox.SelectionChanged += (s, e) =>
            {
                DwmBackdropType = (DwmBackdrop)BackdropBox.SelectedItem;
                bool wantsMaterial = DwmBackdropType != DwmBackdrop.Auto
                    && DwmBackdropType != DwmBackdrop.None;
                ExtendBackdropCheck.IsEnabled = wantsMaterial;
                if (wantsMaterial) ApplyExtendState();
                else Background = SystemColors.WindowBrush;
            };
            BackdropBox.SelectedItem = DwmBackdrop.Auto;
            ExtendBackdropCheck.Click += (s, e) => ApplyExtendState();
            KeepActiveCheck.Click += (s, e) => KeepActiveVisuals = KeepActiveCheck.IsChecked == true;
            OpenLabsButton.Click += (s, e) => StartLabs("WinFrame.Labs.GdiCorner.exe");
            OpenLayeredLabsButton.Click += (s, e) => StartLabs("WinFrame.Labs.LayeredBackdrop.exe");
            OpenNativeChromeLabsButton.Click += (s, e) => StartLabs("WinFrame.Labs.NativeChrome.exe");
            OpenNativeFlashLabsButton.Click += (s, e) => StartLabs("WinFrame.Labs.NativeFlash.exe");
            OpenSnapLayoutLabsButton.Click += (s, e) => StartLabs("WinFrame.Labs.SnapLayoutHack.exe");
            OpenWhiteFlashLabsButton.Click += (s, e) => StartLabs("WinFrame.Labs.WhiteFlash.exe");
            OpenWindowAnimationLabsButton.Click += (s, e) => StartLabs("WinFrame.Labs.WindowAnimation.exe");
            OpenCloakCaptureLabsButton.Click += (s, e) => StartLabs("WinFrame.Labs.CloakCapture.exe");
            // 探针：40 秒窗口，第 5 秒自行结束 DWM（屏幕会闪一下）
            OpenDwmProbeLabsButton.Click += (s, e) => StartLabs("WinFrame.Labs.DwmProbe.exe", "40 5 wait");
        }

        // ── SizeToContent 示例窗 ──
        // 窗口尺寸全由内容决定：自绘 chrome 窗口的 NC 由库按**实际内缩量**
        // 自行算（WPF 缓存的那个 NC 是窗口创建时量的，含尚未剥除的原生
        // 标题栏，直接用会多撑一个标题栏——见 ChromeWindow.SizeToContent.cs）。
        // 拖两个滑块改内容尺寸，窗口跟着长缩。
        private void OpenSizeToContentSample()
        {
            var card = new System.Windows.Controls.Border
            {
                Width = 280,
                Height = 160,
                Background = Brushes.IndianRed,
                CornerRadius = new CornerRadius(6),
                Child = new System.Windows.Controls.TextBlock
                {
                    Text = "内容",
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            var widthSlider = new System.Windows.Controls.Slider
            {
                Minimum = 200,
                Maximum = 460,
                Value = 280,
                Margin = new Thickness(0, 2, 0, 0),
            };
            var heightSlider = new System.Windows.Controls.Slider
            {
                Minimum = 100,
                Maximum = 360,
                Value = 160,
                Margin = new Thickness(0, 2, 0, 0),
            };
            widthSlider.ValueChanged += (s, e) => card.Width = e.NewValue;
            heightSlider.ValueChanged += (s, e) => card.Height = e.NewValue;

            var report = new System.Windows.Controls.TextBlock
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                Margin = new Thickness(0, 12, 0, 0),
            };
            var compareButton = new System.Windows.Controls.Button
            {
                Content = "同内容开 SystemWindow 对照",
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 10, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            var panel = new System.Windows.Controls.StackPanel
            {
                Width = 340,
                Margin = new Thickness(16),
                Children =
                {
                    new System.Windows.Controls.TextBlock
                    {
                        Text = "SizeToContent=WidthAndHeight：窗口尺寸全由内容决定，"
                               + "拖滑块即见窗口跟着长缩（客户区恰好容纳内容 + 自绘标题栏，"
                               + "不余一条空白）。",
                        TextWrapping = TextWrapping.Wrap,
                    },
                    card,
                    new System.Windows.Controls.TextBlock { Text = "内容宽", Margin = new Thickness(0, 10, 0, 0) },
                    widthSlider,
                    new System.Windows.Controls.TextBlock { Text = "内容高", Margin = new Thickness(0, 6, 0, 0) },
                    heightSlider,
                    report,
                    compareButton,
                },
            };

            var w = new ChromeWindow
            {
                Owner = this,
                Title = "SizeToContent 示例",
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = panel,
            };

            compareButton.Click += (s, e) =>
            {
                var compare = new SystemWindow
                {
                    Owner = w,
                    Title = "SystemWindow 对照（原生 chrome）",
                    SizeToContent = SizeToContent.WidthAndHeight,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Content = new System.Windows.Controls.StackPanel
                    {
                        Width = 340,
                        Margin = new Thickness(16),
                        Children =
                        {
                            new System.Windows.Controls.TextBlock
                            {
                                Text = "同尺寸内容、同样按内容自适应：两类窗口的客户区"
                                       + "都恰好容纳内容（原生 chrome 的标题栏由系统占，"
                                       + "自绘的由模板占）。",
                                TextWrapping = TextWrapping.Wrap,
                            },
                            new System.Windows.Controls.Border
                            {
                                Width = 280,
                                Height = 160,
                                Margin = new Thickness(0, 12, 0, 0),
                                Background = Brushes.IndianRed,
                                CornerRadius = new CornerRadius(6),
                            },
                        },
                    },
                };
                BindSampleFromMain(compare);
                compare.Show();
            };

            // 数值：只在文本变化时赋值（改文本会重排，避免自激）。
            // 客户区尺寸取模板根（标题栏 + ContentPresenter 填满客户区）
            w.LayoutUpdated += (s, e) =>
            {
                var root = (FrameworkElement)VisualTreeHelper.GetChild(w, 0);
                string text = "窗口   " + F(w.ActualWidth) + " × " + F(w.ActualHeight)
                    + "\n客户区 " + F(root.ActualWidth) + " × " + F(root.ActualHeight);
                if (report.Text != text)
                    report.Text = text;
            };

            BindSampleFromMain(w);
            w.Show();
        }

        private static string F(double value) => value.ToString("0.0");

        // 文件拖放示例窗：Ole 走 WPF AllowDrop/Drop，Win32 走 FileDrop 事件；
        // 两条事件路径都挂上，示例窗内下拉可对已打开窗口实时切换
        // （切回 Ole 时库恢复原生 OLE 目标），日志按来源标注
        private void OpenFileDropSample()
        {
            var initialMode = FileDropModeBox.SelectedItem is FileDropMode m
                ? m
                : FileDropMode.Ole;
            bool elevatedFilter = AllowElevatedFileDropCheck.IsChecked == true;

            var modeBox = new System.Windows.Controls.ComboBox
            {
                Width = 110,
                Margin = new Thickness(4, 0, 0, 0),
            };
            foreach (var mode in Enum.GetValues(typeof(FileDropMode)))
                modeBox.Items.Add(mode);
            modeBox.SelectedItem = initialMode;

            var modeRow = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                Children =
                {
                    new System.Windows.Controls.TextBlock
                    {
                        Text = "当前拖放模式（实时切换）：",
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                    modeBox,
                },
            };

            var elevatedCheck = new System.Windows.Controls.CheckBox
            {
                Content = "提权放行拖放消息（AllowElevatedFileDrop，仅 Win32 生效）",
                IsChecked = elevatedFilter,
                Margin = new Thickness(0, 6, 0, 0),
            };

            var shellCheck = new System.Windows.Controls.CheckBox
            {
                Content = "解析 Shell 虚拟项（ShellDropData；非 FileDrop 也可放下并记录解析结果）",
                IsChecked = false,
                Margin = new Thickness(0, 6, 0, 0),
                ToolTip = "仅 Ole 路径生效：回收站/此电脑/开始菜单磁贴等只给 "
                          + "Shell IDList Array（无 FileDrop），勾选后经 ShellDropData.Read "
                          + "解析出项才放行；虚拟项没有文件系统路径",
            };

            var zoneCheck = new System.Windows.Controls.CheckBox
            {
                Content = "启用文件拖放热区（FileDropZone；覆盖窗 WM_DROPFILES，与主窗 Ole 共存）",
                IsChecked = true,
                Margin = new Thickness(0, 6, 0, 0),
                ToolTip = "主窗保持当前 FileDropMode（Ole 时 OLE 目标/控件级拖放照常）："
                          + "热区是独立顶层覆盖窗（无 OLE 目标），只对下面元素矩形接收 "
                          + "WM_DROPFILES，普通点击穿透到主窗；日志前缀 [Zone]。"
                          + "管理员启动时热区可收文件、主窗 Ole 收不到；切到 Win32 后"
                          + "整窗已收文件，热区多余。",
            };

            var zoneButton = new System.Windows.Controls.Button
            {
                Content = "点我（穿透验证）",
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            System.Windows.Automation.AutomationProperties.SetAutomationId(zoneButton, "ZoneProbeButton");
            var zoneBorder = new System.Windows.Controls.Border
            {
                Height = 46,
                Margin = new Thickness(0, 6, 0, 0),
                BorderThickness = new Thickness(1),
                BorderBrush = SystemColors.ControlDarkBrush,
                Background = SystemColors.ControlBrush,
                Child = new System.Windows.Controls.StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new System.Windows.Controls.TextBlock
                        {
                            Text = "文件拖放热区（拖文件到这里 → [Zone]；框外 → [Ole]）",
                            VerticalAlignment = VerticalAlignment.Center,
                            Foreground = SystemColors.ControlTextBrush,
                        },
                        zoneButton,
                    },
                },
            };

            var hint = new System.Windows.Controls.TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0),
            };
            UpdateFileDropSampleHint(hint, initialMode, elevatedFilter);

            var log = new System.Windows.Controls.ListBox
            {
                Height = 170,
                Margin = new Thickness(0, 8, 0, 0),
            };
            var w = new SystemWindow
            {
                Owner = this,
                Title = "文件拖放示例（实时切换）",
                Width = 480,
                Height = 532,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                FileDropMode = initialMode,
                AllowElevatedFileDrop = elevatedFilter,
                Content = new System.Windows.Controls.StackPanel
                {
                    Margin = new Thickness(16),
                    Children = { modeRow, elevatedCheck, shellCheck, zoneCheck, hint, zoneBorder, log },
                },
            };

            // 两条事件路径都挂：切换后由当前生效的路径触发——OLE 目标存在
            // 才有 Drop/DragOver，Win32 接管后才有 FileDrop
            w.AllowDrop = true;
            w.DragOver += (s2, e2) =>
            {
                bool accept = e2.Data.GetDataPresent(DataFormats.FileDrop)
                    || (shellCheck.IsChecked == true
                        && ShellDropData.Read(e2.Data).Length > 0);
                // 目标效果必须落在源端允许范围内（回收站/此电脑只允许
                // Move|Link，硬编码 Copy 会让源端视为无效、松手不发 Drop）
                e2.Effects = accept
                    ? ShellDropTarget.GetKeyStateEffect(e2.KeyStates, e2.AllowedEffects)
                    : DragDropEffects.None;
                e2.Handled = true;
            };
            w.Drop += (s2, e2) =>
            {
                Point point = e2.GetPosition(w);
                var files = e2.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null)
                {
                    for (int i = 0; i < files.Length; i++)
                        log.Items.Add($"[Ole] {files[i]}  @ ({point.X:0},{point.Y:0})");
                    return;
                }
                if (shellCheck.IsChecked != true) return;
                ShellDropItem[] items = ShellDropData.Read(e2.Data);
                for (int i = 0; i < items.Length; i++)
                {
                    ShellDropItem item = items[i];
                    log.Items.Add($"[Ole·Shell] {item.DisplayName} | {item.ParsingName} | "
                        + (item.FileSystemPath ?? "(虚拟项，无文件系统路径)")
                        + $"  @ ({point.X:0},{point.Y:0})");
                }
            };
            w.FileDrop += (s2, e2) =>
            {
                for (int i = 0; i < e2.Files.Length; i++)
                {
                    log.Items.Add(
                        $"[Win32] {e2.Files[i]}  @ ({e2.Position.X:0},{e2.Position.Y:0})  client={e2.IsClientArea}");
                }
            };

            // 文件拖放热区：主窗保持当前 FileDropMode（Ole 时 OLE 目标保留），
            // 热区另开独立覆盖窗走 WM_DROPFILES（见 Docs/file-drop-zone.md）
            var zone = new FileDropZone(w, zoneBorder);
            zone.IsEnabled = zoneCheck.IsChecked == true;
            zone.Drop += (s2, e2) =>
            {
                for (int i = 0; i < e2.Files.Length; i++)
                {
                    log.Items.Add(
                        $"[Zone] {e2.Files[i]}  @ ({e2.Position.X:0},{e2.Position.Y:0})");
                }
            };
            zoneCheck.Checked += (s2, e2) =>
            {
                zone.IsEnabled = true;
                log.Items.Add("—— 文件拖放热区 = true ——");
            };
            zoneCheck.Unchecked += (s2, e2) =>
            {
                zone.IsEnabled = false;
                log.Items.Add("—— 文件拖放热区 = false ——");
            };
            // 热区覆盖窗对普通鼠标呈 HTTRANSPARENT：点热区里的按钮应照常触发
            zoneButton.Click += (s2, e2) => log.Items.Add("—— 热区下方按钮点击 ——");

            modeBox.SelectionChanged += (s2, e2) =>
            {
                if (!(modeBox.SelectedItem is FileDropMode selected)) return;
                w.FileDropMode = selected;
                UpdateFileDropSampleHint(hint, selected, elevatedCheck.IsChecked == true);
                log.Items.Add(selected == FileDropMode.Win32
                    ? "—— 切换为 Win32（OLE 目标已撤销）——"
                    : "—— 切换为 Ole（原生 OLE 目标已恢复）——");
            };

            // 放行开关实时生效（库按窗口状态逐条放行/撤销三消息）；
            // 只有「已接管 Win32 + 进程提权」时才有可见差别
            elevatedCheck.Checked += (s2, e2) =>
            {
                w.AllowElevatedFileDrop = true;
                UpdateFileDropSampleHint(hint, (FileDropMode)modeBox.SelectedItem, true);
                log.Items.Add("—— 提权放行 = true ——");
            };
            elevatedCheck.Unchecked += (s2, e2) =>
            {
                w.AllowElevatedFileDrop = false;
                UpdateFileDropSampleHint(hint, (FileDropMode)modeBox.SelectedItem, false);
                log.Items.Add("—— 提权放行 = false ——");
            };

            shellCheck.Checked += (s2, e2) =>
                log.Items.Add("—— 解析 Shell 虚拟项 = true ——");
            shellCheck.Unchecked += (s2, e2) =>
                log.Items.Add("—— 解析 Shell 虚拟项 = false ——");

            BindSampleFromMain(w);
            ApplyHideDemoState(w);
            w.Show();
        }

        private static void UpdateFileDropSampleHint(
            System.Windows.Controls.TextBlock hint, FileDropMode mode, bool allowElevated)
        {
            hint.Text = mode == FileDropMode.Win32
                ? "FileDropMode=Win32（WM_DROPFILES）：拖入文件触发 FileDrop（日志前缀 [Win32]）。"
                  + "切回 Ole 会恢复原生 OLE 目标（依赖 WPF internal 注册方法）。"
                  + "提权放行=" + (allowElevated ? "开" : "关")
                  + "（仅提权进程生效；非提权无 UIPI 过滤面，切换无可见差别；"
                  + "提权且关时 Explorer 拖入光标仍为可接受，但消息被拦、无事件）。"
                  + "『文件拖放热区』在 Win32 下多余（整窗已收文件）；勾选时覆盖窗仍优先"
                  + "接收框内落点（前缀 [Zone]）。"
                : "FileDropMode=Ole（WPF AllowDrop/Drop）：拖入文件触发 Drop（日志前缀 [Ole]）。"
                  + "本模式不放行提权拖放消息（OLE 跨完整性被 COM 代理拦截）；"
                  + "管理员启动的进程请切到 Win32。提权放行开关在 Ole 下不生效。"
                  + "勾选『解析 Shell 虚拟项』后，非 FileDrop 的 Shell 数据"
                  + "（回收站/此电脑/开始菜单磁贴等，Shell IDList Array）经 "
                  + "ShellDropData.Read 解析出项才放行并记录（前缀 [Ole·Shell]）。"
                  + "『文件拖放热区』勾选时热区由独立覆盖窗走 Win32 路径（前缀 [Zone]），"
                  + "主窗 OLE 目标与控件级拖放不受影响；取消勾选则热区让位给主窗。";
        }

        // Shell 拖放图像示例窗：按住卡片拖到资源管理器 / 桌面 / Outlook，
        // 观察自定义拖放图像（源端 IDragSourceHelper2 写入 DragImageBits）。
        // 同目录与跨目录都走 SHCreateDataObject（跨目录以桌面 PIDL 作父、
        // 绝对 PIDL 作 child），两种构造方式都在日志里标注
        private void OpenShellDragImageSample()
        {
            var log = new System.Windows.Controls.ListBox
            {
                Height = 180,
                Margin = new Thickness(0, 10, 0, 0),
            };
            ImageSource image = CreateShellDragImageSource();

            var hint = new System.Windows.Controls.TextBlock
            {
                Text = "按住下面任一卡片拖到资源管理器 / 桌面 / Outlook：Shell 显示自定义"
                       + "拖放图像（默认图像左下角贴合光标）。松开后日志显示目标效果。",
                TextWrapping = TextWrapping.Wrap,
            };
            var fallbackCheck = new System.Windows.Controls.CheckBox
            {
                Content = "Shell 分层拖放窗口不可用时，用图像窗口 + 系统光标兜底",
                IsChecked = true,
                Margin = new Thickness(0, 8, 0, 0),
                ToolTip = "提权进程被 UIPI 拦截、旧系统或 helper 组件缺失时，"
                          + "Shell 不显示拖放图像——勾选后改用独立的 layered 图像窗口"
                          + "跟随光标（指针仍是系统原生光标；否则拖动全程没有任何图像反馈）。",
            };

            var w = new SystemWindow
            {
                Owner = this,
                Title = "Shell 拖放图像示例",
                Width = 540,
                Height = 520,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new System.Windows.Controls.ScrollViewer
                {
                    Content = new System.Windows.Controls.StackPanel
                    {
                        Margin = new Thickness(16),
                        Children =
                        {
                            hint,
                            fallbackCheck,
                            CreateShellDragCard(
                                "同目录两文件（SHCreateDataObject）",
                                "完整 Shell 语义：FileDrop / FileNameW / Shell IDList Array"
                                + " 齐全，Outlook 与资源管理器按原生来源处理",
                                true, log, image, fallbackCheck),
                            CreateShellDragCard(
                                "跨目录两文件（桌面 PIDL + 绝对 PIDL）",
                                "SHCreateDataObject 的跨目录模式：同样带完整 Shell 语义，路径保持原样",
                                false, log, image, fallbackCheck),
                            log,
                        },
                    },
                },
            };
            BindSampleFromMain(w);
            ApplyHideDemoState(w);
            w.Show();
        }

        // Shell 拖放落点示例窗：从资源管理器 / 桌面拖文件进来，观察
        // 目标端 helper 显示的 Shell 拖放图像与描述（DropDescription）；
        // 取消勾选完全不调用 helper，拖放本身照常
        private void OpenShellDropTargetSample()
        {
            var log = new System.Windows.Controls.ListBox
            {
                Height = 180,
                Margin = new Thickness(0, 10, 0, 0),
            };
            var hint = new System.Windows.Controls.TextBlock
            {
                Text = "从资源管理器 / 桌面把文件拖进本窗口：WindowBase 内置的"
                       + "落点显示 Shell 拖放图像与描述（IDropTargetHelper；"
                       + "AllowDrop 由窗口自己开）；按 Ctrl / Shift / Ctrl+Shift "
                       + "切换复制 / 移动 / 链接；松开后下方列出收到的文件。",
                TextWrapping = TextWrapping.Wrap,
            };
            var imageCheck = new System.Windows.Controls.CheckBox
            {
                Content = "显示 Shell 拖放图像与描述（ShowShellDragImage）",
                IsChecked = true,
                Margin = new Thickness(0, 8, 0, 0),
                ToolTip = "取消勾选后完全不调用目标端 helper：拖放照常，"
                          + "但没有跟随光标的 Shell 图像与描述。",
            };

            var w = new SystemWindow
            {
                Owner = this,
                Title = "Shell 拖放落点示例",
                Width = 540,
                Height = 420,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new System.Windows.Controls.ScrollViewer
                {
                    Content = new System.Windows.Controls.StackPanel
                    {
                        Margin = new Thickness(16),
                        Children = { hint, imageCheck, log },
                    },
                },
            };

            // 修饰键 → 目标效果（Ctrl=复制、Shift=移动、Ctrl+Shift/Alt=
            // 快捷方式）：在 Preview 阶段设置，且先于窗口显示（内置落点
            // 在句柄就绪时挂接），描述图标才能读到同一份 e.Effects
            w.PreviewDragEnter += (s, e) =>
                e.Effects = ShellDropTarget.GetKeyStateEffect(
                    e.KeyStates, e.AllowedEffects);
            w.PreviewDragOver += (s, e) =>
                e.Effects = ShellDropTarget.GetKeyStateEffect(
                    e.KeyStates, e.AllowedEffects);

            // 接收拖放仍由窗口自己开（库不耦合 AllowDrop）；图像与描述由
            // WindowBase 内置的落点提供，无需 new ShellDropTarget
            w.AllowDrop = true;
            imageCheck.Click += (s, e) =>
                w.ShowShellDragImage = imageCheck.IsChecked == true;
            w.DropDescriptionRequested += (s, e) =>
            {
                // Message 是格式串且高亮渲染：%1 处由 Insert 替换，
                // 替换进去的那段为普通字体（文案与系统 Explorer 一致）
                if ((e.Effects & DragDropEffects.Copy) != 0)
                    e.Message = "复制到 %1";
                else if ((e.Effects & DragDropEffects.Move) != 0)
                    e.Message = "移动到 %1";
                else if ((e.Effects & DragDropEffects.Link) != 0)
                    e.Message = "在 %1 创建链接";
                e.Insert = "WinFrame";
            };
            w.Drop += (s, e) =>
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null || files.Length == 0) return;
                var text = new System.Text.StringBuilder(
                    "收到 " + files.Length + " 个文件：");
                foreach (string file in files) text.Append("  ").Append(file);
                log.Items.Add(text.ToString());
            };

            BindSampleFromMain(w);
            ApplyHideDemoState(w);
            w.Show();
        }

        // 局部拖放示例窗：窗口本身不接收拖放（AllowDrop 保持 false），
        // 只有下面两个区域接收——内置落点挂的是 Preview 隧道事件，窗口内
        // 任一 AllowDrop 元素都能看到；描述文案按命中区域（Target）定制
        private void OpenShellDropZoneSample()
        {
            var log = new System.Windows.Controls.ListBox
            {
                Height = 120,
                Margin = new Thickness(0, 10, 0, 0),
            };
            var hint = new System.Windows.Controls.TextBlock
            {
                Text = "本窗口不接收拖放（AllowDrop 保持 false），只有下面两个接收区"
                       + "接收：拖过接收区显示 Shell 图像与描述（文案按命中区域定制）；"
                       + "拖到不接收的区域图像消失、光标显示禁止；松开后下方列出收到的文件。",
                TextWrapping = TextWrapping.Wrap,
            };

            var w = new SystemWindow
            {
                Owner = this,
                Title = "局部拖放示例",
                Width = 540,
                Height = 470,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new System.Windows.Controls.ScrollViewer
                {
                    Content = new System.Windows.Controls.StackPanel
                    {
                        Margin = new Thickness(16),
                        Children =
                        {
                            hint,
                            CreateShellDropZone("接收区 A（AllowDrop = true）",
                                Color.FromArgb(255, 34, 118, 210),
                                "复制到 %1", "A 区", log),
                            CreateShellDropZone("接收区 B（AllowDrop = true）",
                                Color.FromArgb(255, 24, 138, 86),
                                "移动到 %1", "B 区", log),
                            log,
                        },
                    },
                },
            };

            // 窗口保持 AllowDrop = false；文案按命中区域定制（Target）
            w.DropDescriptionRequested += (s, e) =>
            {
                if (e.Target is System.Windows.FrameworkElement zone
                    && zone.Tag is string[] texts)
                {
                    e.Message = texts[0];
                    e.Insert = texts[1];
                }
            };

            BindSampleFromMain(w);
            ApplyHideDemoState(w);
            w.Show();
        }

        private static System.Windows.Controls.Border CreateShellDropZone(string title,
            Color color, string message, string insert,
            System.Windows.Controls.ListBox log)
        {
            var zone = new System.Windows.Controls.Border
            {
                Height = 110,
                Margin = new Thickness(0, 12, 0, 0),
                CornerRadius = new CornerRadius(10),
                Background = new LinearGradientBrush(color,
                    Color.FromArgb(255, 16, 40, 70), 45),
                AllowDrop = true,
                Tag = new[] { message, insert },
                Child = new System.Windows.Controls.TextBlock
                {
                    Text = title,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            zone.Drop += (s, e) =>
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null || files.Length == 0) return;
                log.Items.Add(title + " 收到 " + files.Length + " 个文件");
            };
            return zone;
        }

        private System.Windows.Controls.Border CreateShellDragCard(string title,
            string description, bool sameFolder,
            System.Windows.Controls.ListBox log, ImageSource image,
            System.Windows.Controls.CheckBox fallbackCheck)
        {
            var card = new System.Windows.Controls.Border
            {
                Background = new LinearGradientBrush(
                    Color.FromArgb(255, 34, 118, 210), Color.FromArgb(255, 16, 64, 138), 45),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 10, 0, 0),
                Child = new System.Windows.Controls.StackPanel
                {
                    Children =
                    {
                        new System.Windows.Controls.TextBlock
                        {
                            Text = title,
                            FontWeight = FontWeights.Bold,
                            Foreground = Brushes.White,
                        },
                        new System.Windows.Controls.TextBlock
                        {
                            Text = description,
                            FontSize = 11,
                            TextWrapping = TextWrapping.Wrap,
                            Foreground = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)),
                            Margin = new Thickness(0, 3, 0, 0),
                        },
                    },
                },
            };

            Point pressPoint = new Point();
            bool armed = false;
            card.MouseLeftButtonDown += (s, e) =>
            {
                pressPoint = e.GetPosition(card);
                armed = true;
                card.CaptureMouse();
            };
            card.MouseLeftButtonUp += (s, e) =>
            {
                armed = false;
                card.ReleaseMouseCapture();
            };
            card.MouseMove += (s, e) =>
            {
                if (!armed || e.LeftButton != MouseButtonState.Pressed) return;
                Point current = e.GetPosition(card);
                if (Math.Abs(current.X - pressPoint.X) < SystemParameters.MinimumHorizontalDragDistance
                    && Math.Abs(current.Y - pressPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
                    return;

                armed = false;
                card.ReleaseMouseCapture();

                string[] files = EnsureShellDragFiles(sameFolder);
                DragDropEffects result = ShellDragSource.DoDragDropFiles(
                    card, files, DragDropEffects.Copy | DragDropEffects.Move,
                    image, new Point(0, image.Height), fallbackCheck.IsChecked == true);
                log.Items.Add((sameFolder ? "[SH 同父] " : "[SH 桌面] ")
                    + "拖出 " + files.Length + " 个文件 → " + result);
            };
            return card;
        }

        // 示例文件：同目录时两文件都在 shared/，跨目录时分别在 left/ 与 right/
        private static string[] EnsureShellDragFiles(bool sameFolder)
        {
            string root = Path.Combine(Path.GetTempPath(), "WinFrameShellDragDemo");
            string dirA = Path.Combine(root, sameFolder ? "shared" : "left");
            string dirB = Path.Combine(root, sameFolder ? "shared" : "right");
            Directory.CreateDirectory(dirA);
            Directory.CreateDirectory(dirB);

            string[] files =
            {
                Path.Combine(dirA, "alpha.txt"),
                Path.Combine(dirB, "beta.txt"),
            };
            for (int i = 0; i < files.Length; i++)
                File.WriteAllText(files[i], "WinFrame Shell 拖放示例文件 " + (i + 1));
            return files;
        }

        // 拖动时跟随光标的位图：半透明渐变圆角卡片（带 alpha，验证
        // Pbgra32 预乘 → 非预乘 Bgra32 的转换路径）
        private static ImageSource CreateShellDragImageSource()
        {
            var group = new DrawingGroup();
            using (DrawingContext dc = group.Open())
            {
                var background = new LinearGradientBrush(
                    Color.FromArgb(238, 33, 118, 208), Color.FromArgb(238, 14, 60, 132), 45);
                var borderPen = new Pen(
                    new SolidColorBrush(Color.FromArgb(210, 255, 255, 255)), 2);
                dc.DrawRoundedRectangle(background, borderPen,
                    new Rect(0, 0, 176, 104), 14, 14);
                dc.DrawText(
                    CreateDragText("WinFrame", new Typeface("Segoe UI Semibold"),
                        24, Brushes.White),
                    new Point(18, 22));
                dc.DrawText(
                    CreateDragText("Shell 拖放图像", new Typeface("Microsoft YaHei"),
                        15, new SolidColorBrush(Color.FromArgb(228, 255, 255, 255))),
                    new Point(18, 62));
            }
            group.Freeze();
            return new DrawingImage(group);
        }

        // net30 只有 6 参构造；net6/net8 用带 pixelsPerDip 的 7 参重载
        private static FormattedText CreateDragText(string text, Typeface typeface,
            double emSize, Brush foreground)
        {
#if NETFRAMEWORK
            return new FormattedText(text, CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, typeface, emSize, foreground);
#else
            return new FormattedText(text, CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, typeface, emSize, foreground, 1.0);
#endif
        }

        // 按滑块值改示例窗标题栏高度：默认模板内 TitleBar 按名字取
        // （x:Name="TitleBar"，Demo 演示用；使用方定制模板走标注不依赖名字）
        private static void ApplyTitleBarHeight(ChromeWindow window, double height)
        {
            window.ApplyTemplate();
            var titleBar = window.Template.FindName("TitleBar", window) as TitleBar;
            if (titleBar != null)
                titleBar.Height = height;
        }

        // 全屏演示接线：InputBinding 挂库命令的标准姿势（命令不带默认
        // 手势，手势归属消费者）——F11 切换、Esc 只出不进；Esc 的
        // CanExecute=IsFullScreen，不在全屏时不吃键（照常走取消语义）
        private static void AttachFullScreenDemo(WindowBase window)
        {
            window.InputBindings.Add(new System.Windows.Input.KeyBinding(
                WindowBase.ToggleFullScreenCommand,
                new System.Windows.Input.KeyGesture(System.Windows.Input.Key.F11)));
            window.InputBindings.Add(new System.Windows.Input.KeyBinding(
                WindowBase.ExitFullScreenCommand,
                new System.Windows.Input.KeyGesture(System.Windows.Input.Key.Escape)));
        }

        // 示例窗独立全屏按钮（IsFullScreen 不随主窗同步——多窗同时全屏互相
        // 遮挡）；全屏时 ChromeWindow 默认模板折叠标题栏、SystemWindow 原生
        // chrome 随样式剥离收起，退出后原位还原
        private static System.Windows.Controls.Button MakeFullScreenButton(WindowBase window)
        {
            var button = new System.Windows.Controls.Button
            {
                Content = "全屏切换（F11，Esc 退出）",
                Padding = new Thickness(12, 4, 12, 4),
                Margin = new Thickness(0, 12, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            button.Click += (s, e) => window.IsFullScreen = !window.IsFullScreen;
            AttachFullScreenDemo(window);
            return button;
        }

        // 按文件名启动 Labs 实验（与 Demo 同目录同 TFM 输出）。
        // arguments 供控制台型实验传参（如 DwmProbe 的时长/重启秒数）。
        // 部分实验仅 net6/net8 档：net30 Demo 同目录没有实验 exe 时向 net6 档探测。
        // Path.Combine 多参重载是 .NET 4 起，net30 须两参嵌套
        private void StartLabs(string exe, string arguments = null)
        {
            try
            {
                string dir = Path.GetDirectoryName(GetType().Assembly.Location) ?? ".";
                string path = Path.Combine(dir, exe);
                if (!File.Exists(path))
                {
                    string net6Dir = Path.Combine(Path.Combine(dir, ".."), "net6.0-windows");
                    string fallback = Path.GetFullPath(Path.Combine(net6Dir, exe));
                    if (File.Exists(fallback)) path = fallback;
                }
                var psi = new System.Diagnostics.ProcessStartInfo(path)
                {
                    UseShellExecute = true,
                    Arguments = arguments ?? string.Empty,
                };
                System.Diagnostics.Process.Start(psi);
            }
            catch (Win32Exception)
            {
                StatusText.Text = "Labs 未构建或不存在";
            }
        }

        // 深浅两套叠层色（最小「应用内主题」示例，完整主题系统不属窗口库）
        private static readonly Brush LightNav = MakeBrush(0xCD, 0xF3, 0xF3, 0xF3);
        private static readonly Brush LightContent = MakeBrush(0xCD, 0xEF, 0xEF, 0xEF);
        private static readonly Brush DarkNav = MakeBrush(0xCC, 0x2B, 0x2B, 0x2B);
        private static readonly Brush DarkContent = MakeBrush(0xCC, 0x23, 0x23, 0x23);
        private static readonly Brush LightText = MakeBrush(0xCC, 0xFF, 0xFF, 0xFF);
        private static readonly Brush DarkText = MakeBrush(0xCC, 0x00, 0x00, 0x00);

        private static Brush MakeBrush(byte a, byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        // StateChanging 演示：主窗与示例窗共用——文本回显与「拦截最大化」
        // （StateChanging 取消）对所有 Demo 窗口生效
        private void OnStateChanging(object sender, StateChangingEventArgs e)
        {
            StateEventText.Text = $"StateChanging: {e.NewState}";
            if (BlockMaximizeCheck.IsChecked == true && e.NewState == WindowState.Maximized)
                e.Cancel = true;
        }

        // 帮助请求回显：Topic=命中点最近 HelpTopic 继承值（未标注为 null）
        private void OnHelpRequested(object sender, HelpRequestedEventArgs e)
        {
            var w = (WindowBase)sender;
            MessageBox.Show(w,
                $"HelpRequested  Topic={e.Topic ?? "（未标注）"}",
                $"{w.Title} 帮助",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        // 示例窗深浅实底（深色底+浅字；浅色走系统色）与玻璃半透明底
        // （材质扩展时透出 Mica/Acrylic 约一半，材质感明显且文字可读）
        private static readonly Brush DarkSampleBackground = MakeBrush(0xFF, 0x20, 0x20, 0x20);
        private static readonly Brush GlassDarkBackground = MakeBrush(0x80, 0x20, 0x20, 0x20);
        private static readonly Brush GlassLightBackground = MakeBrush(0x80, 0xFF, 0xFF, 0xFF);
        private static readonly Brush LightSampleText = MakeBrush(0xFF, 0xE8, 0xE8, 0xE8);

        // 应用主题态（浅/深/跟随系统的当前值）与活着的示例窗：内容主题
        // 由应用主题驱动，DwmUseDarkMode 只影响 Win32（标题栏/边框/系统
        // 菜单），两者互不代劳
        private bool _appDark;
        private readonly System.Collections.Generic.List<WindowBase> _samples
            = new System.Collections.Generic.List<WindowBase>();

        // ── 系统菜单挂载/复位（SystemMenu=接管，null=原生）──

        // 每窗 SystemMenu 暂存（主窗 XAML 的 MainMenu+示例窗代码构建）：
        // 勾选=挂载，取消=置 null（回原生行为）。同批挂/摘保持与主窗
        // 勾选一致
        private readonly System.Collections.Generic.List<
            System.Collections.Generic.KeyValuePair<WindowBase, SystemMenu>>
            _systemMenuSets = new System.Collections.Generic.List<
                System.Collections.Generic.KeyValuePair<WindowBase, SystemMenu>>();

        private void RegisterSystemMenu(WindowBase window, SystemMenu menu)
        {
            _systemMenuSets.Add(
                new System.Collections.Generic.KeyValuePair<WindowBase, SystemMenu>(window, menu));
            window.Closed += (s, e) => _systemMenuSets.RemoveAll(p => p.Key == window);
            if (SystemMenuCheck.IsChecked == true)
                window.SystemMenu = menu;
        }

        private void OnSystemMenuCheck(object sender, RoutedEventArgs e)
        {
            bool enabled = SystemMenuCheck.IsChecked == true;
            SystemMenu = enabled ? MainMenu : null;
            foreach (var pair in _systemMenuSets)
                pair.Key.SystemMenu = enabled ? pair.Value : null;
        }

        // 置顶三方联动（窗口 Topmost/菜单项对勾/界面复选）：菜单项与
        // 界面复选共用入口，切换必经此处=三态恒一致
        private void SyncTopmost(bool topmost)
        {
            Topmost = topmost;
            TopmostMenuItem.IsChecked = topmost;
            TopmostCheck.IsChecked = topmost;
        }

        // 示例窗全量同步主窗：样式/能力 DP OneWay 绑定（主窗即控制台，
        // 主窗改动实时跟随）
        // 默认项检索（演示用：按原生命令找 MainMenu.Items 中的默认项）
        private SystemMenuItem FindSystemMenuItem(SystemMenuCommand command)
        {
            foreach (object entry in MainMenu.Items)
            {
                if (entry is SystemMenuItem item && item.SystemCommand == command)
                    return item;
            }
            return null;
        }

        private void BindSampleFromMain(WindowBase sample)
        {
            DependencyProperty[] dps =
            {
                WindowStyleProperty, ResizeModeProperty, ShowIconProperty,
                ShowTitleProperty, ShowInAltTabProperty, FlowDirectionProperty,
                IsSystemMenuEnabledProperty,
                ShowMinimizeButtonProperty, ShowMaximizeButtonProperty,
                ShowCloseButtonProperty, ShowHelpButtonProperty,
                DwmUseDarkModeProperty, DwmCornerProperty,
                DwmBorderColorProperty, DwmCaptionColorProperty,
                DwmTextColorProperty, DwmBackdropTypeProperty,
                DwmExtendFrameToClientProperty, KeepActiveVisualsProperty,
                UseWpfSystemMenuProperty,
            };
            for (int i = 0; i < dps.Length; i++)
                sample.SetBinding(dps[i], new Binding { Source = this, Path = new PropertyPath(dps[i]) });

            // StateChanging 演示共用：事件文本与「拦截最大化」对示例窗同样生效
            sample.StateChanging += OnStateChanging;
            // 帮助请求演示：示例窗同路由（内容区未标注 → 窗口自身主题 null）
            sample.HelpRequested += OnHelpRequested;

            // 内容主题随应用主题走（ApplyAppTheme 重刷），登记活窗
            _samples.Add(sample);
            sample.Closed += (s2, e2) => _samples.Remove(sample);

            // 消费侧联动（标题栏/边框/系统菜单由库随 DwmUseDarkMode 绑定值切）：
            // 窗口底色/文字随应用主题与材质扩展态跟随；示例窗关闭时退订
            DependencyProperty[] tracked =
            {
                DwmExtendFrameToClientProperty,
                DwmBackdropTypeProperty,
            };
            for (int i = 0; i < tracked.Length; i++)
            {
                var desc = DependencyPropertyDescriptor.FromProperty(tracked[i], typeof(WindowBase));
                EventHandler handler = (s2, e2) => ApplySampleTheme(sample);
                desc.AddValueChanged(this, handler);
                sample.Closed += (s2, e2) => desc.RemoveValueChanged(this, handler);
            }
            ApplySampleTheme(sample);
        }

        // 隐藏/捕获保护演示统一出口：主窗开关作用于全部活示例窗；新建
        // 示例窗在 BindSampleFromMain 后取当前开关值（ApplyHideDemoState）
        private void ApplyHideDemoToSamples()
        {
            for (int i = 0; i < _samples.Count; i++)
                ApplyHideDemoState(_samples[i]);
        }

        private void ApplyHideDemoState(WindowBase sample)
        {
            sample.IsDwmCloaked = HideCloakCheck.IsChecked == true;
            sample.CaptureProtection = CaptureProtectionBox.SelectedItem is CaptureProtectionMode mode
                ? mode
                : CaptureProtectionMode.None;
        }

        private void ApplySampleTheme(WindowBase sample)
        {
            bool dark = _appDark;
            // 半透明底只在玻璃帧扩展进客户区（材质档+扩展）时有意义：
            // 透出 DWM 材质；非玻璃客户区的半透明与黑混合发暗，保持实底
            bool wantsMaterial = DwmBackdropType != DwmBackdrop.Auto
                && DwmBackdropType != DwmBackdrop.None;
            bool glass = DwmExtendFrameToClient && wantsMaterial;
            sample.Background = dark
                ? (glass ? GlassDarkBackground : DarkSampleBackground)
                : (glass ? GlassLightBackground : SystemColors.WindowBrush);
            sample.Foreground = dark ? LightSampleText : SystemColors.ControlTextBrush;
        }

        private void OnSystemThemeChanged(bool isDark) => ApplyAppTheme(isDark);

        private void DetachFollow() => SystemThemeWatcher.IsDarkChanged -= OnSystemThemeChanged;

        // ── 应用主题三态（浅/深/跟随）：菜单项↔界面 Radio 双向联动 ──

        // 当前模式（light/dark/follow）与勾选同步重入闸：程序设 Radio
        // IsChecked 会触发 Checked 进 SelectTheme，同步期间挡掉
        private string _appThemeMode = "light";
        private bool _syncingThemeSelection;

        /// <summary>主题模式统一入口：菜单项 Command 与 Radio.Checked 共用。</summary>
        private void SelectTheme(string mode)
        {
            if (_syncingThemeSelection)
                return;
            _appThemeMode = mode;
            if (mode == "follow")
            {
                SystemThemeWatcher.IsDarkChanged += OnSystemThemeChanged;
                ApplyAppTheme(SystemThemeWatcher.IsDark);
            }
            else
            {
                DetachFollow();
                ApplyAppTheme(mode == "dark");
            }
            SyncThemeSelection();
        }

        // 勾选态收敛：三菜单项（圆点）↔三 Radio 双向一致。跟随态选中项
        // 跟模式走——dark 值随系统变但选中保持「跟随系统」
        private void SyncThemeSelection()
        {
            _syncingThemeSelection = true;
            ThemeLightRadio.IsChecked = _appThemeMode == "light";
            ThemeDarkRadio.IsChecked = _appThemeMode == "dark";
            ThemeFollowRadio.IsChecked = _appThemeMode == "follow";
            ThemeLightItem.IsChecked = _appThemeMode == "light";
            ThemeDarkItem.IsChecked = _appThemeMode == "dark";
            ThemeFollowItem.IsChecked = _appThemeMode == "follow";
            _syncingThemeSelection = false;
        }

        // 应用主题 → 窗口（DwmUseDarkMode 一体开关）+ 应用内叠层色 +
        // 示例窗内容主题。Border 无 Foreground 属性，文字前景用
        // TextElement 附加属性全树继承。勾选态不在此管（SelectTheme →
        // SyncThemeSelection 收敛，跟随态 dark 值变不动选中）
        private void ApplyAppTheme(bool dark)
        {
            _appDark = dark;
            DarkModeCheck.IsChecked = dark; // 程序设 IsChecked 不触发 Click，DwmUseDarkMode 显式设
            DwmUseDarkMode = dark;
            NavCard.Background = dark ? DarkNav : LightNav;
            ContentCard.Background = dark ? DarkContent : LightContent;
            System.Windows.Documents.TextElement.SetForeground(ContentCard, dark ? LightText : DarkText);
            for (int i = 0; i < _samples.Count; i++)
                ApplySampleTheme(_samples[i]);
        }

        // 扩展开关应用：勾选 = 玻璃帧扩至全窗 + 背景透明（透出材质的两条件，
        // 背景属消费者决策故由 Demo 联动）；取消 = 仅标题栏材质，还原窗口底色
        private void ApplyExtendState()
        {
            bool extend = ExtendBackdropCheck.IsChecked == true;
            DwmExtendFrameToClient = extend;
            Background = extend ? Brushes.Transparent : SystemColors.WindowBrush;
        }

        // 菜单扩展项命令包装（演示用；库内 RelayCommand 不出库）
        private sealed class DelegateCommand : System.Windows.Input.ICommand
        {
            // net30 无无参 Action：命名委托替代
            public delegate void ExecuteCallback();

            private readonly ExecuteCallback _execute;

            public DelegateCommand(ExecuteCallback execute) { _execute = execute; }

            public event EventHandler CanExecuteChanged { add { } remove { } }

            public bool CanExecute(object parameter) => true;

            public void Execute(object parameter) => _execute();
        }
    }
}