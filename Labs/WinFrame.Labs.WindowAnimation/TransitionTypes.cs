using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WinFrame.Labs.WindowAnimation
{
    /// <summary>过渡时机。</summary>
    public enum TransitionPhase
    {
        Show,
        Hide,
        Close,
        Minimize,
        Restore,
        Maximize,
    }

    /// <summary>过渡的呈现后端。</summary>
    public enum TransitionBackend
    {
        /// <summary>按时机自动选：显示/隐藏/关闭走画面，几何变化走几何。</summary>
        Auto,

        /// <summary>画面后端：幽灵窗承载 DWM 缩略图，窗口几何在过渡期间不变。</summary>
        Surface,

        /// <summary>几何后端：逐帧改真实窗口矩形，内容实时重排。</summary>
        Geometry,
    }

    /// <summary>过渡进行中又来了新请求时的处理策略。</summary>
    public enum TransitionPolicy
    {
        /// <summary>打断正在播放的过渡，立即开始新的（默认）。</summary>
        Interrupt,

        /// <summary>忽略新请求，等当前过渡播完。</summary>
        Ignore,
    }

    /// <summary>起点帧：Area 为相对矩形（0–1），全幅即 (0,0,1,1)。</summary>
    public struct TransitionFrame
    {
        public TransitionFrame(double opacity, Rect area)
        {
            Opacity = opacity;
            Area = area;
        }

        public double Opacity { get; set; }

        public Rect Area { get; set; }
    }

    /// <summary>代码式效果回调。</summary>
    public delegate void TransitionEffect(TransitionSurface surface);

    /// <summary>
    /// 过渡效果定义。Storyboard（XAML 主推）与代码回调二选一；
    /// Lab 不内置任何效果。
    /// </summary>
    public class WindowTransition
    {
        public WindowTransition()
        {
            Easing = TransitionEasing.EaseOutCubic;
        }

        /// <summary>呈现后端；Auto 时按时机选。</summary>
        public TransitionBackend Backend { get; set; }

        public TimeSpan Duration { get; set; }

        /// <summary>起点帧；未设时按方向取默认（入场全透明、退场全实）。</summary>
        public TransitionFrame? Start { get; set; }

        /// <summary>作用于舞台的 Storyboard（其动画不带 TargetName，宿主即舞台）。</summary>
        public Storyboard Storyboard { get; set; }

        public TransitionEffect Effect { get; set; }

        /// <summary>几何后端的插值曲线（起止矩形由库算，效果只剩曲线）。</summary>
        public TransitionEasing Easing { get; set; }

        internal bool HasEffect =>
            Storyboard != null || Effect != null || Backend == TransitionBackend.Geometry;

        internal TransitionBackend ResolveBackend(TransitionPhase phase)
        {
            if (Backend != TransitionBackend.Auto)
                return Backend;

            switch (phase)
            {
                case TransitionPhase.Maximize:
                case TransitionPhase.Restore:
                case TransitionPhase.Minimize:
                    return TransitionBackend.Geometry;

                default:
                    return TransitionBackend.Surface;
            }
        }

        internal TransitionFrame ResolveStart(bool entering)
        {
            if (Start.HasValue)
                return Start.Value;

            return new TransitionFrame(entering ? 0.0 : 1.0, new Rect(0, 0, 1, 1));
        }
    }

    public enum TransitionEasing
    {
        Linear,
        EaseOutCubic,
        EaseInOutCubic,
    }

    /// <summary>
    /// 过渡舞台：过渡期间「整个窗口画面」的可动画门面。继承 FrameworkElement
    /// 只为让不带 TargetName 的 Storyboard 有宿主可依附，不参与可视树。
    /// </summary>
    public sealed class TransitionSurface : FrameworkElement
    {
        public static readonly DependencyProperty FrameOpacityProperty =
            DependencyProperty.Register(
                nameof(FrameOpacity),
                typeof(double),
                typeof(TransitionSurface),
                new PropertyMetadata(1.0, OnFramePropertyChanged));

        public static readonly DependencyProperty FrameAreaProperty =
            DependencyProperty.Register(
                nameof(FrameArea),
                typeof(Rect),
                typeof(TransitionSurface),
                new PropertyMetadata(new Rect(0, 0, 1, 1), OnFramePropertyChanged));

        private GhostWindow _ghost;
        private Rect _full;

        public double FrameOpacity
        {
            get { return (double)GetValue(FrameOpacityProperty); }
            set { SetValue(FrameOpacityProperty, value); }
        }

        /// <summary>画面落在幽灵窗内的相对矩形（0–1）。用相对坐标是为了让效果定义与尺寸、DPI 无关。</summary>
        public Rect FrameArea
        {
            get { return (Rect)GetValue(FrameAreaProperty); }
            set { SetValue(FrameAreaProperty, value); }
        }

        public Rect SourceBounds
        {
            get { return _full; }
        }

        public double Progress { get; internal set; }

        internal void Attach(GhostWindow ghost, Rect full)
        {
            _ghost = ghost;
            _full = full;
            Push();
        }

        internal void Detach()
        {
            _ghost = null;
        }

        internal static Rect NormalizeArea(Rect area)
        {
            if (area.IsEmpty || area.Width <= 0.0 || area.Height <= 0.0)
                return new Rect(0, 0, 1, 1);

            return area;
        }

        private static void OnFramePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((TransitionSurface)d).Push();
        }

        private void Push()
        {
            if (_ghost == null)
                return;

            Rect area = NormalizeArea(FrameArea);

            double opacity = FrameOpacity;
            if (opacity < 0.0)
                opacity = 0.0;
            else if (opacity > 1.0)
                opacity = 1.0;

            double width = _ghost.Width;
            double height = _ghost.Height;

            _ghost.SetFrame(
                (byte)Math.Round(255.0 * opacity),
                new NativeApi.RECT
                {
                    left = (int)Math.Round(area.X * width),
                    top = (int)Math.Round(area.Y * height),
                    right = (int)Math.Round((area.X + area.Width) * width),
                    bottom = (int)Math.Round((area.Y + area.Height) * height),
                });
        }
    }

    /// <summary>一次过渡的把手：取消与完成通知（不用 Task，net30 无）。</summary>
    public sealed class TransitionHandle
    {
        private readonly TransitionEngine _owner;

        internal TransitionHandle(TransitionEngine owner, TransitionPhase phase)
        {
            _owner = owner;
            Phase = phase;
            IsRunning = true;
        }

        public TransitionPhase Phase { get; }

        public bool IsRunning { get; internal set; }

        public event EventHandler Completed;

        public void Cancel()
        {
            _owner.CancelTransition(this);
        }

        internal void RaiseCompleted()
        {
            var handler = Completed;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }
    }
}