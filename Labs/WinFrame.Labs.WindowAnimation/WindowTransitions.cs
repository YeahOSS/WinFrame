using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WinFrame.Labs.WindowAnimation
{
    /// <summary>
    /// 不侵入的过渡挂载：附加属性挂到任意 WPF 窗口上，引擎在首次设置时创建。
    /// 挂载点全部走公开面 —— HwndSource 钩子取 WM_SHOWWINDOW；Closing 事件接关闭。
    /// </summary>
    public static class WindowTransitions
    {
        public static readonly DependencyProperty ShowTransitionProperty =
            DependencyProperty.RegisterAttached(
                "ShowTransition", typeof(WindowTransition), typeof(WindowTransitions),
                new PropertyMetadata(null, OnTransitionChanged));

        public static readonly DependencyProperty HideTransitionProperty =
            DependencyProperty.RegisterAttached(
                "HideTransition", typeof(WindowTransition), typeof(WindowTransitions),
                new PropertyMetadata(null, OnTransitionChanged));

        public static readonly DependencyProperty CloseTransitionProperty =
            DependencyProperty.RegisterAttached(
                "CloseTransition", typeof(WindowTransition), typeof(WindowTransitions),
                new PropertyMetadata(null, OnTransitionChanged));

        public static readonly DependencyProperty StateTransitionProperty =
            DependencyProperty.RegisterAttached(
                "StateTransition", typeof(WindowTransition), typeof(WindowTransitions),
                new PropertyMetadata(null, OnTransitionChanged));

        public static readonly DependencyProperty MinimizeTransitionProperty =
            DependencyProperty.RegisterAttached(
                "MinimizeTransition", typeof(WindowTransition), typeof(WindowTransitions),
                new PropertyMetadata(null, OnTransitionChanged));

        public static readonly DependencyProperty PolicyProperty =
            DependencyProperty.RegisterAttached(
                "Policy", typeof(TransitionPolicy), typeof(WindowTransitions),
                new PropertyMetadata(TransitionPolicy.Interrupt));

        public static WindowTransition GetShowTransition(DependencyObject d)
            => (WindowTransition)d.GetValue(ShowTransitionProperty);

        public static void SetShowTransition(DependencyObject d, WindowTransition value)
            => d.SetValue(ShowTransitionProperty, value);

        public static WindowTransition GetHideTransition(DependencyObject d)
            => (WindowTransition)d.GetValue(HideTransitionProperty);

        public static void SetHideTransition(DependencyObject d, WindowTransition value)
            => d.SetValue(HideTransitionProperty, value);

        public static WindowTransition GetCloseTransition(DependencyObject d)
            => (WindowTransition)d.GetValue(CloseTransitionProperty);

        public static void SetCloseTransition(DependencyObject d, WindowTransition value)
            => d.SetValue(CloseTransitionProperty, value);

        public static WindowTransition GetStateTransition(DependencyObject d)
            => (WindowTransition)d.GetValue(StateTransitionProperty);

        public static void SetStateTransition(DependencyObject d, WindowTransition value)
            => d.SetValue(StateTransitionProperty, value);

        public static WindowTransition GetMinimizeTransition(DependencyObject d)
            => (WindowTransition)d.GetValue(MinimizeTransitionProperty);

        public static void SetMinimizeTransition(DependencyObject d, WindowTransition value)
            => d.SetValue(MinimizeTransitionProperty, value);

        public static TransitionPolicy GetPolicy(DependencyObject d)
            => (TransitionPolicy)d.GetValue(PolicyProperty);

        public static void SetPolicy(DependencyObject d, TransitionPolicy value)
            => d.SetValue(PolicyProperty, value);

        /// <summary>
        /// 带过渡地隐藏窗口。WPF 的 Hide() 没有可拦截点（隐藏一旦发生缩略图源
        /// 即失效），故由本方法主动接管：先 cloak + 幽灵窗呈现，动画播完才隐藏。
        /// </summary>
        public static void HideWithTransition(Window window)
        {
            if (window == null)
                return;

            TransitionEngine.Ensure(window).HideWithTransition();
        }

        private static void OnTransitionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var window = d as Window;
            if (window != null)
                TransitionEngine.Ensure(window);
        }
    }

    /// <summary>
    /// 每个窗口一个引擎实例：持钩子、幽灵窗、帧循环与生命周期。
    /// 逻辑与主线被撤下的版本一致（那版的踩坑结论见 legacy/window-animation.md），
    /// 只是把挂载点从 WindowBase 的 override 换成了公开事件 + 消息钩子。
    /// </summary>
    internal sealed class TransitionEngine
    {
        private static readonly Dictionary<Window, TransitionEngine> Engines =
            new Dictionary<Window, TransitionEngine>();

        internal static TransitionEngine Ensure(Window window)
        {
            TransitionEngine engine;
            if (Engines.TryGetValue(window, out engine))
                return engine;

            engine = new TransitionEngine(window);
            Engines[window] = engine;
            engine.Attach();
            return engine;
        }

        private readonly Window _window;
        private nint _hwnd;
        private GhostWindow _ghost;
        private TransitionSurface _surface;
        private TransitionHandle _handle;
        private WindowTransition _transition;
        private Storyboard _storyboard;
        private EventHandler _frameHandler;
        private long _startTick;
        private double _durationMs;
        private bool _entering;
        private bool _closingAfterTransition;

        // 单向完成标志：退场播完调 Close() 会重入 OnClosing，若靠 _closingAfterTransition
        // 判断（它必须先复位再调 Close），就会再起一轮过渡——表现为窗口反复闪烁
        private bool _closeTransitionDone;

        private bool _hideAfterTransition;

        // ── 几何后端 ──
        private bool _geometryRunning;
        private GhostWindow _geometryGhost;
        private EventHandler _geometryFrameHandler;
        private NativeApi.RECT _geometryFrom;
        private NativeApi.RECT _geometryTo;
        private TransitionPhase _geometryPhase;
        private TransitionEasing _geometryEasing;

        // 最小化前的正常矩形。逐帧 SetWindowPos 会改写窗口的「正常位置」记录，
        // 而系统还原正是按那条记录走的——不单独留住它，反复最小化后窗口越来越小
        private bool _hasNormalBounds;
        private NativeApi.RECT _normalBounds;

        // 最小化收尾的顶替幽灵窗（遮住"恢复几何"那一跳）与延迟收起
        private GhostWindow _minimizeCover;
        private bool _minimizeAfterRelayout;

        // 过渡期间到达的最小化/还原命令（只留最后一个），当前过渡结束后补执行
        private bool _hasPendingStateCommand;
        private nint _pendingStateCommand;

        // 上次最小化动画的终点：还原时拿它当起点，窗口才从任务栏飞回来
        //（最小化窗口的 GetWindowRect 是 (-32000,-32000)，直接读会从左上角起飞）
        private bool _hasMinimizeTarget;
        private NativeApi.RECT _minimizeTarget;

        private TransitionEngine(Window window)
        {
            _window = window;
        }

        private void Attach()
        {
            _window.SourceInitialized += OnSourceInitialized;
            _window.Closing += OnClosing;
            _window.Closed += OnClosed;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(_window).Handle;
            HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        }

        private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
        {
            // 窗口即将显示（wParam≠0）：此刻尚未合成，源窗 cloak 后由幽灵窗
            // 从起点帧起播，终态无缝落回源窗
            if (msg == NativeApi.WM_SHOWWINDOW && wParam != IntPtr.Zero)
                BeginShowTransition();

            // 状态切换接管：SC_MAXIMIZE/SC_RESTORE/SC_MINIMIZE 交给几何后端
            if ((uint)msg == NativeApi.WM_SYSCOMMAND && HandleStateCommand(wParam))
            {
                handled = true;
                return IntPtr.Zero;
            }

            return 0;
        }

        /// <summary>带过渡地隐藏：先 cloak + 幽灵窗接管呈现，动画播完才真正隐藏。</summary>
        public void HideWithTransition()
        {
            if (_hideAfterTransition || (_handle != null && _handle.IsRunning))
                return;

            WindowTransition transition = WindowTransitions.GetHideTransition(_window);
            if (transition == null || transition.Duration <= TimeSpan.Zero || !transition.HasEffect)
            {
                _window.Hide();
                return;
            }

            _hideAfterTransition = true;
            if (BeginTransition(TransitionPhase.Hide, transition) == null)
            {
                _hideAfterTransition = false;
                _window.Hide();
            }
        }

        private void BeginShowTransition()
        {
            WindowTransition transition = WindowTransitions.GetShowTransition(_window);
            if (transition != null)
                BeginTransition(TransitionPhase.Show, transition);
        }

        /// <summary>
        /// 状态切换接管。返回 true = 已接管，命令不再下传。
        ///
        /// 过渡进行中到达的命令**排队**（只留最后一个），跑完补执行：打断会让窗口
        /// 停在半途，而半途几何会被下一轮当成起点，快速连点任务栏时逐轮漂移。
        /// </summary>
        private bool HandleStateCommand(nint wParam)
        {
            TransitionPhase phase;
            switch ((int)((long)wParam & NativeApi.SC_MASK))
            {
                case NativeApi.SC_MAXIMIZE: phase = TransitionPhase.Maximize; break;
                case NativeApi.SC_RESTORE: phase = TransitionPhase.Restore; break;
                case NativeApi.SC_MINIMIZE: phase = TransitionPhase.Minimize; break;
                default: return false;
            }

            bool minimizing = phase == TransitionPhase.Minimize;
            WindowTransition transition = minimizing
                ? WindowTransitions.GetMinimizeTransition(_window)
                : WindowTransitions.GetStateTransition(_window);

            if (transition == null || transition.Duration <= TimeSpan.Zero)
                return false;

            if (transition.ResolveBackend(phase) != TransitionBackend.Geometry)
                return false;

            if (_geometryRunning || (_handle != null && _handle.IsRunning))
            {
                _pendingStateCommand = wParam;
                _hasPendingStateCommand = true;
                return true;
            }

            if (minimizing)
            {
                // 目标是任务栏上的近似位置，不是系统状态；且必须在动画**结束后**
                // 才真正最小化（先最小化的话窗口几何就没了，无从逐帧驱动）
                NativeApi.RECT target;
                if (!WindowGeometry.TryGetMinimizeTarget(_hwnd, ResolveMinimizeTargetSize(), out target))
                    return false;

                _minimizeTarget = target;
                _hasMinimizeTarget = true;
                return BeginCustomGeometryTransition(phase, transition, target) != null;
            }

            return BeginStateGeometryTransition(phase, transition) != null;
        }

        // 最小化终点的方块边长（物理像素）：水平任务栏按钮高约 40 逻辑像素
        private int ResolveMinimizeTargetSize()
        {
            double scale = 1.0;

            PresentationSource source = PresentationSource.FromVisual(_window);
            if (source != null && source.CompositionTarget != null)
                scale = source.CompositionTarget.TransformToDevice.M11;

            return (int)Math.Round(40.0 * scale);
        }

        /// <summary>
        /// 状态切换的几何过渡（最大化/还原）：先让系统切状态并落位，读回它算出的
        /// 几何作为终点——不自己推算（最大化矩形含不可见边框补偿，推算会差几像素）。
        /// 切换会让几何瞬移，用「冻结重绘 + 顶替幽灵窗 + cloak」压住。
        /// </summary>
        private TransitionHandle BeginStateGeometryTransition(TransitionPhase phase, WindowTransition transition)
        {
            if (_hwnd == 0)
                return null;

            NativeApi.RECT from;
            if (phase == TransitionPhase.Restore)
            {
                // 先清掉可能还排在队列里的延迟最小化：它会在还原途中把窗口又收起来
                _minimizeAfterRelayout = false;

                if (_minimizeCover != null)
                {
                    _minimizeCover.UncloakSource();
                    _minimizeCover.Dispose();
                    _minimizeCover = null;
                }

                if (_hasMinimizeTarget)
                {
                    from = _minimizeTarget;
                    _hasMinimizeTarget = false;
                }
                else if (!WindowGeometry.TryGetWindowBounds(_hwnd, out from))
                {
                    return null;
                }
            }
            else if (!WindowGeometry.TryGetWindowBounds(_hwnd, out from))
            {
                return null;
            }

            _ = NativeApi.SendMessage(_hwnd, NativeApi.WM_SETREDRAW, 0, 0);

            // 幽灵窗顶替呈现：切换期间真实窗口不可见（否则几何瞬移会露出来），
            // 但只靠 cloak 会让它整个消失一瞬、露出背后内容
            _geometryGhost = GhostWindow.Attach(_hwnd);
            if (_geometryGhost != null)
            {
                _geometryGhost.SetFrame(byte.MaxValue, new NativeApi.RECT
                {
                    left = 0,
                    top = 0,
                    right = _geometryGhost.Width,
                    bottom = _geometryGhost.Height,
                });
                _geometryGhost.Show();
                _geometryGhost.CloakSource();
            }

            NativeApi.DefWindowProc(
                _hwnd, NativeApi.WM_SYSCOMMAND,
                (nint)(phase == TransitionPhase.Maximize ? NativeApi.SC_MAXIMIZE : NativeApi.SC_RESTORE), 0);

            NativeApi.RECT target;
            bool resolved = WindowGeometry.TryGetWindowBounds(_hwnd, out target);

            NativeApi.SetWindowPos(
                _hwnd, 0, from.left, from.top, from.right - from.left, from.bottom - from.top,
                NativeApi.SWP_NOZORDER | NativeApi.SWP_NOACTIVATE);

            // 顺序要紧：必须在还 cloaked 时就解冻并同步重绘到位
            _ = NativeApi.SendMessage(_hwnd, NativeApi.WM_SETREDRAW, 1, 0);
            _ = NativeApi.RedrawWindow(
                _hwnd, 0, 0,
                NativeApi.RDW_INVALIDATE | NativeApi.RDW_ALLCHILDREN | NativeApi.RDW_UPDATENOW);

            // 画面已就绪，撤掉顶替的幽灵窗再解除 cloak：露脸那一刻内容是对的。
            // 解 cloak 必须显式做——幽灵窗 Dispose 不解（那是有意的：退场时源窗
            // 要保持 cloak 直到销毁），漏了这一步窗口会一直停在「不合成」状态，
            // 表现为最大化/还原后窗口整个消失
            if (_geometryGhost != null)
            {
                _geometryGhost.Dispose();
                _geometryGhost = null;
            }

            DwmCloakOff();

            if (!resolved)
                return null;

            return StartGeometryFrames(phase, transition, from, target);
        }

        /// <summary>
        /// 自定义几何过渡：目标矩形由调用方给（任务栏近似位置不是「系统状态」，
        /// 没法靠切状态后读回来取得）。起点无瞬移，不需要顶替遮挡。
        /// </summary>
        private TransitionHandle BeginCustomGeometryTransition(
            TransitionPhase phase, WindowTransition transition, NativeApi.RECT target)
        {
            if (_hwnd == 0)
                return null;

            NativeApi.RECT from;
            if (!WindowGeometry.TryGetWindowBounds(_hwnd, out from))
                return null;

            return StartGeometryFrames(phase, transition, from, target);
        }

        // 几何后端的公共驱动：落字段、起帧循环
        private TransitionHandle StartGeometryFrames(
            TransitionPhase phase, WindowTransition transition, NativeApi.RECT from, NativeApi.RECT target)
        {
            _geometryFrom = from;
            _geometryTo = target;
            _geometryPhase = phase;
            _geometryEasing = transition.Easing;
            _durationMs = transition.Duration.TotalMilliseconds;
            _startTick = Stopwatch.GetTimestamp();
            _geometryRunning = true;

            // 最小化动画的起点就是最小化前的正常矩形，**在此刻**就记下来：
            // 不能等收尾——动画被打断时收尾不执行，记录会丢
            if (phase == TransitionPhase.Minimize)
            {
                _normalBounds = from;
                _hasNormalBounds = true;
            }

            _handle = new TransitionHandle(this, phase);
            _geometryFrameHandler = OnGeometryFrame;
            CompositionTarget.Rendering += _geometryFrameHandler;
            return _handle;
        }

        private void OnGeometryFrame(object sender, EventArgs e)
        {
            double elapsedMs = (Stopwatch.GetTimestamp() - _startTick) * 1000.0 / Stopwatch.Frequency;
            double progress = elapsedMs / _durationMs;
            bool lastFrame = progress >= 1.0;
            if (lastFrame)
                progress = 1.0;

            NativeApi.RECT rect = LerpRect(_geometryFrom, _geometryTo, EaseGeometry(progress, _geometryEasing));
            NativeApi.SetWindowPos(
                _hwnd, 0, rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top,
                NativeApi.SWP_NOZORDER | NativeApi.SWP_NOACTIVATE);

            if (lastFrame)
                FinishTransition(cancelled: false);
        }

        private static NativeApi.RECT LerpRect(NativeApi.RECT from, NativeApi.RECT to, double t)
        {
            return new NativeApi.RECT
            {
                left = from.left + (int)Math.Round((to.left - from.left) * t),
                top = from.top + (int)Math.Round((to.top - from.top) * t),
                right = from.right + (int)Math.Round((to.right - from.right) * t),
                bottom = from.bottom + (int)Math.Round((to.bottom - from.bottom) * t),
            };
        }

        private static double EaseGeometry(double progress, TransitionEasing easing)
        {
            switch (easing)
            {
                case TransitionEasing.Linear:
                    return progress;

                case TransitionEasing.EaseInOutCubic:
                    return progress < 0.5
                        ? 4.0 * progress * progress * progress
                        : 1.0 - Math.Pow(-2.0 * progress + 2.0, 3.0) / 2.0;

                default:
                    return 1.0 - Math.Pow(1.0 - progress, 3.0);
            }
        }

        private void CompleteDeferredMinimize()
        {
            if (!_minimizeAfterRelayout)
                return;

            _minimizeAfterRelayout = false;
            _window.WindowState = WindowState.Minimized;

            // 窗口已收起，顶替的幽灵窗可以撤了
            if (_minimizeCover != null)
            {
                _minimizeCover.Dispose();
                _minimizeCover = null;
                DwmCloakOff();
            }
        }

        private void DwmCloakOff()
        {
            if (_hwnd != 0)
                NativeApi.SetCloak(_hwnd, false);
        }

        internal TransitionHandle BeginTransition(TransitionPhase phase, WindowTransition transition)
        {
            if (transition == null || transition.Duration <= TimeSpan.Zero || !transition.HasEffect)
                return null;

            if (_hwnd == 0)
                return null;

            if (_handle != null && _handle.IsRunning)
            {
                if (WindowTransitions.GetPolicy(_window) == TransitionPolicy.Ignore)
                    return _handle;

                FinishTransition(cancelled: true);
            }

            GhostWindow ghost = GhostWindow.Attach(_hwnd);
            if (ghost == null)
                return null;

            bool entering = phase == TransitionPhase.Show;
            TransitionFrame start = transition.ResolveStart(entering);

            _ghost = ghost;
            _entering = entering;
            _transition = transition;
            _durationMs = transition.Duration.TotalMilliseconds;
            _startTick = Stopwatch.GetTimestamp();

            _surface = new TransitionSurface();
            _surface.Attach(ghost, new Rect(0, 0, ghost.Width, ghost.Height));

            // 首帧先落定再上屏，免得动画第一帧闪出终态
            _surface.FrameOpacity = start.Opacity;
            _surface.FrameArea = TransitionSurface.NormalizeArea(start.Area);

            ghost.Show();
            ghost.CloakSource();

            // Storyboard 以克隆体起（同一效果实例可能被多个窗口共享），宿主即舞台
            if (transition.Storyboard != null)
            {
                _storyboard = transition.Storyboard.Clone();
                _storyboard.Begin(_surface, true);
            }
            else
            {
                transition.Effect(_surface);
            }

            _handle = new TransitionHandle(this, phase);
            _frameHandler = OnTransitionFrame;
            CompositionTarget.Rendering += _frameHandler;
            return _handle;
        }

        internal void CancelTransition(TransitionHandle handle)
        {
            if (handle == null || !ReferenceEquals(handle, _handle))
                return;

            FinishTransition(cancelled: true);
        }

        private void OnTransitionFrame(object sender, EventArgs e)
        {
            double elapsedMs = (Stopwatch.GetTimestamp() - _startTick) * 1000.0 / Stopwatch.Frequency;
            double progress = elapsedMs / _durationMs;

            if (progress >= 1.0)
            {
                FinishTransition(cancelled: false);
                return;
            }

            if (_surface != null)
                _surface.Progress = progress;
        }

        private delegate void VoidCallback();

        private void FinishTransition(bool cancelled)
        {
            StopFrames();
            StopStoryboard();

            if (_geometryRunning)
            {
                _geometryRunning = false;

                if (_geometryGhost != null)
                {
                    _geometryGhost.Dispose();
                    _geometryGhost = null;
                }

                // 被打断时也要收干净
                if (cancelled)
                {
                    _minimizeAfterRelayout = false;

                    if (_minimizeCover != null)
                    {
                        _minimizeCover.UncloakSource();
                        _minimizeCover.Dispose();
                        _minimizeCover = null;
                    }

                    // 把几何落到原定终点，别停在半途：下一轮过渡会把「当前矩形」
                    // 当作起点或依据，半途值会一路传下去（快速连点时逐轮失真）
                    if (_geometryTo.right > _geometryTo.left && _geometryTo.bottom > _geometryTo.top)
                    {
                        NativeApi.SetWindowPos(
                            _hwnd, 0, _geometryTo.left, _geometryTo.top,
                            _geometryTo.right - _geometryTo.left, _geometryTo.bottom - _geometryTo.top,
                            NativeApi.SWP_NOZORDER | NativeApi.SWP_NOACTIVATE);
                    }
                }

                // 从最小化还原的收尾：把「正常位置」记录写回**最小化前的正常矩形**。
                // 逐帧 SetWindowPos 是在窗口 normal 状态下跑的，会把该记录改写成
                // 起点（任务栏那块小矩形），不修则下一轮还原缩到那里、逐轮变小
                if (!cancelled && _geometryPhase == TransitionPhase.Restore)
                {
                    NativeApi.RECT normal = _hasNormalBounds ? _normalBounds : _geometryTo;
                    _hasNormalBounds = false;

                    var restoreFix = new NativeApi.WINDOWPLACEMENT();
                    restoreFix.length = (uint)System.Runtime.InteropServices.Marshal.SizeOf(
                        typeof(NativeApi.WINDOWPLACEMENT));
                    restoreFix.showCmd = NativeApi.SW_SHOWNORMAL;
                    restoreFix.ptMinPosition = new NativeApi.POINT { X = -1, Y = -1 };
                    restoreFix.ptMaxPosition = new NativeApi.POINT { X = -1, Y = -1 };
                    restoreFix.rcNormalPosition = normal;
                    _ = NativeApi.SetWindowPlacement(_hwnd, ref restoreFix);
                }

                // 最小化在动画**结束后**才生效：先把几何还原成动画起点（正常矩形，
                // 否则预览与记录都取到那块小矩形），再延迟一帧收起（WPF 需要一次
                // 布局+渲染，否则预览抓到的是压扁的内容）。顶替幽灵窗遮住那一跳
                if (!cancelled && _geometryPhase == TransitionPhase.Minimize)
                {
                    _minimizeCover = GhostWindow.Attach(_hwnd);
                    if (_minimizeCover != null)
                    {
                        _minimizeCover.SetFrame(byte.MaxValue, new NativeApi.RECT
                        {
                            left = 0,
                            top = 0,
                            right = _minimizeCover.Width,
                            bottom = _minimizeCover.Height,
                        });
                        _minimizeCover.Show();
                        _minimizeCover.CloakSource();
                    }

                    NativeApi.RECT restore = _geometryFrom;
                    NativeApi.SetWindowPos(
                        _hwnd, 0, restore.left, restore.top,
                        restore.right - restore.left, restore.bottom - restore.top,
                        NativeApi.SWP_NOZORDER | NativeApi.SWP_NOACTIVATE);

                    _minimizeAfterRelayout = true;
                    _window.Dispatcher.BeginInvoke(
                        System.Windows.Threading.DispatcherPriority.Background,
                        new VoidCallback(CompleteDeferredMinimize));
                }
            }

            if (_surface != null)
            {
                _surface.Detach();
                _surface = null;
            }

            bool hideAfter = _hideAfterTransition && !cancelled;
            _hideAfterTransition = false;

            if (_ghost != null)
            {
                // 收尾顺序决定会不会闪回一帧原尺寸：
                // · 入场（或被取消）：先让源窗回合成，再无痕撤走幽灵窗
                // · 关闭退场：只撤不解——源窗随即销毁，此刻解 cloak 会闪回
                // · Hide 退场：先真正隐藏窗口、再解 cloak（窗口不销毁，cloak
                //   必须解掉，但反过来先解就会在「已回合成、尚未隐藏」时闪回）
                if (hideAfter)
                    _window.Hide();

                if (_entering || cancelled || hideAfter)
                    _ghost.UncloakSource();

                _ghost.Dispose();
                _ghost = null;
            }

            _transition = null;

            TransitionHandle handle = _handle;
            _handle = null;
            if (handle != null)
            {
                handle.IsRunning = false;
                handle.RaiseCompleted();
            }

            if (cancelled)
            {
                _closingAfterTransition = false;
                return;
            }

            // 关闭过渡播完才真正关闭：重入 OnClosing 时标志已置，直落放行
            if (_closingAfterTransition)
            {
                _closingAfterTransition = false;
                _closeTransitionDone = true;   // 重入 OnClosing 时直落放行，不再起过渡
                _window.Close();
                return;
            }

            // 补执行过渡期间排队的命令（此刻已无过渡在跑，不会递归）
            if (_hasPendingStateCommand && !cancelled)
            {
                nint pending = _pendingStateCommand;
                _pendingStateCommand = 0;
                _hasPendingStateCommand = false;

                if (!HandleStateCommand(pending))
                    _ = NativeApi.SendMessage(_hwnd, NativeApi.WM_SYSCOMMAND, pending, 0);
            }
        }

        private void StopFrames()
        {
            // 两套帧循环各留一个字段：共用会让后注册的覆盖前一个，前者永远摘不掉
            if (_frameHandler != null)
            {
                CompositionTarget.Rendering -= _frameHandler;
                _frameHandler = null;
            }

            if (_geometryFrameHandler != null)
            {
                CompositionTarget.Rendering -= _geometryFrameHandler;
                _geometryFrameHandler = null;
            }
        }

        private void StopStoryboard()
        {
            if (_storyboard == null)
                return;

            if (_surface != null)
                _storyboard.Stop(_surface);

            _storyboard = null;
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            if (_closingAfterTransition || _closeTransitionDone)
                return;

            WindowTransition transition = WindowTransitions.GetCloseTransition(_window);
            if (transition == null || transition.Duration <= TimeSpan.Zero || !transition.HasEffect ||
                _hwnd == 0)
            {
                return;
            }

            _closingAfterTransition = true;
            if (BeginTransition(TransitionPhase.Close, transition) != null)
            {
                e.Cancel = true;   // 动画播完由 FinishTransition 再关
                return;
            }

            _closingAfterTransition = false;
        }

        private void OnClosed(object sender, EventArgs e)
        {
            StopFrames();
            StopStoryboard();

            if (_surface != null)
            {
                _surface.Detach();
                _surface = null;
            }

            if (_ghost != null)
            {
                _ghost.UncloakSource();
                _ghost.Dispose();
                _ghost = null;
            }

            Engines.Remove(_window);
        }
    }
}