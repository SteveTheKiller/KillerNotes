using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using KillerNotes.Services;

namespace KillerNotes.Controls
{
    /// <summary>
    /// A note's title or snippet, or a group's name, wrapped so it reads in its own direction
    /// (TextDirection.Isolate). The sidebar row keeps the interface's alignment; an English title in
    /// an Arabic interface still reads left to right, and a Hebrew one in English right to left.
    /// </summary>
    internal sealed class OwnDirectionTextConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => TextDirection.Isolate(value as string, LayoutDirection.Current);

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => Binding.DoNothing;
    }

    /// <summary>
    /// A Segoe MDL2 chevron that points along the reading direction. The value is the glyph; the
    /// parameter, when given, is the element whose FlowDirection decides, otherwise the interface's.
    /// A right-pointing chevron (collapsed, or "next") points left in a right-to-left interface;
    /// text glyphs do not mirror on their own the way shapes do.
    /// </summary>
    internal sealed class ReadingChevronConverter : IValueConverter
    {
        private const char ChevronRight = '', ChevronLeft = '';

        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => For(value as string, LayoutDirection.Current);

        internal static string For(string? glyph, FlowDirection flow)
        {
            if (flow != FlowDirection.RightToLeft || string.IsNullOrEmpty(glyph) || glyph!.Length != 1) return glyph ?? "";
            return glyph[0] switch
            {
                ChevronRight => ChevronLeft.ToString(),
                ChevronLeft => ChevronRight.ToString(),
                _ => glyph,
            };
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => Binding.DoNothing;
    }
}
