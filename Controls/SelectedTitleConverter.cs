using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using KillerNotes.Services;

namespace KillerNotes.Controls
{
    internal sealed class SelectedTitleConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (SystemParameters.HighContrast)
                return values.Length > 1 && values[1] is SolidColorBrush selected && selected.Color == SystemColors.HighlightColor
                    ? SystemColors.HighlightTextBrush : SystemColors.WindowTextBrush;
            // On a stroke the letters go with that and not with the row (NameOnStroke.cs).
            if (values.Length > 4 && values[4] is SolidColorBrush onStroke) return onStroke;
            var preferred = values[0] as SolidColorBrush ?? new SolidColorBrush(Colors.White);
            if (parameter is "Not98SE" && ThemeManager.Current == Theme.SE98) return preferred;
            Color[] ColorsOf(object value) => value switch
            {
                GradientBrush gradient => [.. gradient.GradientStops.Select(s => s.Color)],
                Brush brush when GrainTexture.PlainColor(brush) is Color color => [color],
                _ => []
            };
            Color[] backgrounds = ColorsOf(values[1]);
            if (values.Length > 3)
            {
                Color window = ColorsOf(values[3]).FirstOrDefault();
                Color pane = ColorsOf(values[2]).FirstOrDefault();
                Color surface = DatabaseRowPalette.Over(pane, window);
                backgrounds = backgrounds.Length == 0 ? [surface]
                    : [.. backgrounds.Select(bg => DatabaseRowPalette.Over(bg, surface))];
            }
            if (backgrounds.Length == 0) return preferred;
            double Score(Color color) => backgrounds.Min(bg => DatabaseRowPalette.Contrast(
                DatabaseRowPalette.Over(color, bg), bg));
            if (Score(preferred.Color) >= 4.5) return preferred;
            Color Adjust(Color end)
            {
                for (int step = 1; step <= 255; step++)
                {
                    double amount = step / 255.0;
                    Color candidate = Color.FromRgb(
                        (byte)Math.Round(preferred.Color.R + (end.R - preferred.Color.R) * amount),
                        (byte)Math.Round(preferred.Color.G + (end.G - preferred.Color.G) * amount),
                        (byte)Math.Round(preferred.Color.B + (end.B - preferred.Color.B) * amount));
                    if (Score(candidate) >= 4.5) return candidate;
                }
                return end;
            }
            Color target = Score(Colors.White) >= Score(Colors.Black) ? Colors.White : Colors.Black;
            var readable = new SolidColorBrush(Adjust(target));
            readable.Freeze();
            return readable;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
