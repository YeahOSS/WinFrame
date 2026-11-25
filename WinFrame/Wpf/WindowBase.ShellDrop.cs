using System;
using System.Windows;

namespace WinFrame
{
    // Shell 拖放图像落点（目标端）：窗口接收拖放时显示 Shell 图像与
    // 「复制/移动到 …」描述。与 FileDrop 一样是被动能力——内置挂接、
    // 零配置，但**不设 AllowDrop**：是否接收拖放仍由用户按 WPF 习惯
    // 决定；窗口不接收时拖放事件不来，内置部分无开销。
    public abstract partial class WindowBase
    {
        public static readonly DependencyProperty ShowShellDragImageProperty =
            DependencyProperty.Register(nameof(ShowShellDragImage), typeof(bool), typeof(WindowBase),
                new PropertyMetadata(true, OnShowShellDragImageChanged));

        /// <summary>
        /// 接收拖放时是否显示 Shell 拖放图像与「复制/移动到 …」描述，
        /// 默认 true。库不自动设置 AllowDrop——置 true 且收到拖放时才有
        /// 效果；置 false 时完全不调用目标端 helper（无图像、无描述，
        /// 拖放本身照常）。描述文案经 <see cref="DropDescriptionRequested"/>。
        /// </summary>
        public bool ShowShellDragImage
        {
            get => (bool)GetValue(ShowShellDragImageProperty);
            set => SetValue(ShowShellDragImageProperty, value);
        }

        /// <summary>
        /// 拖放经过窗口时触发：设置 Message / Insert 自定义描述文案
        /// （见 <see cref="ShellDropDescriptionEventArgs"/>）；未订阅时
        /// 沿用系统默认。若按修饰键调整效果，请在 Preview 拖放事件里设
        /// e.Effects，并在窗口显示前订阅（保证先于内置落点更新）。
        /// </summary>
        public event EventHandler<ShellDropDescriptionEventArgs> DropDescriptionRequested;

        // 目标端落点：句柄就绪且开关打开时创建（见 ShellDropTarget；
        // 不接收拖放的窗口不会走到这里的 COM helper 调用）
        private ShellDropTarget _shellDropImage;

        private static void OnShowShellDragImageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var window = (WindowBase)d;
            bool enabled = (bool)e.NewValue;
            if (enabled) window.ApplyShellDropImage();
            if (window._shellDropImage != null)
                window._shellDropImage.ShowDragImage = enabled;
        }

        // 句柄就绪后由 OnSourceInitialized 调用（时序见主文件）
        private void ApplyShellDropImage()
        {
            if (!ShowShellDragImage || _shellDropImage != null) return;
            _shellDropImage = new ShellDropTarget(this);
            _shellDropImage.DropDescriptionRequested += OnShellDropDescriptionRequested;
        }

        private void OnShellDropDescriptionRequested(object sender, ShellDropDescriptionEventArgs e)
        {
            DropDescriptionRequested?.Invoke(this, e);
        }

        private void ReleaseShellDropImage()
        {
            if (_shellDropImage == null) return;
            _shellDropImage.DropDescriptionRequested -= OnShellDropDescriptionRequested;
            _shellDropImage.Dispose();
            _shellDropImage = null;
        }
    }
}
