using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinFrame.Interop;
using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>自定义标题栏按钮支持：命中分发、NC 交互、三键命令、字形渲染。</summary>
    public class TitleBarTests
    {
        // 标题栏图标字体字形（见 Themes/Generic.xaml）：最小化 U+F02B7（SMP
        // 私用区，代理对）/ 最大化 U+F533 / 还原 U+EB95 / 关闭 U+F369。
        // C# 源必须用转义序列（字面不可见字符会被工具链写坏编码）。
        private const string MinimizeGlyph = "\U000F02B7";
        private const string MaximizeGlyph = "\U0000F533";
        private const string RestoreGlyph = "\U0000EB95";
        private const string CloseGlyph = "\U0000F369";

        [Fact]
        public void Hit_test_annotation_inherits_to_children()
        {
            StaTestRunner.Run(() =>
            {
                var panel = new System.Windows.Controls.StackPanel();
                ChromeWindow.SetHitTest(panel, HitTestCode.Caption);
                var child = new System.Windows.Controls.Border();
                panel.Children.Add(child);
                Assert.Equal(HitTestCode.Caption, ChromeWindow.GetHitTest(child));

                // 未标注默认 Client（客户区路由）
                Assert.Equal(HitTestCode.Client,
                    ChromeWindow.GetHitTest(new System.Windows.Controls.Border()));
            });
        }

        [Fact]
        public void Resize_hit_test_rect_compare()
        {
            // 纯矩形比较：inner 嵌在 outer 里的带区命中
            var outer = new RECT { left = 0, top = 0, right = 100, bottom = 80 };
            var inner = new RECT { left = 8, top = 8, right = 92, bottom = 72 };
            Assert.Equal(HitTestCode.Left, ChromeWindow.GetResizeHitTest(2, 40, outer, inner));
            Assert.Equal(HitTestCode.Right, ChromeWindow.GetResizeHitTest(96, 40, outer, inner));
            Assert.Equal(HitTestCode.Top, ChromeWindow.GetResizeHitTest(50, 2, outer, inner));
            Assert.Equal(HitTestCode.Bottom, ChromeWindow.GetResizeHitTest(50, 76, outer, inner));
            Assert.Equal(HitTestCode.TopLeft, ChromeWindow.GetResizeHitTest(2, 2, outer, inner));
            Assert.Equal(HitTestCode.BottomRight, ChromeWindow.GetResizeHitTest(96, 76, outer, inner));
            Assert.Equal(HitTestCode.Nowhere, ChromeWindow.GetResizeHitTest(50, 40, outer, inner));
        }

        [Fact]
        public void Nc_hit_test_dispatches_title_bar_roles()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var minimize = FindVisual<TitleBarButton>(window, b => ChromeWindow.GetHitTest(b) == HitTestCode.Minimize);
                    Assert.NotNull(minimize);

                    // 三键：按钮中心命中对应 HT 码
                    Point minCenter = minimize.PointToScreen(
                        new Point(minimize.ActualWidth / 2, minimize.ActualHeight / 2));
                    Assert.Equal((int)HitTestCode.Minimize, HitTest(window, minCenter));

                    // 标题栏非标注区默认 Caption（可拖拽）
                    var titleBar = FindVisual<TitleBar>(window, null);
                    Assert.NotNull(titleBar);
                    Point captionPoint = titleBar.PointToScreen(new Point(150, titleBar.ActualHeight / 2));
                    Assert.Equal((int)HitTestCode.Caption, HitTest(window, captionPoint));

                    // 内容区 HTCLIENT
                    Point clientPoint = window.PointToScreen(new Point(200, 180));
                    Assert.Equal((int)HitTestCode.Client, HitTest(window, clientPoint));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Top_edge_resize_band_compensates_zero_anchor()
        {
            // Win11 顶锚 0px（无 NC 顶带）：补偿带自窗口顶向下延伸一个边框厚，
            // 顶边仍可 resize（三键上方除外）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    if (!OsInfo.IsWin11OrNewer) return; // Win10 顶锚 1px，补偿带差异待实测

                    NativeMethods.GetWindowRect(window.Handle, out RECT wr);
                    // 靠左的顶边点（避开三键/角区）：补偿带判 HTTOP
                    Point topPoint = new Point(wr.left + 120, wr.top + 1);
                    Assert.Equal((int)HitTestCode.Top, HitTest(window, topPoint));
                    // 角区斜向
                    Point cornerPoint = new Point(wr.left + 1, wr.top + 1);
                    Assert.Equal((int)HitTestCode.TopLeft, HitTest(window, cornerPoint));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Resize_grip_hits_bottom_right_when_visible()
        {
            // CanResizeWithGrip：原生 ResizeGrip 可见、命中=右下角 resize
            //（方向码标注透传），紧邻手柄的客户区不受影响
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow
                {
                    Width = 400,
                    Height = 260,
                    ResizeMode = ResizeMode.CanResizeWithGrip,
                };
                window.Show();
                try
                {
                    var grip = FindVisual<ResizeGrip>(window, null);
                    Assert.NotNull(grip);
                    Assert.Equal(Visibility.Visible, grip.Visibility);

                    // 手柄中心：NC 命中=右下角 resize
                    Point center = grip.PointToScreen(
                        new Point(grip.ActualWidth / 2, grip.ActualHeight / 2));
                    Assert.Equal((int)HitTestCode.BottomRight, HitTest(window, center));

                    // 紧邻手柄内侧的客户区仍是 HTCLIENT
                    Point inside = window.PointToScreen(new Point(360, 220));
                    Assert.Equal((int)HitTestCode.Client, HitTest(window, inside));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Resize_grip_hidden_by_default()
        {
            // 默认 CanResize：手柄隐藏（边缘 resize 由热区承担）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    Assert.Null(FindVisual<ResizeGrip>(window, g => g.IsVisible));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Resize_grip_hidden_when_maximized()
        {
            // 最大化不可 resize：手柄隐藏
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow
                {
                    Width = 400,
                    Height = 260,
                    ResizeMode = ResizeMode.CanResizeWithGrip,
                };
                window.Show();
                try
                {
                    window.WindowState = WindowState.Maximized;
                    Assert.Null(FindVisual<ResizeGrip>(window, g => g.IsVisible));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Caption_buttons_execute_commands()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    // 最小化
                    ClickCaptionButton(window, HitTestCode.Minimize);
                    Assert.Equal(WindowState.Minimized, window.WindowState);
                    window.WindowState = WindowState.Normal;

                    // 最大化 → 还原
                    ClickCaptionButton(window, HitTestCode.Maximize);
                    Assert.Equal(WindowState.Maximized, window.WindowState);
                    ClickCaptionButton(window, HitTestCode.Maximize);
                    Assert.Equal(WindowState.Normal, window.WindowState);

                    // 关闭：Close 在消息处理中被延迟销毁，断言同步触发的 Closing
                    bool closing = false;
                    window.Closing += (s2, e2) => closing = true;
                    ClickCaptionButton(window, HitTestCode.Close);
                    Assert.True(closing);
                }
                finally
                {
                    if (window.IsLoaded) window.Close();
                }
            });
        }

        [Fact]
        public void Caption_button_path_fires_state_changing()
        {
            // 三键走系统命令管线（与原生标题栏按钮/系统菜单同路径）：
            // StateChanging 事前触发且 Cancel 可阻止
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    bool fired = false;
                    window.StateChanging += (s2, e2) =>
                    {
                        fired = true;
                        e2.Cancel = true;
                    };
                    ClickCaptionButton(window, HitTestCode.Maximize);
                    Assert.True(fired);
                    Assert.Equal(WindowState.Normal, window.WindowState);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Caption_double_click_toggles_maximize()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    SendMessage(window, NativeConstants.WM_NCLBUTTONDBLCLK, (int)HitTestCode.Caption);
                    Assert.Equal(WindowState.Maximized, window.WindowState);
                    SendMessage(window, NativeConstants.WM_NCLBUTTONDBLCLK, (int)HitTestCode.Caption);
                    Assert.Equal(WindowState.Normal, window.WindowState);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Button_double_click_executes_button_command()
        {
            // 三键 DBLCLK 是系统对快速连点第二击的合成（第一击的 DOWN/UP
            // 已执行过一次命令）：第二击必须执行，否则「点最大化后再点
            // 还原」会被吞掉、表现为没反应
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    SendMessage(window, NativeConstants.WM_NCLBUTTONDBLCLK,
                        (int)HitTestCode.Maximize);
                    Assert.Equal(WindowState.Maximized, window.WindowState);
                    SendMessage(window, NativeConstants.WM_NCLBUTTONDBLCLK,
                        (int)HitTestCode.Maximize);
                    Assert.Equal(WindowState.Normal, window.WindowState);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Nc_hover_pressed_written_back()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var minimize = FindVisual<TitleBarButton>(window,
                        b => ChromeWindow.GetHitTest(b) == HitTestCode.Minimize);
                    Assert.NotNull(minimize);

                    // 命中按钮 → hover 回写
                    Point minCenter = minimize.PointToScreen(
                        new Point(minimize.ActualWidth / 2, minimize.ActualHeight / 2));
                    NcMouseMove(window, minCenter);
                    Assert.True(ChromeWindow.GetIsNonClientHovered(minimize));

                    // 按下回写 pressed；DOWN 不执行命令（释放才执行）
                    SendMessage(window, NativeConstants.WM_NCLBUTTONDOWN, (int)HitTestCode.Minimize);
                    Assert.True(ChromeWindow.GetIsNonClientPressed(minimize));
                    Assert.Equal(WindowState.Normal, window.WindowState);
                    // 抬起执行命令并清除 pressed
                    SendMessage(window, NativeConstants.WM_NCLBUTTONUP, (int)HitTestCode.Minimize);
                    Assert.False(ChromeWindow.GetIsNonClientPressed(minimize));
                    Assert.Equal(WindowState.Minimized, window.WindowState);
                    window.WindowState = WindowState.Normal;
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Release_on_different_button_does_not_execute()
        {
            // 释放与按下不同键=取消（原生按钮语义）：按下最大化拖到关闭上
            // 释放，不执行任一命令、pressed 归属清除
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var maxButton = FindVisual<TitleBarButton>(window,
                        b => ChromeWindow.GetHitTest(b) == HitTestCode.Maximize);
                    Assert.NotNull(maxButton);

                    SendMessage(window, NativeConstants.WM_NCLBUTTONDOWN, (int)HitTestCode.Maximize);
                    Assert.True(ChromeWindow.GetIsNonClientPressed(maxButton));
                    SendMessage(window, NativeConstants.WM_NCLBUTTONUP, (int)HitTestCode.Close);
                    Assert.Equal(WindowState.Normal, window.WindowState);
                    Assert.True(window.IsLoaded); // 未关窗
                    Assert.False(ChromeWindow.GetIsNonClientPressed(maxButton));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Release_on_non_button_cancels()
        {
            // 按下拖到拖拽区释放=取消
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var minimize = FindVisual<TitleBarButton>(window,
                        b => ChromeWindow.GetHitTest(b) == HitTestCode.Minimize);
                    Assert.NotNull(minimize);

                    SendMessage(window, NativeConstants.WM_NCLBUTTONDOWN, (int)HitTestCode.Minimize);
                    SendMessage(window, NativeConstants.WM_NCLBUTTONUP, (int)HitTestCode.Caption);
                    Assert.Equal(WindowState.Normal, window.WindowState);
                    Assert.False(ChromeWindow.GetIsNonClientPressed(minimize));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Captured_release_executes_same_key()
        {
            // SetCapture 后释放以 WM_LBUTTONUP 进来（NC 族停发）：释放点
            // 重查命中，同键执行命令
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var minimize = FindVisual<TitleBarButton>(window,
                        b => ChromeWindow.GetHitTest(b) == HitTestCode.Minimize);
                    Assert.NotNull(minimize);
                    Point minCenter = minimize.PointToScreen(
                        new Point(minimize.ActualWidth / 2, minimize.ActualHeight / 2));

                    SendMessage(window, NativeConstants.WM_NCLBUTTONDOWN, (int)HitTestCode.Minimize);
                    SendMessage(window, NativeConstants.WM_LBUTTONUP, 0, ClientLParam(window, minCenter));
                    Assert.Equal(WindowState.Minimized, window.WindowState);
                    Assert.False(ChromeWindow.GetIsNonClientPressed(minimize));
                    window.WindowState = WindowState.Normal;
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Captured_release_on_other_point_cancels()
        {
            // 捕获期释放在非按钮点（客户区/窗外）=取消
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var minimize = FindVisual<TitleBarButton>(window,
                        b => ChromeWindow.GetHitTest(b) == HitTestCode.Minimize);
                    Assert.NotNull(minimize);

                    SendMessage(window, NativeConstants.WM_NCLBUTTONDOWN, (int)HitTestCode.Minimize);
                    Point contentCenter = window.PointToScreen(
                        new Point(window.Width / 2, window.Height / 2));
                    SendMessage(window, NativeConstants.WM_LBUTTONUP, 0,
                        ClientLParam(window, contentCenter));
                    Assert.Equal(WindowState.Normal, window.WindowState);
                    Assert.False(ChromeWindow.GetIsNonClientPressed(minimize));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Drag_between_buttons_switches_hover()
        {
            // 捕获期拖动：hover 跟随光标（按住最大化拖到关闭上关闭键高亮）、
            // pressed 视觉拖出即弹起（归属保留到释放判定）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var maxButton = FindVisual<TitleBarButton>(window,
                        b => ChromeWindow.GetHitTest(b) == HitTestCode.Maximize);
                    var closeButton = FindVisual<TitleBarButton>(window,
                        b => ChromeWindow.GetHitTest(b) == HitTestCode.Close);
                    Assert.NotNull(maxButton);
                    Assert.NotNull(closeButton);
                    Point closeCenter = closeButton.PointToScreen(
                        new Point(closeButton.ActualWidth / 2, closeButton.ActualHeight / 2));

                    SendMessage(window, NativeConstants.WM_NCLBUTTONDOWN, (int)HitTestCode.Maximize);
                    SendMessage(window, NativeConstants.WM_MOUSEMOVE, 0,
                        ClientLParam(window, closeCenter));
                    Assert.True(ChromeWindow.GetIsNonClientHovered(closeButton));
                    Assert.False(ChromeWindow.GetIsNonClientHovered(maxButton));
                    Assert.False(ChromeWindow.GetIsNonClientPressed(maxButton));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Nc_mouse_leave_ignored_while_cursor_on_button()
        {
            // NCMOUSELEAVE 误报复查（消费侧实测：ToolTip 显示时按下左键
            // 会误发 leave 而鼠标未离开按钮）：光标仍命中三键则忽略；
            // 真离开才清 hover/pressed
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var minimize = FindVisual<TitleBarButton>(window,
                        b => ChromeWindow.GetHitTest(b) == HitTestCode.Minimize);
                    Assert.NotNull(minimize);
                    Point minCenter = minimize.PointToScreen(
                        new Point(minimize.ActualWidth / 2, minimize.ActualHeight / 2));
                    NcMouseMove(window, minCenter);
                    Assert.True(ChromeWindow.GetIsNonClientHovered(minimize));

                    var saved = new POINT();
                    GetCursorPos(out saved);
                    try
                    {
                        // 光标停在按钮上注入 leave=误报场景
                        SetCursorPos((int)minCenter.X, (int)minCenter.Y);
                        SendMessage(window, NativeConstants.WM_NCMOUSELEAVE, 0);
                        Assert.True(ChromeWindow.GetIsNonClientHovered(minimize));

                        // 光标在客户区（非三键）注入 leave=真离开
                        Point contentCenter = window.PointToScreen(
                            new Point(window.Width / 2, window.Height / 2));
                        SetCursorPos((int)contentCenter.X, (int)contentCenter.Y);
                        SendMessage(window, NativeConstants.WM_NCMOUSELEAVE, 0);
                        Assert.False(ChromeWindow.GetIsNonClientHovered(minimize));
                    }
                    finally
                    {
                        SetCursorPos(saved.X, saved.Y);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Title_bar_present_in_default_template()
        {
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260, Title = "TB" };
                window.Show();
                try
                {
                    var titleBar = FindVisual<TitleBar>(window, null);
                    Assert.NotNull(titleBar);
                    // 中区内容槽默认绑定窗口 Title
                    Assert.Equal("TB", titleBar.Content);
                    // 四键含默认隐藏的帮助键（ShowHelpButton 驱动）
                    Assert.Equal(4, CountCaptionButtons(window));
                    // 最大化键是普通按钮（原生标题栏按钮无 Toggle 语义）
                    Assert.NotNull(FindVisual<TitleBarButton>(window,
                        b => ChromeWindow.GetHitTest(b) == HitTestCode.Maximize));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Title_bar_content_client_annotation_routes_to_client()
        {
            // 中区自定义交互控件标 Client：命中走客户区路由（收得到
            // 点击），不落入 Caption 拖拽语义
            StaTestRunner.Run(() =>
            {
                var button = new TitleBarButton { Width = 48, Content = "H" };
                ChromeWindow.SetHitTest(button, HitTestCode.Client);
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    // TitleBar 在窗口模板里，Show 后经视觉树设中区内容
                    FindVisual<TitleBar>(window, null).Content = button;
                    button.UpdateLayout();
                    Assert.True(button.ActualWidth > 0);

                    Point center = button.PointToScreen(
                        new Point(button.ActualWidth / 2, button.ActualHeight / 2));
                    Assert.Equal((int)HitTestCode.Client, HitTest(window, center));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Title_bar_glyphs_render_with_icon_font()
        {
            // 三键字形经标题栏图标字体渲染：字体资源可加载、字形真实出像素
            //（最小化字形在 SMP 私用区，代理对渲染是实测关注点）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var glyph = FindVisual<TextBlock>(window, t => t.Text == MinimizeGlyph);
                    Assert.NotNull(glyph);
                    Assert.Contains("FluentSystemIcons-Regular", glyph.FontFamily.FamilyNames.Values);

                    // 渲染字形到位图：非全透明即字形存在且文本管线出图
                    var ft = new FormattedText(glyph.Text, CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight,
                        new Typeface(glyph.FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                        glyph.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(glyph).PixelsPerDip);
                    var dv = new DrawingVisual();
                    using (DrawingContext dc = dv.RenderOpen())
                    {
                        dc.DrawText(ft, new Point(0, 0));
                    }
                    var bmp = new RenderTargetBitmap(48, 48, 96, 96, PixelFormats.Pbgra32);
                    bmp.Render(dv);
                    var pixels = new byte[48 * 48 * 4];
                    bmp.CopyPixels(pixels, 48 * 4, 0);
                    bool anyInk = false;
                    for (int i = 3; i < pixels.Length; i += 4)
                    {
                        if (pixels[i] != 0) { anyInk = true; break; }
                    }
                    Assert.True(anyInk);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Maximize_glyph_tracks_window_state()
        {
            // 最大化键字形跟随窗口状态（普通 TitleBarButton，无 IsChecked/
            // Toggle 语义——原生标题栏按钮同款）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var max = FindVisual<TitleBarButton>(window,
                        b => ChromeWindow.GetHitTest(b) == HitTestCode.Maximize);
                    Assert.NotNull(max);
                    Assert.Equal(MaximizeGlyph, GlyphText(max));

                    window.WindowState = WindowState.Maximized;
                    Assert.Equal(RestoreGlyph, GlyphText(max));

                    window.WindowState = WindowState.Normal;
                    Assert.Equal(MaximizeGlyph, GlyphText(max));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Tool_window_hides_min_max_buttons()
        {
            // ToolWindow（工具窗口）：原生语义只有关闭键
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260, WindowStyle = WindowStyle.ToolWindow };
                window.Show();
                try
                {
                    var min = FindVisual<TitleBarButton>(window, b => ChromeWindow.GetHitTest(b) == HitTestCode.Minimize);
                    var max = FindVisual<TitleBarButton>(window, b => ChromeWindow.GetHitTest(b) == HitTestCode.Maximize);
                    var close = FindVisual<TitleBarButton>(window, b => ChromeWindow.GetHitTest(b) == HitTestCode.Close);
                    Assert.Equal(Visibility.Collapsed, min.Visibility);
                    Assert.Equal(Visibility.Collapsed, max.Visibility);
                    Assert.Equal(Visibility.Visible, close.Visibility);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Title_keeps_left_inset_without_icon()
        {
            // 图标塌掉（ShowIcon=false）时标题仍保持 8 左内距（WPF 逻辑坐标，
            // DPI 无关）。塌陷语义=ShowIcon 驱动——Icon 为空时显示原生解析
            // 图标（EffectiveIcon 兜底），不再塌
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260, Title = "Inset", ShowIcon = false };
                window.Show();
                try
                {
                    var title = FindVisual<TextBlock>(window, t => t.Text == "Inset");
                    Assert.NotNull(title);
                    Assert.Equal(8, title.TranslatePoint(new Point(0, 0), window).X, 3);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Window_style_none_hides_title_bar()
        {
            // WindowStyle.None：无 chrome 语义，整个标题栏隐藏
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260, WindowStyle = WindowStyle.None };
                window.Show();
                try
                {
                    var titleBar = FindVisual<TitleBar>(window, null);
                    Assert.NotNull(titleBar);
                    Assert.Equal(Visibility.Collapsed, titleBar.Visibility);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Inactive_window_darkens_translucent_background_and_greys_foreground()
        {
            // 默认背景两态都是半透明黑叠加：激活 #0D0B0B0C（白底≈原生
            // #F3F3F3，与客户区分开，材质仍透出），失活加深到 #140B0B0C
            // （原生实测两态同色，加深是让状态可见的库增强）。失活态同时
            // 断言前景灰，证明失活 DataTrigger 生效。
            // ShowActivated=false 的窗口 IsActive 恒 false，稳定进入失活态
            // （不依赖前台窗口/激活锁定，避开 flaky）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow
                {
                    Width = 400,
                    Height = 260,
                    ShowActivated = false,
                };
                window.Show();
                try
                {
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                        () => { }, System.Windows.Threading.DispatcherPriority.Loaded);
                    var titleBar = FindVisual<TitleBar>(window, null);
                    Assert.NotNull(titleBar);
                    Assert.False(window.IsActive);
                    // 失活背景：TitleBar.InactiveBackground=#140B0B0C
                    var background = titleBar.Background as SolidColorBrush;
                    Assert.NotNull(background);
                    Assert.Equal(Color.FromArgb(0x14, 0x0B, 0x0B, 0x0C), background.Color);
                    // 失活前景：TitleBar.InactiveForeground=#730B0B0C
                    var foreground = titleBar.Foreground as SolidColorBrush;
                    Assert.NotNull(foreground);
                    Assert.Equal(Color.FromArgb(0x73, 0x0B, 0x0B, 0x0C), foreground.Color);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Title_bar_colors_decoupled_from_dark_mode()
        {
            // 标题栏色彩与 DwmUseDarkMode 完全解耦：库不写窗口 Resources
            // （token 默认值在主题字典，由样式内 DynamicResource 消费；
            // 深色主题由使用方自行覆盖，主题字典键不在运行时查找链上）
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    Assert.False(window.Resources.Contains("TitleBar.Foreground"));
                    Assert.False(window.Resources.Contains("TitleBar.Background"));

                    window.DwmUseDarkMode = true;
                    Assert.False(window.Resources.Contains("TitleBar.Foreground"));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Nc_hover_pressed_triggers_apply_token_background()
        {
            // hover/pressed 回写经样式触发器落到背景（token 在主题字典内
            // 经 StaticResource 解析期绑定——DynamicResource 不进运行时
            // 资源链，解析不到，视觉反馈链路以此锁定）
            StaTestRunner.Run(() =>
            {
                var button = new TitleBarButton { Width = 100, Height = 32 };
                var window = new ChromeWindow { Width = 400, Height = 260, Content = button };
                window.Show();
                try
                {
                    button.SetValue(ChromeWindow.IsNonClientHoveredKey, true);
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                        () => { }, System.Windows.Threading.DispatcherPriority.Loaded);
                    var hover = button.Background as SolidColorBrush;
                    Assert.NotNull(hover);
                    Assert.Equal(Color.FromArgb(0x1A, 0x0B, 0x0B, 0x0C), hover.Color);

                    button.SetValue(ChromeWindow.IsNonClientPressedKey, true);
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                        () => { }, System.Windows.Threading.DispatcherPriority.Loaded);
                    var pressed = button.Background as SolidColorBrush;
                    Assert.NotNull(pressed);
                    Assert.Equal(Color.FromArgb(0x33, 0x0B, 0x0B, 0x0C), pressed.Color);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Default_style_tokens_apply_foreground()
        {
            // 普通 Setter 的 token 前景（TitleBar.Foreground=#0B0B0C，
            // Button 默认前景纯黑 #000000，可分辨）
            StaTestRunner.Run(() =>
            {
                var button = new TitleBarButton { Width = 100, Height = 32 };
                var window = new ChromeWindow { Width = 400, Height = 260, Content = button };
                window.Show();
                try
                {
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                        () => { }, System.Windows.Threading.DispatcherPriority.Loaded);
                    var fg = button.Foreground as SolidColorBrush;
                    Assert.NotNull(fg);
                    Assert.Equal(Color.FromRgb(0x0B, 0x0B, 0x0C), fg.Color);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Implicit_style_merges_with_theme_style()
        {
            // 使用方隐式 Style 只覆盖所设属性，theme style 其余 Setter/模板
            // 保留（合并而非整替换）——轻覆盖定制路径的契约
            StaTestRunner.Run(() =>
            {
                var button = new TitleBarButton();
                var style = new Style(typeof(TitleBarButton));
                style.Setters.Add(new Setter(
                    System.Windows.Controls.Control.ForegroundProperty, Brushes.Green));
                var window = new ChromeWindow
                {
                    Width = 400,
                    Height = 260,
                    Content = button,
                };
                window.Resources[typeof(TitleBarButton)] = style;
                window.Show();
                try
                {
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                        () => { }, System.Windows.Threading.DispatcherPriority.Loaded);
                    Assert.Equal(Brushes.Green, button.Foreground);
                    // theme Setter Width=48 保留（隐式 Style 未设则回落）
                    Assert.Equal(48, button.Width);
                    Assert.NotNull(button.Template);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Nc_mouse_leave_switches_hover_when_cursor_moved_to_other_button()
        {
            // Snap 浮窗弹出期间系统不派发 NCHITTEST（输入被浮窗接管）：
            // 光标从最大化移到关闭后，hover 只能靠 NCMOUSELEAVE 复查切换。
            // 原实现复查命中就只保留旧 hover——最大化保持高亮、关闭不变色
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var maximize = FindVisual<TitleBarButton>(window,
                        b => ChromeWindow.GetHitTest(b) == HitTestCode.Maximize);
                    var close = FindVisual<TitleBarButton>(window,
                        b => ChromeWindow.GetHitTest(b) == HitTestCode.Close);
                    Assert.NotNull(maximize);
                    Assert.NotNull(close);
                    Point maxCenter = maximize.PointToScreen(
                        new Point(maximize.ActualWidth / 2, maximize.ActualHeight / 2));
                    Point closeCenter = close.PointToScreen(
                        new Point(close.ActualWidth / 2, close.ActualHeight / 2));
                    NcMouseMove(window, maxCenter);
                    Assert.True(ChromeWindow.GetIsNonClientHovered(maximize));

                    var saved = new POINT();
                    GetCursorPos(out saved);
                    try
                    {
                        SetCursorPos((int)closeCenter.X, (int)closeCenter.Y);
                        SendMessage(window, NativeConstants.WM_NCMOUSELEAVE, 0);
                        Assert.False(ChromeWindow.GetIsNonClientHovered(maximize));
                        Assert.True(ChromeWindow.GetIsNonClientHovered(close));
                    }
                    finally
                    {
                        SetCursorPos(saved.X, saved.Y);
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Nc_mouse_move_updates_hover()
        {
            // 系统在标题栏区域每帧发 NCMOUSEMOVE（Snap 浮窗接管 NCHITTEST
            // 期间也到）：hover 与 TME_LEAVE 跟踪由它维持，不依赖 NCHITTEST
            StaTestRunner.Run(() =>
            {
                var window = new ChromeWindow { Width = 400, Height = 260 };
                window.Show();
                try
                {
                    var maximize = FindVisual<TitleBarButton>(window,
                        b => ChromeWindow.GetHitTest(b) == HitTestCode.Maximize);
                    var close = FindVisual<TitleBarButton>(window,
                        b => ChromeWindow.GetHitTest(b) == HitTestCode.Close);
                    Assert.NotNull(maximize);
                    Assert.NotNull(close);
                    Point maxCenter = maximize.PointToScreen(
                        new Point(maximize.ActualWidth / 2, maximize.ActualHeight / 2));
                    Point closeCenter = close.PointToScreen(
                        new Point(close.ActualWidth / 2, close.ActualHeight / 2));
                    NcMouseMove(window, maxCenter);
                    Assert.True(ChromeWindow.GetIsNonClientHovered(maximize));

                    NativeMethods.SendMessage(window.Handle,
                        NativeConstants.WM_NCMOUSEMOVE, 0,
                        NativeMethods.MakeLParam(
                            (int)closeCenter.X, (int)closeCenter.Y));
                    Assert.False(ChromeWindow.GetIsNonClientHovered(maximize));
                    Assert.True(ChromeWindow.GetIsNonClientHovered(close));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void Nc_hover_refreshes_on_show_without_activation()
        {
            // ShowActivated=false：OnActivated 不来；窗口出现在光标下
            //（最大化按钮在光标上、鼠标未移动）时初始 hover 仍要建立
            StaTestRunner.Run(() =>
            {
                var probe = new ChromeWindow
                {
                    Width = 400,
                    Height = 260,
                    Left = 200,
                    Top = 200,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                };
                probe.Show();
                probe.UpdateLayout();
                var probeMax = FindVisual<TitleBarButton>(probe,
                    b => ChromeWindow.GetHitTest(b) == HitTestCode.Maximize);
                Assert.NotNull(probeMax);
                Point target = probeMax.PointToScreen(
                    new Point(probeMax.ActualWidth / 2, probeMax.ActualHeight / 2));
                probe.Close();

                var saved = new POINT();
                GetCursorPos(out saved);
                try
                {
                    SetCursorPos((int)target.X, (int)target.Y);
                    var window = new ChromeWindow
                    {
                        Width = 400,
                        Height = 260,
                        Left = 200,
                        Top = 200,
                        ShowActivated = false,
                        WindowStartupLocation = WindowStartupLocation.Manual,
                    };
                    window.Show();
                    try
                    {
                        window.Dispatcher.Invoke(
                            () => { },
                            System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        window.UpdateLayout();
                        var maximize = FindVisual<TitleBarButton>(window,
                            b => ChromeWindow.GetHitTest(b) == HitTestCode.Maximize);
                        Assert.NotNull(maximize);
                        Assert.True(
                            ChromeWindow.GetIsNonClientHovered(maximize),
                            "ShowActivated=false 时初始 hover 也应建立");
                    }
                    finally
                    {
                        window.Close();
                    }
                }
                finally
                {
                    SetCursorPos(saved.X, saved.Y);
                }
            });
        }

        [Fact]
        public void Client_area_annotation_added_after_show_takes_effect()
        {
            // 标注写在树外（缓存已按版本建出空数组），随后挂入树没有新的
            // DP 写入：靠 Loaded 再失效一次，缓存重建后方向码才能命中
            StaTestRunner.Run(() =>
            {
                var panel = new Grid();
                var window = new ChromeWindow
                {
                    Width = 400,
                    Height = 260,
                    Content = panel,
                };
                var grip = new Border
                {
                    Width = 40,
                    Height = 40,
                    Background = Brushes.Gray,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                };
                ChromeWindow.SetHitTest(grip, HitTestCode.BottomRight);

                window.Show();
                try
                {
                    window.UpdateLayout();
                    // 先建立一次缓存（此时 grip 未入树）
                    Point inside = window.PointToScreen(new Point(200, 150));
                    HitTest(window, inside);

                    panel.Children.Add(grip);
                    window.Dispatcher.Invoke(
                        () => { },
                        System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    window.UpdateLayout();

                    Point center = grip.PointToScreen(
                        new Point(grip.ActualWidth / 2, grip.ActualHeight / 2));
                    Assert.Equal((int)HitTestCode.BottomRight,
                        HitTest(window, center));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ── helpers ──

        // 屏幕物理像素 → 客户区 lParam（捕获期鼠标消息坐标语义）
        private static nint ClientLParam(ChromeWindow window, Point screenPoint)
        {
            Point origin = window.PointToScreen(new Point(0, 0));
            return NativeMethods.MakeLParam(
                (int)(screenPoint.X - origin.X), (int)(screenPoint.Y - origin.Y));
        }

        private static int HitTest(ChromeWindow window, Point screenPoint)
            => (int)NativeMethods.SendMessage(
                window.Handle, NativeConstants.WM_NCHITTEST, 0,
                NativeMethods.MakeLParam((int)screenPoint.X, (int)screenPoint.Y));

        private static void SendMessage(ChromeWindow window, uint msg, int wParam)
            => NativeMethods.SendMessage(window.Handle, msg, (nint)wParam, 0);

        private static void SendMessage(ChromeWindow window, uint msg, int wParam, nint lParam)
            => NativeMethods.SendMessage(window.Handle, msg, (nint)wParam, lParam);

        // 光标移动（NCMOUSELEAVE 误报复查测试用；结束恢复原位）
        [System.Runtime.InteropServices.DllImport(
            "user32.dll", EntryPoint = "GetCursorPos", ExactSpelling = true)]
        [return: System.Runtime.InteropServices.MarshalAs(
            System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool GetCursorPos(out POINT lpPoint);

        // 模拟 NC 鼠标移动：hover 的真实驱动路径（NCHITTEST 已不承担 hover）
        private static void NcMouseMove(ChromeWindow window, Point screenPoint)
            => NativeMethods.SendMessage(
                window.Handle, NativeConstants.WM_NCMOUSEMOVE, 0,
                NativeMethods.MakeLParam((int)screenPoint.X, (int)screenPoint.Y));

        [System.Runtime.InteropServices.DllImport(
            "user32.dll", EntryPoint = "SetCursorPos", ExactSpelling = true)]
        [return: System.Runtime.InteropServices.MarshalAs(
            System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool SetCursorPos(int x, int y);

        private static void ClickCaptionButton(ChromeWindow window, HitTestCode hitTest)
        {
            int ht = (int)hitTest;
            SendMessage(window, NativeConstants.WM_NCLBUTTONDOWN, ht);
            SendMessage(window, NativeConstants.WM_NCLBUTTONUP, ht);
        }

        private static string GlyphText(DependencyObject button)
            => FindVisual<TextBlock>(button, null).Text;

        private static int CountCaptionButtons(ChromeWindow window)
        {
            int count = 0;
            Walk(window);
            return count;

            void Walk(DependencyObject parent)
            {
                if (parent is TitleBarButton || parent is TitleBarToggleButton) count++;
                int n = VisualTreeHelper.GetChildrenCount(parent);
                for (int i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(parent, i));
            }
        }

        private static T FindVisual<T>(DependencyObject root, Func<T, bool> predicate)
            where T : DependencyObject
        {
            return Walk(root);

            T Walk(DependencyObject parent)
            {
                T hit = parent as T;
                if (hit != null && (predicate == null || predicate(hit)))
                    return hit;
                int n = VisualTreeHelper.GetChildrenCount(parent);
                for (int i = 0; i < n; i++)
                {
                    T r = Walk(VisualTreeHelper.GetChild(parent, i));
                    if (r != null) return r;
                }
                return null;
            }
        }
    }
}
