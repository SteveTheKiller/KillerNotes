using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using KillerFamily.Theming;

namespace KillerNotes.Screens
{
    /// <summary>The marker stroke behind a note's name, in the color its title has, as in the desktop windows
    /// (Controls/NameOnStroke.cs). It goes before the name in the same panel, takes no room and moves no letter. A name on
    /// several lines has a stroke behind each. 98SE has none.</summary>
    internal sealed class NameStroke : Control
    {
        private readonly Control _name;
        private readonly string _owner;
        private readonly IBrush? _fill;
        private Color? _ink;
        private Rect[] _drawn = [];

        /// <param name="name">A text or a box to type one in.</param>
        /// <param name="note">Whose stroke it is. The same note has the same one everywhere.</param>
        /// <param name="fill">What a selected row is filled with. A stroke in nearly the same color has a rim there.</param>
        internal NameStroke(Control name, long note, IBrush? fill = null)
        {
            (_name, _owner, _fill) = (name, "note " + note, fill);
            IsHitTestVisible = false;
            ClipToBounds = false;
            void Follow(object? _, EventArgs __) { if (_ink != null && !Lines().AsSpan().SequenceEqual(_drawn)) InvalidateVisual(); }
            AttachedToVisualTree += (_, _) => _name.LayoutUpdated += Follow;
            DetachedFromVisualTree += (_, _) => _name.LayoutUpdated -= Follow;
        }

        internal static bool Has(Palette palette) => palette.Theme != "98SE";

        /// <summary>Near black or white, whichever has more contrast on a color.</summary>
        internal static Color Letters(Color ground) => Palette.Contrast(NearBlack, ground) >= Palette.Contrast(Colors.White, ground) ? NearBlack : Colors.White;
        private static readonly Color NearBlack = Color.FromRgb(0x11, 0x11, 0x11);

        internal Color? Ink { get => _ink; set { _ink = value; InvalidateVisual(); } }

        // Where the lines of the name are, in this control's own coordinates, which a right-to-left screen mirrors.
        private Rect[] Lines()
        {
            (Visual? on, TextLayout? text, double size) = _name switch
            {
                TextBlock block => (block, string.IsNullOrEmpty(block.Text) ? null : block.TextLayout, block.FontSize),
                TextBox { Text.Length: > 0 } box when box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is { } words => (words, words.TextLayout, box.FontSize),
                _ => ((Visual?)null, (TextLayout?)null, 0.0),
            };
            if (on == null || text == null || TopLevel.GetTopLevel(this) is not { } window) return [];
            // By way of the window: from one mirrored control straight to another, Avalonia is off by the box's padding.
            Point? Here(double across, double down) => on.TranslatePoint(new(across, down), window) is { } there ? window.TranslatePoint(there, this) : null;
            var lines = new List<Rect>();
            double y = 0;
            foreach (var line in text.TextLines)
            {
                double high = Math.Min(line.Height, size * 1.3) + (text.TextLines.Count == 1 ? 4 : 0), top = y + (line.Height - high) / 2;
                y += line.Height;
                if (line.Width <= 0 || Here(line.Start, top) is not { } from || Here(line.Start + line.Width, top + high) is not { } to) continue;
                // A name that fills its room can have a pin right after it.
                double left = Math.Min(from.X, to.X), right = Math.Max(from.X, to.X), after = _name is TextBlock ? Math.Clamp(Bounds.Width - right + 5, 5, 10) : 10;
                lines.Add(new Rect(new Point(left - 6, from.Y), new Point(right + after, to.Y)));
            }
            return [.. lines];
        }

        public override void Render(DrawingContext context)
        {
            _drawn = Lines();
            if (_ink is not { } ink) return;
            var brush = new ImmutableSolidColorBrush(ink);
            bool hides = _fill switch
            {
                IGradientBrush ramp => ramp.GradientStops.Any(stop => Palette.Contrast(ink, stop.Color) < 1.35),
                ISolidColorBrush flat => Palette.Contrast(ink, flat.Color) < 1.35,
                _ => false,
            };
            for (int i = 0; i < _drawn.Length; i++)
            {
                var room = _drawn[i];
                var pieces = new StreamGeometry();
                using (var pen = pieces.Open())
                {
                    pen.SetFillRule(FillRule.NonZero);
                    foreach (double[] p in MarkerStroke.Behind(room.Width, room.Height, i == 0 ? _owner : $"{_owner} {i}"))
                    {
                        pen.BeginFigure(new(room.X + p[0], room.Y + p[1]), true);
                        for (int at = 2; at < p.Length; at += 2) pen.LineTo(new(room.X + p[at], room.Y + p[at + 1]));
                        pen.EndFigure(true);
                    }
                }
                if (hides) context.DrawGeometry(null, new ImmutablePen(new ImmutableSolidColorBrush(Letters(ink)), 2), pieces);
                context.DrawGeometry(brush, null, pieces);
            }
        }
    }
}
