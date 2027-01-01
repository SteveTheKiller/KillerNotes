using Avalonia;
using Avalonia.Automation;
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

        /// <summary>The app's name as its sign, without the icon: the words on their border.</summary>
        internal Control Wordmark(double size) => new AppName(P, "KillerNotes", whole: false, size);

        /// <summary>The icon and the name in one piece.</summary>
        internal Control Brand(double size) => new AppName(P, "KillerNotes", whole: true, size);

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
