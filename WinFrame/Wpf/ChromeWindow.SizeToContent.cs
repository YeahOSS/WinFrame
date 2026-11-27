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

        // 本次重测后是否重放启动定位：只有启动首帧修正需要。运行期从
        // Manual 打开 SizeToContent 时窗口位置已由用户掌控，重放会把
        // 已挪走的 CenterScreen/CenterOwner 窗口拉回启动居中位
        private bool _remeasureShouldReposition;

        // 重定位排队句柄：关窗前可取消（排队回调不得再作用于已关闭窗口）
        private DispatcherOperation _startupRepositionOperation;

        // 首帧修正期间暂存的 SizeToContent（Manual = 无暂存）
        private SizeToContent _deferredSizeToContent;

        // Prepare 写入前的本地值与写入值：恢复时只回滚本修正写过的轴，
        // 且仅当本地值仍是写入值（消费方没改过）。SizeToContent.Height
        // 时 Width 归消费方管，无条件置 NaN 会覆盖显式尺寸与绑定。
        private object _savedWidthLocal;
        private object _savedHeightLocal;
        private object _savedSizeToContentLocal;
        private bool _preparedWidth;
        private bool _preparedHeight;
        private double _writtenWidth;
        private double _writtenHeight;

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
            // 启动首帧修正（Prepare 已执行）才在重测后重放启动定位；
            // 运行期从 Manual 打开 SizeToContent 不重定位
            _remeasureShouldReposition = _deferredSizeToContent != SizeToContent.Manual;
            Dispatcher.BeginInvoke(
                DispatcherPriority.Loaded, new RemeasureCallback(RemeasureForActualNonClient));
            return size;
        }

        private void RemeasureForActualNonClient()
        {
            InvalidateMeasure();
            UpdateLayout();
            if (!_remeasureShouldReposition)
                return;
            // 用户正在拖拽/调整：不打断（SetWindowPos 会抢走交互）
            if (SizeMoveState != SizeMoveState.None)
                return;
            // 重测改写了窗口高度：启动定位是按旧尺寸算的。HWND 尺寸要到
            // 下一拍才落定（此刻 GetWindowRect 还是旧值，居中会被「位置
            // 没变」直接跳过），故再排一拍到渲染之后执行
            _startupRepositionOperation = Dispatcher.BeginInvoke(
                DispatcherPriority.Background, new RemeasureCallback(ReapplyStartupPosition));
        }

        protected override void OnClosed(EventArgs e)
        {
            // 关窗后不再重放启动定位（排队回调可能晚于 Closed 执行）
            if (_startupRepositionOperation != null)
            {
                _startupRepositionOperation.Abort();
                _startupRepositionOperation = null;
            }
            base.OnClosed(e);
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
            _savedSizeToContentLocal = ReadLocalValue(SizeToContentProperty);
            _deferredSizeToContent = SizeToContent;
            SizeToContent = SizeToContent.Manual;

            ApplyTemplate();
            // GetChild 在无子视觉时抛 ArgumentOutOfRange（该 API 不返回
            // null）：空模板（自定义 ControlTemplate）直接放弃修正
            if (VisualTreeHelper.GetChildrenCount(this) == 0)
                return;
            if (!(VisualTreeHelper.GetChild(this, 0) is FrameworkElement root))
                return;
            if (!TryGetClientInsets(out Thickness insets))
                return;

            // 单轴模式只放开该轴：WPF 在 SizeToContent.Width/Height 下对
            // 固定轴仍按窗口可用尺寸约束，两轴都按无限测量会把换行内容
            // 测成一行（固定轴尺寸严重偏小），恢复后重测才跳回——正是
            // 本修正要消除的启动跳动
            bool autoWidth = _deferredSizeToContent != SizeToContent.Height;
            bool autoHeight = _deferredSizeToContent != SizeToContent.Width;

            uint dpi = NativeMethods.GetDpiForWindow(Handle);
            double scale = dpi != 0 ? dpi / 96.0 : 1.0;
            NativeMethods.GetClientRect(Handle, out RECT clientRect);
            Size available = new Size(
                (clientRect.right - clientRect.left) / scale,
                (clientRect.bottom - clientRect.top) / scale);
            root.Measure(new Size(
                autoWidth ? double.PositiveInfinity : available.Width,
                autoHeight ? double.PositiveInfinity : available.Height));

            double width = root.DesiredSize.Width + ((insets.Left + insets.Right) / scale);
            double height = root.DesiredSize.Height + ((insets.Top + insets.Bottom) / scale);

            // 自动轴按内容定尺寸；固定轴未显式设置（未设/NaN）时 Manual
            // 过渡期 WPF 同样按「内容 + 缓存 NC」自算，也要写实测值——
            // 只写自动轴的话首帧仍多一个系统标题栏。显式值/绑定的轴不碰
            //（写入会摘掉绑定，恢复时按保存值还原）。
            if (autoWidth || IsUnsetOrNaN(ReadLocalValue(WidthProperty)))
            {
                _savedWidthLocal = ReadLocalValue(WidthProperty);
                _writtenWidth = width;
                _preparedWidth = true;
                Width = width;
            }
            if (autoHeight || IsUnsetOrNaN(ReadLocalValue(HeightProperty)))
            {
                _savedHeightLocal = ReadLocalValue(HeightProperty);
                _writtenHeight = height;
                _preparedHeight = true;
                Height = height;
            }
        }

        // 固定轴是否显式设置：UnsetValue（未设）与显式 NaN 都视为未设；
        // 绑定/其他表达式不算（不覆盖，保留其行为）
        private static bool IsUnsetOrNaN(object localValue)
        {
            if (localValue == DependencyProperty.UnsetValue)
                return true;
            return localValue is double value && double.IsNaN(value);
        }

        private void RestoreSizeToContent()
        {
            SizeToContent deferred = _deferredSizeToContent;
            if (deferred == SizeToContent.Manual)
                return;
            _deferredSizeToContent = SizeToContent.Manual;

            // 只回滚本修正实际写过的轴（见 Prepare）：无条件把两轴置 NaN
            // 会覆盖消费方显式设置的另一轴（SizeToContent.Height +
            // Width=400 时宽度归调用方管）。消费方在 Show 后改过该轴的
            //（本地值已不是写入值）保留其修改。
            RestorePreparedValue(WidthProperty, _preparedWidth, _savedWidthLocal, _writtenWidth);
            RestorePreparedValue(HeightProperty, _preparedHeight, _savedHeightLocal, _writtenHeight);
            _preparedWidth = _preparedHeight = false;
            _savedWidthLocal = _savedHeightLocal = null;

            // 恢复 SizeToContent：仍是 Prepare 写下的 Manual 才还原，
            // 消费方在 Show 后改了 SizeToContent 就尊重其设置
            if (SizeToContent == SizeToContent.Manual)
                RestoreProperty(SizeToContentProperty, _savedSizeToContentLocal);
            _savedSizeToContentLocal = null;
        }

        private void RestorePreparedValue(
            DependencyProperty property, bool prepared, object saved, double written)
        {
            if (!prepared)
                return;
            object current = ReadLocalValue(property);
            // 本地值已不是本修正写入的值：消费方改过，保留
            if (!(current is double value) || value != written)
                return;
            RestoreProperty(property, saved);
        }

        // 还原本地值：未设 → ClearValue（样式/默认值随之恢复）、绑定 →
        // 重新挂回（Prepare 的 SetValue 把原绑定摘掉了）
        private void RestoreProperty(DependencyProperty property, object saved)
        {
            var binding = saved as System.Windows.Data.BindingExpression;
            if (binding != null)
            {
                System.Windows.Data.BindingOperations.SetBinding(
                    this, property, binding.ParentBinding);
                return;
            }
            if (saved == DependencyProperty.UnsetValue)
                ClearValue(property);
            else
                SetValue(property, saved);
        }
    }
}
