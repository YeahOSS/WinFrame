using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Media;

namespace WinFrame
{
    /// <summary>DwmColor 的 XAML 字符串转换：Default / None / 颜色（委托 ColorConverter）。</summary>
    public sealed class DwmColorConverter : TypeConverter
    {
        public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType) =>
            sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

        public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value)
        {
            if (value is string text)
            {
                text = text.Trim();
                if (string.Equals(text, nameof(DwmColor.Default), StringComparison.OrdinalIgnoreCase)) return DwmColor.Default;
                if (string.Equals(text, nameof(DwmColor.None), StringComparison.OrdinalIgnoreCase)) return DwmColor.None;
                return DwmColor.FromColor((Color)ColorConverter.ConvertFromString(text));
            }
            return base.ConvertFrom(context, culture, value);
        }
    }
}
