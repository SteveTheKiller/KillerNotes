using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
            LayoutUpdated += (_, _) => { UpdateRetroBarZone(); UpdateTabBarSeal(); UpdateRetroTabTopJoin(); UpdateRetroTabWell(); UpdateRetroTabFoot(); UpdateFormatBarFrame(); UpdateRetroTabStrip(); };
        }

        /// <summary>
        /// 98SE with the tabs on top and no docked bar's panel under them. The active tab is part of the note, so
        /// the note's raised edge follows the same rules it does with no tabs: its white and #dfdfdf top rows run
        /// along the card, turn up the tab's left side, cross its top and come back down its right side in black
        /// and #808080, and only the stretch under the tab opens into the note. The tab's own raised outline sits
        /// under these rows in the same colors. The join (UpdateRetroTabTopJoin) and the seal along a floating
        /// bar have nothing to do then (RetroInnerRow, TryTabBarSeal).
        /// </summary>
        private bool RetroOpenTop() =>
            ThemeManager.Current == Theme.SE98 && NoteTabBar.IsShown && !NoteTabBar.TabsAtBottom
            && !(FormatBarDocked && FormatBar.IsVisible);

        private FrameworkElement[]? _wellParts;

        private void UpdateRetroTabWell()
        {
            _wellParts ??= [TabWellOpen, TabWellOuterLeft, TabWellOuterTop, TabWellOuterRight, TabWellInnerLeft, TabWellInnerTop, TabWellInnerRight];
            if (!TryRetroTabWell(out double left, out double right, out double top, out double card, out double gap))
            {
                foreach (var part in _wellParts) ShowJoin(part, false);
                return;
            }
            double inner = card + gap;
            void Put(FrameworkElement part, double x, double y, double w, double h)
            {
                if (part.Width != w) part.Width = w;
                if (part.Height != h) part.Height = h;
                PlaceJoin(part, x, y, w);
                ShowJoin(part, true);
            }
            // The open stretch first, so the edge rows draw over its ends. The tab's top corners are cut as a
            // Win98 tab's are: the top rows stop two pixels short of each side and the sides start two rows
            // down, so the tab's own corner pixels (NoteTabStrip.xaml, RetroTabCorners) show through there.
            Put(TabWellOpen, left + 2, card, right - left - 4, inner - card + 1);
            Put(TabWellOuterLeft, left, top + 2, 1, card - top - 1);
            Put(TabWellOuterTop, left + 2, top, right - left - 4, 1);
            Put(TabWellOuterRight, right - 1, top + 2, 1, card - top - 1);
            Put(TabWellInnerLeft, left + 1, top + 2, 1, inner - top - 1);
            Put(TabWellInnerTop, left + 2, top + 1, right - left - 4, 1);
            Put(TabWellInnerRight, right - 2, top + 2, 1, inner - top - 1);
        }

        private bool TryRetroTabWell(out double left, out double right, out double top, out double card, out double gap)
        {
            left = right = top = card = gap = 0;
            if (!RetroOpenTop() || RetroPaintedStrip() || NoteTabBar.ActiveTabPart("tabActiveRetroOuterOutline") is not FrameworkElement outline
                || !outline.IsVisible || outline.ActualWidth <= 0 || NotePaneFace.ActualWidth <= 0)
                return false;
            Point cardAt = NotePaneFace.TranslatePoint(new Point(0, 0), TabSealLayer);
            Point at = outline.TranslatePoint(new Point(0, 0), TabSealLayer);
            left = Math.Max(Math.Round(cardAt.X), Math.Round(at.X));
            right = Math.Min(Math.Round(cardAt.X + NotePaneFace.ActualWidth), Math.Round(at.X) + Math.Round(outline.ActualWidth));
            top = Math.Round(at.Y);
            card = Math.Round(cardAt.Y);
            gap = TryFindResource("PaneBevelInnerMargin") is Thickness m ? m.Top : 1;
            return right - left >= 6 && card - top >= 3;
        }

        /// <summary>
        /// 98SE with the format bar docked. The card's frame is a sunken well, and with the bar inside it the
        /// well's #808080 and black edge ran down beside the bar, so the bar and the active tab read as sunk
        /// below the note instead of standing above it. A Win98 tab opens into a raised panel with its tools on
        /// it, and only the document sits in a well. So the well's four edges start at the bar's bottom, and the
        /// stretch above them gets the raised panel's edges: a white top and left, and #808080 then black down
        /// the right, the same edges the active tab wears. With the tabs on top, the panel's white top is the
        /// row the inactive tabs stand on; the tab's join (drawn after) opens the active tab through it.
        /// </summary>
        private double _barZoneOffset;

        private void UpdateRetroBarZone()
        {
            bool zone = TryRetroBarZone(out double left, out double top, out double width, out double bottom, out double offset);
            UpdateRetroCardEdge(!zone);
            if (!zone) offset = 0;
            if (_barZoneOffset != offset || offset > 0) PlaceWellBelowBar(offset);
            _barZoneOffset = offset;
            // With the tabs on top in their own row, the strip's painter draws the panel's edges with the tabs'
            // (NoteTabs.RetroStrip.cs); the well below still moves down with the bar.
            bool painted = RetroPaintedStrip();
            foreach (var part in new FrameworkElement[] { BarZoneLight, BarZoneDark })
            {
                if (!zone || painted) { ShowJoin(part, false); continue; }
                if (part.Height != bottom - top) part.Height = bottom - top;
                PlaceJoin(part, left, top, width);
                ShowJoin(part, true);
            }
            // With the tabs on top, the card's border row shows past the last tab; the panel's white top runs
            // under it, so that stretch is window face, as beside a Win98 tab row.
            double tabsEnd = 0;
            bool face = zone && !painted && top > Math.Round(NotePaneFace.TranslatePoint(new Point(0, 0), TabSealLayer).Y)
                && NoteTabBar.TabItems.ActualWidth > 0 && NoteTabBar.TabScroll.ActualWidth > 0;
            if (face)
                tabsEnd = Math.Round(Math.Min(
                    NoteTabBar.TabItems.TranslatePoint(new Point(NoteTabBar.TabItems.ActualWidth, 0), TabSealLayer).X,
                    NoteTabBar.TabScroll.TranslatePoint(new Point(NoteTabBar.TabScroll.ActualWidth, 0), TabSealLayer).X));
            if (face) JoinSegment(BarZoneTopFace, Math.Max(left, tabsEnd), left + width, top - 1);
            else ShowJoin(BarZoneTopFace, false);
        }

        /// <summary>
        /// On 98SE the note card stands on top of the window, as KillerPDF's document pane does
        /// (PdfViewer.TabStrip.cs): white down the top and left, black then #808080 up the bottom and right.
        /// Win98's #dfdfdf second row on the top and left is left off: it is made to fade into a gray page,
        /// and between the white row and the white note page it reads as a gray stripe, so the page itself
        /// shows there. Only a docked bar's panel keeps the sunken well under it. The other themes mirror
        /// the DocumentPaneBevel brushes from the PaneBevel ones (ThemeManager), so this changes nothing there.
        /// </summary>
        private (bool Raised, Theme Theme)? _cardEdge;

        private void UpdateRetroCardEdge(bool raised)
        {
            if (_cardEdge == (raised, ThemeManager.Current)) return;
            _cardEdge = (raised, ThemeManager.Current);
            PaneBevelOuterDark.SetResourceReference(Border.BorderBrushProperty, raised ? "DocumentPaneBevelTopLeftBrush" : "PaneBevelDarkBrush");
            PaneBevelOuterLight.SetResourceReference(Border.BorderBrushProperty, raised ? "DocumentPaneBevelBottomRightBrush" : "PaneBevelLightBrush");
            if (raised && ThemeManager.Current == Theme.SE98) PaneBevelInnerDark.BorderBrush = Brushes.Transparent;
            else PaneBevelInnerDark.SetResourceReference(Border.BorderBrushProperty, raised ? "DocumentPaneBevelInnerTopLeftBrush" : "PaneBevelDark2Brush");
            PaneBevelInnerLight.SetResourceReference(Border.BorderBrushProperty, raised ? "DocumentPaneBevelInnerBottomRightBrush" : "PaneBevelLight2Brush");
        }

        // The well's edges carry the card's margins from the theme (and the strip's inset on ScaleHost);
        // with the bar docked their top moves down by the bar zone's height.
        private void PlaceWellBelowBar(double offset)
        {
            foreach (var (bevel, key) in new[] { (PaneBevelOuterDark, "ContentPaneMargin"), (PaneBevelOuterLight, "ContentPaneMargin"),
                                                 (PaneBevelInnerDark, "ContentPaneInnerMargin"), (PaneBevelInnerLight, "ContentPaneInnerMargin") })
            {
                if (offset <= 0) { bevel.SetResourceReference(MarginProperty, key); continue; }
                var m = bevel.TryFindResource(key) is Thickness t ? t : new Thickness(0);
                var moved = new Thickness(m.Left, m.Top + offset, m.Right, m.Bottom);
                if (bevel.Margin != moved) bevel.Margin = moved;
            }
            SeatInnerWellRow(offset > 0);
        }

        // At app sizes like 125% the well's two top rows, each one DIP, can round two device pixels apart and
        // leave a light row between the #808080 and the black. Under the docked bar that row runs the width of
        // the card, so the inner pair slides down or up by the fraction that puts its black row one device pixel
        // under the gray one. Measured from the layout offsets, so the slide never feeds back into itself.
        private void SeatInnerWellRow(bool seat)
        {
            double dy = 0;
            if (seat && VisualTreeHelper.GetParent(PaneBevelOuterDark) is Visual parent && parent.IsDescendantOf(this))
            {
                var toWindow = parent.TransformToAncestor(this);
                double dpi = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M22 ?? 1;
                double Device(UIElement e) => toWindow.Transform(new Point(0, VisualTreeHelper.GetOffset(e).Y)).Y * dpi;
                double scale = (toWindow.Transform(new Point(0, 1)).Y - toWindow.Transform(new Point(0, 0)).Y) * dpi;
                double gap = Device(PaneBevelInnerDark) - Device(PaneBevelOuterDark);
                if (scale > 0 && Math.Abs(gap - 1) > 0.01) dy = (1 - gap) / scale;
            }
            foreach (var bevel in new[] { PaneBevelInnerDark, PaneBevelInnerLight })
            {
                if (dy == 0) { if (bevel.RenderTransform != Transform.Identity) bevel.RenderTransform = Transform.Identity; continue; }
                if (bevel.RenderTransform is TranslateTransform tt && Math.Abs(tt.Y - dy) < 0.001) continue;
                bevel.RenderTransform = new TranslateTransform(0, dy);
            }
        }

        private bool TryRetroBarZone(out double left, out double top, out double width, out double bottom, out double offset)
        {
            left = top = width = bottom = offset = 0;
            // Only a docked bar gets the raised panel. A floating bar joins the page straight under the tabs, with no
            // sunken frame between them.
            bool docked = FormatBarDocked && FormatBar.IsVisible && FormatBar.ActualWidth > 0;
            if (ThemeManager.Current != Theme.SE98 || NotePaneFace.ActualWidth <= 0 || !docked)
                return false;
            Point card = NotePaneFace.TranslatePoint(new Point(0, 0), TabSealLayer);
            left = Math.Round(card.X);
            width = Math.Round(NotePaneFace.ActualWidth);
            double cardTop = Math.Round(card.Y);
            // A row of tabs on top covers the card's border row, so the panel's top is the row under them.
            top = NoteTabBar.IsShown && !NoteTabBar.TabsAtBottom && !_tabsInTitle ? cardTop + 1 : cardTop;
            bottom = Math.Round(FormatBar.TranslatePoint(new Point(0, FormatBar.ActualHeight), TabSealLayer).Y);
            offset = bottom - cardTop;
            return bottom - top >= 4 && width >= 4;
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
                KillerFamily.Theming.PaneColors.SetOn(TabJoinFace, docked ? null : "Pane");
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
            if (row <= 0 || !NoteTabBar.IsShown || RetroPaintedStrip() || NoteTabBar.ActiveTabPart("tabActiveRetroOuterOutline") is not FrameworkElement outline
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
            if (!NoteTabBar.IsShown || NoteTabBar.TabsAtBottom || FormatBarDocked || !FormatBar.IsVisible || RetroOpenTop() || RetroPaintedStrip()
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
            // The painted bottom strip draws the foot itself (NoteTabs.RetroStrip.cs).
            if (ThemeManager.Current != Theme.SE98 || !NoteTabBar.IsShown || !NoteTabBar.TabsAtBottom || RetroPaintedFoot()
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
