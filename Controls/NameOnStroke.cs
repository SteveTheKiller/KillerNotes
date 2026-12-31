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
    /// A note's name on the family's marker stroke, in the color the note's title has. The name is this panel's one child
    /// and stays exactly where it would be without it: the stroke reaches out on every side and takes no room. A name
    /// without a color, 98SE and a Windows contrast theme have no stroke, and then <see cref="Letters"/> is empty.
    /// </summary>
    public sealed class NameOnStroke : Panel
    {
        /// <summary>How far the stroke reaches past the words. The line of a nested group is 8 before them, and the stroke stays clear of it.</summary>
        internal const double Before = 6, After = 10, Edge = 2;

#if NET48 || WINDOWS
        public static readonly DependencyProperty InkProperty = DependencyProperty.Register(
            nameof(Ink), typeof(Brush), typeof(NameOnStroke), new PropertyMetadata(null, OnChanged));
        public static readonly DependencyProperty OwnerProperty = DependencyProperty.Register(
            nameof(Owner), typeof(string), typeof(NameOnStroke), new PropertyMetadata("", OnChanged));
        public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
            nameof(Fill), typeof(Brush), typeof(NameOnStroke), new PropertyMetadata(null, OnChanged));
        public static readonly DependencyProperty IsPlainProperty = DependencyProperty.Register(
            nameof(IsPlain), typeof(bool), typeof(NameOnStroke), new PropertyMetadata(false, OnChanged));
        public static readonly DependencyProperty LettersProperty = DependencyProperty.Register(
            nameof(Letters), typeof(Brush), typeof(NameOnStroke), new PropertyMetadata(null, (d, _) => ((NameOnStroke)d).LettersChanged?.Invoke()));
        private static readonly DependencyProperty MarkerProperty = DependencyProperty.Register(
            "Marker", typeof(Brush), typeof(NameOnStroke), new PropertyMetadata(null, OnChanged));

        private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((NameOnStroke)d).Update();
#else
        // Typed, as Avalonia's window file wants them (NoteTabStrip.xaml.cs).
        public static readonly Avalonia.StyledProperty<Brush?> InkProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, Brush?>(nameof(Ink));
        public static readonly Avalonia.StyledProperty<string?> OwnerProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, string?>(nameof(Owner), "");
        // A row's Tag, whatever is in it.
        public static readonly Avalonia.StyledProperty<object?> FillProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, object?>(nameof(Fill));
        public static readonly Avalonia.StyledProperty<bool> IsPlainProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, bool>(nameof(IsPlain));
        public static readonly Avalonia.StyledProperty<Brush?> LettersProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, Brush?>(nameof(Letters));
        private static readonly Avalonia.StyledProperty<object?> MarkerProperty = Avalonia.AvaloniaProperty.Register<NameOnStroke, object?>("Marker");

        static NameOnStroke()
        {
            foreach (var property in new Avalonia.AvaloniaProperty[] { InkProperty, OwnerProperty, FillProperty, IsPlainProperty, MarkerProperty })
                property.Changed.AddClassHandler<NameOnStroke>((name, _) => name.Update());
            LettersProperty.Changed.AddClassHandler<NameOnStroke>((name, _) => name.LettersChanged?.Invoke());
        }
#endif

        /// <summary>The color of the note's title, or none.</summary>
        public Brush? Ink { get => GetValue(InkProperty) as Brush; set => SetValue(InkProperty, value); }

        /// <summary>Whose stroke it is. The same note has the same one everywhere, also under another name.</summary>
        public string Owner { get => GetValue(OwnerProperty) as string ?? ""; set => SetValue(OwnerProperty, value); }

        /// <summary>What a selected row is filled with. A stroke in nearly the same color has a thin rim there.</summary>
        public Brush? Fill { get => GetValue(FillProperty) as Brush; set => SetValue(FillProperty, value); }

        /// <summary>The name is being typed.</summary>
        public bool IsPlain { get => GetValue(IsPlainProperty) is true; set => SetValue(IsPlainProperty, value); }

        /// <summary>The letters' color on the stroke, and nothing without one.</summary>
        public Brush? Letters { get => GetValue(LettersProperty) as Brush; private set => SetValue(LettersProperty, value); }


        /// <summary>The theme writes on strokes, which only 98SE doesn't.</summary>
        internal bool HasMarker => GetValue(MarkerProperty) is SolidColorBrush;

        internal event Action? LettersChanged;

        public NameOnStroke() => this.SetResourceReference(MarkerProperty, "TabMarkerBrush");

        /// <summary>Looks again, for a contrast theme that came or went.</summary>
        internal void Refresh() => Update();

        /// <summary>Near black or white, whichever has more contrast on a color.</summary>
        internal static Color LettersOn(Color ground) =>
            DatabaseRowPalette.Contrast(NearBlack, ground) >= DatabaseRowPalette.Contrast(Colors.White, ground) ? NearBlack : Colors.White;
        private static readonly Color NearBlack = Color.FromRgb(0x11, 0x11, 0x11);

        private void Update()
        {
            Color? ink = !IsPlain && !SystemParameters.HighContrast && HasMarker && Ink is SolidColorBrush own ? own.Color : null;
            if (ink is not { } color)
            {
                Letters = null;
                Stroke?.Show(null, "", null);
                return;
            }
            var letters = LettersOn(color) == NearBlack ? Dark : Light;
            if (Stroke == null) Children.Insert(0, Stroke = new NameStroke());
            Stroke.Show(Ink, Owner, Hides(color, Fill) ? letters : null);
            Letters = letters;
        }

        /// <summary>The stroke itself, once the name has had a color.</summary>
        internal NameStroke? Stroke { get; private set; }

        private static readonly Brush Dark = Frozen(NearBlack), Light = Frozen(Colors.White);
        private static Brush Frozen(Color color) { var brush = new SolidColorBrush(color); brush.Freeze(); return brush; }

        /// <summary>A stroke in this color couldn't be told from what it lies on.</summary>
        internal static bool Hides(Color color, Brush? on) => on switch
        {
            GradientBrush gradient => gradient.GradientStops.Any(stop => DatabaseRowPalette.Contrast(color, stop.Color) < 1.35),
            SolidColorBrush { Color.A: 255 } solid => DatabaseRowPalette.Contrast(color, solid.Color) < 1.35,
            _ => false,
        };

        protected override Size MeasureOverride(Size available)
        {
            foreach (UIElement child in Children) child.Measure(available);
            return Children.Count == 0 ? default : Children[Children.Count - 1].DesiredSize;
        }

        protected override Size ArrangeOverride(Size size)
        {
            if (Children.Count == 0) return size;
            var name = Children[Children.Count - 1];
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
        /// <summary>A thin line around it, where it lies on nearly its own color.</summary>
        internal Brush? Rim { get; private set; }
        internal string Owner => _owner;

        internal void Show(Brush? ink, string owner, Brush? rim)
        {
            if (Equals((ink as SolidColorBrush)?.Color, (Ink as SolidColorBrush)?.Color) && owner == _owner && ReferenceEquals(rim, Rim)) return;
            (Ink, _owner, Rim) = (ink, owner, rim);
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
            if (Rim != null) drawingContext.DrawGeometry(null, new Pen(Rim, 2), _shape);
            drawingContext.DrawGeometry(Ink, null, _shape);
        }
    }
}
