using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WinFrame.Interop;
using WinFrame.Native;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;
using WpfDataObject = System.Windows.DataObject;
using WpfIDataObject = System.Windows.IDataObject;

namespace WinFrame
{
    /// <summary>
    /// Shell 拖放源端：给数据对象挂拖放图像（IDragSourceHelper2），
    /// 经 WPF DoDragDrop 发起拖放，并在 GiveFeedback 中刷新 Shell
    /// 拖放窗口；分层拖放窗口不可用时（提权进程 UIPI 拦截、旧系统、
    /// helper 缺失）用独立的 layered 图像窗口兜底，光标始终是 WPF/系统
    /// 光标（图像与指针不合成，尺寸/阴影由系统渲染）。文件拖放优先
    /// SHCreateDataObject（完整 Shell 语义）。
    /// </summary>
    public static class ShellDragSource
    {
        private static readonly object _constructorSync = new object();
        private static ConstructorInfo _comDataObjectConstructor;
        private static bool _constructorResolved;

        /// <summary>
        /// 发起拖放（图像左下角对齐光标）。dragImage 为 null 时不挂图像。
        /// </summary>
        public static DragDropEffects DoDragDrop(DependencyObject dragSource,
            WpfIDataObject data, DragDropEffects allowedEffects, ImageSource dragImage)
        {
            if (dragImage == null)
                return DoDragDropCore(dragSource, data, allowedEffects, null, new Point(), true);
            return DoDragDrop(dragSource, data, allowedEffects, dragImage,
                new Point(0, dragImage.Height));
        }

        /// <summary>发起拖放，dragImageOffset 是光标在图像中的位置（DIP）。</summary>
        public static DragDropEffects DoDragDrop(DependencyObject dragSource,
            WpfIDataObject data, DragDropEffects allowedEffects,
            ImageSource dragImage, Point dragImageOffset)
        {
            return DoDragDrop(dragSource, data, allowedEffects, dragImage, dragImageOffset, true);
        }

        /// <summary>
        /// 发起拖放；showCursorFallback 为 true（默认）时，Shell 分层拖放
        /// 窗口不可用的场景改用自己的 layered 图像窗口跟随光标（指针仍是
        /// 系统原生光标，否则拖动全程无图像）。
        /// </summary>
        public static DragDropEffects DoDragDrop(DependencyObject dragSource,
            WpfIDataObject data, DragDropEffects allowedEffects,
            ImageSource dragImage, Point dragImageOffset, bool showCursorFallback)
        {
            return DoDragDropCore(dragSource, data, allowedEffects,
                dragImage, dragImageOffset, showCursorFallback);
        }

        /// <summary>文件拖放（图像左下角对齐光标）：先试完整 Shell 语义的数据对象。</summary>
        public static DragDropEffects DoDragDropFiles(DependencyObject dragSource,
            string[] files, DragDropEffects allowedEffects, ImageSource dragImage)
        {
            if (dragImage == null)
                return DoDragDropFilesCore(
                    dragSource, files, allowedEffects, null, new Point(), true);
            return DoDragDropFiles(dragSource, files, allowedEffects, dragImage,
                new Point(0, dragImage.Height));
        }

        /// <summary>文件拖放，dragImageOffset 是光标在图像中的位置（DIP）。</summary>
        public static DragDropEffects DoDragDropFiles(DependencyObject dragSource,
            string[] files, DragDropEffects allowedEffects,
            ImageSource dragImage, Point dragImageOffset)
        {
            return DoDragDropFilesCore(
                dragSource, files, allowedEffects, dragImage, dragImageOffset, true);
        }

        /// <summary>文件拖放；showCursorFallback 语义同 DoDragDrop。</summary>
        public static DragDropEffects DoDragDropFiles(DependencyObject dragSource,
            string[] files, DragDropEffects allowedEffects,
            ImageSource dragImage, Point dragImageOffset, bool showCursorFallback)
        {
            return DoDragDropFilesCore(dragSource, files, allowedEffects,
                dragImage, dragImageOffset, showCursorFallback);
        }

        private static DragDropEffects DoDragDropCore(DependencyObject dragSource,
            WpfIDataObject data, DragDropEffects allowedEffects,
            ImageSource dragImage, Point dragImageOffset, bool showCursorFallback)
        {
            if (dragSource == null) throw new ArgumentNullException(nameof(dragSource));
            if (data == null) throw new ArgumentNullException(nameof(data));

            // ShellDataObject 直接传入时保持原实例（调用方可能已自定义格式）
            var shellData = data as ShellDataObject;
            if (shellData != null)
                return DragCom(dragSource, shellData, allowedEffects,
                    dragImage, dragImageOffset, showCursorFallback);

            var converted = ShellDataObject.FromDataObject(data);
            try
            {
                return DragCom(dragSource, converted, allowedEffects,
                    dragImage, dragImageOffset, showCursorFallback);
            }
            finally
            {
                converted.Dispose();
            }
        }

        private static DragDropEffects DoDragDropFilesCore(DependencyObject dragSource,
            string[] files, DragDropEffects allowedEffects,
            ImageSource dragImage, Point dragImageOffset, bool showCursorFallback)
        {
            if (dragSource == null) throw new ArgumentNullException(nameof(dragSource));
            if (files == null || files.Length == 0)
                throw new ArgumentException(
                    "The file list must not be empty.", nameof(files));

            ComDataObject data;
            ShellDataObject fallback = null;
            if (!ShellDataObjectFactory.TryCreateForFiles(files, out data))
            {
                // 旧系统/路径无效/创建失败：回退自实现 CF_HDROP
                // （无 Shell 扩展格式；跨目录已由工厂用桌面 PIDL 支持）
                fallback = new ShellDataObject();
                fallback.SetFileDrop(files);
                data = fallback;
            }

            try
            {
                return DragCom(dragSource, data, allowedEffects,
                    dragImage, dragImageOffset, showCursorFallback);
            }
            finally
            {
                // SHCreateDataObject 返回原生 COM 对象（RCW）释放本方法持有的
                // 那一份；回退对象是本方法创建的，释放介质。
                // 用 ReleaseComObject 而非 FinalReleaseComObject：后者无视引用
                // 计数直接归零，会连带作废 WPF DataObject 等共享同一 RCW 的
                // 持有者（包装见 WrapComDataObject），留下悬空 RCW
                if (fallback != null) fallback.Dispose();
                else Marshal.ReleaseComObject(data);
            }
        }

        private static DragDropEffects DragCom(DependencyObject dragSource,
            ComDataObject data, DragDropEffects allowedEffects,
            ImageSource dragImage, Point dragImageOffset, bool showCursorFallback)
        {
            WpfDataObject wpfData = WrapComDataObject(data);
            if (wpfData == null)
            {
                // 反射入口不可用：退回 WPF 托管值路径（自定义 Shell 格式丢失）
                var managed = data as ShellDataObject;
                if (managed == null)
                    throw new InvalidOperationException(
                        "This runtime does not expose WPF's COM data object " +
                        "bridging constructor; the drag cannot be started.");
                wpfData = new WpfDataObject(managed);
            }

            // 位图快照一次：helper 写 DragImageBits 与兜底图像窗口共用，
            // 拖放过程中跨 DPI 显示器不重算
            DragImage snapshot = RenderDragImage(dragSource, dragImage);
            ApplyDragImage(data, snapshot, dragImageOffset);

            // 兜底：图像用独立的 layered 窗口显示（与 Shell 的分层拖放
            // 窗口同构）；光标不自己构造，直接用系统光标（Cursors.Arrow/
            // No）——形状、尺寸、阴影完全由系统按用户指针方案与 DPI 渲染。
            // 偏移与 SHDRAGIMAGE.ptOffset 同义（光标在图像内的物理像素位置）
            DragImageWindow imageWindow = null;
            int imageOffsetX = 0;
            int imageOffsetY = 0;
            if (showCursorFallback && snapshot != null)
            {
                imageOffsetX = (int)Math.Round(dragImageOffset.X * snapshot.ScaleX);
                imageOffsetY = (int)Math.Round(dragImageOffset.Y * snapshot.ScaleY);
                imageWindow = DragImageWindow.TryCreate(snapshot.PixelWidth,
                    snapshot.PixelHeight, snapshot.BgraPixels, FallbackImageOpacityPercent);
            }

            // 拖放中 Shell 按 DragWindow 维护拖放窗口：源窗口状态变化后
            // 刷新一次。光标按三种情形处理（都需要自己接管——OLE 的
            // 默认拖放光标（DRAGDROP_S_USEDEFAULTCURSORS）是 ole32 的
            // 「箭头 + 虚线方框」，与 Explorer 的纯指针观感不同）：
            //   Shell 在显示图像 → 纯箭头/禁止（按目标端当前 effect）
            //     ——系统光标本身，热点准确，用户据此判断落点
            //   两者都不可用且未关闭兜底 → 图像窗口跟随 + 同一个系统光标
            //   无图像（未提供或渲染失败）→ 保持 WPF 默认光标
            GiveFeedbackEventHandler handler = delegate(object sender, GiveFeedbackEventArgs e)
            {
                bool shellVisible = ShellDragDrop.IsShowingLayered(data)
                    || ShellDragDrop.TryGetDragWindow(data, out _);
                if (shellVisible)
                    ShellDragDrop.TryRefreshDragWindow(data);

                Cursor cursor;
                if (!shellVisible && imageWindow != null)
                {
                    // 兜底：图像窗口跟随光标（左上角 = 光标 − 图像内偏移）
                    POINT point;
                    if (NativeMethods.GetCursorPos(out point))
                        imageWindow.MoveTo(point.X - imageOffsetX, point.Y - imageOffsetY);
                    cursor = GetEffectCursor(e.Effects);
                }
                else if (snapshot != null)
                {
                    if (imageWindow != null) imageWindow.Hide();
                    cursor = GetEffectCursor(e.Effects);
                }
                else
                    return;   // 无图像：不接管，保持 WPF 默认

                if (!ReferenceEquals(Mouse.OverrideCursor, cursor))
                    Mouse.OverrideCursor = cursor;
                e.Handled = true;
                e.UseDefaultCursors = false;
            };
            DragDrop.AddGiveFeedbackHandler(dragSource, handler);
            try
            {
                return DragDrop.DoDragDrop(dragSource, wpfData, allowedEffects);
            }
            finally
            {
                DragDrop.RemoveGiveFeedbackHandler(dragSource, handler);
                Mouse.OverrideCursor = null;
                if (imageWindow != null) imageWindow.Dispose();
            }
        }

        /// <summary>
        /// 用 WPF 的 internal 构造 DataObject(ComTypes.IDataObject) 把自实现
        /// 数据对象作为 WPF 数据对象的底层：IDragSourceHelper 与 DoDragDrop
        /// 共享同一实例，格式与介质不经托管值往返。反射失败返回 null。
        /// </summary>
        private static WpfDataObject WrapComDataObject(ComDataObject data)
        {
            ConstructorInfo constructor = ResolveComDataObjectConstructor();
            if (constructor == null) return null;

            try
            {
                return (WpfDataObject)constructor.Invoke(new object[] { data });
            }
            catch (TargetInvocationException)
            {
                return null;
            }
            catch (MemberAccessException)
            {
                return null;
            }
        }

        private static ConstructorInfo ResolveComDataObjectConstructor()
        {
            lock (_constructorSync)
            {
                if (_constructorResolved) return _comDataObjectConstructor;
                _constructorResolved = true;
                _comDataObjectConstructor = typeof(WpfDataObject).GetConstructor(
                    BindingFlags.Instance | BindingFlags.NonPublic,
                    null,
                    new[] { typeof(ComDataObject) },
                    null);
                return _comDataObjectConstructor;
            }
        }

        // 兜底图像窗口的整体不透明度（Explorer 的拖放图像带半透明，
        // 直通原 alpha 显得过实）；系统光标不参与这个衰减
        private const int FallbackImageOpacityPercent = 75;

        // 目标端当前 effect 对应的光标：可放置 = 纯箭头（Explorer 观感，
        // 效果差异由拖放图像与目标端提示体现），不可放置 = 禁止符号；
        // 两者都是系统光标，形状/尺寸/阴影由系统按指针方案与 DPI 渲染。
        // Scroll 是拖动滚动标志位，不参与判定
        private static Cursor GetEffectCursor(DragDropEffects effects)
        {
            DragDropEffects effective = effects & ~DragDropEffects.Scroll;
            return effective == DragDropEffects.None ? Cursors.No : Cursors.Arrow;
        }

        // 拖放位图快照（DPI 取源窗口当前值）；无图像/渲染失败返回 null
        private static DragImage RenderDragImage(DependencyObject dragSource, ImageSource dragImage)
        {
            if (dragImage == null) return null;
            var visual = dragSource as Visual;
            PresentationSource presentationSource =
                visual == null ? null : PresentationSource.FromVisual(visual);
            return DragImage.FromImageSource(dragImage, presentationSource);
        }

        // 把快照写进数据对象（helper 维护的 DragImageBits）；helper 组件
        // 不可用时静默跳过（拖放照常，图像交由兜底窗口）
        private static void ApplyDragImage(ComDataObject data, DragImage image,
            Point dragImageOffset)
        {
            if (image == null || data == null) return;

            IDragSourceHelper2 helper = ShellDragDrop.TryCreateDragSourceHelper();
            if (helper == null) return;

            nint hbmp = DragImageBitmap.Create(image.PixelWidth, image.PixelHeight, image.BgraPixels);
            if (hbmp == 0) return;

            bool transferred = false;
            try
            {
                var dragImageInfo = new SHDRAGIMAGE
                {
                    sizeDragImage = new SIZE
                    {
                        cx = image.PixelWidth,
                        cy = image.PixelHeight,
                    },
                    ptOffset = new POINT
                    {
                        X = (int)Math.Round(dragImageOffset.X * image.ScaleX),
                        Y = (int)Math.Round(dragImageOffset.Y * image.ScaleY),
                    },
                    hbmpDragImage = hbmp,
                    // 32bpp 有 alpha 时 Shell 不用色键；填白色仅为结构完整
                    crColorKey = unchecked((int)0xFFFFFFFF),
                };

                // DSH_ALLOWDROPDESCRIPTIONTEXT 须在 InitializeFromBitmap 之前
                // 设置（允许拖放目标写描述文本）；旧版 helper 无此方法，忽略失败
                helper.SetFlags(NativeConstants.DSH_ALLOWDROPDESCRIPTIONTEXT);
                transferred = helper.InitializeFromBitmap(ref dragImageInfo, data) >= 0;
            }
            finally
            {
                if (!transferred) NativeMethods.DeleteObject(hbmp);
            }
        }
    }
}
