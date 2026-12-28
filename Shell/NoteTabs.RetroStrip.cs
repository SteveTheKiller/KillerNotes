using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using KillerFamily.Windowing;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        /// <summary>
        /// 98SE with the tabs on top in their own row: Windows 98's tab control, drawn by one painter from the
        /// strip's cells, as measured pixel by pixel on Win98 SE's System Properties. Inactive tab faces stay the
        /// family's darker TabInactiveBrush, the one deliberate difference; every other face is window face;
        /// every edge is two pixels, white over #dfdfdf on the top and left, #808080 then black on the right; the
        /// top corners are cut with one diagonal pixel; inactive tabs abut and their sides run down to the row
        /// above the page; the page's white over #dfdfdf top runs under every inactive tab and opens only under
        /// the selected one, which stands two rows taller and two pixels wider on each side, over its neighbors.
        /// The tabs' own outlines and the older seal overlays stand down while this draws (NoteTabStrip.RetroPainted).
        /// In the title bar the same tabs stand on the caption, and a painter there draws them (UpdateRetroTitleTabs).
        /// This one is left with the page.
        /// </summary>
        private bool RetroPaintedStrip() =>
            ThemeManager.Current == Theme.SE98 && NoteTabBar.IsShown && NoteTabBar.RetroPainted;

        /// <summary>98SE with the tabs below the card in their own row: the same tab control turned upside down.</summary>
        private bool RetroPaintedFoot() =>
            ThemeManager.Current == Theme.SE98 && NoteTabBar.IsShown && NoteTabBar.RetroPaintedBelow;

        /// <summary>
        /// A Win98 tab's edges: two pixels each, white over #dfdfdf on the top and left, #808080 then black on the
        /// right, with the top corners cut to one diagonal pixel. Columns and rows are inclusive, and the sides run
        /// down through the last row given.
        /// </summary>
        private void RetroTabEdges(Action<double, double, double, double, Brush> put, double left, double right, double top, double last)
        {
            Brush Find(string key) => TryFindResource(key) as Brush ?? Brushes.Transparent;
            Brush w = Find("BevelLightBrush"), l = Find("TabActiveInnerBevelBrush"), g = Find("BevelDarkBrush"), k = Find("BevelOuterDarkBrush");
            put(left + 2, right - 2, top, top, w);
            put(left + 1, left + 1, top + 1, top + 1, w);
            put(left + 2, right - 2, top + 1, top + 1, l);
            put(right - 1, right - 1, top + 1, top + 1, k);
            put(left, left, top + 2, last, w);
            put(left + 1, left + 1, top + 2, last, l);
            put(right - 1, right - 1, top + 2, last, g);
            put(right, right, top + 2, last, k);
        }

        /// <summary>A brush for a tab that is fading in or out, whose edges fade with it.</summary>
        private static Brush Faint(Brush brush, double shown) =>
            shown < 1 && brush is SolidColorBrush { Color: var c } ? new SolidColorBrush(Color.FromArgb((byte)(c.A * Math.Max(0, shown)), c.R, c.G, c.B)) : brush;

        /// <summary>
        /// 98SE's tabs in the title bar, behind the strip, whose own faces are see-through there. Nothing is drawn where a
        /// corner is cut or a closed tab stands lower, so the caption shows. The page is laid out apart from the caption, so
        /// the open tab's foot is measured: its sides run down through the page's white row and its face on through the
        /// #dfdfdf one, which joins it to the page with no line between them. One row more lies gray on gray, so that no
        /// rounding leaves a line there either.
        /// Everything here counts in lines, each as many whole pixels as on the buttons beside the tabs (RetroCaption.Line),
        /// so no line is thicker than the next at any screen scale and app size.
        /// </summary>
        private void UpdateRetroTitleTabs()
        {
            var cells = _tabsInTitle && RetroPaintedStrip() ? NoteTabBar.VisibleCells(RetroTitlePaint) : [];
            if (cells.Count == 0) { RetroTitlePaint.Clear(); return; }

            double pixels = VisualTreeHelper.GetDpi(this).DpiScaleX * (TitleBarHost.LayoutTransform is ScaleTransform bar ? bar.ScaleX : 1);
            double line = Controls.RetroCaption.Line(pixels), unit = line / pixels;
            double Lines(double at) => Math.Floor(at * pixels + 0.5) / line;

            Point card = NotePaneFace.TranslatePoint(new Point(0, 0), TabSealLayer);
            double Row(int row) => Lines(TabSealLayer.TranslatePoint(new Point(card.X, Math.Round(card.Y) + row), RetroTitlePaint).Y);
            double page = Row(0), inner = Row(1), face = Row(3);
            double open = Lines(TitleTabs.Clear), closed = open + TitleTabs.ClassicStep;
            Brush gray = TryFindResource("BgFlyout") as Brush ?? Brushes.Transparent, dark = TryFindResource("TabInactiveBrush") as Brush ?? Brushes.Transparent;

            double Left(int i) => Lines(cells[i].Cell.Left);
            double Right(int i) => Lines(cells[i].Cell.Right) - 1;
            int active = cells.FindIndex(c => c.Active);
            double sl = active >= 0 ? Left(active) - TitleTabs.ClassicOverhang : double.MinValue;
            double sr = active >= 0 ? Right(active) + TitleTabs.ClassicOverhang : double.MinValue;

            var runs = new List<(Rect, Brush)>();
            double shown = 1;
            void Run(double x0, double x1, double y0, double y1, Brush brush)
            {
                // A row of the page can be half a line tall.
                if (x1 > x0 - 1 && y1 > y0 - 1) runs.Add((new Rect(x0 * unit, y0 * unit, (x1 - x0 + 1) * unit, (y1 - y0 + 1) * unit), Faint(brush, shown)));
            }
            void Behind(double x0, double x1, double y0, double y1, Brush brush)
            {
                if (x1 < sl || x0 > sr) { Run(x0, x1, y0, y1, brush); return; }
                Run(x0, sl - 1, y0, y1, brush);
                Run(sr + 1, x1, y0, y1, brush);
            }
            for (int i = 0; i < cells.Count; i++)
            {
                if (i == active) continue;
                shown = cells[i].Opacity;
                Behind(Left(i) + 2, Right(i) - 2, closed + 2, page - 1, dark);
                RetroTabEdges(Behind, Left(i), Right(i), closed, page - 1);
            }
            if (active >= 0)
            {
                shown = cells[active].Opacity;
                Run(sl + 2, sr - 2, open + 2, inner - 1, gray);
                Run(sl + 2, sr, inner, face - 1, gray);
                RetroTabEdges(Run, sl, sr, open, inner - 1);
            }
            RetroTitlePaint.Set(runs);
        }

        private void UpdateRetroTabStrip()
        {
            UpdateRetroTitleTabs();
            if (RetroPaintedFoot()) { UpdateRetroTabFootStrip(); return; }
            if (!RetroPaintedStrip() || NotePaneFace.ActualWidth <= 0 || NoteTabBar.TabItems.ActualWidth <= 0)
            {
                RetroTabPaint.Clear();
                return;
            }
            // With the tabs in the title bar the page's top edge runs from side to side here, and the open tab's foot
            // covers it from above.
            bool row = !_tabsInTitle;
            var cells = row ? NoteTabBar.VisibleCells(TabSealLayer) : [];
            if (row && cells.Count == 0) { RetroTabPaint.Clear(); return; }

            Brush Find(string key) => TryFindResource(key) as Brush ?? Brushes.Transparent;
            Brush w = Find("BevelLightBrush"), l = Find("TabActiveInnerBevelBrush"), g = Find("BevelDarkBrush"),
                  k = Find("BevelOuterDarkBrush"), face = Find("BackgroundBrush"), page = Find("BgFlyout"),
                  inactive = Find("TabInactiveBrush");

            Point cardAt = NotePaneFace.TranslatePoint(new Point(0, 0), TabSealLayer);
            double left = Math.Round(cardAt.X), right = left + Math.Round(NotePaneFace.ActualWidth) - 1;
            bool zone = TryRetroBarZone(out _, out double zoneTop, out _, out double zoneBottom, out _);
            // The page's top edge: the raised panel's top under a docked bar. With a floating bar it is the same
            // row, the one under the card's border row, which the tabs cover, so the tabs stand as tall either way.
            // Without a row of tabs on it, it is the card's own first row.
            double top = zone ? zoneTop : Math.Round(cardAt.Y) + (row ? 1 : 0);
            double selectedTop = Math.Round(NoteTabBar.TabItems.TranslatePoint(new Point(0, 0), TabSealLayer).Y) + 2;
            double inactiveTop = selectedTop + 2;

            // Win98 lays its tabs out two pixels in from the page's side, so a selected first tab, two pixels wider
            // on each side, lands on the page's edge. Columns are inclusive: a tab's white side is at its left, its
            // black side at its right, and the next tab's white side is the column after.
            double TabLeft(int i) => Math.Round(cells[i].Cell.Left) + 2;
            double TabRight(int i) => Math.Round(cells[i].Cell.Right) + 1;
            int active = cells.FindIndex(c => c.Active);
            double sl = active >= 0 ? TabLeft(active) - 2 : double.MinValue, sr = active >= 0 ? TabRight(active) + 2 : double.MinValue;

            var runs = new List<(Rect, Brush)>();
            double shown = 1;
            void Run(double x0, double x1, double y0, double y1, Brush brush)
            {
                if (x1 >= x0 && y1 >= y0) runs.Add((new Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1), Faint(brush, shown)));
            }
            // A run on an inactive tab skips the columns the selected tab stands over.
            void Behind(double x0, double x1, double y0, double y1, Brush brush)
            {
                if (x1 < sl || x0 > sr) { Run(x0, x1, y0, y1, brush); return; }
                Run(x0, sl - 1, y0, y1, brush);
                Run(sr + 1, x1, y0, y1, brush);
            }

            // Window face where nothing stands: left of the first tab, above the inactive tabs, and along the
            // card's top row past the last tab.
            double last = row ? TabRight(cells.Count - 1) : right;
            if (row)
            {
                Behind(left, TabLeft(0) - 1, selectedTop, top - 1, face);
                Run(last + 1, right, top - 1, top - 1, face);
            }

            for (int i = 0; i < cells.Count; i++)
            {
                if (i == active) continue;
                shown = cells[i].Opacity;
                double a = TabLeft(i), b = TabRight(i), t = inactiveTop;
                Behind(a, b, selectedTop, t - 1, face);
                Behind(a, a + 1, t, t, face);
                Behind(a, a, t + 1, t + 1, face);
                Behind(b - 1, b, t, t, face);
                Behind(b, b, t + 1, t + 1, face);
                RetroTabEdges(Behind, a, b, t, top - 1);
                // The card's own top row runs under the tabs, where the kit tab's foot curves would show; the tab's
                // face carries on over it down to the page.
                Behind(a + 2, b - 2, top - 1, top - 1, inactive);
            }
            shown = 1;

            // The page's top edge, open across the selected tab. Under a docked bar the panel's sides run down to
            // the bar's bottom; over a floating bar the card's raised edge draws them.
            // Where no selected tab stands on a page corner, the corner is cut as a tab's is:
            // the top rows stop two pixels short of the side, one diagonal pixel joins them, window face outside.
            // Under the caption no corner is cut.
            bool notchLeft = sl > left, notchRight = sr < right - 1 && last < right - 1;
            double from = notchLeft ? left + 2 : left, to = notchRight ? right - 2 : right - 1;
            Behind(from, to, top, top, w);
            if (notchLeft) { Run(left, left + 1, top, top, face); Run(left, left, top + 1, top + 1, face); Run(left + 1, left + 1, top + 1, top + 1, w); }
            else Run(left, left, top + 1, top + 1, w);
            double innerFrom = notchLeft ? left + 2 : left + 1, innerTo = notchRight ? right - 2 : right - 2;
            double openFrom = sl + 2, openTo = sr;
            if (openTo < innerFrom || openFrom > innerTo) Run(innerFrom, innerTo, top + 1, top + 1, l);
            else
            {
                Run(innerFrom, openFrom - 1, top + 1, top + 1, l);
                Run(openTo + 1, innerTo, top + 1, top + 1, l);
            }
            // The page's gray carries two rows into the note along the top under the tabs, then one #808080 row,
            // the same bottom edge the floating bar has (FormatBar.UpdateFormatBarFrame), before the white paper
            // starts. The bar is a raised piece of this strip and the strip runs behind it, so it only shows either
            // side of the bar. Only the top carries the strip, not the sides or bottom, and there is no black row.
            double paperFrom = left + 2, paperTo = right - 2;
            bool floating = !zone && !FormatBarDocked && FormatBar.IsVisible && FormatBar.ActualWidth > 0;
            double fbLeft = 0, fbRight = -1, fbTop = 0, fbBottom = 0;
            if (floating)
            {
                Point bar = FormatBar.TranslatePoint(new Point(0, 0), TabSealLayer);
                fbLeft = Math.Round(bar.X); fbTop = Math.Round(bar.Y);
                fbRight = fbLeft + Math.Round(FormatBar.ActualWidth) - 1;
                fbBottom = fbTop + Math.Round(FormatBar.ActualHeight);
                floating = fbTop <= top + 5 && fbBottom > top + 5 && fbRight >= paperFrom && fbLeft <= paperTo;
            }
            if (!zone)
            {
                // This layer draws over the bar, so the strip skips the columns the bar stands over.
                void Strip(double y0, double y1, Brush brush)
                {
                    if (!floating) { Run(paperFrom, paperTo, y0, y1, brush); return; }
                    Run(paperFrom, Math.Min(paperTo, fbLeft - 1), y0, y1, brush);
                    Run(Math.Max(paperFrom, fbRight + 1), paperTo, y0, y1, brush);
                }
                Strip(top + 2, top + 3, face);
                Strip(top + 4, top + 4, g);
                // The card's raised edge is white alone down its left (UpdateRetroCardEdge): its #dfdfdf inner
                // column belongs beside the strip's gray, and beside the white paper it read as a stripe.
                Run(left + 1, left + 1, top + 2, top + 4, l);
            }
            // Where the bar stands in the strip's rows it is the strip: no side edges there. Its white left and
            // gray right sides start only below the strip, where the bar stands out of it. Above the strip the
            // page's own top rows run across the bar.
            // A bar pushed against a side of the page leaves that side's two edge columns, and a cut corner, to the
            // page, so the side stays one unbroken line.
            if (floating)
            {
                if (fbTop <= top + 1)
                {
                    Run(Math.Max(fbLeft, innerFrom), Math.Min(fbRight, innerTo), top + 1, top + 1, l);
                    if (fbTop <= top) Run(Math.Max(fbLeft, from), Math.Min(fbRight, to), top, top, w);
                }
                // Under the caption the bar's own white top row lies under the #dfdfdf one. Off 100% it ends partway into
                // the next pixel, which came out as a light row in the gray.
                if (fbTop == top + 1) Run(Math.Max(fbLeft, paperFrom), Math.Min(fbRight, paperTo), top + 2, top + 2, face);
                double y0 = Math.Max(fbTop, top + 2), y1 = Math.Min(fbBottom - 1, top + 4);
                if (fbLeft >= paperFrom) Run(fbLeft, fbLeft, y0, y1, face);
                // The right side's gray meets the strip's gray bottom row in its corner pixel, one unbroken line.
                if (fbRight <= paperTo) Run(fbRight, fbRight, y0, Math.Min(y1, top + 3), face);
                // Flush against the left side, the bar's white column would stand beside the page's own and double
                // it: the bar shares the page's white edge instead, face up to it, its #808080 bottom row unchanged.
                if (fbLeft < paperFrom && fbBottom - 2 >= top + 5) Run(left + 1, left + 1, Math.Max(fbTop, top + 5), fbBottom - 2, face);
            }
            if (notchRight)
            {
                Run(right - 1, right, top, top, face);
                Run(right, right, top + 1, top + 1, face);
                Run(right - 1, right - 1, top + 1, top + 1, k);
            }
            else
            {
                Run(right, right, top, top, k);
                Run(right - 1, right - 1, top + 1, top + 1, g);
                Run(right, right, top + 1, top + 1, k);
            }
            if (zone)
            {
                // With no docked bar on it, the page's face shows between its top edge and the note's well.
                if (!(FormatBarDocked && FormatBar.IsVisible)) Run(left + 2, right - 2, top + 2, zoneBottom - 1, face);
                Run(left, left, top + 2, zoneBottom - 1, w);
                Run(left + 1, left + 1, top + 2, zoneBottom - 1, l);
                Run(right - 1, right - 1, top + 2, zoneBottom - 1, g);
                Run(right, right, top + 2, zoneBottom - 1, k);
            }

            if (active >= 0)
            {
                shown = cells[active].Opacity;
                double t = selectedTop;
                Run(sl, sl + 1, t, t, face);
                Run(sl, sl, t + 1, t + 1, face);
                Run(sr - 1, sr, t, t, face);
                Run(sr, sr, t + 1, t + 1, face);
                RetroTabEdges(Run, sl, sr, t, top);
                // The next tab's cell starts two columns inside the selected tab's right edge; its darker face must
                // not show there.
                if (active < cells.Count - 1) Run(sr - 3, sr - 2, t + 2, top - 2, page);
                Run(sl + 2, sr - 2, top - 1, top, page);
                Run(sl + 2, Math.Min(sr, right - 2), top + 1, top + 1, page);
            }
            RetroTabPaint.Set(runs);
        }

        /// <summary>
        /// The bottom strip: the top strip's tab control turned upside down, with Win98's light still from the
        /// top left, as the kit's bottom tab draws it (TabSurfaceBorder.DrawRetroBottomEdges). Each tab has a white
        /// left side, #808080 then black on its right side and foot, and its foot corners cut with one diagonal
        /// pixel, white on the left and black on the right. Inactive tabs abut and hang from the row under the
        /// page; the page's #808080 over black foot runs over every inactive tab and opens only over the selected
        /// one, which hangs two rows lower and two pixels wider on each side. The selected tab's sides climb
        /// through both of the page's rows.
        /// </summary>
        private void UpdateRetroTabFootStrip()
        {
            if (NotePaneFace.ActualWidth <= 0 || NoteTabBar.TabItems.ActualWidth <= 0) { RetroTabPaint.Clear(); return; }
            var cells = NoteTabBar.VisibleCells(TabSealLayer);
            if (cells.Count == 0) { RetroTabPaint.Clear(); return; }

            Brush Find(string key) => TryFindResource(key) as Brush ?? Brushes.Transparent;
            Brush w = Find("BevelLightBrush"), g = Find("BevelDarkBrush"), k = Find("BevelOuterDarkBrush"),
                  face = Find("BackgroundBrush"), inactive = Find("TabInactiveBrush");
            // The selected tab is the page's own color (UpdateTabChrome), so its opening through the foot is too.
            Brush page = Find("ContentPaneBrush");

            Point cardAt = NotePaneFace.TranslatePoint(new Point(0, 0), TabSealLayer);
            double left = Math.Round(cardAt.X), right = left + Math.Round(NotePaneFace.ActualWidth) - 1;
            // The card's last row runs under the tabs, as its top row does above; the page's black foot is the row
            // over it and its #808080 row the one over that.
            double cardLast = Math.Round(cardAt.Y + NotePaneFace.ActualHeight) - 1;
            double foot = cardLast - 1;
            double stripBottom = Math.Round(NoteTabBar.TabItems.TranslatePoint(new Point(0, NoteTabBar.TabItems.ActualHeight), TabSealLayer).Y);
            double selectedBottom = stripBottom - 3;
            double inactiveBottom = selectedBottom - 2;

            double TabLeft(int i) => Math.Round(cells[i].Cell.Left) + 2;
            double TabRight(int i) => Math.Round(cells[i].Cell.Right) + 1;
            int active = cells.FindIndex(c => c.Active);
            double sl = active >= 0 ? TabLeft(active) - 2 : double.MinValue, sr = active >= 0 ? TabRight(active) + 2 : double.MinValue;

            var runs = new List<(Rect, Brush)>();
            double shown = 1;
            void Run(double x0, double x1, double y0, double y1, Brush brush)
            {
                if (x1 >= x0 && y1 >= y0) runs.Add((new Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1), Faint(brush, shown)));
            }
            void Behind(double x0, double x1, double y0, double y1, Brush brush)
            {
                if (x1 < sl || x0 > sr) { Run(x0, x1, y0, y1, brush); return; }
                Run(x0, sl - 1, y0, y1, brush);
                Run(sr + 1, x1, y0, y1, brush);
            }

            // Window face where nothing hangs: left of the first tab, under the inactive tabs, and along the
            // card's last row past the last tab.
            double first = TabLeft(0), last = TabRight(cells.Count - 1);
            Behind(left, first - 1, cardLast, selectedBottom, face);
            Run(last + 1, right, cardLast, cardLast, face);

            for (int i = 0; i < cells.Count; i++)
            {
                if (i == active) continue;
                shown = cells[i].Opacity;
                double a = TabLeft(i), b = TabRight(i), t = inactiveBottom;
                Behind(a, b, t + 1, selectedBottom, face);
                Behind(a, a + 1, t, t, face);
                Behind(a, a, t - 1, t - 1, face);
                Behind(b - 1, b, t, t, face);
                Behind(b, b, t - 1, t - 1, face);
                Behind(a + 2, b - 2, t, t, k);
                Behind(a + 1, a + 1, t - 1, t - 1, w);
                Behind(a + 2, b - 2, t - 1, t - 1, g);
                Behind(b - 1, b - 1, t - 1, t - 1, k);
                Behind(a, a, cardLast, t - 2, w);
                Behind(b - 1, b - 1, cardLast, t - 2, g);
                Behind(b, b, cardLast, t - 2, k);
                // The card's last row runs over the tab; the tab's face carries on over it up to the page.
                Behind(a + 1, b - 2, cardLast, cardLast, inactive);
                // Turned over, the tab's own face stops one column short of its #808080 side; the face fills it.
                Behind(b - 2, b - 2, cardLast + 1, t - 2, inactive);
            }
            shown = 1;

            // The page's foot, open across the selected tab. Where no selected tab hangs from a page corner, the
            // corner is cut as a tab's is: the foot rows stop two pixels short of the side, one diagonal pixel
            // joins them, window face outside.
            bool notchLeft = sl > left, notchRight = sr < right - 1 && last < right - 1;
            double from = notchLeft ? left + 2 : left, to = notchRight ? right - 2 : right;
            Behind(from, to, foot, foot, k);
            double innerFrom = notchLeft ? left + 2 : left + 1, innerTo = notchRight ? right - 2 : right - 1;
            Behind(innerFrom, innerTo, foot - 1, foot - 1, g);
            if (notchLeft) { Run(left, left + 1, foot, foot, face); Run(left, left, foot - 1, foot - 1, face); Run(left + 1, left + 1, foot - 1, foot - 1, w); }
            else Run(left, left, foot - 1, foot - 1, w);
            if (notchRight) { Run(right - 1, right, foot, foot, face); Run(right, right, foot - 1, foot - 1, face); Run(right - 1, right - 1, foot - 1, foot - 1, k); }
            else Run(right, right, foot - 1, foot - 1, k);

            if (active >= 0)
            {
                shown = cells[active].Opacity;
                double t = selectedBottom;
                Run(sl, sl + 1, t, t, face);
                Run(sl, sl, t - 1, t - 1, face);
                Run(sr - 1, sr, t, t, face);
                Run(sr, sr, t - 1, t - 1, face);
                Run(sl + 2, sr - 2, t, t, k);
                Run(sl + 1, sl + 1, t - 1, t - 1, w);
                Run(sl + 2, sr - 2, t - 1, t - 1, g);
                Run(sr - 1, sr - 1, t - 1, t - 1, k);
                Run(sl, sl, foot - 1, t - 2, w);
                Run(sr - 1, sr - 1, foot - 1, t - 2, g);
                Run(sr, sr, foot - 1, t - 2, k);
                // The next tab's cell starts two columns inside the selected tab's right edge; its darker face must
                // not show there.
                if (active < cells.Count - 1) Run(sr - 3, sr - 2, cardLast + 1, t - 2, page);
                Run(sl + 1, sr - 2, foot - 1, cardLast, page);
            }
            RetroTabPaint.Set(runs);
        }
    }

    /// <summary>Draws a list of flat runs, each snapped to whole device pixels (MainWindow.UpdateRetroTabStrip).</summary>
#if NET48
    public sealed class RetroTabPainter : FrameworkElement
#else
    public sealed class RetroTabPainter : KillerFamily.Compat.DrawnElement
#endif
    {
        private List<(Rect Rect, Brush Brush)> _runs = [];

        public RetroTabPainter()
        {
            IsHitTestVisible = false;
#if NET48
            SnapsToDevicePixels = true;
#endif
        }

        internal int RunCount => _runs.Count;

        internal void Clear() => Set([]);

        internal void Set(List<(Rect Rect, Brush Brush)> runs)
        {
            if (Same(runs)) return;
            _runs = runs;
            InvalidateVisual();
        }

        private bool Same(List<(Rect Rect, Brush Brush)> runs)
        {
            if (runs.Count != _runs.Count) return false;
            for (int i = 0; i < runs.Count; i++)
                if (runs[i].Rect != _runs[i].Rect || !Alike(runs[i].Brush, _runs[i].Brush)) return false;
            return true;
        }

        // By color, because a fading tab's edges get new brushes every time (MainWindow.Faint). Compared as objects they
        // always differed, and as drawing asks for a layout and every layout comes back here, that went round and round.
        private static bool Alike(Brush a, Brush b) => ReferenceEquals(a, b)
            || a is SolidColorBrush one && b is SolidColorBrush two && one.Color == two.Color && one.Opacity == two.Opacity;

        protected override void OnRender(DrawingContext dc)
        {
#if !NET48
            var to = ToDevice();
#endif
            foreach (var (rect, brush) in _runs)
            {
#if NET48
                dc.PushGuidelineSet(new GuidelineSet([rect.Left, rect.Right], [rect.Top, rect.Bottom]));
                dc.DrawRectangle(brush, null, rect);
                dc.Pop();
#else
                dc.DrawRectangle(brush, null, OnWholePixels(rect, to));
#endif
            }
        }

#if !NET48
        // What WPF's guidelines do: off 100% a run ended partway into a pixel, and the page's white top line showed through
        // under the open tab as a faint line.
        private Avalonia.Matrix ToDevice() => Avalonia.Controls.TopLevel.GetTopLevel(this) is { } top
            && Avalonia.VisualExtensions.TransformToVisual(this, top) is { } map
            ? map * Avalonia.Matrix.CreateScale(top.RenderScaling, top.RenderScaling) : Avalonia.Matrix.Identity;

        private static Rect OnWholePixels(Rect area, Avalonia.Matrix to)
        {
            if (to.M12 != 0 || to.M21 != 0 || to.M11 == 0 || to.M22 == 0) return area;
            double X(double x) => (Math.Floor(x * to.M11 + to.M31 + 0.5) - to.M31) / to.M11;
            double Y(double y) => (Math.Floor(y * to.M22 + to.M32 + 0.5) - to.M32) / to.M22;
            double left = X(area.Left), right = X(area.Right), top = Y(area.Top), bottom = Y(area.Bottom);
            return right > left && bottom > top ? new Rect(left, top, right - left, bottom - top) : area;
        }
#endif
    }
}
