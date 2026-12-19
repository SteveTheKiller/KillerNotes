// What the sketch pad draws, under the names of the Windows app's Models/SketchModel.cs. The rules are in
// Screens/SketchShapes.cs, which the Android app draws its sketches with too.
using Avalonia;
using Avalonia.Media;
using KillerNotes.Screens;
using KillerNotes.Services;

namespace KillerNotes.Models
{
    internal static class SketchModel
    {
        public static byte[] Serialize(IEnumerable<SketchObject> objects) => SketchData.Serialize(objects);

        public static List<SketchObject> Deserialize(byte[]? payload) => SketchData.Deserialize(payload);

        public static string HexOf(Color c) => SketchShapes.Hex(c);

        public static List<SketchObject> CloneList(IEnumerable<SketchObject> objects) => [.. objects.Select(o => o.Clone())];

        /// <summary>An object on the sheet. It stands at the sheet's corner without a size, and draws where the
        /// object is. The one who holds the pointer is the sheet itself, as it finds objects by their shape.</summary>
        private sealed class Drawn : Avalonia.Controls.Control
        {
            private readonly SketchObject _object;
            internal Drawn(SketchObject o) { _object = o; IsHitTestVisible = false; }
            public override void Render(Avalonia.Media.DrawingContext context) => SketchShapes.Draw(context, _object);
        }

        /// <summary>A stroke is a line that can be given more points while it is drawn.</summary>
        public static Avalonia.Controls.Control BuildElement(SketchObject o)
        {
            if (o.Kind != SketchKind.Freehand) return new Drawn(o);
            var line = new System.Windows.Shapes.Polyline
            {
                Stroke = new SolidColorBrush(SketchShapes.ColorOf(o.Color)), StrokeThickness = o.Width, IsHitTestVisible = false,
                StrokeJoin = PenLineJoin.Round, StrokeLineCap = Avalonia.Media.PenLineCap.Round,
            };
            for (int i = 0; i + 1 < o.Pts.Count; i += 2) line.Points.Add(new Point(o.Pts[i], o.Pts[i + 1]));
            return line;
        }

        public static Avalonia.Media.Imaging.Bitmap RenderObjects(IEnumerable<SketchObject> objects, int w, int h) => SketchShapes.Flatten(objects, new PixelSize(w, h));

        public static Rect BoundsOf(SketchObject o) => SketchShapes.Bounds(o);

        public static bool HitTest(SketchObject o, Point p, double tolerance) => SketchShapes.Hits(o, p, tolerance);

        public static List<SketchObject> EraseAt(IEnumerable<SketchObject> objects, Point at, double radius) => SketchShapes.Erase(objects, at, radius);
    }
}

namespace KillerNotes.Services
{
    /// <summary>The size of a new sheet, from the Windows app's Services/Sketch.cs. What that file does for pictures in a
    /// note is in Editor.Objects.Linux.cs, as a note's picture carries the mark of its sketch itself.</summary>
    internal static class Sketch
    {
        public const int CanvasW = 800, CanvasH = 500;
    }
}
