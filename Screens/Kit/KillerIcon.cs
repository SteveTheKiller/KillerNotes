using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using KillerFamily.Controls;

namespace KillerNotes.Screens
{
    /// <summary>One of the Killer icons (Controls/KillerIconShapes.cs, which the app links): a dark shape with a white outline, the
    /// same in every theme but 98SE. <see cref="Kit.Icon(string, double, string)"/> makes it from the names the screens use already,
    /// and from an icon's own name. The Windows and Linux apps have Controls/CutIcon.cs for it.</summary>
    internal sealed class KillerIcon : Control
    {
        private readonly Shapes _shapes;
        private readonly IBrush? _body;

        private KillerIcon(Shapes shapes, double size, IBrush? body)
        {
            _shapes = shapes;
            _body = body;
            Width = Height = size;
        }

        /// <summary>The shape's own color, or null for the usual dark one.</summary>
        internal IBrush? Body => _body;

        /// <summary>The icon, or null when the name has none or is a mark, which stays a plain line: the tick, the X and a small arrow.</summary>
        /// <param name="body">The shape's color where that says something, such as the color that was picked.</param>
        internal static KillerIcon? Make(string name, double size, IBrush? body = null)
        {
            if (name is "tick" or "x" or "close" || name is "left" or "right" or "up" or "down" && size < 24) return null;
            return Look(Names.GetValueOrDefault(name, name)) is { } shapes ? new(shapes, size, body) : null;
        }

        public override void Render(DrawingContext on)
        {
            double unit = Bounds.Width / KillerIconShapes.Box;
            using var _ = on.PushTransform(Matrix.CreateScale(unit, unit));
            on.DrawGeometry(null, Edges, _shapes.Body);
            on.DrawGeometry(_body ?? Dark, null, _shapes.Body);
            if (_shapes.Light != null) on.DrawGeometry(Pale, null, _shapes.Light);
            if (_shapes.Over != null)
            {
                on.DrawGeometry(null, Edges, _shapes.Over);
                on.DrawGeometry(_body ?? Dark, null, _shapes.Over);
            }
            if (_shapes.OverLight != null) on.DrawGeometry(Pale, null, _shapes.OverLight);
            if (_shapes.Mark != null) on.DrawGeometry(_shapes.MarkColor, null, _shapes.Mark);
        }

        private sealed record Shapes(Geometry Body, Geometry? Light, Geometry? Over, Geometry? OverLight, Geometry? Mark, IBrush? MarkColor);

        private static readonly Dictionary<string, Shapes?> Ready = [];
        private static readonly IBrush Dark = Solid(KillerIconShapes.BodyColor), Pale = Solid(KillerIconShapes.LightColor);
        private static readonly IPen Edges = new ImmutablePen(new ImmutableLinearGradientBrush(
            [new ImmutableGradientStop(0, Color.Parse(KillerIconShapes.OutlineFrom)), new ImmutableGradientStop(1, Color.Parse(KillerIconShapes.OutlineTo))],
            startPoint: At(KillerIconShapes.GradientFrom), endPoint: At(KillerIconShapes.GradientTo)), 2 * KillerIconShapes.Outline, lineJoin: PenLineJoin.Round);

        private static RelativePoint At(double down) => new(0, down, RelativeUnit.Absolute);   // the outline fades straight down
        private static ImmutableSolidColorBrush Solid(string color) => new(Color.Parse(color));

        // Read once, and then the same for every place that shows it.
        private static Shapes? Look(string name)
        {
            if (Ready.TryGetValue(name, out var ready)) return ready;
            if (!KillerIconShapes.ByName.TryGetValue(name, out var shape)) return Ready[name] = null;
            static Geometry? Read(string path) => path.Length == 0 ? null : StreamGeometry.Parse("F1 " + path);
            return Ready[name] = new(Read(shape.Body)!, Read(shape.Light), Read(shape.Over), Read(shape.OverLight), Read(shape.Mark), shape.MarkColor.Length == 0 ? null : Solid(shape.MarkColor));
        }

        // What the screens call an icon, where that isn't its own name. From the "phone" column of Branding's icons.tsv.
        private static readonly Dictionary<string, string> Names = new()
        {
            ["agenda"] = "list", ["all"] = "checkbox-on", ["area"] = "polygon", ["arrow"] = "line-arrow", ["arrowdown"] = "arrow-down", ["arrowup"] = "arrow-up",
            ["attach"] = "attachment", ["back"] = "arrow-left", ["blank"] = "document-new", ["books"] = "library", ["box"] = "square", ["bucket"] = "fill",
            ["bullets"] = "list", ["check"] = "checkbox-on", ["clearslices"] = "eraser-all", ["comments"] = "comment", ["continuous"] = "page-continuous", ["custom"] = "list",
            ["cutout"] = "cut-out", ["day"] = "calendar-day", ["distance"] = "measure", ["down"] = "chevron-down", ["enter"] = "text-wrap", ["export"] = "save",
            ["eyeoff"] = "eye-off", ["fit"] = "fit-all", ["flatten"] = "layers", ["image"] = "picture", ["info"] = "about", ["invert"] = "select-invert",
            ["keep"] = "swap", ["label"] = "tag", ["label-notes"] = "text", ["left"] = "chevron-left", ["minus"] = "remove", ["month"] = "calendar",
            ["numbers"] = "list-numbered", ["ocr"] = "read-text", ["open"] = "folder-open", ["out"] = "export", ["outline"] = "list", ["page"] = "page-one",
            ["page-html"] = "document-code", ["panel"] = "pane-open", ["pen"] = "draw", ["plus"] = "add", ["putin"] = "page-insert", ["range"] = "calendar-range",
            ["recent"] = "history", ["rect"] = "square", ["restore"] = "restore-default", ["right"] = "chevron-right", ["saveas"] = "save-as", ["select"] = "pointer",
            ["sidebyside"] = "book-pages", ["single"] = "page-one", ["sketchpad"] = "draw", ["slice"] = "cut", ["split"] = "split-side", ["strike"] = "strikethrough",
            ["table"] = "grid-small", ["takeout"] = "page-extract", ["textbox"] = "text", ["theme"] = "palette", ["title"] = "text", ["toback"] = "back",
            ["today"] = "calendar-today", ["tofront"] = "front", ["tomarkdown"] = "markdown", ["torich"] = "rich-text", ["turnleft"] = "rotate-left", ["turnright"] = "rotate-right",
            ["up"] = "chevron-up", ["warn"] = "warning", ["week"] = "calendar-week", ["width"] = "fit-width", ["year"] = "grid",
        };
    }
}
