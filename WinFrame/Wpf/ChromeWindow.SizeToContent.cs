using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using WinFrame.Interop;

namespace WinFrame
{
    /// <summary>
    /// ChromeWindow 的 SizeToContent 适配：把 WPF 缓存的 NC 尺寸换成实测值。
    ///
    /// WPF 的算式是「模板内容 desired + NC」，那个 NC 是**窗口创建那一刻**
    /// 量下来缓存的——而本类剥原生标题栏样式在 <see cref="OnHandleReady"/>，
    /// 晚于 CreateWindowEx，量到的是**含原生标题栏**的 NC（实测物理 47px），
    /// 实际生效的只有 resize 边框（实测物理 9px）。这个缓存同时决定两件事：
    /// **窗口尺寸**（= 内容 + 缓存 NC）与**模板内容的内缩**。首次测量因此把
    /// 窗口撑高约一个系统标题栏、内容下方留一条窗口底色（实测内容 300×200
    /// 时窗口高 269.6、正解 239.2，多 30.4 DIP）。
    ///
    /// 修法只能是让 WPF 把缓存换成实测值——**自己按实际 NC 算返回值行不通**：
    /// 那会破坏「窗口尺寸 = 客户区 + 缓存 NC」这个不变量，渲染根视觉比真实
    /// 客户区大，内容底部被裁（实测按实际 NC 返回后：窗口 436.4、模板根
    /// 429.2，而渲染根视觉仍是 436.4 → 底部一个标题栏高的内容被窗口边框
    /// 盖住）。缓存的刷新要一次**真正的重新测量**：实测 UpdateLayout /
    /// InvalidateVisual / SWP_FRAMECHANGED（全屏切换用的 RefreshNonClientFrame）
    /// / 改窗口尺寸再改回**均无效**，只有 InvalidateMeasure 有效。
    ///
    /// 重测排在 Dispatcher 队列（Loaded 优先级，高于 Render）：窗口尺寸已按
    /// 实际 NC 生效之后再测，WPF 量到实测 NC 并刷新缓存，窗口与渲染区随之
    /// 同时自洽，且赶在首次渲染之前，显示出来的第一帧就是对的。
    /// </summary>
    public partial class ChromeWindow
    {
        // ── SizeToContent：把 WPF 缓存的 NC 尺寸换成实测值 ──
        //
        // WPF 的算式是「模板内容 desired + NC」，那个 NC 是**窗口创建那一刻**
        // 量下来缓存的——而本类剥原生标题栏样式在 OnHandleReady，晚于
        // CreateWindowEx，量到的是**含原生标题栏**的 NC（实测物理 47px），
        // 实际生效的只有 resize 边框（实测物理 9px）。这个缓存同时决定两件事：
        // **窗口尺寸**（= 内容 + 缓存 NC）与**模板内容的内缩**。首次测量因此把
        // 窗口撑高约一个系统标题栏、内容下方留一条窗口底色（实测内容 300×200
        // 时窗口高 269.6、正解 239.2，多 30.4 DIP）。
        //
        // 修法只能是让 WPF 把缓存换成实测值——**自己按实际 NC 算返回值行不通**：
        // 那会破坏「窗口尺寸 = 客户区 + 缓存 NC」这个不变量，渲染根视觉比真实
        // 客户区大，内容底部被裁（实测按实际 NC 返回后：窗口 436.4、模板根
        // 429.2，而渲染根视觉仍是 436.4 → 底部一个标题栏高的内容被窗口边框
        // 盖住）。缓存的刷新要一次**真正的重新测量**：实测 UpdateLayout /
        // InvalidateVisual / SWP_FRAMECHANGED（全屏切换用的 RefreshNonClientFrame）
        // / 改窗口尺寸再改回**均无效**，只有 InvalidateMeasure 有效。
        //
        // 重测排在 Dispatcher 队列（Loaded 优先级，高于 Render）：窗口尺寸已按
        // 实际 NC 生效之后再测，WPF 量到实测 NC 并刷新缓存，窗口与渲染区随之
        // 同时自洽，且赶在首次渲染之前，显示出来的第一帧就是对的。

        private bool _sizeToContentRemeasureQueued;

        // 首帧修正期间暂存的 SizeToContent（Manual = 无暂存）
        private SizeToContent _deferredSizeToContent;

        // net30 无无参 Action：命名委托替代（同 RelayCommand 的做法）
        private delegate void SizeToContentRestoreCallback();

        // net30 无无参 Action：命名委托替代（同 RelayCommand 的做法）
        private delegate void RemeasureCallback();

        protected override Size MeasureOverride(Size availableSize)
        {
            Size size = base.MeasureOverride(availableSize);

            // 只有「按内容定尺寸」的窗口需要这次修正；排一次即可（缓存刷新
            // 是单向的，不存在反复失效）
            if (_sizeToContentRemeasureQueued || SizeToContent == SizeToContent.Manual)
                return size;

            _sizeToContentRemeasureQueued = true;
            Dispatcher.BeginInvoke(
                DispatcherPriority.Loaded, new RemeasureCallback(RemeasureForActualNonClient));
            return size;
        }

        private void RemeasureForActualNonClient()
        {
            InvalidateMeasure();
            UpdateLayout();
            // 重测改写了窗口高度：启动定位是按旧尺寸算的。HWND 尺寸要到
            // 下一拍才落定（此刻 GetWindowRect 还是旧值，居中会被「位置
            // 没变」直接跳过），故再排一拍到渲染之后执行
            Dispatcher.BeginInvoke(
                DispatcherPriority.Background, new RemeasureCallback(ReapplyStartupPosition));
        }

        /// <summary>
        /// SizeToContent 首帧修正（剥样式后、首次布局前调用）：WPF 首次测量
        /// 用的是窗口创建时（含原生标题栏）的 NC，会把窗口撑高一个标题栏；
        /// 该缓存要等窗口**真正显示**后才刷新（剥样式后强制 WM_SIZE 预热
        /// 实测无效）。故先把 SizeToContent 暂设 Manual、按「内容 + 实测
        /// NC」手动定尺寸——首帧即正确；Loaded 后恢复 SizeToContent（此刻
        /// 缓存已刷新，测量结果与手动尺寸一致，不再跳动）。
        /// </summary>
        private void PrepareSizeToContentFirstFrame()
        {
            _deferredSizeToContent = SizeToContent;
            SizeToContent = SizeToContent.Manual;

            ApplyTemplate();
            if (!(VisualTreeHelper.GetChild(this, 0) is FrameworkElement root))
                return;
            if (!TryGetClientInsets(out Thickness insets))
                return;

            // 无限约束测出内容自然尺寸（与 WPF 在 SizeToContent 下的测量同语义）
            root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            uint dpi = NativeMethods.GetDpiForWindow(Handle);
            double scale = dpi != 0 ? dpi / 96.0 : 1.0;
            if (_deferredSizeToContent != SizeToContent.Height)
                Width = root.DesiredSize.Width + ((insets.Left + insets.Right) / scale);
            if (_deferredSizeToContent != SizeToContent.Width)
                Height = root.DesiredSize.Height + ((insets.Top + insets.Bottom) / scale);
        }

        private void RestoreSizeToContent()
        {
            if (_deferredSizeToContent == SizeToContent.Manual)
                return;
            SizeToContent = _deferredSizeToContent;
            _deferredSizeToContent = SizeToContent.Manual;
            // 手动尺寸交还 WPF（SizeToContent 下本就不生效，置 NaN 不留脏值）
            Width = double.NaN;
            Height = double.NaN;
        }
    }
}
