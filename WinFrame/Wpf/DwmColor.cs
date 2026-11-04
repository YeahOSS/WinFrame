using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Media;
using WinFrame.Interop;

namespace WinFrame
{
    /// <summary>
    /// DWM 颜色属性值（边框/标题栏/文字）：三态——系统默认 / 不绘制 / 自定义色。
    /// XAML 可用字符串：Default、None、任意颜色（"Red"、"#FF3366"）。
    /// 自定义色不支持透明：底层 COLORREF 无 alpha 通道，A 位经 FromColor
    /// 丢弃（拍平为不透明），ToString 亦只输出 #RRGGBB。
    /// </summary>
    [TypeConverter(typeof(DwmColorConverter))]
    public struct DwmColor : IEquatable<DwmColor>
    {
        private readonly byte _kind; // 0=Default 1=None 2=Color
        private readonly Color _color;

        private DwmColor(byte kind, Color color)
        {
            _kind = kind;
            _color = color;
        }

        /// <summary>恢复系统默认色。</summary>
        public static DwmColor Default => default;

        /// <summary>不绘制（仅边框/标题栏；文字色官方未定义此态）。</summary>
        public static DwmColor None => new DwmColor(1, default);

        /// <summary>自定义颜色（COLORREF 无 alpha 通道，透明度不支持——
        /// A 位丢弃拍平为不透明，与实际生效值一致）。</summary>
        public static DwmColor FromColor(Color color) =>
            new DwmColor(2, Color.FromRgb(color.R, color.G, color.B));

        public bool IsDefault => _kind == 0;
        public bool IsNone => _kind == 1;
        public bool HasColor => _kind == 2;

        /// <summary>自定义色；非 Color 态为 Transparent。</summary>
        public Color Color => HasColor ? _color : default;

        // 转原生 COLORREF（R | G<<8 | B<<16）与特殊值
        internal int ToRaw()
        {
            if (IsNone) return NativeConstants.DWMWA_COLOR_NONE;
            if (!HasColor) return NativeConstants.DWMWA_COLOR_DEFAULT;
            return _color.R | (_color.G << 8) | (_color.B << 16);
        }

        public bool Equals(DwmColor other) =>
            _kind == other._kind && (_kind != 2 || _color.Equals(other._color));

        public override bool Equals(object obj) => obj is DwmColor other && Equals(other);

        public override int GetHashCode() => _kind == 2
            ? (_color.R << 24) | (_color.G << 16) | (_color.B << 8) | _kind
            : _kind;

        // 输出 #RRGGBB（不带 A 位）：与 COLORREF 语义一致，也避免展示
        // 不生效的透明度（Color.ToString() 恒 #AARRGGBB，无参可去）
        public override string ToString() =>
            IsDefault ? nameof(Default)
            : IsNone ? nameof(None)
            : string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", _color.R, _color.G, _color.B);
    }
}
