using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using KillerFamily.Controls;
using KillerFamily.Theming;

namespace KillerNotes.Screens
{
    /// <summary>The app's icon and name in one piece on a shared border, as Branding draws it (Resources/WordmarkArt.cs), or its name
    /// alone where the icon stands apart. The looks are the desktop's (Controls/AppMark.cs). Its box is the border, with the middle of the icon and the stroke in the middle. Where there is less room, the
    /// piece gets smaller. As on the desktop, a letter's drip and the shadow reach out of the box (Past).</summary>
    internal sealed class AppName : Control
    {
        private static readonly IBrush Black = Flat(0x08, 0x08, 0x08), Gray = Flat(0x30, 0x30, 0x30), Red = Flat(0xD7, 0x1C, 0x1C);
        private static readonly Dictionary<string, Geometry> Shapes = [];

        private readonly KillerWordmark _art;
        private readonly bool _whole;
        private readonly KillerWordmarkBorder _border;
        private readonly double _scale, _half;
        private readonly IBrush _stroke;
        private readonly IBrush? _name;   // Exposure's light letters
        private readonly int _top;   // the gray that the white parts begin with

        /// <param name="palette">The theme's colors.</param>
        /// <param name="name">What a screen reader calls it.</param>
        /// <param name="whole">With the icon.</param>
        /// <param name="size">How large the first word is, as a font size. In a title bar on the desktop it is 15.</param>
        /// <param name="art">Another drawing than the app's own, such as the one with the name under the icon.</param>
        internal AppName(Palette palette, string name, bool whole, double size, KillerWordmark? art = null)
        {
            _art = art ?? WordmarkArt.Own;
            (_whole, _border, _scale) = (whole, whole ? _art.Whole : _art.Words, size / 15);
            _half = _art.Middle - _border.Y;
            if (palette.Theme == "Exposure") _name = new ImmutableSolidColorBrush(palette.Color("WordmarkNameBrush"));
            // InkTheme's rule: Light has a marker's color of its own, and so have Trash Polka and Exposure. 98SE's accents are too dark for the black
            // letters, so it has the light end of its caption.
            _stroke = new ImmutableSolidColorBrush(palette.Theme == "98SE" && palette["DialogTitleBarBrush"] is IGradientBrush { GradientStops.Count: > 0 } caption
                ? caption.GradientStops.MaxBy(stop => stop.Offset)!.Color
                : palette.Color(palette.HasInk ? "MarkerBrush" : palette.Theme is "TrashPolka" or "Exposure" ? "HeadingMarkerBrush" : "AccentLogo"));
            FlowDirection = FlowDirection.LeftToRight;   // as with a picture, it is never mirrored
            (HorizontalAlignment, VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Center);
            ClipToBounds = false;
            var ink = palette.Color("TextBrush");
            bool light = ink.R + ink.G + ink.B < 384;
            // White would glare in a dark theme, so it is silver there, or what the theme names, as on the desktop.
            _top = light || palette.Theme == "98SE" || _border.First != 0xF0 ? 0xF0 : palette.Has("WordmarkPaperBrush") ? palette.Color("WordmarkPaperBrush").G : 0xC0;
            Effect = new ImmutableDropShadowEffect(.9 * _scale, 1.1 * _scale, Blur(_scale), Colors.Black, light ? .42 : .75);
            AutomationProperties.SetName(this, name);
            AutomationProperties.SetControlTypeOverride(this, AutomationControlType.Text);
        }

        /// <summary>How far the shadow and a drip reach out on each side. What cuts the piece off has to leave it this room.</summary>
        internal Thickness Past
        {
            get
            {
                double soft = Math.Ceiling(4 * _scale);
                return new(soft, soft, soft, soft + Math.Ceiling(Math.Max(0, _border.Height - 2 * _half) * _scale));
            }
        }

        // Avalonia's blur for a shadow as soft as the desktop's, whose standard deviation is 1 in a title bar.
        private static double Blur(double softness) => Math.Max(0, (softness - .5) / .288675);

        private static ImmutableSolidColorBrush Flat(byte r, byte g, byte b) => new(Color.FromRgb(r, g, b));

        private static Geometry Shape(string path) => Shapes.TryGetValue(path, out var made) ? made : Shapes[path] = Geometry.Parse(path);

        // Even down to the middle, and then it fades.
        private static ImmutableLinearGradientBrush Fade(double top, double foot, byte first, byte last) => new(
            [new ImmutableGradientStop(.5, Color.FromRgb(first, first, first)), new ImmutableGradientStop(1, Color.FromRgb(last, last, last))],
            startPoint: new RelativePoint(0, top, RelativeUnit.Absolute), endPoint: new RelativePoint(0, foot, RelativeUnit.Absolute));

        protected override Size MeasureOverride(Size room)
        {
            var full = new Size(_border.Width, 2 * _half) * _scale;
            return full * Math.Min(1, Math.Min(room.Width / full.Width, room.Height / full.Height));
        }

        public override void Render(DrawingContext context)
        {
            double scale = Math.Min(Bounds.Width / _border.Width, Bounds.Height / (2 * _half));
            if (scale <= 0) return;
            double left = (Bounds.Width - _border.Width * scale) / 2;
            using var _ = context.PushTransform(new Matrix(scale, 0, 0, scale, left - _border.X * scale, Bounds.Height / 2 - _art.Middle * scale));
            byte Tone(byte gray) => (byte)(gray * _top / 0xF0);
            context.DrawGeometry(Fade(_border.StartY, _border.EndY, Tone(_border.First), Tone(_border.Last)), null, Shape(_border.Path));
            foreach (var part in _name is not null && _art.Pale is { } pale ? _art.Parts.Where(p => p.Icon || p.Ink != KillerWordmarkInk.Black).Concat(pale) : _art.Parts)
                if (_whole || !part.Icon) context.DrawGeometry(part.Ink switch
                {
                    KillerWordmarkInk.Stroke => _stroke,
                    KillerWordmarkInk.Paper => Fade(part.StartY, part.EndY, Tone(0xF0), Tone(0xA0)),
                    KillerWordmarkInk.Gray => Gray,
                    KillerWordmarkInk.Red => Red,
                    KillerWordmarkInk.Name when _name is not null => _name,
                    _ => Black,
                }, null, Shape(part.Path));
        }
    }
}
