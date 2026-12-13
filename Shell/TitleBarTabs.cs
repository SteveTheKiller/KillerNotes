using System;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerNotes.Services;

// ============================================================
// Note tabs in the title bar, KillerScan's "Tabs in title bar" (KillerScan Shell/TitleBarTabs.cs).
// With the tabs on top, the note tab strip moves out of its row above the note card, unless the
// window card's "Tabs in title bar" tile is off, and into the title bar's free space, right-aligned before the
// caption buttons, with its feet tucked into the card's top edge just below, so the active tab
// still opens into its note. The tabs go narrow there (TitleTabMax at most, TitleTabMin at least)
// and compact in height, and always leave at least TitleTabGrab of empty title bar after the note
// search to drag the window by. When the bar is too short for that, or the tabs are at the bottom,
// or the theme is 98SE (a navy Win98 caption has no tabs in it), the strip sits in its own row as
// before; the setting stays on and the tabs come back up once the window is wide enough again.
//
// KillerNotes differs from KillerScan in three ways:
//   - The card does not span the window: the sidebar sits on its left or right. The strip is kept
//     inside the card's top edge, clear of both rounded corners, so the active tab's foot always
//     lands on the card and never on the sidebar.
//   - The title bar sits outside ScaleHost, so the tabs there keep the title bar's fixed size at
//     any app size, as the wordmark and caption buttons do. The tuck is measured from the card's
//     top edge and stroke as they land in the title bar, so it follows the app size and a theme
//     whose ContentPaneMargin has a top inset.
//   - A notepad can hold any number of tabs, where KillerScan has five. The fit rule below.
//
// The fit rule: the strip goes in the title bar when the free stretch, from TitleTabGrab past the
// note search (at its visible width) to TitleTabGap before the caption buttons and inside the
// card's corners, holds TitleTabsShown tabs at TitleTabMin plus the new note button, the overflow
// button and the first tab's foot curve. With fewer tabs open it also goes up as soon as every
// open one fits at TitleTabMin, so opening or closing a tab in a narrow window can move the card
// between rows. App Settings' "Tabs in title bar whenever they fit" turns that part off, which
// leaves the fixed minimum and a card that stays put. Inside that stretch the tabs take
// TitleTabMax each when they all fit at that width and share the stretch down to TitleTabMin when
// they do not; past that, the strip's own overflow button lists the rest, as in the tab row.
// ============================================================
namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        private const string TabsInTitleBarSetting = "TabsInTitleBar";
        private const string TitleTabsWhenOpenFitSetting = "TitleTabsWhenOpenFit";
        private bool _titleTabsWhenOpenFit;
        internal const double TitleTabMax = 120, TitleTabMin = 84, TitleTabGrab = 120, TitleTabGap = 8;
        internal const int TitleTabsShown = 3;
        private bool _tabsInTitleSetting;
        private bool _tabsInTitle;
        private double _titleTabLeft, _titleTabWidth, _titleTabDrop;
        private bool _titleTabsQueued;

        /// <summary>InitNoteTabs' hook: reads the setting and re-runs the fit whenever an input to it changes.</summary>
        private void BuildTitleBarTabs()
        {
            _tabsInTitleSetting = TabsInTitleOn(App.GetSetting(TabsInTitleBarSetting));
            _titleTabsWhenOpenFit = App.GetSetting(TitleTabsWhenOpenFitSetting) != "0";
            // The tabs are clickable inside the caption; the rest of the bar stays the window's to drag.
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(NoteTabBar, true);
            NotesTitleBar.SizeChanged += (_, _) => QueueTitleTabs();
            TitleNoteSearch.SizeChanged += (_, _) => QueueTitleTabs();
            if (DatabasesBtn.Parent is FrameworkElement captionButtons) captionButtons.SizeChanged += (_, _) => QueueTitleTabs();
            // The card resizes with the window, the sidebar's width and the app size; a sidebar side switch
            // moves it without resizing it, so ApplySidebarSide queues the fit too.
            NotePaneFace.SizeChanged += (_, _) => QueueTitleTabs();
            ((INotifyCollectionChanged)_tabs.Tabs).CollectionChanged += (_, _) => QueueTitleTabs();
            Loaded += (_, _) => QueueTitleTabs();
            DpiChanged += (_, _) => QueueTitleTabs();
            // A theme can take the tabs out of the title bar (98SE) or let them back in.
            ThemeManager.ThemeChanged += () => Dispatcher.BeginInvoke(
                new Action(() => UpdateTitleTabs(force: true)), DispatcherPriority.Loaded);
            BuildClassicSearchRow();   // ClassicSearchRow.cs
        }

        /// <summary>On unless the tile turned it off, as in KillerScan and KillerShot.</summary>
        internal static bool TabsInTitleOn(string? saved) => saved != "0";

        private void QueueTitleTabs()
        {
            if (_titleTabsQueued) return;
            _titleTabsQueued = true;
            Dispatcher.BeginInvoke(new Action(() => { _titleTabsQueued = false; UpdateTitleTabs(); }), DispatcherPriority.Loaded);
        }

        internal void SetTabsInTitleBar(bool on)
        {
            _tabsInTitleSetting = on;
            App.SetSetting(TabsInTitleBarSetting, on ? "1" : "0");
            UpdateTitleTabs(force: true);
        }

        /// <summary>App Settings' box: go up as soon as the open tabs fit, or wait for room for three.</summary>
        internal void SetTitleTabsWhenOpenFit(bool on)
        {
            _titleTabsWhenOpenFit = on;
            App.SetSetting(TitleTabsWhenOpenFitSetting, on ? "1" : "0");
            UpdateTitleTabs(force: true);
        }

        /// <summary>Puts the tabs in the title bar or their own row, whichever applies at this size.</summary>
        private void UpdateTitleTabs(bool force = false)
        {
            bool fits = TitleTabsFit(out double left, out double width);
            double drop = fits ? TitleTabDrop() : 0;
            bool moved = fits && (Math.Abs(left - _titleTabLeft) > 0.25 || Math.Abs(width - _titleTabWidth) > 0.01
                || Math.Abs(drop - _titleTabDrop) > 0.01);
            if (!force && fits == _tabsInTitle && !moved) return;
            bool switched = fits != _tabsInTitle;
            _titleTabLeft = left;
            _titleTabWidth = width;
            _titleTabDrop = drop;
            _tabsInTitle = fits;
            PlaceTitleTabBand();
            if (switched || force)
            {
                // The card gives the band's row back in the title bar and takes it again in the row.
                ApplySidebarInsets();
                UpdateTabChrome();
            }
        }

        /// <summary>
        /// True when the strip fits the title bar by the rule in the header. Left is the strip's left edge in
        /// the title bar and width its width, both in the title bar's own units.
        /// </summary>
        private bool TitleTabsFit(out double left, out double width)
        {
            left = width = 0;
            if (!_tabsInTitleSetting || NoteTabBar.TabsAtBottom || ThemeManager.Current == Theme.SE98) return false;
            if (!NotesTitleBar.IsVisible || NotesTitleBar.ActualWidth <= 0 || !NotePaneFace.IsVisible || NotePaneFace.ActualWidth <= 0)
                return false;
            // The title ends after the note search at its visible width, or after the wordmark when the search is hidden.
            double titleEnd = LogoBar.IsVisible ? LogoBar.TranslatePoint(new Point(LogoBar.ActualWidth + LogoBar.Margin.Right, 0), NotesTitleBar).X : 0;
            if (TitleNoteSearch.IsVisible)
                titleEnd = Math.Max(titleEnd, TitleNoteSearch.TranslatePoint(
                    new Point(TitleNoteSearch.ActualWidth + TitleNoteSearch.Margin.Right, 0), NotesTitleBar).X);
            double buttons = DatabasesBtn.Parent is FrameworkElement caption && caption.IsVisible
                ? caption.TranslatePoint(new Point(0, 0), NotesTitleBar).X : NotesTitleBar.ActualWidth;
            // The card's full corner radius, as it is in the title bar: the tabs stand clear of both corners.
            var radius = TryFindResource("PanelCornerRadius") is CornerRadius r ? r : new CornerRadius(0);
            double cardLeft = NotePaneFace.TranslatePoint(new Point(radius.TopLeft, 0), NotesTitleBar).X;
            double cardRight = NotePaneFace.TranslatePoint(new Point(NotePaneFace.ActualWidth - radius.TopRight, 0), NotesTitleBar).X;
            double from = Math.Max(titleEnd + TitleTabGrab, cardLeft);
            double to = Math.Min(buttons - TitleTabGap, cardRight);
            return FitTitleTabs(from, to, _tabs.Tabs.Count, NoteTabBar.FlareRoom(), _titleTabsWhenOpenFit, out left, out width);
        }

        /// <summary>
        /// The fit rule's arithmetic (see the header). From and to bound the stretch the strip may use, tabs is the
        /// open tab count and flare the room left of the first tab for its foot curve. Width is the strip's whole
        /// width, from the first tab's curve to the new note button, and left puts its right end at <paramref name="to"/>.
        /// </summary>
        internal static bool FitTitleTabs(double from, double to, int tabs, double flare, bool whenOpenFit, out double left, out double width)
        {
            left = width = 0;
            double room = to - from;
            double chrome = NoteTabStrip.ButtonRoom + Math.Max(0, flare);
            int count = Math.Max(1, tabs);
            double least = TitleTabsShown * TitleTabMin + chrome + NoteTabStrip.ButtonRoom;
            if (whenOpenFit) least = Math.Min(least, count * TitleTabMin + chrome);
            if (!(room >= least)) return false;
            if (count * TitleTabMin + chrome <= room)
                width = Math.Min(TitleTabMax, (room - chrome) / count) * count + chrome;
            else
            {
                // More tabs than fit at TitleTabMin: as many as do, and the overflow button for the rest. The
                // minimum above leaves room for at least TitleTabsShown of them.
                double strip = room - chrome - NoteTabStrip.ButtonRoom;
                int shown = Math.Max(1, (int)(strip / TitleTabMin));
                width = Math.Min(TitleTabMax, strip / shown) * shown + chrome + NoteTabStrip.ButtonRoom;
            }
            left = to - width;
            return true;
        }

        /// <summary>
        /// The band's bottom margin in the title bar: its foot ends one stroke of the card's top border below the
        /// card's top edge, as the family tab tucks one row, and one stroke more off whole device rows (KillerUI
        /// TabTuck). The band is unscaled in the title bar and the card is not, so both are checked.
        /// </summary>
        private double TitleTabDrop()
        {
            Point edge = NotePaneFace.TranslatePoint(new Point(0, 0), NotesTitleBar);
            double stroke = NotePaneFace.TranslatePoint(new Point(0, NotePaneFace.BorderThickness.Top), NotesTitleBar).Y - edge.Y;
            bool offRows = KillerFamily.Windowing.TabTuck.OffWholeRows(NoteTabBar.Band)
                || KillerFamily.Windowing.TabTuck.OffWholeRows(NotePaneFace);
            double tuck = stroke + KillerFamily.Windowing.TabTuck.Extra(offRows, stroke);
            return NotesTitleBar.ActualHeight - (edge.Y + tuck);
        }

        /// <summary>Moves the strip between its row above the card and the title bar.</summary>
        private void PlaceTitleTabBand()
        {
            Panel target = _tabsInTitle ? NotesTitleBar : ScaleHost;
            if (!ReferenceEquals(NoteTabBar.Parent, target))
            {
                (NoteTabBar.Parent as Panel)?.Children.Remove(NoteTabBar);
                target.Children.Add(NoteTabBar);
            }
            if (_tabsInTitle)
            {
                NoteTabBar.TabMin = TitleTabMin;
                NoteTabBar.TabMax = TitleTabMax;
                NoteTabBar.SetTitleBarMode(true);
                Grid.SetRow(NoteTabBar, 0);
                Grid.SetColumn(NoteTabBar, 0);
                Grid.SetColumnSpan(NoteTabBar, 3);
                NoteTabBar.HorizontalAlignment = HorizontalAlignment.Left;
                NoteTabBar.VerticalAlignment = VerticalAlignment.Bottom;
                if (Math.Abs(NoteTabBar.Width - _titleTabWidth) > 0.01 || double.IsNaN(NoteTabBar.Width)) NoteTabBar.Width = _titleTabWidth;
                var margin = new Thickness(_titleTabLeft, 0, 0, _titleTabDrop);
                if (NoteTabBar.Margin != margin) NoteTabBar.Margin = margin;
            }
            else
            {
                NoteTabBar.SetTitleBarMode(false);
                NoteTabBar.ClearValue(NoteTabStrip.TabMinProperty);
                NoteTabBar.ClearValue(NoteTabStrip.TabMaxProperty);
                NoteTabBar.ClearValue(WidthProperty);
                Grid.SetColumnSpan(NoteTabBar, 1);
                // The card's column, which a right sidebar mirrors (SidebarDock.cs) while the strip may be away.
                Grid.SetColumn(NoteTabBar, Grid.GetColumn(NotePaneFace));
                NoteTabBar.HorizontalAlignment = HorizontalAlignment.Stretch;
                // ApplySidebarInsets (PlaceTabBand) sets the row's margin and side.
            }
            NoteTabBar.Refresh();
        }

        /// <summary>
        /// SystemMenu.Extras.cs adds this tile in the last row, before Close. It dims with the tabs at the bottom
        /// or on 98SE, where the tabs keep their own row. E737 is KillerScan's glyph for the same tile.
        /// </summary>
        private KillerFamily.Controls.CardTile TabsInTitleTile()
        {
            string caption = Loc("Str_Sys_TabsInTitle");
            bool enabled = !NoteTabBar.TabsAtBottom && ThemeManager.Current != Theme.SE98;
            return new KillerFamily.Controls.CardTile(char.ConvertFromUtf32(0xE737), caption, null,
                () => SetTabsInTitleBar(!_tabsInTitleSetting), false, enabled)
            { Checked = _tabsInTitleSetting, Id = "TabsInTitle" };
        }
    }
}
