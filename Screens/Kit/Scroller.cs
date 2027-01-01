using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.VisualTree;

namespace KillerNotes.Screens
{
    /// <summary>Something that scrolls and fades out at an edge for as long as there is more behind it, as in the desktop apps
    /// (Controls/ScrollFade.cs). The fade comes in with the first pixels and never pops. 98SE has none.</summary>
    internal sealed class Scroller : ScrollViewer
    {
        /// <summary>How far in from an edge the content is less than whole.</summary>
        internal const double Reach = 16;

        /// <param name="inside">What scrolls. It can be given later, as Content.</param>
        /// <param name="over">How far it reaches over the space around it, so that the fade is at the edge of
        /// the card and not inside it. What scrolls stays where it was.</param>
        internal Scroller(Control? inside = null, Thickness over = default)
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            Margin = new(-over.Left, -over.Top, -over.Right, -over.Bottom);
            Room = over.Top + over.Bottom;
            Content = over == default ? inside : new Border { Padding = over, Child = inside };
        }

        protected override Type StyleKeyOverride => typeof(ScrollViewer);

        /// <summary>The height inside of it that is empty.</summary>
        internal double Room { get; }

        /// <summary>How far the fade at the top has come in, from 0 to 1.</summary>
        internal double FadeAbove { get; private set; }

        /// <summary>How far the fade at the bottom has come in, from 0 to 1.</summary>
        internal double FadeBelow { get; private set; }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == ContentProperty)
            {
                (change.OldValue as Control)?.RemoveHandler(RequestBringIntoViewEvent, KeepClear);
                (change.NewValue as Control)?.AddHandler(RequestBringIntoViewEvent, KeepClear);
            }
            if (change.Property != OffsetProperty && change.Property != ExtentProperty && change.Property != ViewportProperty) return;
            bool none = IsClassic;
            double At(double more) => none || more <= 0.5 ? 0 : Math.Min(1, more / Reach);
            (FadeAbove, FadeBelow) = (At(Offset.Y), At(Extent.Height - Viewport.Height - Offset.Y));
            OpacityMask = Mask(FadeAbove, FadeBelow, Viewport.Height);
        }

        private bool IsClassic => this.FindAncestorOfType<AppView>()?.Kit.P.Theme == "98SE";

        // The text cursor asks to be seen. It gets that much more room, so that it never stands under a fade.
        private void KeepClear(object? sender, RequestBringIntoViewEventArgs e)
        {
            if (e.TargetObject is TextPresenter && !IsClassic && e.TargetRect.Height + 2 * Reach < Viewport.Height) e.TargetRect = e.TargetRect.Inflate(new Thickness(0, Reach));
        }

        private static ImmutableLinearGradientBrush? Mask(double above, double below, double height)
        {
            if (height <= 0 || above <= 0 && below <= 0) return null;
            static Color Left(double gone) => Color.FromArgb((byte)Math.Round(255 * (1 - gone)), 0, 0, 0);
            double edge = Math.Min(0.45, Reach / height);
            return new([new(0, Left(above)), new(edge, Colors.Black), new(1 - edge, Colors.Black), new(1, Left(below))],
                startPoint: new(0, 0, RelativeUnit.Absolute), endPoint: new(0, height, RelativeUnit.Absolute));
        }
    }
}
