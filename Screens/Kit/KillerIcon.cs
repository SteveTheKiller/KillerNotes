using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using KillerFamily.Controls;

namespace KillerNotes.Screens
{
    /// <summary>One of the Killer icons (Controls/KillerIconShapes.cs, which the app links): a dark shape with a light outline,
    /// white in Light and silver in the dark themes. 98SE has none. <see cref="Kit.Icon(string, double, string)"/> makes it from the names the screens use already,
    /// and from an icon's own name. The Windows and Linux apps have Controls/CutIcon.cs for it.</summary>
    internal sealed class KillerIcon : Control
    {
        private readonly string _name;
        private readonly IBrush? _body;
        private readonly bool _silver;

        private KillerIcon(string name, double size, IBrush? body, bool silver)
        {
            _name = name;
            _body = body;
            _silver = silver;
            Width = Height = size;
        }

        /// <summary>The shape's own color, or null for the usual dark one.</summary>
        internal IBrush? Body => _body;

        /// <summary>The icon, or null when the name has none or is a mark, which stays a plain line: the tick, the X and a small arrow.</summary>
        /// <param name="body">The shape's color where that says something, such as the color that was picked.</param>
        /// <param name="silver">The theme is dark.</param>
        internal static KillerIcon? Make(string name, double size, IBrush? body = null, bool silver = false)
        {
            if (name is "tick" or "x" or "close" || name is "left" or "right" or "up" or "down" && size < 24) return null;
            string own = Names.GetValueOrDefault(name, name);
            return KillerIconShapes.ByName.ContainsKey(own) ? new(own, size, body, silver) : null;
        }

        public override void Render(DrawingContext on)
        {
            // A whole number of the screen's pixels wide, and it begins on one, so every straight edge in it is sharp.
            double unit = 1, x = 0, y = 0;
            if (TopLevel.GetTopLevel(this) is { } page)
            {
                unit = page.RenderScaling;
                if (this.TransformToVisual(page) is { } place)
                {
                    unit *= Math.Sqrt(place.M11 * place.M11 + place.M12 * place.M12);
                    (x, y) = (place.M31 * page.RenderScaling, place.M32 * page.RenderScaling);
                }
            }
            if (!(unit > 0)) return;
            int pixels = Math.Max(1, (int)Math.Round(Bounds.Width * unit));
            double Start(double at, double wide) { double middle = at + (wide * unit - pixels) / 2; return (Math.Round(middle) - at) / unit; }
            Shapes icon = Look(_name, pixels);
            using var _ = on.PushTransform(Matrix.CreateScale(1 / unit, 1 / unit) * Matrix.CreateTranslation(Start(x, Bounds.Width), Start(y, Bounds.Height)));
            var (edges, pale) = _silver ? (icon.Silver, Silver) : (icon.Edges, White);
            on.DrawGeometry(null, edges, icon.Body);
            on.DrawGeometry(_body ?? Dark, null, icon.Body);
            if (icon.Light != null) on.DrawGeometry(pale, null, icon.Light);
            if (icon.Over != null)
            {
                on.DrawGeometry(null, edges, icon.Over);
                on.DrawGeometry(_body ?? Dark, null, icon.Over);
            }
            if (icon.OverLight != null) on.DrawGeometry(pale, null, icon.OverLight);
            if (icon.Mark != null) on.DrawGeometry(icon.MarkColor, null, icon.Mark);
        }

        private sealed record Shapes(Geometry Body, Geometry? Light, Geometry? Over, Geometry? OverLight, Geometry? Mark, IBrush? MarkColor, IPen Edges, IPen Silver);

        private static readonly Dictionary<(string, int), Shapes> Ready = [];
        private static readonly IBrush Dark = Solid(KillerIconShapes.BodyColor), White = Solid(KillerIconShapes.LightColor), Silver = Solid(KillerIconFit.SilverColor);
        private static ImmutablePen Outline(KillerIconFit.Fitted icon, string top, string foot) => new(new ImmutableLinearGradientBrush(
            [new ImmutableGradientStop(0, Color.Parse(top)), new ImmutableGradientStop(1, Color.Parse(foot))],
            startPoint: At(icon.GradientFrom), endPoint: At(icon.GradientTo)), 2 * icon.Outline, lineJoin: PenLineJoin.Round);

        private static RelativePoint At(double down) => new(0, down, RelativeUnit.Absolute);   // the outline fades straight down
        private static ImmutableSolidColorBrush Solid(string color) => new(Color.Parse(color));

        // Fitted (Controls/KillerIconFit.cs) and read once for a size in pixels, and then the same for every place that shows it.
        private static Shapes Look(string name, int pixels)
        {
            if (Ready.TryGetValue((name, pixels), out var ready)) return ready;
            var fitted = KillerIconFit.For(name, pixels);
            var shape = fitted.Shape;
            static Geometry? Read(string path) => path.Length == 0 ? null : StreamGeometry.Parse("F1 " + path);
            return Ready[(name, pixels)] = new(Read(shape.Body)!, Read(shape.Light), Read(shape.Over), Read(shape.OverLight), Read(shape.Mark), shape.MarkColor.Length == 0 ? null : Solid(shape.MarkColor),
                Outline(fitted, KillerIconShapes.OutlineFrom, KillerIconShapes.OutlineTo), Outline(fitted, KillerIconFit.SilverFrom, KillerIconFit.SilverTo));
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
