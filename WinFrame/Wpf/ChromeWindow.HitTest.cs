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
                    FrameworkPropertyMetadataOptions.Inherits,
                    OnHitTestPropertyChanged));

        // 标注版本：任何 HitTest 标注写入都让它 +1，窗口侧据此重建
        // 「客户区标注」缓存（见 HasClientAreaAnnotation）
        private static int s_hitTestVersion;

        private static void OnHitTestPropertyChanged(
            DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            s_hitTestVersion++;
            // 标注后才挂入树的元素不会再有 DP 写入（local 值不变、继承值
            // 也可能不变）：Loaded 时再失效一次，否则客户区标注缓存不重建、
            // 方向码一直不生效。静态 handler 不捕获窗口；重复订阅先摘后挂。
            var visual = d as FrameworkElement;
            if (visual != null)
            {
                visual.Loaded -= OnAnnotatedElementLoaded;
                visual.Loaded += OnAnnotatedElementLoaded;
                return;
            }
            var content = d as FrameworkContentElement;
            if (content != null)
            {
                content.Loaded -= OnAnnotatedElementLoaded;
                content.Loaded += OnAnnotatedElementLoaded;
            }
        }

        private static void OnAnnotatedElementLoaded(object sender, RoutedEventArgs e)
        {
            s_hitTestVersion++;
        }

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

        // ── 客户区标注缓存 ──
        // 客户区里是否存在「NC 语义」的标注元素（默认模板的 resize 手柄）。
        // 为空时客户区命中不必跑 InputHitTest（它遍历整棵内容树，成本随
        // 内容规模增长）；非空则照原路径精判——保守，行为完全不变。
        // 缓存按标注版本失效；典型用法（XAML/模板里静态标注）在首次
        // NCHITTEST 时一次建好，此后 O(1)。
        private FrameworkElement[] _clientAnnotationElements;
        private int _clientAnnotationVersion = -1;

        private bool HasClientAreaAnnotation()
        {
            if (_clientAnnotationVersion != s_hitTestVersion)
            {
                _clientAnnotationVersion = s_hitTestVersion;
                _clientAnnotationElements = CollectClientAnnotationElements();
            }
            // 可见性实时读（默认模板的 resize 手柄常驻树、按 ResizeMode
            // Collapsed/Visible 切换）：Collapsed 的标注不参与命中，也不算数
            for (int i = 0; i < _clientAnnotationElements.Length; i++)
            {
                if (_clientAnnotationElements[i].IsVisible)
                    return true;
            }
            return false;
        }

        private FrameworkElement[] CollectClientAnnotationElements()
        {
            var list = new System.Collections.Generic.List<FrameworkElement>();
            Collect(this);
            return list.ToArray();

            void Collect(DependencyObject parent)
            {
                if (parent is FrameworkElement element
                    && IsClientAreaAnnotationCode(GetHitTest(element)))
                {
                    list.Add(element);
                }
                int count = VisualTreeHelper.GetChildrenCount(parent);
                for (int i = 0; i < count; i++)
                    Collect(VisualTreeHelper.GetChild(parent, i));
            }
        }

        // 标题栏系标注（Caption/SystemMenu/三键）由标题栏分支先行处理，
        // 与本缓存无关；客户区路由与不声明同样不算
        private static bool IsClientAreaAnnotationCode(HitTestCode code)
            => code != HitTestCode.Client
            && code != HitTestCode.Nowhere
            && code != HitTestCode.Caption
            && code != HitTestCode.SystemMenu
            && !IsCaptionButtonHitTest(code);

        // ═════════════════════════════════════════════════════════════
        //  NCHITTEST — resize 热区 + HitTest 标注分发
        // ═════════════════════════════════════════════════════════════

        private IntPtr HandleNcHitTest(nint lParam, ref bool handled)
        {
            int x = NativeMethods.GetXLParam(lParam);
            int y = NativeMethods.GetYLParam(lParam);

            // 几何与资格一次取清：本函数每次 NCHITTEST 都跑（鼠标移动每帧），
            // 窗口矩形原先是 resize 两段与兜底各取一次，资格也是各判各的
            bool fullScreen = IsFullScreen;
            bool canResize = !fullScreen
                && IsResizable && WindowState == WindowState.Normal;
            if (!TryGetWindowScreenRect(out RECT windowRect))
                return IntPtr.Zero;

            // resize 热区优先（顶补偿带先判才有斜向角区，矩形比较兜左右底）；
            // 全屏窗口即整个屏幕，禁 resize 命中
            if (canResize)
            {
                HitTestCode resizeHitTest = GetTopEdgeResizeHitTest(x, y, windowRect);
                if (resizeHitTest == HitTestCode.Nowhere)
                    resizeHitTest = GetResizeHitTest(x, y, windowRect);
                if (resizeHitTest != HitTestCode.Nowhere)
                {
                    handled = true;
                    return (IntPtr)(int)resizeHitTest;
                }
            }

            // 标题栏区域内按 HitTest 标注分发；未标注默认 Caption（整条可拖）。
            // hover 不在这里更新：系统会用**旧坐标**重复探测 NCHITTEST
            //（日志实证：光标已移到关闭，仍收到初始位置的 HTMAXBUTTON
            // 查询），在此更新会把 hover 拉回旧按钮、与 NCMOUSEMOVE 交替
            // 闪烁——hover 只由 NCMOUSEMOVE/NCMOUSELEAVE 驱动
            if (TryGetTitleBarScreenRect(out RECT titleBarBounds)
                && x >= titleBarBounds.left && x < titleBarBounds.right
                && y >= titleBarBounds.top && y < titleBarBounds.bottom)
            {
                Point pt = PointFromScreen(new Point(x, y));
                GetHitTestOwner(InputHitTest(pt), out HitTestCode hitTest);
                handled = true;
                // 显式 Nowhere=不声明，按区域默认（标题栏内 Caption 整条可拖）
                HitTestCode resolved = hitTest == HitTestCode.Nowhere
                    ? HitTestCode.Caption : hitTest;
                // 图标（SystemMenu 标注）：菜单可弹才认（单击弹菜单/双击执行
                // 默认项/拖动移动由接管方代发，见 WindowBase.SystemMenu）；不可弹
                // 降级 Caption——图标区保持标题栏可拖语义（与启用前一致）
                if (resolved == HitTestCode.SystemMenu && !CanShowSystemMenu)
                    resolved = HitTestCode.Caption;
                // 全屏标题栏纯展示（默认模板已折叠；自定义模板保留标题栏时
                // 兜底）：caption（拖拽/双击最大化）与最大化按钮降级为普通
                // 客户区命中，min/close/help 保持可用
                if (IsFullScreen
                    && (resolved == HitTestCode.Caption || resolved == HitTestCode.Maximize
                        || resolved == HitTestCode.SystemMenu))
                {
                    resolved = HitTestCode.Client;
                }
                return (IntPtr)(int)MirrorDirectionForRtl(resolved);
            }

            // 客户区内显式标注（默认模板的 resize 手柄标 BottomRight）：非
            // Client/Nowhere 标注透传 NC 语义；方向码在不可 resize 态
            // （NoResize/最大化/全屏）忽略，防使用方常驻标注致误拖。
            //
            // 无客户区标注的窗口（绝大多数）跳过 InputHitTest——它遍历整棵
            // 内容树，成本随内容规模增长（实测 2000 元素内容 68µs/次，
            // 而鼠标移动每帧都会进本函数）
            if (HasClientAreaAnnotation())
            {
                GetHitTestOwner(
                    InputHitTest(PointFromScreen(new Point(x, y))), out HitTestCode annotation);
                if (annotation != HitTestCode.Client && annotation != HitTestCode.Nowhere
                    && !(IsResizeHitTest(annotation) && !canResize))
                {
                    handled = true;
                    return (IntPtr)(int)MirrorDirectionForRtl(annotation);
                }
            }

            // 兜底：窗口矩形内未分类的点一律 HTCLIENT，不让 DefWindowProc
            // 按样式分类（NoResize 补的 WS_THICKFRAME 会把边缘判成系统 resize）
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
        private HitTestCode GetTopEdgeResizeHitTest(int x, int y, RECT wr)
        {
            // 先用窗口矩形粗判：绝大多数鼠标位置不在窗口顶行附近，
            // 早退免掉边框厚度换算（本函数每次 NCHITTEST 都跑）
            if (y < wr.top || y >= wr.bottom)
                return HitTestCode.Nowhere;

            GetResizeBorderThickness(out int frameX, out int frameY);

            if (y >= wr.top + frameY)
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

        /// <summary>
        /// 矩形比较 resize 命中：窗口矩形与客户区矩形之间的带。客户区矩形
        /// 经 <see cref="WindowBase.TryGetClientScreenRect"/>（RTL 两极归一，
        /// 见 WindowBase.Geometry.cs）。
        /// </summary>
        private HitTestCode GetResizeHitTest(int x, int y, RECT outer)
        {
            if (!TryGetClientScreenRect(out RECT inner))
                return HitTestCode.Nowhere;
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

        // ── NC 按钮消息（按下捕获-释放判定）──

        private IntPtr HandleNcLButtonDown(nint wParam, ref bool handled)
        {
            HitTestCode ht = (HitTestCode)(int)wParam;
            if (IsCaptionButtonHitTest(ht))
            {
                handled = true;
                SetNcPressed(ht);
                // 捕获光标：释放通知必达（拖出按钮/窗口外也能收口），
                // 捕获期间鼠标消息以客户区形式进来（NC 族停发），见
                // HandleCapturedMouseMove/HandleCapturedLButtonUp
                NativeMethods.SetCapture(Handle);
            }
            return IntPtr.Zero;
        }

        private IntPtr HandleNcLButtonUp(nint wParam, ref bool handled)
        {
            HitTestCode ht = (HitTestCode)(int)wParam;
            if (IsCaptionButtonHitTest(ht) || _ncPressed != null)
            {
                handled = true;
                // SetCapture 后释放走 WM_LBUTTONUP；这里兜注入/未捕获路径
                NativeMethods.ReleaseCapture();
                ReleaseNcButton(ht);
            }
            return IntPtr.Zero;
        }

        private IntPtr HandleNcLButtonDblClk(nint wParam, ref bool handled)
        {
            HitTestCode ht = (HitTestCode)(int)wParam;
            // 仅拖拽区双击切最大化
            if (ht == HitTestCode.Caption && IsResizable)
            {
                handled = true;
                MaximizeRestoreCommand.Execute(null);
            }
            else if (IsCaptionButtonHitTest(ht))
            {
                // 三键 DBLCLK 是系统对快速连点第二击的合成（第一击的
                // DOWN/UP 已执行过一次命令）：第二击若吞掉，用户会看到
                //「点最大化后再点还原没反应」。执行与单击相同的命令，
                // 逐击语义与原生一致
                handled = true;
                ExecuteCaptionButtonCommand(ht);
            }
            return IntPtr.Zero;
        }

        // 捕获期鼠标移动（客户区消息，lParam=客户区物理像素）：NC 族停发，
        // 手动重查命中刷新 hover——按住拖过按钮高亮切换、拖出即灭
        private IntPtr HandleCapturedMouseMove(nint lParam)
        {
            if (_ncPressed == null)
                return IntPtr.Zero;
            UpdateNcHover(GetCaptionButtonAt(ClientToScreenPoint(lParam), out HitTestCode ignored));
            return IntPtr.Zero;
        }

        // 捕获期释放（SetCapture 后必达）：释放在按下同键才执行命令
        private IntPtr HandleCapturedLButtonUp(nint lParam, ref bool handled)
        {
            if (_ncPressed == null)
                return IntPtr.Zero;
            handled = true;
            NativeMethods.ReleaseCapture();
            POINT screen = ClientToScreenPoint(lParam);
            GetCaptionButtonAt(screen, out HitTestCode ht);
            // 命中失败兜底：最大化/还原瞬间布局在动，InputHitTest 可能
            // 落空（表现为「点击还原没反应」）。释放点仍在按下元素的
            // 屏幕矩形内就按按下码执行；在矩形外仍按拖出取消处理
            if (ht == HitTestCode.Nowhere && IsPointInElement(_ncPressed, screen))
                ht = GetHitTest(_ncPressed);
            ReleaseNcButton(ht); // 非按钮点=Nowhere→不同键→只清不执行
            return IntPtr.Zero;
        }

        private static bool IsPointInElement(DependencyObject element, POINT screen)
        {
            var visual = element as FrameworkElement;
            if (visual == null || !visual.IsVisible)
                return false;
            RECT bounds = GetElementScreenRect(visual);
            return screen.X >= bounds.left && screen.X < bounds.right
                && screen.Y >= bounds.top && screen.Y < bounds.bottom;
        }

        /// <summary>
        /// 释放收口：释放与按下同键才执行命令（按住拖到别处释放=取消，
        /// 原生按钮语义），pressed 归属清除。
        /// </summary>
        private void ReleaseNcButton(HitTestCode releaseHit)
        {
            bool sameKey = _ncPressed != null && GetHitTest(_ncPressed) == releaseHit;
            ClearNcPressed();
            if (!sameKey)
                return;
            ExecuteCaptionButtonCommand(releaseHit);
        }

        // 三键命令分派（单击释放与双击第二击共用）
        private void ExecuteCaptionButtonCommand(HitTestCode hitTest)
        {
            if (hitTest == HitTestCode.Minimize)
                MinimizeCommand.Execute(null);
            else if (hitTest == HitTestCode.Maximize)
                MaximizeRestoreCommand.Execute(null);
            else if (hitTest == HitTestCode.Close)
                CloseCommand.Execute(null);
            else if (hitTest == HitTestCode.Help)
                EnterHelpModeCommand.Execute(null); // 与原生"?"同语义：进帮助模式而非直发请求
        }

        private IntPtr HandleNcMouseLeave()
        {
            // OS 会误报 NCMOUSELEAVE（消费侧实测：ToolTip 显示/Snap 浮窗
            // 弹出时，鼠标并未离开按钮）：复查光标位置再决定
            if (NativeMethods.GetCursorPos(out POINT cursor))
            {
                DependencyObject owner = GetCaptionButtonAt(cursor, out HitTestCode ignored);
                if (owner != null)
                {
                    // 复查命中三键：可能是误报，也可能光标已移到另一个按钮
                    //（Snap 浮窗期间系统不派发 NCHITTEST，hover 会停在旧
                    // 按钮上）。按当前光标切换 hover，不能只保留旧值——
                    // 否则最大化保持高亮、关闭不变色。
                    // 不在本分支重注册 TME_LEAVE：按住按钮时系统会以每
                    // ~1ms 一次的频率误报 leave，重注册会放大成风暴
                    //（日志实测）；跟踪由 NCMOUSEMOVE 每帧续订
                    UpdateNcHover(owner);
                    return IntPtr.Zero;
                }
            }
            ClearNcHover();
            ClearNcPressed();
            return IntPtr.Zero;
        }

        // NC 鼠标移动：系统在标题栏区域每帧发（Snap 浮窗接管 NCHITTEST
        // 期间也到，日志实证）——hover 与一次性 TME_LEAVE 跟踪都靠它维持，
        // 不再依赖 NCHITTEST 是否被派发
        private IntPtr HandleNcMouseMove(nint lParam)
        {
            var screen = new POINT
            {
                X = NativeMethods.GetXLParam(lParam),
                Y = NativeMethods.GetYLParam(lParam),
            };
            DependencyObject owner = GetCaptionButtonAt(screen, out HitTestCode ignored);
            UpdateNcHover(owner);
            if (owner != null)
                RequestNcMouseLeave();
            return IntPtr.Zero;
        }

        // 主动按光标刷新 NC hover：窗口出现在光标下（鼠标未移动，不会
        // 自发 NCHITTEST）——激活后按当前光标刷新一次
        private void RefreshNcHoverFromCursor()
        {
            if (!TryGetTitleBarScreenRect(out RECT titleBar))
                return;
            if (!NativeMethods.GetCursorPos(out POINT cursor))
                return;
            // 标题栏外由 NCHITTEST 路径负责清理，这里不越权
            if (cursor.X < titleBar.left || cursor.X >= titleBar.right
                || cursor.Y < titleBar.top || cursor.Y >= titleBar.bottom)
            {
                return;
            }
            DependencyObject owner = GetCaptionButtonAt(cursor, out HitTestCode ignored);
            if (owner != null)
            {
                UpdateNcHover(owner);
                RequestNcMouseLeave();
            }
            else
            {
                UpdateNcHover(null);
            }
        }

        // 窗口出现时鼠标可能已停在按钮上（未移动不产生 NCHITTEST）：
        // 激活后按当前光标刷新一次
        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background,
                new ExecuteCallback(RefreshNcHoverFromCursor));
        }

        /// <summary>
        /// 屏幕点上的三键命中（hover 归属+码）：不在标题栏三键上返回 null。
        /// NCMOUSELEAVE 误报复查与捕获期命中重查共用。
        /// </summary>
        private DependencyObject GetCaptionButtonAt(POINT screenPoint, out HitTestCode hitTest)
        {
            hitTest = HitTestCode.Nowhere;
            if (!TryGetTitleBarScreenRect(out RECT bounds))
                return null;
            if (screenPoint.X < bounds.left || screenPoint.X >= bounds.right
                || screenPoint.Y < bounds.top || screenPoint.Y >= bounds.bottom)
                return null;
            DependencyObject owner = GetHitTestOwner(
                InputHitTest(PointFromScreen(new Point(screenPoint.X, screenPoint.Y))),
                out HitTestCode hit);
            if (!IsCaptionButtonHitTest(hit))
                return null;
            hitTest = hit;
            return owner;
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

            // 四键与标题栏矩形都只在标题栏子树内：从标题栏元素开始遍历，
            // 不再从窗口根遍历整棵内容树。系统悬停最大化按钮时会高频发
            // 本消息（Snap 浮窗定位，鼠标移动每帧）——原先每次遍历完整
            // 内容树且不提前停止（实测 2000 元素内容 223µs/次），快速划过
            // 标题栏按钮时表现为卡顿；槽 0/1 为 MSDN 保留位，不填
            var buttons = new FrameworkElement[4];
            FrameworkElement titleBar = FindHitTestElement(HitTestCode.Caption);
            if (titleBar != null && titleBar.ActualWidth > 0 && titleBar.ActualHeight > 0)
            {
                info.rcTitleBar = GetElementScreenRect(titleBar);
                CollectCaptionButtonElements(titleBar, buttons);
            }
            FillCaptionButtonRect(ref info, 2, buttons[0]);
            FillCaptionButtonRect(ref info, 3, buttons[1]);
            FillCaptionButtonRect(ref info, 4, buttons[2]);
            FillCaptionButtonRect(ref info, 5, buttons[3]);

            Marshal.StructureToPtr(info, lParam, false);
            handled = true;
            return (IntPtr)1; // 与 DefWindowProc 返回值一致（TRUE）
        }

        // 顺序：最小化 / 最大化 / 帮助 / 关闭（对应上报槽 2~5）。
        // 返回 true=四槽已齐，可提前停止（调用方从标题栏元素进入，
        // 遍历范围限定在标题栏子树，不随内容规模增长）
        private static bool CollectCaptionButtonElements(
            DependencyObject parent, FrameworkElement[] found)
        {
            if (parent is FrameworkElement element && element.IsVisible)
            {
                switch (GetHitTest(element))
                {
                    case HitTestCode.Minimize:
                        if (found[0] == null) found[0] = element;
                        break;
                    case HitTestCode.Maximize:
                        if (found[1] == null) found[1] = element;
                        break;
                    case HitTestCode.Help:
                        if (found[2] == null) found[2] = element;
                        break;
                    case HitTestCode.Close:
                        if (found[3] == null) found[3] = element;
                        break;
                }
                if (found[0] != null && found[1] != null
                    && found[2] != null && found[3] != null)
                {
                    return true;
                }
            }
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                if (CollectCaptionButtonElements(VisualTreeHelper.GetChild(parent, i), found))
                    return true;
            }
            return false;
        }

        // 槽位填充：有可见元素则矩形+正常态，无则空+INVISIBLE
        private static void FillCaptionButtonRect(
            ref TITLEBARINFOEX info, int index, FrameworkElement element)
        {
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
        // _ncPressed 是按下归属（保留到释放判定）；pressed 视觉跟随光标
        // （在按下键上才显示按压，拖出即弹起、拖回恢复）

        private void UpdateNcHover(DependencyObject element)
        {
            if (element == _ncHovered) return;
            if (_ncHovered != null)
                _ncHovered.SetValue(IsNonClientHoveredKey, false);
            // pressed 视觉跟随光标：迁移前清旧视觉（归属 _ncPressed 保留
            // 到释放判定）；到达按下键恢复按压
            if (_ncPressed != null && _ncPressed != element)
                _ncPressed.SetValue(IsNonClientPressedKey, false);
            if (element != null)
            {
                element.SetValue(IsNonClientHoveredKey, true);
                if (element == _ncPressed)
                    element.SetValue(IsNonClientPressedKey, true);
            }
            _ncHovered = element;
        }

        // 按下归属按 wParam 码定（注入路径可能无 hover 前置）
        private void SetNcPressed(HitTestCode hitTest)
        {
            FrameworkElement element = FindHitTestElement(hitTest);
            if (element == null) return;
            element.SetValue(IsNonClientPressedKey, true);
            _ncPressed = element;
        }

        private void ClearNcHover()
        {
            if (_ncHovered != null)
            {
                _ncHovered.SetValue(IsNonClientHoveredKey, false);
                _ncHovered = null;
            }
            if (_ncPressed != null)
                _ncPressed.SetValue(IsNonClientPressedKey, false);
        }

        private void ClearNcPressed()
        {
            if (_ncPressed == null) return;
            _ncPressed.SetValue(IsNonClientPressedKey, false);
            _ncPressed = null;
        }

        // TRACKMOUSEEVENT 大小（结构固定，不每次反射）
        private static readonly int s_trackMouseEventSize =
            Marshal.SizeOf(typeof(TRACKMOUSEEVENT));

        // NC 鼠标跟踪：离开窗口即收 hover/pressed（按钮悬停不残留）；
        // TME_LEAVE 与 TME_NONCLIENT 同订（MSDN 组合语义）
        private void RequestNcMouseLeave()
        {
            var tme = new TRACKMOUSEEVENT
            {
                cbSize = (uint)s_trackMouseEventSize,
                dwFlags = TME_LEAVE | TME_NONCLIENT,
                hwndTrack = Handle,
            };
            NativeMethods.TrackMouseEvent(ref tme);
        }

        // ── Hit test 辅助 ──

        private static bool IsCaptionButtonHitTest(HitTestCode hitTest)
            => hitTest == HitTestCode.Minimize
            || hitTest == HitTestCode.Maximize
            || hitTest == HitTestCode.Close
            || hitTest == HitTestCode.Help;

        // 方向码（resize 边/角）：范围与 WindowBase 拖拽分派一致
        private static bool IsResizeHitTest(HitTestCode hitTest)
            => hitTest >= HitTestCode.Left && hitTest <= HitTestCode.BottomRight;

        /// <summary>
        /// RTL 下标注方向码的左右互换。FlowDirection=RightToLeft 会镜像客户区
        /// 布局（WPF 对 HorizontalAlignment 亦左右互换：模板里
        /// HorizontalAlignment="Right" 的 resize 手柄实测跑到窗口左下角），
        /// 而标注值是写死的语义码——不互换则视觉在左、命中码报 Right，
        /// 拖拽改的是屏幕右边那侧。使用方按 LTR 直觉标注即可，库适配 RTL。
        /// 上下方向与左右对称的角无关；Caption/三键等非方向码不受影响。
        /// </summary>
        private HitTestCode MirrorDirectionForRtl(HitTestCode hitTest)
        {
            if (!IsRightToLeft)
                return hitTest;
            switch (hitTest)
            {
                case HitTestCode.Left: return HitTestCode.Right;
                case HitTestCode.Right: return HitTestCode.Left;
                case HitTestCode.TopLeft: return HitTestCode.TopRight;
                case HitTestCode.TopRight: return HitTestCode.TopLeft;
                case HitTestCode.BottomLeft: return HitTestCode.BottomRight;
                case HitTestCode.BottomRight: return HitTestCode.BottomLeft;
                default: return hitTest;
            }
        }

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

        // 拖拽区元素的屏幕矩形（标题栏命中分发的作用域 + 系统菜单弹出锚点：
        // 自绘标题栏高度即菜单纵坐标，不回落原生）
        internal override bool TryGetTitleBarScreenRect(out RECT bounds)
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

        /// <summary>
        /// 元素的屏幕矩形。FlowDirection=RightToLeft 时局部 X 轴被镜像：
        /// 局部 (0,0) 映射到屏幕**右**边缘、(Width,Height) 到左边缘，直接
        /// 当成 left/top 与 right/bottom 会得到 left&gt;right 的倒矩形，
        /// 随之所有「点在矩形内」的判断全部落空（实测 RTL 下标题栏整条
        /// 命中退化成 HTCLIENT，三键点不动）。故按两极取小/取大。
        /// </summary>
        private static RECT GetElementScreenRect(FrameworkElement element)
        {
            Point corner0 = element.PointToScreen(new Point(0, 0));
            Point corner1 = element.PointToScreen(
                new Point(element.ActualWidth, element.ActualHeight));
            return new RECT
            {
                left = (int)Math.Floor(Math.Min(corner0.X, corner1.X)),
                top = (int)Math.Floor(Math.Min(corner0.Y, corner1.Y)),
                right = (int)Math.Ceiling(Math.Max(corner0.X, corner1.X)),
                bottom = (int)Math.Ceiling(Math.Max(corner0.Y, corner1.Y)),
            };
        }
    }
}
