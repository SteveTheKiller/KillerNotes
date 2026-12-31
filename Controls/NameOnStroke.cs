#nullable enable
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerFamily.Theming;
using KillerNotes.Services;
#if NET48 || WINDOWS
using DrawnBase = System.Windows.FrameworkElement;
#else
using DrawnBase = KillerFamily.Compat.DrawnElement;
#endif

namespace KillerNotes.Controls
{
    /// <summary>
    /// The name of a note or a group on the family's marker stroke, in the color it has or in the theme's gray. The name is this
    /// panel's one child. A note's stays exactly where it would be without a stroke, which reaches out on every side and takes no
    /// room. A group's is larger on it (<see cref="LineSize"/>). A name nobody has typed yet, 98SE and a Windows contrast theme
    /// have no stroke, and then <see cref="Letters"/> is empty.
    /// </summary>
    public sealed class NameOnStroke : Panel
    {
        /// <summary>How far the stroke reaches past the words. The line of a nested group is 8 before them, and the stroke stays clear of it.</summary>
        internal const double Before = 6, After = 10, Edge = 2;

        /// <summary>A group's name is that much larger on its stroke, and this much farther from its arrow.</summary>
        internal const double Larger = 1.14, FromArrow = 3;

#if NET48 || WINDOWS
        public static readonly DependencyProperty InkProperty = Register<Brush>(nameof(Ink));
        public static readonly DependencyProperty OwnerProperty = Register<string>(nameof(Owner), "");
        public static readonly DependencyProperty FillProperty = Register<Brush>(nameof(Fill));
        public static readonly DependencyProperty GroundProperty = Register<Brush>(nameof(Ground));
        public static readonly DependencyProperty IsPlainProperty = Register<bool>(nameof(IsPlain), false);
        public static readonly DependencyProperty IsUnnamedProperty = Register<bool>(nameof(IsUnnamed), false);
        public static readonly DependencyProperty LineSizeProperty = Register<double>(nameof(LineSize), 0.0);
        public static readonly DependencyProperty StrokeHeightProperty = DependencyProperty.Register(
            nameof(StrokeHeight), typeof(double), typeof(NameOnStroke), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsArrange));
        public static readonly DependencyProperty HasStrokeProperty =DependencyProperty.Register(nameof(HasStroke), typeof(bool), typeof(NameOnStroke), new PropertyMetadata(false));
        public static readonly DependencyProperty LettersProperty = DependencyProperty.Register(
            nameof(Letters), typeof(Brush), typeof(NameOnStroke), new PropertyMetadata(null, (d, _) => ((NameOnStroke)d).LettersChanged?.Invoke()));
        private static readonly DependencyProperty GrayProperty = Register<Brush>("Gray");

        private static DependencyProperty Register<T>(string name, object? otherwise = null) => DependencyProperty.Register(
            name, typeof(T), typeof(NameOnStroke), new PropertyMetadata(otherwise, (d, _) => ((NameOnStroke)d).Update()));
#else
        // Typed, as Avalonia's window file wants them (NoteTabStrip.xaml.cs).
        public static readonly Avalonia.StyledProperty<Brush?> InkProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, Brush?>(nameof(Ink));
        public static readonly Avalonia.StyledProperty<string?> OwnerProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, string?>(nameof(Owner), "");
        public static readonly Avalonia.StyledProperty<object?> FillProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, object?>(nameof(Fill));
        public static readonly Avalonia.StyledProperty<object?> GroundProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, object?>(nameof(Ground));
        public static readonly Avalonia.StyledProperty<bool> IsPlainProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, bool>(nameof(IsPlain));
        public static readonly Avalonia.StyledProperty<bool> IsUnnamedProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, bool>(nameof(IsUnnamed));
        public static readonly Avalonia.StyledProperty<double> LineSizeProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, double>(nameof(LineSize));
        public static readonly Avalonia.StyledProperty<double> StrokeHeightProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, double>(nameof(StrokeHeight));
        public static readonly Avalonia.StyledProperty<bool> HasStrokeProperty =Avalonia.AvaloniaProperty.Register<NameOnStroke, bool>(nameof(HasStroke));
        public static readonly Avalonia.StyledProperty<Brush?> LettersProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, Brush?>(nameof(Letters));
        private static readonly Avalonia.StyledProperty<object?> GrayProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, object?>("Gray");

        static NameOnStroke()
        {
            foreach (var property in new Avalonia.AvaloniaProperty[] { InkProperty, OwnerProperty, FillProperty, GroundProperty, IsPlainProperty, IsUnnamedProperty, LineSizeProperty, GrayProperty })
                property.Changed.AddClassHandler<NameOnStroke>((name, _) => name.Update());
            StrokeHeightProperty.Changed.AddClassHandler<NameOnStroke>((name, _) => name.InvalidateArrange());
            LettersProperty.Changed.AddClassHandler<NameOnStroke>((name, _) => name.LettersChanged?.Invoke());
        }
#endif

        /// <summary>The color of the name, or none, which is the theme's gray.</summary>
        public Brush? Ink { get => GetValue(InkProperty) as Brush; set => SetValue(InkProperty, value); }

        /// <summary>Whose stroke it is. The same note has the same one everywhere, also under another name.</summary>
        public string Owner { get => GetValue(OwnerProperty) as string ?? ""; set => SetValue(OwnerProperty, value); }

        /// <summary>What the row is filled with while it is selected. The stroke is lighter or darker than its color where it couldn't be told from that.</summary>
        public Brush? Fill { get => GetValue(FillProperty) as Brush; set => SetValue(FillProperty, value); }

        /// <summary>What it lies on otherwise.</summary>
        public Brush? Ground { get => GetValue(GroundProperty) as Brush; set => SetValue(GroundProperty, value); }

        /// <summary>The name is being typed.</summary>
        public bool IsPlain { get => GetValue(IsPlainProperty) is true; set => SetValue(IsPlainProperty, value); }

        /// <summary>It is only what stands there until a name is typed. That has a stroke only in a color somebody picked.</summary>
        public bool IsUnnamed { get => GetValue(IsUnnamedProperty) is true; set => SetValue(IsUnnamedProperty, value); }

        /// <summary>The size of a group's name without a stroke. The row stays as high as that makes it. 0 for a note, whose name keeps its size.</summary>
        public double LineSize { get => GetValue(LineSizeProperty) is double size ? size : 0; set => SetValue(LineSizeProperty, value); }

        /// <summary>How high a group's stroke is.</summary>
        public double StrokeHeight { get => GetValue(StrokeHeightProperty) is double high ? high : 0; set => SetValue(StrokeHeightProperty, value); }

        /// <summary>The name stands on a stroke now.</summary>
        public bool HasStroke { get => GetValue(HasStrokeProperty) is true; private set => SetValue(HasStrokeProperty, value); }

        /// <summary>The letters' color on the stroke, and nothing without one.</summary>
        public Brush? Letters { get => GetValue(LettersProperty) as Brush; private set => SetValue(LettersProperty, value); }

        /// <summary>The theme writes on strokes, which only 98SE doesn't (Services/AppTheme.cs).</summary>
        internal bool HasMarker => GetValue(GrayProperty) is SolidColorBrush;

        internal event Action? LettersChanged;

        public NameOnStroke() => this.SetResourceReference(GrayProperty, "PlainStrokeBrush");

        /// <summary>Looks again, for a contrast theme that came or went.</summary>
        internal void Refresh() => Update();

        private (Color, Brush?, bool)? _shaded;

        private void Update()
        {
            var ink = IsPlain || SystemParameters.HighContrast || !HasMarker ? null
                : Ink as SolidColorBrush ?? (IsUnnamed ? null : GetValue(GrayProperty) as SolidColorBrush);
            if (HasStroke != (ink != null)) { HasStroke = ink != null; InvalidateMeasure(); }
            if (ink == null)
            {
                _shaded = null;
                Letters = null;
                Stroke?.Show(null, "");
                return;
            }
            var on = Fill ?? Ground;
            if (Stroke == null) Children.Insert(0, Stroke = new NameStroke());
            if (_shaded != (ink.Color, on, Fill != null))
            {
                _shaded = (ink.Color, on, Fill != null);
                var (color, dark) = Shade(ink.Color, on);
                Stroke.Show(color == ink.Color ? ink : Frozen(color), Owner);
                Letters = dark ? Dark : Light;
            }
            else Stroke.Show(Stroke.Ink, Owner);
        }

        /// <summary>The color of the stroke on that ground, and whether near black letters are read best on it (StrokeColor.cs).</summary>
        internal static (Color Color, bool Dark) Shade(Color own, params Brush?[] on)
        {
            var under = on.SelectMany(brush => brush switch
            {
                GradientBrush gradient => gradient.GradientStops.Select(stop => stop.Color).ToArray(),
                _ when GrainTexture.PlainColor(brush) is { A: 255 } plain => new[] { plain },
                _ => Array.Empty<Color>(),
            }).Select(c => (c.R, c.G, c.B)).ToArray();
            var (r, g, b) = StrokeColor.Shade((own.R, own.G, own.B), under);
            return (Color.FromRgb(r, g, b), StrokeColor.TakesDark((r, g, b)));
        }

        /// <summary>The stroke itself, once the name has had one.</summary>
        internal NameStroke? Stroke { get; private set; }

        internal static readonly Brush Dark = Frozen(Color.FromRgb(0x11, 0x11, 0x11)), Light = Frozen(Colors.White);
        private static Brush Frozen(Color color) { var brush = new SolidColorBrush(color); brush.Freeze(); return brush; }

        // A group's name on its stroke, which takes room before and after the words.
        private bool OfGroup => LineSize > 0 && HasStroke;

        private UIElement? Name_ => Children.Count == 0 ? null : Children[Children.Count - 1];

        private (string?, FontFamily, FontWeight, double) _said;
        private double _wide;

        // A name that would only end in dots because it is larger is as large as it can be and still be whole.
        private double GroupSize(TextBlock text, double room)
        {
            double full = LineSize * Larger;
            if (double.IsInfinity(room)) return full;
            if (_said != (text.Text, text.FontFamily, text.FontWeight, full))
            {
                _said = (text.Text, text.FontFamily, text.FontWeight, full);
                var probe = new TextBlock { Text = text.Text, FontFamily = text.FontFamily, FontWeight = text.FontWeight, FontSize = full };
                probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                _wide = probe.DesiredSize.Width;
            }
            if (_wide <= room) return full;
            double whole = Math.Floor(full * (room - 0.5) / _wide * 10) / 10;
            return whole >= LineSize ? whole : full;
        }

        protected override Size MeasureOverride(Size available)
        {
            if (Name_ is not { } name) return default;
            if (LineSize > 0 && name is TextBlock text)
            {
                double size = HasStroke ? GroupSize(text, available.Width - FromArrow - After) : LineSize;
                if (text.FontSize != size) text.FontSize = size;
            }
            Stroke?.Measure(available);
            if (!OfGroup) { name.Measure(available); return name.DesiredSize; }
            // The larger name reaches over the row's own height, as it was without the stroke.
            name.Measure(new Size(Math.Max(0, available.Width - FromArrow - After), double.PositiveInfinity));
            return new Size(name.DesiredSize.Width + FromArrow + After, name.DesiredSize.Height * LineSize / ((name as TextBlock)?.FontSize ?? LineSize));
        }

        protected override Size ArrangeOverride(Size size)
        {
            if (Name_ is not { } name) return size;
            if (OfGroup)
            {
                double across = Math.Min(name.DesiredSize.Width, Math.Max(0, size.Width - FromArrow - After));
                name.Arrange(new Rect(FromArrow, (size.Height - name.DesiredSize.Height) / 2, across, name.DesiredSize.Height));
                Stroke?.Arrange(new Rect(FromArrow - Before, (size.Height - StrokeHeight) / 2, across + Before + After, StrokeHeight));
                return size;
            }
            name.Arrange(new Rect(size));
            // As wide as the words, which end in three dots where they have too little room, and as high as a line of them.
            double wide = Math.Min(name.DesiredSize.Width, size.Width);
            double high = Math.Min(name.DesiredSize.Height, name is TextBlock text ? text.FontSize * 1.3 : size.Height);
            // A name that fills its room can have a pin 6 after it.
            double after = Math.Max(5, Math.Min(After, size.Width - wide + 5));
            Stroke?.Arrange(new Rect(-Before, (size.Height - high) / 2 - Edge, wide + Before + after, high + 2 * Edge));
            return size;
        }
    }

    /// <summary>Draws the kit's stroke (MarkerStroke) at its own size. The kit's MarkerBack does the same for a tab, but it watches
    /// every layout of the window, and a list of names on it scrolled at half the speed.</summary>
    internal sealed class NameStroke : DrawnBase
    {
        private string _owner = "";
        private StreamGeometry? _shape;
        private (string, double, double) _shaped;

        internal NameStroke() => IsHitTestVisible = false;

        internal Brush? Ink { get; private set; }
        internal string Owner => _owner;

        internal void Show(Brush? ink, string owner)
        {
            if (Equals((ink as SolidColorBrush)?.Color, (Ink as SolidColorBrush)?.Color) && owner == _owner) return;
            (Ink, _owner) = (ink, owner);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            double wide = ActualWidth, high = ActualHeight;
            if (Ink == null || wide < 20 || high < 6) return;
            if (_shape == null || _shaped != (_owner, wide, high))
            {
                // Its strands overlap, and what two of them cover is not a hole.
#if NET48 || WINDOWS
                _shape = new StreamGeometry { FillRule = FillRule.Nonzero };
                using (var pen = _shape.Open())
                {
#else
                _shape = new StreamGeometry();
                using (var pen = ((Avalonia.Media.StreamGeometry)_shape).Open())
                {
                    pen.SetFillRule(FillRule.Nonzero);
#endif
                    foreach (double[] p in MarkerStroke.Behind(wide, high, _owner))
                    {
#if NET48 || WINDOWS
                        pen.BeginFigure(new Point(p[0], p[1]), true, true);
                        for (int i = 2; i < p.Length; i += 2) pen.LineTo(new Point(p[i], p[i + 1]), true, false);
#else
                        pen.BeginFigure(new Point(p[0], p[1]), true);
                        for (int i = 2; i < p.Length; i += 2) pen.LineTo(new Point(p[i], p[i + 1]));
                        pen.EndFigure(true);
#endif
                    }
                }
                _shape.Freeze();
                _shaped = (_owner, wide, high);
            }
            drawingContext.DrawGeometry(Ink, null, _shape);
        }
    }
}
