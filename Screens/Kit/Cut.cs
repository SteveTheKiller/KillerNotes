using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering;

namespace KillerNotes.Screens
{
    /// <summary>
    /// A button's face, cut from paper by hand: four straight edges, none of them quite level. The five cuts are those of the
    /// desktop's Controls/CutFace.cs. The piece covers the button's box and reaches a little past it. The box, which takes the
    /// finger, stays as it is. Which cut a button has goes by its place among the ones beside it.
    /// <para>Set IsOn on whatever holds the buttons before they are shown, and every Tap in it is cut. Leave it off in 98SE.</para>
    /// </summary>
    internal sealed class Cut : Decorator, ICustomHitTest
    {
        internal static readonly AttachedProperty<bool> IsOnProperty = AvaloniaProperty.RegisterAttached<Cut, Control, bool>("IsOn", inherits: true);
        internal static bool GetIsOn(Control control) => control.GetValue(IsOnProperty);
        internal static void SetIsOn(Control control, bool value) => control.SetValue(IsOnProperty, value);

        /// <summary>How much smaller the piece is than the box, for buttons at the edge of the panel, where nothing can reach past.
        /// An icon button needs 3, and a wide row 4.</summary>
        internal static readonly AttachedProperty<Thickness> InsetProperty = AvaloniaProperty.RegisterAttached<Cut, Control, Thickness>("Inset", inherits: true);
        internal static void SetInset(Control control, Thickness value) => control.SetValue(InsetProperty, value);

        internal static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<Cut, IBrush?>("Fill");
        internal static readonly StyledProperty<IBrush?> LineProperty = AvaloniaProperty.Register<Cut, IBrush?>("Line");

        /// <summary>Whose film grain lies on the piece while its button is off.</summary>
        internal Palette? Look { get; init; }

        static Cut() => AffectsRender<Cut>(FillProperty, LineProperty, PaddingProperty, InsetProperty, IsEffectivelyEnabledProperty);

        // How far each corner stands inside the largest piece: x and y of the top left, top right, bottom right, bottom left.
        private static readonly double[][] Cuts =
        [
            [0, 2, 4, 0, 0, 3, 3, 0], [3, 0, 0, 3, 3, 0, 0, 2], [0, 0, 2, 3, 0, 0, 4, 2], [4, 3, 0, 0, 2, 2, 0, 0], [0, 3, 2, 0, 4, 0, 2, 3],
        ];

        // Half of that on a wide button, as on the desktop, and less on a small one.
        private static readonly (double Wide, double Share)[] Shares = [(20, 0.175), (26, 0.25), (34, 0.3), (52, 0.375), (90, 0.5)];

        /// <summary>A phone's rows are nearly twice as high as the desktop's, and the same lean would not be seen on them.</summary>
        private const double Phone = 1.8;

        private static double Share(double wide, double high)
        {
            wide = Math.Min(wide, high * 3);
            if (wide <= Shares[0].Wide) return Shares[0].Share;
            for (int i = 1; i < Shares.Length; i++)
                if (wide <= Shares[i].Wide)
                    return Shares[i - 1].Share + (Shares[i].Share - Shares[i - 1].Share) * (wide - Shares[i - 1].Wide) / (Shares[i].Wide - Shares[i - 1].Wide);
            return Shares[^1].Share;
        }

        /// <summary>The four corners over a box of this size, clockwise from the top left. Each edge touches the box at one end and
        /// is past it at the other.</summary>
        internal static Point[] Corners(int cut, double w, double h)
        {
            double[] c = Cuts[cut % Cuts.Length];
            double k = Share(w, h) * Phone, top = Math.Max(c[1], c[3]), bottom = Math.Max(c[5], c[7]), right = Math.Max(c[2], c[4]), left = Math.Max(c[0], c[6]);
            return
            [
                new((c[0] - left) * k, (c[1] - top) * k), new(w + (right - c[2]) * k, (c[3] - top) * k),
                new(w + (right - c[4]) * k, h + (bottom - c[5]) * k), new((c[6] - left) * k, h + (bottom - c[7]) * k),
            ];
        }

        // The same edges moved inward, for a line of one thickness all round.
        private static Point[] Inside(Point[] corners, double by)
        {
            var moved = new Point[4];
            for (int i = 0; i < 4; i++)
            {
                var before = Avalonia.Vector.Normalize(corners[i] - corners[(i + 3) % 4]);
                var after = Avalonia.Vector.Normalize(corners[(i + 1) % 4] - corners[i]);
                Avalonia.Vector one = new(-before.Y, before.X), other = new(-after.Y, after.X);
                moved[i] = corners[i] + (one + other) / (1 + one.X * other.X + one.Y * other.Y) * by;
            }
            return moved;
        }

        private int Place => TemplatedParent is Control { Parent: Panel panel } own ? Math.Max(0, panel.Children.IndexOf(own)) : 0;

        public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

        public override void Render(DrawingContext context)
        {
            var box = new Rect(Bounds.Size).Deflate(GetValue(InsetProperty));
            if (box.Width <= 0 || box.Height <= 0) return;
            Point[] corners = [.. Corners(Place, box.Width, box.Height).Select(corner => corner + box.Position)];
            if (GetValue(FillProperty) is { } fill)
            {
                var piece = new PolylineGeometry(corners, true);
                context.DrawGeometry(fill, null, piece);
                if (!IsEffectivelyEnabled && Look is { } look && Tap.IsFace(fill)) Grain.Lay(context, this, look, piece);
            }
            double line = Padding.Top;
            if (line > 0 && GetValue(LineProperty) is { } ink)
                context.DrawGeometry(null, new Avalonia.Media.Pen(ink, line, lineJoin: PenLineJoin.Miter), new PolylineGeometry(Inside(corners, line / 2), true));
        }
    }
}
