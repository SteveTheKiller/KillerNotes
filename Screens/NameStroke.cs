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
    /// <summary>The marker stroke behind the name of a note or a group, in its color or the theme's gray, as in the desktop windows
    /// (Controls/NameOnStroke.cs). It goes before the name in the same panel, takes no room and moves no letter. A name on
    /// several lines has a stroke behind each. 98SE has none.</summary>
    internal sealed class NameStroke : Control
    {
        private readonly Control _name;
        private readonly string _owner;
        private readonly double _high;
        private Color? _ink;
        private Rect[] _drawn = [];

        /// <param name="name">A text or a box to type one in.</param>
        /// <param name="owner">Whose stroke it is. The same note has the same one everywhere.</param>
        /// <param name="high">How high it is, or 0 for a little higher than a line of the name.</param>
        internal NameStroke(Control name, string owner, double high = 0)
        {
            (_name, _owner, _high) = (name, owner, high);
            IsHitTestVisible = false;
            ClipToBounds = false;
            void Follow(object? _, EventArgs __) { if (_ink != null && !Lines().AsSpan().SequenceEqual(_drawn)) InvalidateVisual(); }
            AttachedToVisualTree += (_, _) => _name.LayoutUpdated += Follow;
            DetachedFromVisualTree += (_, _) => _name.LayoutUpdated -= Follow;
        }

        internal static bool Has(Palette palette) => palette.Theme != "98SE";

        /// <summary>A name on its stroke, with the letters that are read best there.</summary>
        internal static Panel Under(TextBlock name, string owner, Palette palette, string color, string ground, double high = 0)
        {
            var (ink, letters) = palette.Stroke(Color.TryParse(color, out var own) ? own : palette.PlainStroke, ground);
            name.Foreground = new ImmutableSolidColorBrush(letters);
            return new Panel { Children = { new NameStroke(name, owner, high) { Ink = ink }, name } };
        }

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
                double high = _high > 0 ? _high : Math.Min(line.Height, size * 1.3) + (text.TextLines.Count == 1 ? 4 : 0), top = y + (line.Height - high) / 2;
                y += line.Height;
                if (line.Width <= 0 || Here(line.Start, top) is not { } from || Here(line.Start + line.Width, top + high) is not { } to) continue;
                // A name that fills its room can have a pin right after it.
                double left = Math.Min(from.X, to.X), right = Math.Max(from.X, to.X), after = _name is TextBlock && _high == 0 ? Math.Clamp(Bounds.Width - right + 5, 5, 10) : 10;
                lines.Add(new Rect(new Point(left - 6, from.Y), new Point(right + after, to.Y)));
            }
            return [.. lines];
        }

        public override void Render(DrawingContext context)
        {
            _drawn = Lines();
            if (_ink is not { } ink) return;
            var brush = new ImmutableSolidColorBrush(ink);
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
                context.DrawGeometry(brush, null, pieces);
            }
        }
    }
}
