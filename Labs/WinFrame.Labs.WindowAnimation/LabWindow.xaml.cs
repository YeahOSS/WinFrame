using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinFrame;

namespace WinFrame.Labs.WindowAnimation
{
    public partial class LabWindow
    {
        private Window _target;

        // 卡片调色板：几何过渡每帧都改真实窗口矩形，色块随可用宽度流式换行，
        // 重排看得见（纯文字只是重绘，缩放过程中只剩闪烁）
        private static readonly Color[] CardColors =
        {
            Color.FromRgb(0x4C, 0x8B, 0xF5),
            Color.FromRgb(0x67, 0xC2, 0x8A),
            Color.FromRgb(0xE0, 0x8A, 0x5A),
            Color.FromRgb(0xB2, 0x7C, 0xF0),
            Color.FromRgb(0x3F, 0xB8, 0xC4),
            Color.FromRgb(0xE2, 0x5C, 0x88),
        };

        public LabWindow()
        {
            InitializeComponent();
            BuildCards();

            // Lab 主窗口自己就是演示体：直接按标题栏的最大化/还原/最小化
            // 就能看几何过渡（子窗有 owner 约束，最大化不是全屏，看着不直观）
            WindowTransitions.SetShowTransition(this, MakeFade(entering: true));
            WindowTransitions.SetCloseTransition(this, MakeFade(entering: false));
            WindowTransitions.SetStateTransition(this, MakeGeometry());
            WindowTransitions.SetMinimizeTransition(this, MakeGeometry());
        }

        // 卡片主体：18 块固定尺寸色块，窗口变宽就多排一列、变窄就回流
        private void BuildCards()
        {
            for (int i = 0; i < 18; i++)
            {
                var label = new TextBlock
                {
                    Text = (i + 1).ToString("00"),
                    Foreground = Brushes.White,
                    FontSize = 22,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };

                CardsPanel.Children.Add(new Border
                {
                    Width = 118,
                    Height = 86,
                    Margin = new Thickness(4),
                    CornerRadius = new CornerRadius(8),
                    Background = new SolidColorBrush(CardColors[i % CardColors.Length]),
                    Child = label,
                });
            }
        }

        private void OnOpenSystem(object sender, RoutedEventArgs e) => OpenTarget(new SystemWindow());

        private void OnOpenChrome(object sender, RoutedEventArgs e) => OpenTarget(new ChromeWindow());

        private void OpenTarget(Window window)
        {
            if (_target != null)
            {
                _target.Closed -= OnTargetClosed;
                _target.Close();
            }

            window.Title = "窗口过渡演示（附加属性挂载）";
            window.Width = 520;
            window.Height = 340;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            window.Owner = this;
            window.Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E));
            window.Content = new TextBlock
            {
                Text = "显示 / 关闭均带过渡\n（附加属性挂载，主线无改动）",
                Foreground = Brushes.White,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };

            // 效果在代码里定义；Lab 不内置，也支持 XAML 资源（同主线版本）
            WindowTransitions.SetShowTransition(window, MakeFade(entering: true));
            WindowTransitions.SetCloseTransition(window, MakeFade(entering: false));
            WindowTransitions.SetHideTransition(window, MakeFade(entering: false));
            WindowTransitions.SetStateTransition(window, MakeGeometry());
            WindowTransitions.SetMinimizeTransition(window, MakeGeometry());

            window.Closed += OnTargetClosed;
            _target = window;
            window.Show();

            StatusText.Text = "已开：" + window.GetType().Name;
        }

        private void OnTargetClosed(object sender, EventArgs e)
        {
            _target = null;
            StatusText.Text = "演示窗已关闭";
        }

        // 纯淡入淡出：不缩放就没有重采样，不位移就没有几何换算误差
        private static WindowTransition MakeFade(bool entering)
        {
            var transition = new WindowTransition
            {
                Duration = TimeSpan.FromMilliseconds(entering ? 500 : 400),
            };

            transition.Effect = surface =>
            {
                surface.FrameOpacity = entering ? 0.0 : 1.0;

                // 缓动用 AccelerationRatio/DecelerationRatio —— 缓动函数
                // （EasingFunction/ExponentialEase）是 .NET 3.5 才有的，net30 没有
                var animation = new DoubleAnimation(
                    entering ? 0.0 : 1.0,
                    entering ? 1.0 : 0.0,
                    transition.Duration)
                {
                    AccelerationRatio = 0.2,
                    DecelerationRatio = 0.5,
                };

                surface.BeginAnimation(TransitionSurface.FrameOpacityProperty, animation);
            };

            return transition;
        }

        // 几何后端的效果就是曲线：起止矩形由库向系统取
        private static WindowTransition MakeGeometry()
        {
            return new WindowTransition
            {
                Backend = TransitionBackend.Geometry,
                Duration = TimeSpan.FromMilliseconds(600),
                Easing = TransitionEasing.EaseOutCubic,
            };
        }

        private void OnHide(object sender, RoutedEventArgs e)
        {
            if (_target == null)
            {
                StatusText.Text = "先开一个演示窗";
                return;
            }

            Window target = _target;
            WindowTransitions.HideWithTransition(target);

            // 2 秒后自动显示回来（隐藏后没有入口再叫它出来）
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (s2, e2) =>
            {
                timer.Stop();
                if (target.IsLoaded)
                    target.Show();
            };
            timer.Start();

            StatusText.Text = "已隐藏（2 秒后自动回来）";
        }

        private void OnClose(object sender, RoutedEventArgs e)
        {
            if (_target == null)
            {
                StatusText.Text = "先开一个演示窗";
                return;
            }

            _target.Close();
        }
    }
}