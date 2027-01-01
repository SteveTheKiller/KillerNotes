using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Rendering;
using Avalonia.VisualTree;
using KillerNotes.Controls;
using A = Avalonia;
using M = Avalonia.Media;
using W = System.Windows.Media;

namespace KillerNotes.Screens
{
    /// <summary>The film grain of the Windows app over a ground: the same tile, made by the same code
    /// (Controls/GrainTexture.cs), as strong as the theme says. It lies under everything that is read. What can be tapped has none:
    /// it is one clean color, and gets the grain while it is off (Tap, Cut).</summary>
    internal sealed class Grain : Control
    {
        /// <summary>The setting's name in the Windows app. The app keeps it and tells <see cref="IsOn"/> before its first screen.</summary>
        internal const string Setting = "FilmGrain";

        private readonly M.ImageBrush? _tile;
        private readonly double _corner;

        // Exposure's darkness toward the corners of a card, and a little of its damage, under the grain.
        private readonly M.IBrush? _corners;

        internal Grain(Palette palette, double corner = 0, bool card = false)
        {
            if (card && palette.Theme == "Exposure") _corners = Ink.Corners();
            (_corner, IsHitTestVisible) = (corner, false);
            _tile = TileFor(palette);
        }

        private static M.ImageBrush? TileFor(Palette palette) => palette.GrainOpacity <= 0 ? null
            : new() { Source = TileOf(palette), TileMode = M.TileMode.Tile, Stretch = M.Stretch.Fill, Opacity = palette.GrainOpacity };

        internal static bool IsOn { get; set; } = true;

        /// <summary>Shows it or takes it away on everything there is, and on everything that comes.</summary>
        internal static void Turn(Control app, bool on)
        {
            IsOn = on;
            foreach (var grain in app.GetVisualDescendants().Where(v => v is Grain or Cut)) grain.InvalidateVisual();
        }

        private static Bitmap TileOf(Palette palette)
        {
            static W.Color Of(M.Color c) => W.Color.FromRgb(c.R, c.G, c.B);
            var lean = GrainTexture.LeanFor(Of(palette.Color("PrimaryBrush")), Of(palette.Color("BackgroundBrush")));
            int key = ((lean is { } c ? (c.R << 16) | (c.G << 8) | c.B : -1) + 1) * 2 + (palette.GrainHighlightsOnly ? 1 : 0);
            return GrainTexture.Cached(key, () => GrainTexture.Generate(lean, palette.GrainHighlightsOnly)).Picture;
        }

        public override void Render(M.DrawingContext to)
        {
            var piece = new M.RectangleGeometry(new A.Rect(Bounds.Size), _corner, _corner);
            if (_corners != null)
            {
                to.DrawGeometry(_corners, null, piece);
                Ink.Damage(to, Bounds.Size, FilmInk.OnTop);
            }
            Lay(to, this, _tile, piece);
        }

        /// <summary>Lays the grain on a piece that is being drawn.</summary>
        internal static void Lay(M.DrawingContext to, A.Visual on, Palette palette, M.Geometry piece) => Lay(to, on, TileFor(palette), piece);

        private static void Lay(M.DrawingContext to, A.Visual on, M.ImageBrush? brush, M.Geometry piece)
        {
            if (!IsOn || brush?.Source is not Bitmap tile) return;
            // A phone is held closer than a monitor stands, so its specks are smaller. Each is a whole number
            // of the screen's own points, or they would be of different sizes.
            double scaling = TopLevel.GetTopLevel(on)?.RenderScaling ?? 1;
            double side = tile.PixelSize.Width * Math.Max(1, Math.Round(scaling * 0.75)) / scaling;
            brush.DestinationRect = new(0, 0, side, side, A.RelativeUnit.Absolute);
            using (to.PushRenderOptions(new M.RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None })) to.DrawGeometry(brush, null, piece);
        }
    }

    /// <summary>A ground with the grain on it and, above that, its content.</summary>
    internal class Surface : Border
    {
        private Grain? _grain;
        private RaisedEdges? _edges;

        /// <summary>Gives it a pane's raised edges in place of its line, which is 1 thick. The fill is the color they are lighter and darker than.</summary>
        internal void Raise(M.IBrush fill)
        {
            BorderBrush = fill;
            if (_edges != null) VisualChildren.Remove(_edges);
            VisualChildren.Add(_edges = new RaisedEdges { IsPane = true });
            _edges.SetValue(RaisedEdges.FillProperty, fill);
        }

        /// <summary>Comes after the edge and the corners are set. A card has light of its own in a theme with a film. Words without
        /// a color of their own get the one that belongs to this ground.</summary>
        internal void Cover(Palette palette, bool card = false)
        {
            A.Controls.Documents.TextElement.SetForeground(this, palette.Flat("TextBrush"));
            if (_grain != null) VisualChildren.Remove(_grain);
            VisualChildren.Insert(0, _grain = new Grain(palette, Math.Max(0, CornerRadius.TopLeft - BorderThickness.Left), card));
        }

        protected override A.Size MeasureOverride(A.Size available)
        {
            _grain?.Measure(available);
            _edges?.Measure(available);
            return base.MeasureOverride(available);
        }

        protected override A.Size ArrangeOverride(A.Size size)
        {
            _grain?.Arrange(new A.Rect(size).Deflate(BorderThickness));
            _edges?.Arrange(new A.Rect(size));
            return base.ArrangeOverride(size);
        }
    }
}
