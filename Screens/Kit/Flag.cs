using Avalonia.Controls;
using Avalonia.Layout;
using KillerFamily.Theming;
using A = Avalonia;
using M = Avalonia.Media;

namespace KillerNotes.Screens
{
    /// <summary>The flag of a language, the same one in the same shape as the Windows app has in its menu, and round in 98SE
    /// (Controls/LanguageFlags.cs, with the drawing types in InkCanvas.cs and WpfTypes.cs).</summary>
    internal sealed class Flag : Control
    {
        private readonly System.Windows.Media.DrawingGroup _picture;
        private readonly M.IPen? _rim;   // 98SE's, where it is round
        private readonly int _place;

        internal Flag(Kit kit, string language, double size)
        {
            var locale = Enum.Parse<Services.Locale>(language);
            var badge = (System.Windows.Controls.Grid)Controls.LanguageFlags.Badge(locale, size);
            _picture = badge.Children.OfType<System.Windows.Controls.Image>().Single().Source!.Picture;
            _place = Controls.LanguageFlags.Place(locale);
            if (kit.P.Theme == "98SE") _rim = new M.Pen(kit.Veil(0.25));
            (Width, Height, VerticalAlignment) = (size, size, VerticalAlignment.Center);
            FlowDirection = M.FlowDirection.LeftToRight;   // a flag has the same sides in every language
        }

        internal bool HasPicture => _picture.Children.Count > 0;

        public override void Render(M.DrawingContext to)
        {
            var all = new A.Rect(Bounds.Size);
            var corners = CutShape.Pick(_place, all.Width, all.Height);
            using (to.PushGeometryClip(_rim is null ? Piece(corners) : new M.EllipseGeometry(all)))
            using (to.PushTransform(A.Matrix.CreateScale(all.Width / 24, all.Height / 24)))
                foreach (var (fill, line, shape) in _picture.Children) to.DrawGeometry(fill?.Here, line?.Here, shape.Here);
            if (_rim is not null) { to.DrawEllipse(null, _rim, all.Deflate(0.5)); return; }
            var bands = CutShape.Edges(corners, 1);
            to.DrawGeometry(new M.Immutable.ImmutableSolidColorBrush(M.Colors.White, CutShape.OverPicture.Light), null, Piece(bands.Light));
            to.DrawGeometry(new M.Immutable.ImmutableSolidColorBrush(M.Colors.Black, CutShape.OverPicture.Dark), null, Piece(bands.Dark));
        }

        private static M.Geometry Piece((double X, double Y)[] corners) => new M.PolylineGeometry(corners.Select(p => new A.Point(p.X, p.Y)), true);
    }
}
