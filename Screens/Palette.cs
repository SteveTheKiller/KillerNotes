using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace KillerNotes.Screens
{
    /// <summary>The colors of one of the Windows app's themes, read from its own .xaml file and the
    /// file of the chosen accent over it. A brush is asked for by the name it has there.</summary>
    internal sealed class Palette
    {
        /// <summary>In the order of the Windows app's list (Shell/ThemeFlyout.cs).</summary>
        internal static readonly string[] Themes =
            ["Dark", "Light", "Black", "98SE", "TrashPolka", "Exposure", "Bruised", "Mourning", "Delirium", "Sepulchre", "Decay"];

        internal static readonly string[] Accents = ["Red", "Orange", "Yellow", "Green", "Teal", "Blue", "Purple", "Magenta"];

        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        private readonly Dictionary<string, IImmutableBrush> _brushes = [];

        internal Palette(string theme, string accent) : this(theme, accent, false) { }

        private Palette(string theme, string accent, bool isPane)
        {
            Theme = Themes.Contains(theme) ? theme : "Black";
            Read("Themes/" + Theme + ".xaml");
            Accent = HasAccents(Theme) && Accents.Contains(accent) ? accent : BuiltInAccent(Theme);
            if (HasAccents(Theme)) Read($"{(isPane ? "Panes" : "Accents")}/{Theme}/{Accent}.xaml");   // the built-in accent has no file of its own
        }

        internal string Theme { get; }
        internal string Accent { get; }

        /// <summary>The colors of everything on a pane, the app's main page. A theme whose panes have colors of their own says so
        /// in the file of its accent, and every other one has the same colors there.</summary>
        internal Palette Pane => _pane ??= _hasPane ? new(Theme, Accent, true) : this;
        private Palette? _pane;
        private bool _hasPane;

        /// <summary>How strong the film grain is. 98SE has none, and Black only its bright specks.</summary>
        internal double GrainOpacity { get; private set; }
        internal bool GrainHighlightsOnly { get; private set; }

        internal static bool HasAccents(string theme) => theme is "Dark" or "Light" or "Black" or "98SE" or "TrashPolka" or "Exposure" or "Bruised" or "Mourning" or "Delirium" or "Sepulchre";

        private static string BuiltInAccent(string theme) => theme switch { "TrashPolka" or "Bruised" or "Delirium" => "Red", "Exposure" => "Orange", "Sepulchre" => "Teal", "Mourning" => "Purple", _ => "Green" };

        /// <summary>What the Windows app starts with before anything is chosen (Services/AppTheme.cs).</summary>
        internal static string FirstAccent(string theme) => theme switch { "Black" => "Purple", "98SE" => "Blue", _ => BuiltInAccent(theme) };

        /// <summary>Where the accent of a theme is kept: each family of themes remembers its own.</summary>
        internal static string AccentSetting(string theme) => theme + "Accent";

        /// <summary>Until 2.1.0 these were themes of their own. Blood, Greed and Cyanotic are Bruised in these colors now, and Malaise
        /// and Ectoplasm are Delirium.</summary>
        private static string? OldColor(string? theme) => theme switch { "Blood" => "Red", "Greed" => "Green", "Cyanotic" => "Blue", "Malaise" => "Teal", "Ectoplasm" => "Purple", _ => null };

        private static string NameNow(string? oldTheme) => oldTheme is "Malaise" or "Ectoplasm" ? "Delirium" : "Bruised";

        /// <summary>A setting of the look. An old name counts as the theme it is now every time it is read, and its color wins over one
        /// that was saved for that theme. It stays saved until something new is chosen.</summary>
        internal static string? Kept(Settings settings, string name) => OldColor(settings["Theme"]) is not { } old ? settings[name]
            : name == "Theme" ? NameNow(settings["Theme"]) : name == AccentSetting(NameNow(settings["Theme"])) ? old : settings[name];

        /// <summary>Keeps a choice. An old name's color is saved for the theme it is now before the name goes, so it is there after another theme.</summary>
        internal static void Keep(Settings settings, string name, string value)
        {
            if (name == "Theme" && OldColor(settings[name]) is { } old) settings[AccentSetting(NameNow(settings[name]))] = old;
            settings[name] = value;
        }

        internal IBrush this[string name] => Brush(name);

        /// <summary>Whether the theme names that color.</summary>
        internal bool Has(string name) => _brushes.ContainsKey(name);

        internal Color Color(string name) => Brush(name) switch
        {
            ISolidColorBrush solid => solid.Color,
            IGradientBrush { GradientStops.Count: > 0 } ramp => ramp.GradientStops[0].Color,
            _ => Colors.Gray,
        };

        /// <summary>One plain color, also where the theme has a gradient for a whole window.</summary>
        internal IBrush Flat(string name) => new ImmutableSolidColorBrush(Color(name));

        /// <summary>Whether the theme writes its accents in highlighter ink, as Light does: things are filled with the ink, and
        /// thin things and words are dark.</summary>
        internal bool HasInk => _brushes.ContainsKey("MarkerBrush");

        /// <summary>The accent where it fills something, and what is behind OnPrimaryBrush.</summary>
        internal IBrush Fill => Brush(HasInk ? "AccentFillBrush" : "PrimaryBrush");
        internal Color FillColor => Color(HasInk ? "AccentFillBrush" : "PrimaryBrush");

        /// <summary>The red words are in, on a pane.</summary>
        internal Color DangerWords => _brushes.ContainsKey("DangerRed") ? Color("DangerRed") : Avalonia.Media.Color.FromRgb(0xE0, 0x44, 0x44);

        internal bool IsDark => Luminance(Color("PaneBrush")) < 0.4;

        /// <summary>Black or white, whichever can be read on a color.</summary>
        internal static Color On(Color ground) => Luminance(ground) > 0.4 ? Avalonia.Media.Color.FromRgb(0x11, 0x11, 0x11) : Colors.White;

        internal static double Luminance(Color c)
        {
            static double One(byte v) { double s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            return 0.2126 * One(c.R) + 0.7152 * One(c.G) + 0.0722 * One(c.B);
        }

        /// <summary>The stroke behind a name without a color of its own: the gray of a dark theme's buttons, and in Light a dark one
        /// (Services/AppTheme.cs).</summary>
        internal Color PlainStroke
        {
            get
            {
                if (HasInk) return Color("ChromeTextBrush");
                if (_brushes.ContainsKey("SecondaryGrayBrush")) return Color("SecondaryGrayBrush");   // Exposure has its own
                var (r, g, b) = Controls.StrokeColor.Gray(new[] { "BackgroundBrush", "PaneBrush" }.SelectMany(Fills).Select(c => (c.R, c.G, c.B)));
                return Avalonia.Media.Color.FromRgb(r, g, b);
            }
        }

        /// <summary>A stroke in that color on one of the theme's fills, and the letters on it.</summary>
        internal (Color Stroke, Color Letters) Stroke(Color own, string ground)
        {
            var (r, g, b) = Controls.StrokeColor.Shade((own.R, own.G, own.B), [.. Fills(ground).Select(c => (c.R, c.G, c.B))]);
            return (Avalonia.Media.Color.FromRgb(r, g, b), Controls.StrokeColor.TakesDark((r, g, b)) ? Avalonia.Media.Color.FromRgb(0x11, 0x11, 0x11) : Colors.White);
        }

        private Color[] Fills(string name) => Brush(name) is IGradientBrush ramp ? [.. ramp.GradientStops.Select(s => s.Color)] : [Color(name)];

        internal static double Contrast(Color a, Color b)
        {
            double x = Luminance(a) + 0.05, y = Luminance(b) + 0.05;
            return Math.Max(x, y) / Math.Min(x, y);
        }

        /// <summary>The color itself where it can be read on a fill of the theme, and otherwise the nearest
        /// lighter or darker one that can (Controls/SelectedTitleConverter.cs).</summary>
        internal Color Readable(Color wanted, string ground)
        {
            Color[] under = Fills(ground);
            double Score(Color color) => under.Min(g => Contrast(color, g));
            var end = Score(Colors.White) >= Score(Colors.Black) ? Colors.White : Colors.Black;
            for (int step = 0; step < 255; step++)
            {
                byte Toward(byte from, byte to) => (byte)Math.Round(from + (to - from) * step / 255.0);
                var color = Avalonia.Media.Color.FromRgb(Toward(wanted.R, end.R), Toward(wanted.G, end.G), Toward(wanted.B, end.B));
                if (Score(color) >= 4.5) return color;
            }
            return end;
        }

        private IImmutableBrush Brush(string name)
        {
            if (_brushes.TryGetValue(name, out var brush)) return brush;
            // A text field never takes a window's gradient, only the color it starts with (ThemeManager.cs).
            if (name == "TextFieldBrush") return new ImmutableSolidColorBrush(Color("BackgroundBrush"));
            throw new KeyNotFoundException(Theme + " has no " + name);
        }

        private void Read(string file)
        {
            using var stream = typeof(Palette).Assembly.GetManifestResourceStream(file);
            if (stream == null) return;
            foreach (var element in XDocument.Load(stream).Root!.Elements())
            {
                if ((string?)element.Attribute(X + "Key") is not { } key) continue;
                switch (element.Name.LocalName)
                {
                    case "SolidColorBrush" when (string?)element.Attribute("Color") is { } color:
                        _brushes[key] = new ImmutableSolidColorBrush(Avalonia.Media.Color.Parse(color), Number(element, "Opacity", 1));
                        break;
                    case "LinearGradientBrush":
                        var stops = element.Descendants().Where(e => e.Name.LocalName == "GradientStop")
                            .Select(e => new ImmutableGradientStop(Number(e, "Offset", 0), Avalonia.Media.Color.Parse((string)e.Attribute("Color")!))).ToList();
                        _brushes[key] = new ImmutableLinearGradientBrush(stops, startPoint: Place(element, "StartPoint", "0,0"), endPoint: Place(element, "EndPoint", "1,1"));
                        break;
                    case "Double" when key == "GrainOpacity":
                        GrainOpacity = double.Parse(element.Value, CultureInfo.InvariantCulture);
                        break;
                    case "Boolean" when key == "PaneColors":
                        _hasPane = bool.Parse(element.Value);
                        break;
                    case "Boolean" when key == "GrainHighlightsOnly":
                        GrainHighlightsOnly = bool.Parse(element.Value);
                        break;
                }
            }
        }

        private static double Number(XElement element, string name, double otherwise) =>
            double.TryParse((string?)element.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : otherwise;

        private static RelativePoint Place(XElement element, string name, string otherwise)
        {
            var parts = ((string?)element.Attribute(name) ?? otherwise).Split(',').Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();
            return new(parts[0], parts[1], RelativeUnit.Relative);
        }
    }
}
