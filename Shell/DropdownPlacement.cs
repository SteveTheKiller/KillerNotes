using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace KillerNotes.Shell
{
    /// <summary>
    /// Where a format bar dropdown opens: hanging from its own button, never floating near it (Steve 2026-11-29,
    /// steve-rules "toolbar dropdowns remain attached to their own triggers"). The visible card's left edge sits on
    /// the button's left edge and its top 4px under the button's foot. The shadow halo round the card is taken off
    /// first, which is what Placement="Bottom" never did: it put the halo's corner there, so the card itself
    /// landed 12 to 22px off to the side and below. A card that would run past the window's edge slides back
    /// inside it, 8px in, and one with no room under the button opens above it instead.
    /// App-local rather than a FlyoutPlacement mode, so the family's placement file stays as KillerUI has it.
    /// </summary>
    internal static class DropdownPlacement
    {
        private const double Gap = 4;
        private const double Inset = 8;

        internal static void Attach(ContextMenu menu, FrameworkElement button)
        {
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Custom;
            menu.HorizontalOffset = menu.VerticalOffset = 0;
            menu.CustomPopupPlacementCallback = (popupSize, targetSize, _) =>
            {
                // A context menu keeps its own size whatever the app size is, so its device scale comes from the
                // size WPF reports against the menu's own DIPs.
                menu.ApplyTemplate();
                Thickness halo = menu.Template?.FindName("MenuRoot", menu) is FrameworkElement face ? face.Margin : new Thickness();
                double fx = menu.ActualWidth > 0 ? popupSize.Width / menu.ActualWidth : 1;
                double fy = menu.ActualHeight > 0 ? popupSize.Height / menu.ActualHeight : 1;
                var left = new Point(halo.Left * fx, halo.Top * fy);
                var card = new Size(Math.Max(0, popupSize.Width - (halo.Left + halo.Right) * fx),
                                    Math.Max(0, popupSize.Height - (halo.Top + halo.Bottom) * fy));
                return Place(button, targetSize, left, card);
            };
        }

        internal static void Attach(Popup popup, FrameworkElement button)
        {
            popup.PlacementTarget = button;
            popup.Placement = PlacementMode.Custom;
            popup.HorizontalOffset = popup.VerticalOffset = 0;
            popup.CustomPopupPlacementCallback = (_, targetSize, _) =>
            {
                // A popup's card scales with the app size exactly as its button does, and the size WPF reports
                // leaves the halo margin out, so both come from the card's desired size at the button's scale.
                var face = popup.Child as FrameworkElement;
                Thickness halo = face?.Margin ?? new Thickness();
                Size desired = face?.DesiredSize ?? new Size();
                double sx = button.ActualWidth > 0 ? targetSize.Width / button.ActualWidth : 1;
                double sy = button.ActualHeight > 0 ? targetSize.Height / button.ActualHeight : 1;
                var left = new Point(halo.Left * sx, halo.Top * sy);
                var card = new Size(Math.Max(0, desired.Width - halo.Left - halo.Right) * sx,
                                    Math.Max(0, desired.Height - halo.Top - halo.Bottom) * sy);
                return Place(button, targetSize, left, card);
            };
        }

        /// <summary>
        /// The callback's sizes and the point it returns are device pixels from the button's top-left. haloOffset is
        /// where the visible card sits inside the popup and card is the visible card's size, both in device pixels.
        /// </summary>
        internal static CustomPopupPlacement[] Place(FrameworkElement button, Size targetSize, Point haloOffset, Size card)
        {
            double bx = button.ActualWidth > 0 ? targetSize.Width / button.ActualWidth : 1;
            double by = button.ActualHeight > 0 ? targetSize.Height / button.ActualHeight : 1;
            // The point is a screen offset from the button's screen origin, which is its visual top-right in a
            // right-to-left window (FlyoutPlacement.ScreenX). There the card's start edge is its right edge.
            bool mirrored = button.FlowDirection == FlowDirection.RightToLeft;
            double faceX = mirrored ? -card.Width : 0;
            double faceY = targetSize.Height + Gap * by;

            if (Window.GetWindow(button)?.Content is FrameworkElement content && content.IsVisible &&
                PresentationSource.FromVisual(button) != null && PresentationSource.FromVisual(content) != null)
            {
                Point origin = button.PointToScreen(new Point());
                Point windowTop = content.PointToScreen(new Point());
                Point windowFoot = content.PointToScreen(new Point(content.ActualWidth, content.ActualHeight));
                double inX = Inset * bx, inY = Inset * by;
                // The window in the button's own device pixels, then the room the visible card has in it.
                // A right-to-left window's origin is its visual top-right, so its corners are sorted first.
                double windowLeft = Math.Min(windowTop.X, windowFoot.X), windowRight = Math.Max(windowTop.X, windowFoot.X);
                double minX = windowLeft - origin.X + inX, maxX = windowRight - origin.X - inX - card.Width;
                faceX = Math.Max(minX, Math.Min(maxX, faceX));
                double footY = windowFoot.Y - origin.Y - inY;
                double aboveY = -Gap * by - card.Height;
                if (faceY + card.Height > footY && windowTop.Y - origin.Y + inY <= aboveY) faceY = aboveY;
            }
            return [new CustomPopupPlacement(new Point(faceX - haloOffset.X, faceY - haloOffset.Y), PopupPrimaryAxis.None)];
        }
    }
}
