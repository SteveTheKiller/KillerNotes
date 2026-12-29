using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace KillerNotes.Screens
{
    /// <summary>What KillerNotes has of its own in the kit's Kit/Kit.cs: its sign, its icon, and what its words, colors and icons are called.</summary>
    internal sealed partial class Kit
    {
        internal const string ChosenWord = "Db_FlagActive", ShowWord = "Pw_Show", HideWord = "Pw_Hide", FieldBrush = "TextFieldBrush", CloseIcon = "close", ThemeWord = "TT_Theme", AccentWord = "Swatch_";
        internal static string NameOf(string theme) => "Theme_" + (theme == "98SE" ? "SE98" : theme);

        // Icons with a thicker line, and those that turn around where text runs from right to left.
        private static readonly HashSet<string> Dots = ["more", "bullets", "custom"];
        private static readonly HashSet<string> Directions = ["left", "right", "back", "indent", "outdent", "bullets", "undo", "redo"];

        /// <summary>One of the two icons for changing a note's kind, as high as the others and wider. Their arrow turns
        /// around with the text, and nothing else in them shows it.</summary>
        internal Control WideIcon(string name, double height, string color) => new Viewbox
        {
            Width = height * 40 / 24, Height = height,
            Child = new Canvas
            {
                Width = 40, Height = 24,
                Children = { new Avalonia.Controls.Shapes.Path { Data = Icons.Get(name), Stroke = P.Flat(color), StrokeThickness = 1.6, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round } },
            },
        };

        /// <summary>The app's name as its sign: one word in typewriter, one in paint.</summary>
        // One line of two runs, so both words stand on the same baseline. Two blocks centered on each other
        // drop the bigger word below the smaller one.
        internal TextBlock Wordmark(double size)
        {
            var sign = new TextBlock
            {
                FlowDirection = FlowDirection.LeftToRight,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.NoWrap,
                ClipToBounds = false,   // the painted letters hang below the line
            };
            sign.Inlines = new Avalonia.Controls.Documents.InlineCollection
            {
                new Avalonia.Controls.Documents.Run("Killer") { FontFamily = Punktype, FontSize = size, Foreground = P.Flat("TextBrush") },
                new Avalonia.Controls.Documents.Run("Notes") { FontFamily = Lacquer, FontSize = size * 1.48, Foreground = P.Flat("AccentLogo") },
            };
            return sign;
        }

        /// <summary>The icon with the name beside it. The word "Killer", from the top of its K to its baseline, is
        /// level with the middle of the icon, so the icon hangs below the baseline. The taller "Notes" and the
        /// drip of its N hang free, or the name would look low.</summary>
        internal Control Brand(double icon, double size, double gap)
        {
            var line = new FormattedText("K", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Punktype), size, Brushes.Black);   // without a brush there is no outline
            var sign = Wordmark(size);
            sign.Measure(Size.Infinity);
            var shown = sign.TextLayout.TextLines[0];
            double low = (line.BuildGeometry(default)!.Bounds.Top - line.Baseline) / 2 + shown.Baseline - shown.Height / 2;
            low += icon * 2.5 / 256;   // the shape in kn-icon.png sits 3.5 of 256 pixels above the middle, and on whole pixels 2.5 lands closest to it
            sign.Margin = new(0, -low, 0, low);
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = gap, Children = { AppIcon(icon), sign } };
        }

        internal TextBlock Painted(string text, double size, IBrush brush) => new()
        {
            Text = text, FontFamily = Lacquer, FontSize = size, Foreground = brush,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
        };

        private static Bitmap? _icon;

        internal static Image AppIcon(double size)
        {
            _icon ??= new Bitmap(AssetLoader.Open(new Uri("avares://KillerNotes.Screens/Assets/kn-icon.png")));
            var image = new Image { Source = _icon, Width = size, Height = size };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
            return image;
        }
    }
}
