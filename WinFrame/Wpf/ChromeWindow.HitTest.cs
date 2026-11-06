using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using WinFrame.Interop;
using static WinFrame.Interop.NativeConstants;

namespace WinFrame
{
    /// <summary>
    /// ChromeWindow 的 NC 命中测试：HitTest 标注分发、resize 热区、
    /// NC 按钮消息与 hover/pressed 状态机。
    /// </summary>
    public partial class ChromeWindow
    {
        // ── HitTest（附加、可继承）──

        /// <summary>
        /// 元素的 NC 命中标注（值=HitTestCode，与 Win32 HT* 码一致）：命中
        /// 分发据此返回 NC 语义（Client 走客户区路由、Caption 可拖、三键
        /// 触发命令）。默认 Client（未标注=客户区路由）；标题栏模板整体
        /// 标注 Caption（整条可拖），子元素默认继承父级值。
        /// </summary>
        public static readonly DependencyProperty HitTestProperty =
            DependencyProperty.RegisterAttached(
                "HitTest",
                typeof(HitTestCode),
                typeof(ChromeWindow),
                new FrameworkPropertyMetadata(
                    HitTestCode.Client,
                    FrameworkPropertyMetadataOptions.Inherits));

        public static HitTestCode GetHitTest(DependencyObject obj)
            => (HitTestCode)obj.GetValue(HitTestProperty);

        public static void SetHitTest(DependencyObject obj, HitTestCode value)
            => obj.SetValue(HitTestProperty, value);

        // ── NC hover / pressed（附加、只读回写）──

        internal static readonly DependencyPropertyKey IsNonClientHoveredKey =
            DependencyProperty.RegisterAttachedReadOnly(
                "IsNonClientHovered", typeof(bool), typeof(ChromeWindow),
                new PropertyMetadata(false));

        public static readonly DependencyProperty IsNonClientHoveredProperty =
            IsNonClientHoveredKey.DependencyProperty;

        /// <summary>NC 悬停回写：供样式触发器呈现按钮悬停态。</summary>
        public static bool GetIsNonClientHovered(DependencyObject obj)
            => (bool)obj.GetValue(IsNonClientHoveredProperty);

        internal static readonly DependencyPropertyKey IsNonClientPressedKey =
            DependencyProperty.RegisterAttachedReadOnly(
                "IsNonClientPressed", typeof(bool), typeof(ChromeWindow),
                new PropertyMetadata(false));

        public static readonly DependencyProperty IsNonClientPressedProperty =
            IsNonClientPressedKey.DependencyProperty;

        /// <summary>NC 按下回写：供样式触发器呈现按钮按压态。</summary>
        public static bool GetIsNonClientPressed(DependencyObject obj)
            => (bool)obj.GetValue(IsNonClientPressedProperty);

        // NC hover/pressed 的当前归属元素
        private DependencyObject _ncHovered;
        private DependencyObject _ncPressed;

        // ═════════════════════════════════════════════════════════════
        //  NCHITTEST — resize 热区 + HitTest 标注分发
        // ═════════════════════════════════════════════════════════════

        private IntPtr HandleNcHitTest(nint lParam, ref bool handled)
        {
            int x = NativeMethods.GetXLParam(lParam);
            int y = NativeMethods.GetYLParam(lParam);

            // resize 热区优先（顶补偿带先判才有斜向角区，矩形比较兜左右底）
            HitTestCode resizeHitTest = GetTopEdgeResizeHitTest(x, y);
            if (resizeHitTest == HitTestCode.Nowhere)
                resizeHitTest = GetResizeHitTest(x, y);
            if (resizeHitTest != HitTestCode.Nowhere)
            {
                ClearNcHover();
                handled = true;
                return (IntPtr)(int)resizeHitTest;
            }

            // 标题栏区域内按 HitTest 标注分发；未标注默认 Caption（整条可拖）
            if (TryGetTitleBarScreenRect(out RECT titleBarBounds)
                && x >= titleBarBounds.left && x < titleBarBounds.right
                && y >= titleBarBounds.top && y < titleBarBounds.bottom)
            {
                Point pt = PointFromScreen(new Point(x, y));
                DependencyObject owner = GetHitTestOwner(InputHitTest(pt), out HitTestCode hitTest);
                bool isCaptionButton = IsCaptionButtonHitTest(hitTest);
                UpdateNcHover(isCaptionButton ? owner : null);
                if (isCaptionButton)
                    RequestNcMouseLeave();
                handled = true;
                // 显式 Nowhere=不声明，按区域默认（标题栏内 Caption 整条可拖）
                return (IntPtr)(int)(hitTest == HitTestCode.Nowhere
                    ? HitTestCode.Caption : hitTest);
            }

            // 客户区内显式标注（默认模板的 resize 手柄标 BottomRight）：非
            // Client/Nowhere 标注透传 NC 语义；方向码在不可 resize 态
            // （NoResize/最大化）忽略，防使用方常驻标注致误拖
            GetHitTestOwner(InputHitTest(PointFromScreen(new Point(x, y))), out HitTestCode annotation);
            if (annotation != HitTestCode.Client && annotation != HitTestCode.Nowhere
                && !(IsResizeHitTest(annotation) && (!IsResizable || WindowState != WindowState.Normal)))
            {
                ClearNcHover();
                handled = true;
                return (IntPtr)(int)annotation;
            }

            ClearNcHover();
            // 兜底：窗口矩形内未分类的点一律 HTCLIENT，不让 DefWindowProc
            // 按样式分类（NoResize 补的 WS_THICKFRAME 会把边缘判成系统 resize）
            NativeMethods.GetWindowRect(Handle, out RECT windowRect);
            if (x >= windowRect.left && x < windowRect.right
                && y >= windowRect.top && y < windowRect.bottom)
            {
                handled = true;
                return (IntPtr)(int)HitTestCode.Client;
            }
            return IntPtr.Zero;
        }

        /// <summary>
        /// 顶边 resize 补偿带：顶锚只有 0/1px，矩形比较里顶带几乎不存在——
        /// 把命中带自窗口顶向下延伸一个系统边框厚度（Windows Terminal 同款），
        /// 角区给斜向 HTTOPLEFT/HTTOPRIGHT；三键按钮上方不抢命中。
        /// </summary>
        private HitTestCode GetTopEdgeResizeHitTest(int x, int y)
        {
            if (!IsResizable || WindowState != WindowState.Normal)
                return HitTestCode.Nowhere;

            NativeMethods.GetWindowRect(Handle, out RECT wr);
            GetResizeBorderThickness(Handle, out int frameX, out int frameY);

            if (y < wr.top || y >= wr.top + frameY)
                return HitTestCode.Nowhere;

            // 三键按钮上方不抢 resize，让标题栏命中分发接管
            if (TryGetTitleBarScreenRect(out RECT tb)
                && x >= tb.left && x < tb.right && y >= tb.top && y < tb.bottom)
            {
                DependencyObject owner = GetHitTestOwner(
                    InputHitTest(PointFromScreen(new Point(x, y))),
                    out HitTestCode hitTest);
                if (IsCaptionButtonHitTest(hitTest))
                    return HitTestCode.Nowhere;
            }

            if (x < wr.left + frameX) return HitTestCode.TopLeft;
            if (x >= wr.right - frameX) return HitTestCode.TopRight;
            return HitTestCode.Top;
        }

        /// <summary>矩形比较 resize 命中：窗口矩形与客户区矩形之间的带。</summary>
        private HitTestCode GetResizeHitTest(int x, int y)
        {
            if (!IsResizable || WindowState != WindowState.Normal)
                return HitTestCode.Nowhere;

            NativeMethods.GetWindowRect(Handle, out RECT outer);
            NativeMethods.GetClientRect(Handle, out RECT inner);
            var topLeft = new POINT { X = inner.left, Y = inner.top };
            var bottomRight = new POINT { X = inner.right, Y = inner.bottom };
            NativeMethods.ClientToScreen(Handle, ref topLeft);
            NativeMethods.ClientToScreen(Handle, ref bottomRight);
            inner.left = topLeft.X;
            inner.top = topLeft.Y;
            inner.right = bottomRight.X;
            inner.bottom = bottomRight.Y;

            return GetResizeHitTest(x, y, outer, inner);
        }

        // 纯矩形比较（可单测）：inner 超出 outer 时放弃（几何异常防误判）
        internal static HitTestCode GetResizeHitTest(int x, int y, RECT outerBounds, RECT innerBounds)
        {
            if (innerBounds.left < outerBounds.left
                || innerBounds.top < outerBounds.top
                || innerBounds.right > outerBounds.right
                || innerBounds.bottom > outerBounds.bottom)
                return HitTestCode.Nowhere;

            bool left = x >= outerBounds.left && x < innerBounds.left;
            bool right = x >= innerBounds.right && x < outerBounds.right;
            bool top = y >= outerBounds.top && y < innerBounds.top;
            bool bottom = y >= innerBounds.bottom && y < outerBounds.bottom;

            if (top && left) return HitTestCode.TopLeft;
            if (top && right) return HitTestCode.TopRight;
            if (bottom && left) return HitTestCode.BottomLeft;
            if (bottom && right) return HitTestCode.BottomRight;
            if (top) return HitTestCode.Top;
            if (bottom) return HitTestCode.Bottom;
            if (left) return HitTestCode.Left;
            if (right) return HitTestCode.Right;
            return HitTestCode.Nowhere;
        }

        // ── NC 按钮消息 ──

        private IntPtr HandleNcLButtonDown(nint wParam, ref bool handled)
        {
            if (IsCaptionButtonHitTest((HitTestCode)(int)wParam))
            {
                handled = true;
                SetNcPressed();
            }
            return IntPtr.Zero;
        }

        private IntPtr HandleNcLButtonUp(nint wParam, ref bool handled)
        {
            HitTestCode ht = (HitTestCode)(int)wParam;
            if (IsCaptionButtonHitTest(ht))
            {
                handled = true;
                ClearNcPressed();
                if (ht == HitTestCode.Minimize)
                    MinimizeCommand.Execute(null);
                else if (ht == HitTestCode.Maximize)
                    MaximizeRestoreCommand.Execute(null);
                else if (ht == HitTestCode.Close)
                    CloseCommand.Execute(null);
            }
            return IntPtr.Zero;
        }

        private IntPtr HandleNcLButtonDblClk(nint wParam, ref bool handled)
        {
            // 仅拖拽区双击切最大化；三键双击不动作（不放大窗口）
            if ((HitTestCode)(int)wParam == HitTestCode.Caption && IsResizable)
            {
                handled = true;
                MaximizeRestoreCommand.Execute(null);
            }
            return IntPtr.Zero;
        }

        private IntPtr HandleNcMouseLeave()
        {
            ClearNcHover();
            ClearNcPressed();
            return IntPtr.Zero;
        }

        // ── WM_GETTITLEBARINFOEX：标题栏元素几何汇报 ──

        /// <summary>
        /// 按 HitTestCode 标注汇报标题栏元素矩形（屏幕物理像素）：shell
        /// 悬停最大化按钮时据此定位 Snap Layout 浮窗（触发条件=命中返回
        /// HTMAXBUTTON）。rgrect/rgstate 索引见 TITLEBARINFOEX 注释；
        /// 元素缺失（模板显隐折叠/无标注）填 STATE_SYSTEM_INVISIBLE，
        /// cbSize 不足不写（防越界）。
        /// </summary>
        private IntPtr HandleGetTitleBarInfoEx(nint lParam, ref bool handled)
        {
            var info = (TITLEBARINFOEX)Marshal.PtrToStructure(lParam, typeof(TITLEBARINFOEX));
            if (info.cbSize < (uint)Marshal.SizeOf(typeof(TITLEBARINFOEX)))
                return IntPtr.Zero;

            if (TryGetTitleBarScreenRect(out RECT titleBarBounds))
                info.rcTitleBar = titleBarBounds;

            // 槽 0/1 为 MSDN 保留位，不填
            FillCaptionButtonRect(ref info, 2, HitTestCode.Minimize);
            FillCaptionButtonRect(ref info, 3, HitTestCode.Maximize);
            FillCaptionButtonRect(ref info, 4, HitTestCode.Help);
            FillCaptionButtonRect(ref info, 5, HitTestCode.Close);

            Marshal.StructureToPtr(info, lParam, false);
            handled = true;
            return (IntPtr)1; // 与 DefWindowProc 返回值一致（TRUE）
        }

        // 槽位填充：按标注找可见元素，有则矩形+正常态，无则空+INVISIBLE
        private void FillCaptionButtonRect(
            ref TITLEBARINFOEX info, int index, HitTestCode hitTest)
        {
            FrameworkElement element = FindHitTestElement(hitTest);
            if (element != null)
            {
                info.rgrect[index] = GetElementScreenRect(element);
                info.rgstate[index] = 0;
            }
            else
            {
                info.rgstate[index] = STATE_SYSTEM_INVISIBLE;
            }
        }

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            ClearNcPressed();
            ClearNcHover();
        }

        // ── NC hover / pressed 状态机 ──

        private void UpdateNcHover(DependencyObject element)
        {
            if (element == _ncHovered) return;
            if (_ncHovered != null)
                _ncHovered.SetValue(IsNonClientHoveredKey, false);
            if (element != null)
                element.SetValue(IsNonClientHoveredKey, true);
            _ncHovered = element;
        }

        private void SetNcPressed()
        {
            if (_ncHovered == null) return;
            _ncHovered.SetValue(IsNonClientPressedKey, true);
            _ncPressed = _ncHovered;
        }

        private void ClearNcHover()
        {
            if (_ncHovered == null) return;
            _ncHovered.SetValue(IsNonClientHoveredKey, false);
            _ncHovered = null;
        }

        private void ClearNcPressed()
        {
            if (_ncPressed == null) return;
            _ncPressed.SetValue(IsNonClientPressedKey, false);
            _ncPressed = null;
        }

        // NC 鼠标跟踪：离开窗口即收 hover/pressed（按钮悬停不残留）
        private void RequestNcMouseLeave()
        {
            var tme = new TRACKMOUSEEVENT
            {
                cbSize = (uint)Marshal.SizeOf(typeof(TRACKMOUSEEVENT)),
                dwFlags = TME_NONCLIENT,
                hwndTrack = Handle,
            };
            NativeMethods.TrackMouseEvent(ref tme);
        }

        // ── Hit test 辅助 ──

        private static bool IsCaptionButtonHitTest(HitTestCode hitTest)
            => hitTest == HitTestCode.Minimize
            || hitTest == HitTestCode.Maximize
            || hitTest == HitTestCode.Close;

        // 方向码（resize 边/角）：范围与 WindowBase 拖拽分派一致
        private static bool IsResizeHitTest(HitTestCode hitTest)
            => hitTest >= HitTestCode.Left && hitTest <= HitTestCode.BottomRight;

        // 视觉树里首个可见的命中标注元素
        private FrameworkElement FindHitTestElement(HitTestCode hitTest)
            => WalkVisualForHitTest(this, hitTest);

        private static FrameworkElement WalkVisualForHitTest(DependencyObject parent, HitTestCode hitTest)
        {
            FrameworkElement element = parent as FrameworkElement;
            if (element != null && element.IsVisible && GetHitTest(element) == hitTest)
                return element;
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                FrameworkElement r = WalkVisualForHitTest(VisualTreeHelper.GetChild(parent, i), hitTest);
                if (r != null) return r;
            }
            return null;
        }

        // 命中元素沿同标注向上收拢到最高标注者（按钮内 Path 归按钮）
        private static DependencyObject GetHitTestOwner(
            IInputElement hit, out HitTestCode hitTest)
        {
            DependencyObject owner = hit as DependencyObject;
            if (owner == null)
            {
                hitTest = HitTestCode.Nowhere;
                return null;
            }

            hitTest = GetHitTest(owner);
            if (hitTest == HitTestCode.Nowhere || hitTest == HitTestCode.Client)
                return null; // 不声明/客户区路由：无 NC 归属

            DependencyObject parent;
            while ((parent = GetHitTestParent(owner)) != null
                && GetHitTest(parent) == hitTest)
            {
                owner = parent;
            }
            return owner;
        }

        private static DependencyObject GetHitTestParent(DependencyObject element)
        {
            FrameworkContentElement contentElement = element as FrameworkContentElement;
            if (contentElement != null)
                return contentElement.Parent;
            return VisualTreeHelper.GetParent(element);
        }

        // 拖拽区元素的屏幕矩形（标题栏命中分发的作用域）
        private bool TryGetTitleBarScreenRect(out RECT bounds)
        {
            FrameworkElement titleBar = FindHitTestElement(HitTestCode.Caption);
            if (titleBar != null && titleBar.ActualWidth > 0 && titleBar.ActualHeight > 0)
            {
                bounds = GetElementScreenRect(titleBar);
                return true;
            }
            bounds = default(RECT);
            return false;
        }

        private static RECT GetElementScreenRect(FrameworkElement element)
        {
            Point topLeft = element.PointToScreen(new Point(0, 0));
            Point bottomRight = element.PointToScreen(
                new Point(element.ActualWidth, element.ActualHeight));
            return new RECT
            {
                left = (int)Math.Floor(topLeft.X),
                top = (int)Math.Floor(topLeft.Y),
                right = (int)Math.Ceiling(bottomRight.X),
                bottom = (int)Math.Ceiling(bottomRight.Y),
            };
        }
    }
}
