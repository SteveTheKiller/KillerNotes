using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using KillerFamily.Theming;

namespace KillerNotes.Screens
{
    /// <summary>The app's name on one line: the first word in typewriter, the second in paint on a brush stroke. The stroke's outline,
    /// its reach and its colors are the desktop's (Controls/MarkerStroke.cs, Linux/Kit/Marker.cs), so an app has the same stroke
    /// everywhere. It takes no room of its own (Past), and no letter moves for it. 98SE has none.</summary>
    internal sealed class AppName : TextBlock
    {
        private readonly Run _word;
        private readonly IBrush? _ink;

        internal AppName(Palette palette, Run first, Run word)
        {
            FlowDirection = FlowDirection.LeftToRight;
            VerticalAlignment = VerticalAlignment.Center;
            TextWrapping = TextWrapping.NoWrap;
            ClipToBounds = false;   // the stroke and a letter's drip reach past the line
            Inlines = new InlineCollection { first, word };
            _word = word;
            if (palette.Theme == "98SE") return;
            // InkTheme's rule: Light writes on its marker in its own dark color and Trash Polka names both colors. Elsewhere the
            // stroke has the color the word had, and the word is bone, or charcoal where bone has a contrast under 3.
            (Color ink, Color? letters) = palette.HasInk ? (palette.Color("MarkerBrush"), (Color?)null)
                : palette.Theme == "TrashPolka" ? (palette.Color("HeadingMarkerBrush"), palette.Color("HeadingMarkerTextBrush"))
                : (palette.Color("AccentLogo"), Letters(palette.Color("AccentLogo")));
            _ink = new ImmutableSolidColorBrush(ink);
            if (letters is { } color) word.Foreground = new ImmutableSolidColorBrush(color);
        }

        /// <summary>How far the stroke reaches past the last letter. Whatever cuts off or shrinks the name has to leave it this room.</summary>
        internal double Past => _ink == null ? 0 : Math.Ceiling(MarkerStroke.WordPast(_word.FontSize));

        private static readonly Color Bone = Color.FromRgb(0xF0, 0xE8, 0xE2), Charcoal = Color.FromRgb(0x34, 0x33, 0x2D);
        private static Color Letters(Color stroke) => Palette.Contrast(Bone, stroke) >= 3 ? Bone : Charcoal;

        protected override void RenderTextLayout(DrawingContext context, Point origin)
        {
            if (_ink != null)
            {
                string name = string.Concat(Inlines!.OfType<Run>().Select(run => run.Text));
                double size = _word.FontSize, edge = MarkerStroke.Reach(size * .95, MarkerStroke.Fray(size)).Edge;
                foreach (var part in TextLayout.HitTestTextRange(name.Length - _word.Text!.Length, _word.Text.Length))
                {
                    double high = Math.Min(part.Height, size * .85);
                    Point At(double x, double y) => new(origin.X + part.X + x, origin.Y + part.Y + (part.Height - high) / 2 - edge + y);
                    var pieces = new StreamGeometry();
                    using (var pen = pieces.Open())
                    {
                        pen.SetFillRule(FillRule.NonZero);
                        foreach (double[] p in MarkerStroke.Wordmark(part.Width, high + 2 * edge, size, name))
                        {
                            pen.BeginFigure(At(p[0], p[1]), true);
                            for (int i = 2; i < p.Length; i += 2) pen.LineTo(At(p[i], p[i + 1]));
                            pen.EndFigure(true);
                        }
                    }
                    context.DrawGeometry(_ink, null, pieces);
                }
            }
            base.RenderTextLayout(context, origin);
        }
    }
}
