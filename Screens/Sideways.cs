using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace KillerNotes.Screens
{
    /// <summary>A row that scrolls sideways. What is in it fades out towards a side for as long as there is more
    /// there, so it shows that it can be pushed along. The fade comes in with the first pixels and never pops.</summary>
    internal sealed class Sideways : ScrollViewer
    {
        private const double Fade = 60, Gone = 5;   // how wide it is, and how much of that at the edge is empty

        internal Sideways(Control row)
        {
            Content = row;
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        }

        protected override Type StyleKeyOverride => typeof(ScrollViewer);

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property != OffsetProperty && change.Property != ExtentProperty && change.Property != ViewportProperty) return;
            double wide = Viewport.Width;
            double before = Math.Clamp(Offset.X / Fade, 0, 1), after = Math.Clamp((Extent.Width - wide - Offset.X) / Fade, 0, 1);
            if (wide < 3 * Fade || before < 0.01 && after < 0.01) { OpacityMask = null; return; }
            static Color Left(double gone) => Color.FromArgb((byte)Math.Round(255 * (1 - gone)), 0, 0, 0);
            OpacityMask = new ImmutableLinearGradientBrush(
                [
                    new(0, Left(before)), new(Gone / wide, Left(before)), new(Fade / wide, Left(0)),
                    new(1 - Fade / wide, Left(0)), new(1 - Gone / wide, Left(after)), new(1, Left(after)),
                ],
                startPoint: new(0, 0, RelativeUnit.Relative), endPoint: new(1, 0, RelativeUnit.Relative));
        }
    }
}
