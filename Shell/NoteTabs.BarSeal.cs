using System;
using System.Windows;
using System.Windows.Controls;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        /// <summary>
        /// KillerPDF's bar seal (PdfViewer.BarSeal.cs). The floating format bar hangs from the note
        /// card's top edge. With the tabs on top, the active tab paints the card's top border row in its
        /// own face so it opens into the card, and a bar slid under it merged into the tab with no edge
        /// between them. This draws the card's border line back across the stretch where the bar and the
        /// active tab overlap, on the border's own row, above the strip. A docked bar needs none: the tab
        /// wears the bar's color and opens into it. On 98SE the tab also opens through the card's black
        /// inner row (UpdateRetroTabTopJoin), so the seal draws that row back too.
        /// </summary>
        private void InitTabBarSeal()
        {
            // The bar slides, minimizes and floats; the strip shows, hides and changes side. One check per
            // layout pass costs a few TranslatePoints, and a pass that moved nothing changes nothing.
            LayoutUpdated += (_, _) => { UpdateTabBarSeal(); UpdateRetroTabTopJoin(); UpdateRetroTabFoot(); };
        }

        private void UpdateTabBarSeal()
        {
            if (!TryTabBarSeal(out double from, out double to, out Point at))
            {
                ShowJoin(TabSealLine, false);
                ShowJoin(TabSealInnerLine, false);
                return;
            }
            PlaceJoin(TabSealLine, at.X, at.Y, to - from);
            ShowJoin(TabSealLine, true);
            var (gap, inner) = RetroInnerRow();
            if (inner > 0)
            {
                if (TabSealInnerLine.Height != inner) TabSealInnerLine.Height = inner;
                PlaceJoin(TabSealInnerLine, at.X, at.Y + gap, to - from);
                ShowJoin(TabSealInnerLine, true);
            }
            else ShowJoin(TabSealInnerLine, false);
        }

        /// <summary>
        /// 98SE with the tabs on top: the active tab stands on the card's black inner row, and a docked bar
        /// starts under it with its own edge and white highlight. A Win98 tab opens into its panel, so the
        /// tab's face carries on down through those rows across the tab, and its white left edge and
        /// #808080 and black right edges run down with it. The tab and a docked bar read as one surface;
        /// over a page, the tab opens straight into the page. The seal (above) still redraws the rows where
        /// a floating bar sits under the tab.
        /// </summary>
        private bool? _joinFaceDocked;

        private void UpdateRetroTabTopJoin()
        {
            if (!TryRetroTabTopJoin(out double left, out double right, out double top, out double bottom, out bool docked))
            {
                foreach (var part in new FrameworkElement[] { TabJoinFace, TabJoinLeftEdge, TabJoinRightShade, TabJoinRightDark })
                    ShowJoin(part, false);
                return;
            }
            if (_joinFaceDocked != docked)
            {
                _joinFaceDocked = docked;
                TabJoinFace.SetResourceReference(Border.BackgroundProperty, docked ? "BgFlyout" : "ContentPaneBrush");
            }
            double height = bottom - top;
            foreach (var part in new FrameworkElement[] { TabJoinFace, TabJoinLeftEdge, TabJoinRightShade, TabJoinRightDark })
                if (part.Height != height) part.Height = height;
            JoinSegment(TabJoinFace, left + 1, right - 2, top);
            JoinSegment(TabJoinLeftEdge, left, left + 1, top);
            JoinSegment(TabJoinRightShade, right - 2, right - 1, top);
            JoinSegment(TabJoinRightDark, right - 1, right, top);
        }

        private bool TryRetroTabTopJoin(out double left, out double right, out double top, out double bottom, out bool docked)
        {
            left = right = top = bottom = 0;
            docked = false;
            var (gap, row) = RetroInnerRow();
            // The outline is the tab's visible extent; the face itself sits inside the 98SE bevels.
            if (row <= 0 || !NoteTabBar.IsShown || NoteTabBar.ActiveTabPart("tabActiveRetroOuterOutline") is not FrameworkElement outline
                || !outline.IsVisible || outline.ActualWidth <= 0)
                return false;
            Point card = NotePaneFace.TranslatePoint(new Point(0, 0), TabSealLayer);
            left = Math.Round(outline.TranslatePoint(new Point(0, 0), TabSealLayer).X);
            right = left + Math.Round(outline.ActualWidth);
            left = Math.Max(Math.Round(card.X), left);
            right = Math.Min(Math.Round(card.X + NotePaneFace.ActualWidth), right);
            top = Math.Round(card.Y) + gap;
            bottom = top + row;
            if (FormatBarDocked && FormatBar.IsVisible && FormatBar.ActualWidth > 0)
            {
                // Down through the docked bar's edge row and the bottom of its white highlight (the bar's
                // 98SE frame, FormatBarBevelLight), measured where it lands.
                Point bar = FormatBar.TranslatePoint(new Point(0, 0), TabSealLayer);
                double barLeft = Math.Round(bar.X), barRight = barLeft + Math.Round(FormatBar.ActualWidth);
                if (barLeft <= left && barRight >= right)
                {
                    double light = FormatBarBevelLight.TranslatePoint(new Point(0, 0), TabSealLayer).Y;
                    bottom = Math.Max(bottom, Math.Round(light + FormatBarBevelLight.BorderThickness.Top));
                    docked = true;
                }
            }
            return right - left >= 4;
        }

        private bool TryTabBarSeal(out double from, out double to, out Point at)
        {
            from = to = 0;
            at = default;
            if (!NoteTabBar.IsShown || NoteTabBar.TabsAtBottom || FormatBarDocked || !FormatBar.IsVisible
                || FormatBar.ActualWidth <= 0 || NoteTabBar.ActiveTabFace() is not FrameworkElement face || !face.IsVisible)
                return false;
            // Both spans along the card's top edge, in the card's own coordinates.
            double tabLeft = Math.Round(face.TranslatePoint(new Point(0, 0), NotePaneFace).X);
            double barLeft = Math.Round(FormatBar.TranslatePoint(new Point(0, 0), NotePaneFace).X);
            from = Math.Max(tabLeft, barLeft);
            to = Math.Min(tabLeft + Math.Round(face.ActualWidth), barLeft + Math.Round(FormatBar.ActualWidth));
            // The line stops where the card's top corner starts to curve, so the card's own rounded border
            // draws there; the corners change with the active tab (UpdateTabChrome), so read them live.
            var card = NotePaneFace.CornerRadius;
            from = Math.Max(from, Math.Ceiling(card.TopLeft) - 1);
            to = Math.Min(to, NotePaneFace.ActualWidth - Math.Ceiling(card.TopRight) + 1);
            if (to <= from) return false;
            at = NotePaneFace.TranslatePoint(new Point(from, 0), TabSealLayer);
            return true;
        }

        /// <summary>
        /// 98SE with the tabs below the card: KillerPDF's foot lines (PdfViewer.TabStrip.cs,
        /// UpdateRetroTabInnerJoin). Win98 tabs under a page hang from a raised foot, #808080 over black,
        /// and the selected tab breaks both rows. The tab's white left edge climbs through them, and its
        /// #808080 and black right edges do the same one pixel apart, so those pixels wear the tab's colors.
        /// </summary>
        private void UpdateRetroTabFoot()
        {
            if (!TryRetroTabFoot(out double cardLeft, out double cardWidth, out double bottom, out double left, out double right))
            {
                foreach (UIElement part in TabFootLayer.Children) ShowJoin((FrameworkElement)part, false);
                return;
            }
            // The black row: the card's last row, which the tabs tuck under.
            JoinSegment(TabFootJoinLeft, cardLeft, left, bottom - 1);
            JoinSegment(TabFootJoinLeftEdge, left, left + 1, bottom - 1);
            JoinSegment(TabFootJoinCorner, right - 2, right - 1, bottom - 1);
            JoinSegment(TabFootJoinRight, right - 1, cardLeft + cardWidth, bottom - 1);
            // The #808080 row above it, one pixel in from the card's sides.
            JoinSegment(TabFootShadeLeft, cardLeft + 1, left, bottom - 2);
            JoinSegment(TabFootShadeLeftEdge, left, left + 1, bottom - 2);
            JoinSegment(TabFootShadeRight, right - 2, cardLeft + cardWidth - 1, bottom - 2);
            JoinSegment(TabFootShadeCorner, right - 1, right, bottom - 2);
        }

        private bool TryRetroTabFoot(out double cardLeft, out double cardWidth, out double bottom, out double left, out double right)
        {
            cardLeft = cardWidth = bottom = left = right = 0;
            if (ThemeManager.Current != Theme.SE98 || !NoteTabBar.IsShown || !NoteTabBar.TabsAtBottom
                || NoteTabBar.ActiveTabFace() is not FrameworkElement face || !face.IsVisible || face.ActualWidth <= 0)
                return false;
            Point card = NotePaneFace.TranslatePoint(new Point(0, NotePaneFace.ActualHeight), TabFootLayer);
            cardLeft = Math.Round(card.X);
            cardWidth = Math.Round(NotePaneFace.ActualWidth);
            bottom = Math.Round(card.Y);
            // The tab is flipped upside down for a bottom strip, which leaves its x span alone.
            left = Math.Round(face.TranslatePoint(new Point(0, 0), TabFootLayer).X);
            right = left + Math.Round(face.ActualWidth);
            left = Math.Max(cardLeft, left);
            right = Math.Min(cardLeft + cardWidth, right);
            return right - left >= 4;
        }

        private static void JoinSegment(FrameworkElement part, double from, double to, double y)
        {
            if (to <= from) { ShowJoin(part, false); return; }
            PlaceJoin(part, from, y, to - from);
            ShowJoin(part, true);
        }

        private static void PlaceJoin(FrameworkElement part, double x, double y, double width)
        {
            if (Canvas.GetLeft(part) != x) Canvas.SetLeft(part, x);
            if (Canvas.GetTop(part) != y) Canvas.SetTop(part, y);
            if (part.Width != width) part.Width = width;
        }

        private static void ShowJoin(FrameworkElement part, bool shown)
        {
            var visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            if (part.Visibility != visibility) part.Visibility = visibility;
        }
    }
}
