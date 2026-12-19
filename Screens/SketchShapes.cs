using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    // The Linux app gives these names to its WPF look-alikes (Linux/Kit/Compat/Usings.cs).
    using DrawingContext = Avalonia.Media.DrawingContext;
    using FormattedText = Avalonia.Media.FormattedText;
    using Pen = Avalonia.Media.Pen;
    using PenLineCap = Avalonia.Media.PenLineCap;
    using StreamGeometry = Avalonia.Media.StreamGeometry;
    using Typeface = Avalonia.Media.Typeface;

    /// <summary>
    /// Draws the objects of a sketch, finds them under a finger and rubs them out. It follows the Windows
    /// app's SketchModel.cs rule for rule, since either app opens what the other one has drawn. The
    /// objects themselves and how they are stored are the engine's (Engine/SketchObject.cs).
    /// </summary>
    internal static class SketchShapes
    {
        /// <summary>The size of the sheet before sheets had sizes. A backdrop from then still fills it.</summary>
        private static readonly Rect OldSheet = new(0, 0, 800, 500);

        private static readonly Color FirstColor = Color.FromRgb(0x50, 0xAE, 0xE8);

        // ---- Colors ----

        internal static Color ColorOf(string? hex) => Color.TryParse(hex, out var color) ? color : FirstColor;

        internal static string Hex(Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

        /// <summary>A nearly white or nearly black line would vanish on the page of some theme, so the
        /// picture in the note has it in a middle tone. The sketch keeps its own color.</summary>
        internal static Color Readable(Color c)
        {
            double light = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
            if (light >= 209)
            {
                double f = 184.0 / light;
                return new(c.A, (byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));
            }
            if (light <= 41)
            {
                double t = (77.0 - light) / (255.0 - light);
                return new(c.A, (byte)(c.R + (255 - c.R) * t), (byte)(c.G + (255 - c.G) * t), (byte)(c.B + (255 - c.B) * t));
            }
            return c;
        }

        // ---- Points ----

        private static Point At(List<double> points, int i) => new(points[2 * i], points[2 * i + 1]);

        private static (Point First, Point Last) Ends(SketchObject o) =>
            o.Pts.Count >= 4 ? (At(o.Pts, 0), new(o.Pts[^2], o.Pts[^1])) : default;

        /// <summary>A line as it is seen: two points, or a curve when a third one bends it.</summary>
        internal static List<Point> Shaft(SketchObject o)
        {
            if (o.Pts.Count < 6) { var (first, last) = Ends(o); return [first, last]; }
            var (a, bend, b) = (At(o.Pts, 0), At(o.Pts, 1), At(o.Pts, 2));
            var points = new List<Point>();
            for (int i = 0; i <= 24; i++)
            {
                double t = i / 24.0, u = 1 - t;
                points.Add(new(u * u * a.X + 2 * u * t * bend.X + t * t * b.X, u * u * a.Y + 2 * u * t * bend.Y + t * t * b.Y));
            }
            return points;
        }

        internal static Rect Box(SketchObject o)
        {
            var (a, b) = Ends(o);
            return new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
        }

        internal static Rect Bounds(SketchObject o)
        {
            switch (o.Kind)
            {
                case SketchKind.Rect or SketchKind.Ellipse: return Box(o);
                case SketchKind.Text:
                    var lines = (o.Text ?? "").Split('\n');
                    return new(o.X, o.Y, Math.Max(20, Math.Max(1, lines.Max(l => l.Length)) * o.FontSize * 0.6), lines.Length * o.FontSize * 1.4);
                case SketchKind.Image: return o.Backdrop ? OldSheet : new(o.X, o.Y, o.W, o.H);
            }
            if (o.Pts.Count < 2) return default;
            double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
            for (int i = 0; i + 1 < o.Pts.Count; i += 2)
            {
                (left, right) = (Math.Min(left, o.Pts[i]), Math.Max(right, o.Pts[i]));
                (top, bottom) = (Math.Min(top, o.Pts[i + 1]), Math.Max(bottom, o.Pts[i + 1]));
            }
            return new(left, top, right - left, bottom - top);
        }

        // ---- Finding ----

        private static double Away(Point p, Point a, Point b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, length = dx * dx + dy * dy;
            double t = length < 1e-6 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / length, 0, 1);
            return Point.Distance(p, new(a.X + t * dx, a.Y + t * dy));
        }

        private static bool IsNear(List<double> points, Point p, double reach, bool closed)
        {
            int n = points.Count / 2;
            if (n == 1) return Point.Distance(p, At(points, 0)) <= reach;
            for (int i = 0; i + 1 < n; i++) if (Away(p, At(points, i), At(points, i + 1)) <= reach) return true;
            return closed && n >= 3 && Away(p, At(points, n - 1), At(points, 0)) <= reach;
        }

        private static bool IsInside(List<double> points, Point p)
        {
            bool inside = false;
            for (int i = 0, n = points.Count / 2, j = n - 1; i < n; j = i++)
            {
                var (a, b) = (At(points, i), At(points, j));
                if (a.Y > p.Y != b.Y > p.Y && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
            }
            return inside;
        }

        internal static bool Hits(SketchObject o, Point p, double tolerance)
        {
            double reach = tolerance + o.Width / 2;
            switch (o.Kind)
            {
                case SketchKind.Freehand: return IsNear(o.Pts, p, reach, closed: false);
                case SketchKind.Polygon: return (o.Fill != null && IsInside(o.Pts, p)) || IsNear(o.Pts, p, reach, closed: true);
                case SketchKind.Line or SketchKind.Arrow:
                    var shaft = Shaft(o);
                    for (int i = 0; i + 1 < shaft.Count; i++) if (Away(p, shaft[i], shaft[i + 1]) <= reach) return true;
                    return false;
                case SketchKind.Rect:
                    var box = Box(o);
                    if (o.Fill != null) return box.Inflate(reach).Contains(p);
                    return Away(p, box.TopLeft, box.TopRight) <= reach || Away(p, box.TopRight, box.BottomRight) <= reach
                        || Away(p, box.BottomRight, box.BottomLeft) <= reach || Away(p, box.BottomLeft, box.TopLeft) <= reach;
                case SketchKind.Ellipse:
                    var round = Box(o);
                    double rx = Math.Max(1, round.Width / 2), ry = Math.Max(1, round.Height / 2);
                    double d = Math.Sqrt(Math.Pow((p.X - round.Center.X) / rx, 2) + Math.Pow((p.Y - round.Center.Y) / ry, 2)), band = reach / Math.Min(rx, ry);
                    return o.Fill != null ? d <= 1 + band : Math.Abs(d - 1) <= band;
                default: return Bounds(o).Inflate(tolerance).Contains(p);
            }
        }

        // ---- Erasing ----

        /// <summary>What is left after an eraser touched a place. Strokes, lines and polygons break where it
        /// was and their rest stays as strokes. Everything else is a solid thing and goes whole. What it did
        /// not reach is the same object as before.</summary>
        internal static List<SketchObject> Erase(IEnumerable<SketchObject> objects, Point at, double radius)
        {
            var left = new List<SketchObject>();
            foreach (var o in objects)
            {
                if (o.Kind is not (SketchKind.Freehand or SketchKind.Polygon or SketchKind.Line or SketchKind.Arrow))
                {
                    if (!Hits(o, at, radius)) left.Add(o);
                    continue;
                }
                double reach = radius + o.Width / 2;
                var path = o.Kind == SketchKind.Freehand ? [.. Enumerable.Range(0, o.Pts.Count / 2).Select(i => At(o.Pts, i))] : Outline(o);
                if (!path.Any(p => Point.Distance(p, at) <= reach)) { left.Add(o); continue; }
                var run = new List<double>();
                void End()
                {
                    if (run.Count >= 4) left.Add(new SketchObject { Kind = SketchKind.Freehand, Color = o.Color, Width = o.Width, Pts = [.. run] });
                    run.Clear();
                }
                foreach (var p in path)
                    if (Point.Distance(p, at) <= reach) End();
                    else { run.Add(p.X); run.Add(p.Y); }
                End();
            }
            return left;
        }

        // A point every two units along what is seen, so that it can break anywhere.
        private static List<Point> Outline(SketchObject o)
        {
            var corners = o.Kind == SketchKind.Polygon ? [.. Enumerable.Range(0, o.Pts.Count / 2).Select(i => At(o.Pts, i))] : Shaft(o);
            if (corners.Count < 2) return corners;
            var path = new List<Point>();
            for (int s = 0; s < corners.Count - (o.Kind == SketchKind.Polygon ? 0 : 1); s++)
            {
                var (a, b) = (corners[s], corners[(s + 1) % corners.Count]);
                int steps = Math.Max(1, (int)(Point.Distance(a, b) / 2));
                for (int i = 0; i < steps; i++) path.Add(a + (b - a) * ((double)i / steps));
            }
            if (o.Kind != SketchKind.Polygon) path.Add(corners[^1]);
            return path;
        }

        // ---- Moving ----

        internal static void Move(SketchObject o, double dx, double dy)
        {
            if (o.Kind is SketchKind.Text or SketchKind.Image)
            {
                if (!o.Backdrop) (o.X, o.Y) = (o.X + dx, o.Y + dy);
                return;
            }
            for (int i = 0; i + 1 < o.Pts.Count; i += 2) { o.Pts[i] += dx; o.Pts[i + 1] += dy; }
        }

        /// <summary>Makes an object the size another one was, times something, seen from a corner that stays.</summary>
        internal static void Resize(SketchObject o, SketchObject was, Point corner, double sx, double sy)
        {
            if (o.Kind is SketchKind.Text or SketchKind.Image)
            {
                if (o.Backdrop) return;
                (o.X, o.Y) = (corner.X + (was.X - corner.X) * sx, corner.Y + (was.Y - corner.Y) * sy);
                if (o.Kind == SketchKind.Image) (o.W, o.H) = (was.W * sx, was.H * sy);
                else o.FontSize = Math.Max(4, was.FontSize * sy);
                return;
            }
            for (int i = 0; i + 1 < was.Pts.Count; i += 2)
                (o.Pts[i], o.Pts[i + 1]) = (corner.X + (was.Pts[i] - corner.X) * sx, corner.Y + (was.Pts[i + 1] - corner.Y) * sy);
        }

        // ---- Drawing ----

        internal static void Draw(DrawingContext context, SketchObject o, Color? instead = null)
        {
            var brush = new SolidColorBrush(instead ?? ColorOf(o.Color));
            var pen = new Pen(brush, o.Width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            var fill = o.Fill != null ? new SolidColorBrush(ColorOf(o.Fill)) : null;
            switch (o.Kind)
            {
                case SketchKind.Freehand:
                    if (o.Pts.Count >= 2) context.DrawGeometry(null, pen, Path([.. Enumerable.Range(0, o.Pts.Count / 2).Select(i => At(o.Pts, i))], closed: false));
                    break;
                case SketchKind.Polygon:
                    if (o.Pts.Count >= 4) context.DrawGeometry(fill, pen, Path([.. Enumerable.Range(0, o.Pts.Count / 2).Select(i => At(o.Pts, i))], closed: true));
                    break;
                case SketchKind.Line:
                    context.DrawGeometry(null, pen, Path(Shaft(o), closed: false));
                    break;
                case SketchKind.Arrow:
                    var shaft = Shaft(o);
                    var (tip, before) = (shaft[^1], shaft[^2]);
                    double angle = Math.Atan2(tip.Y - before.Y, tip.X - before.X), head = Math.Max(15, o.Width * 4.6);
                    Point Barb(double turn) => new(tip.X - head * Math.Cos(angle + turn), tip.Y - head * Math.Sin(angle + turn));
                    context.DrawGeometry(null, pen, Path([.. shaft, Barb(-0.5), tip, Barb(0.5)], closed: false));
                    break;
                // The line of these runs inside their box.
                case SketchKind.Rect:
                    context.DrawRectangle(fill, new Pen(brush, o.Width), Inside(o));
                    break;
                case SketchKind.Ellipse:
                    context.DrawEllipse(fill, new Pen(brush, o.Width), Inside(o));
                    break;
                case SketchKind.Text:
                    context.DrawText(new FormattedText(o.Text ?? "", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface(FontFamily.Default, weight: o.Bold ? FontWeight.Bold : FontWeight.Normal), o.FontSize, brush), new(o.X, o.Y));
                    break;
                case SketchKind.Image:
                    if (Decode(o) is not { } bitmap) break;
                    var at = Bounds(o);
                    if (o.Backdrop)
                    {
                        double scale = Math.Min(at.Width / bitmap.Size.Width, at.Height / bitmap.Size.Height);
                        at = at.CenterRect(new(bitmap.Size * scale));
                    }
                    using (context.PushOpacity(o.Opacity <= 0 ? 1 : Math.Min(1, o.Opacity))) context.DrawImage(bitmap, at);
                    break;
            }
        }

        private static Rect Inside(SketchObject o)
        {
            var box = Box(o);
            return box.Deflate(new Thickness(Math.Min(o.Width, box.Width) / 2, Math.Min(o.Width, box.Height) / 2));
        }

        private static StreamGeometry Path(List<Point> points, bool closed)
        {
            var path = new StreamGeometry();
            using var to = path.Open();
            to.BeginFigure(points[0], closed);
            foreach (var p in points.Skip(1)) to.LineTo(p);
            if (points.Count == 1) to.LineTo(points[0]);
            to.EndFigure(closed);
            return path;
        }

        /// <summary>An image object's picture, decoded once for as long as it is the same picture.</summary>
        internal static Bitmap? Decode(SketchObject o)
        {
            if (o.Decoded != null && ReferenceEquals(o.DecodedFrom, o.Img)) return (Bitmap)o.Decoded;
            if (o.Img is not { Length: > 0 }) return null;
            try { (o.Decoded, o.DecodedFrom) = (new Bitmap(new MemoryStream(Convert.FromBase64String(o.Img))), o.Img); }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException or FormatException) { return null; }
            return (Bitmap)o.Decoded;
        }

        // ---- Pictures of the whole sheet ----

        /// <summary>The sheet as a picture without a ground, so that the page shows through.</summary>
        internal static RenderTargetBitmap Flatten(IEnumerable<SketchObject> objects, PixelSize size)
        {
            var picture = new RenderTargetBitmap(size);
            using var context = picture.CreateDrawingContext();
            foreach (var o in objects) Draw(context, o, o.Kind == SketchKind.Image ? null : Readable(ColorOf(o.Color)));
            return picture;
        }

        internal static byte[] Png(Bitmap picture)
        {
            var file = new MemoryStream();
            picture.Save(file, PngBitmapEncoderOptions.Default);
            return file.ToArray();
        }

        /// <summary>The picture that stands for a sketch in a note. In the place of an old one it keeps the size that
        /// one had there, unless the sheet has another shape now.</summary>
        internal static NoteNode InNote(NotePicture file, PixelSize sheet, Attachment sketch, NoteNode? old)
        {
            NoteNode made;
            if (old == null) made = NoteNode.Image(file).With("MaxWidth", "640").With("Stretch", "Uniform");
            else
            {
                made = NoteNode.Read(NodeKind.Image, old.Attributes, old.Properties, old.Children, old.Text, file);
                PixelSize was;
                using (var picture = new Bitmap(new MemoryStream(old.Picture!.Bytes))) was = picture.PixelSize;
                bool hasWidth = double.TryParse(old["Width"], NumberStyles.Float, CultureInfo.InvariantCulture, out double width);
                if (Math.Abs((double)was.Width / was.Height - (double)sheet.Width / sheet.Height) > 0.01)
                {
                    made = made.With("Height", null);
                    if (hasWidth) made = made.With("Width", Math.Round(Math.Min(width, sheet.Width), 2).ToString(CultureInfo.InvariantCulture));
                }
                if (!hasWidth && old["MaxWidth"] == null && old["Height"] == null) made = made.With("MaxWidth", "640");
            }
            return made.With("ToolTip", Attachments.Marker(sketch.Kind, sketch.Hash));
        }

        /// <summary>Colors the area around a point up to the lines that surround it, and returns that area
        /// as an image object. Null when it has the color already.</summary>
        internal static SketchObject? Flood(IEnumerable<SketchObject> objects, PixelSize size, Point at, Color color)
        {
            var (w, h) = (size.Width, size.Height);
            int start = Math.Clamp((int)at.Y, 0, h - 1) * w + Math.Clamp((int)at.X, 0, w - 1);
            var pixels = new uint[w * h];
            bool isRgba;
            using (var picture = Flatten(objects, size))
            {
                isRgba = picture.Format == PixelFormat.Rgba8888;
                var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                try { picture.CopyPixels(new PixelRect(size), pinned.AddrOfPinnedObject(), pixels.Length * 4, w * 4); }
                finally { pinned.Free(); }
            }
            // As alpha, red, green and blue, and not multiplied by the alpha.
            uint Straight(uint p)
            {
                if (isRgba) p = (p & 0xFF00FF00) | ((p & 0xFF) << 16) | ((p >> 16) & 0xFF);
                uint a = p >> 24;
                if (a is 0 or 255) return a == 0 ? 0 : p;
                uint Part(int shift) => Math.Min(255, ((p >> shift) & 0xFF) * 255 / a) << shift;
                return (a << 24) | Part(16) | Part(8) | Part(0);
            }
            static bool IsClose(uint a, uint b)
            {
                for (int shift = 0; shift < 32; shift += 8)
                    if (Math.Abs((int)((a >> shift) & 0xFF) - (int)((b >> shift) & 0xFF)) > 48) return false;
                return true;
            }
            uint fill = color.ToUInt32(), target = Straight(pixels[start]);
            if (IsClose(target, fill)) return null;

            var filled = new bool[w * h];
            var next = new Stack<int>([start]);
            int left = w, top = h, right = -1, bottom = -1;
            while (next.TryPop(out int i))
            {
                if (filled[i] || !IsClose(Straight(pixels[i]), target)) continue;
                filled[i] = true;
                int x = i % w, y = i / w;
                (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
                if (x > 0) next.Push(i - 1);
                if (x < w - 1) next.Push(i + 1);
                if (y > 0) next.Push(i - w);
                if (y < h - 1) next.Push(i + w);
            }
            var area = new PixelSize(right - left + 1, bottom - top + 1);
            var colored = new uint[area.Width * area.Height];
            for (int y = 0; y < area.Height; y++)
                for (int x = 0; x < area.Width; x++)
                    if (filled[(top + y) * w + left + x]) colored[y * area.Width + x] = fill;
            var held = GCHandle.Alloc(colored, GCHandleType.Pinned);
            try
            {
                using var bitmap = new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Unpremul, held.AddrOfPinnedObject(), area, new(96, 96), area.Width * 4);
                return new SketchObject { Kind = SketchKind.Image, Img = Convert.ToBase64String(Png(bitmap)), X = left, Y = top, W = area.Width, H = area.Height };
            }
            finally { held.Free(); }
        }
    }
}
