using System;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KillerFamily.Windowing;
using KillerNotes.Services;

// ============================================================
// Note tabs in the title bar, KillerScan's "Tabs in title bar" (KillerScan Shell/TitleBarTabs.cs).
// The sizes and the fit are the family's (KillerUI Controls/TitleTabs.cs).
// With the tabs on top, the note tab strip moves out of its row above the note card, unless the
// window card's "Tabs in title bar" tile is off, and into the title bar's free space, right-aligned before the
// caption buttons, with its feet tucked into the card's top edge just below, so the active tab
// still opens into its note. The tabs share the bar there (TitleTabs.Widest at most, Crowded at
// least), fill its height, and always leave at least TitleTabs.Grab of empty title bar after the note
// search to drag the window by. One open note shows no strip at all, here or in the row. When the
// bar is too short for two tabs, or the tabs are at the bottom, the strip sits in its own row as
// before; the setting stays on and the tabs come back up once the window is wide enough again.
//
// 98SE holds the same things in its title bar by the same rules. Its caption is short, so it grows to
// them (FitTitleBar), and its tabs are Windows 98's, drawn by the window behind the strip
// (NoteTabs.RetroStrip.cs).
//
// KillerNotes differs from KillerScan in three ways:
//   - The card does not span the window: the sidebar sits on its left or right. The strip is kept
//     inside the card's top edge, clear of both rounded corners, so the active tab's foot always
//     lands on the card and never on the sidebar.
//   - The title bar sits outside ScaleHost and takes the app size itself, as one piece
//     (FitTitleBar), and everything here is measured in the bar's own units. The tuck is measured from the card's
//     top edge and stroke as they land in the title bar, so it follows the app size and a theme
//     whose ContentPaneMargin has a top inset.
//   - A notepad can hold any number of tabs, where KillerScan has five. The fit rule below.
//
// The fit rule: the strip has the free stretch from TitleTabs.Grab past the note search to
// TitleTabs.Gap before the caption buttons, inside the card's corners. As that fills up, from more
// notes or a narrower window, room is given up in this order, and comes back in reverse:
//   1. The tabs shrink from TitleTabs.Widest to Narrowest.
//   2. The note search shrinks from SearchWidest to SearchNarrowest.
//   3. The tabs shrink to TitleTabs.Crowded. Above 100% they stop at the width the longest open name needs
//      (NoteTabStrip.NameRoom), so a larger app size doesn't cut a name.
//   4. As many tabs show as fit, the open note's always among them, and the overflow button lists
//      the rest.
//   5. The note search folds to its icon, once there is no room for a second tab beside the open one.
//   6. The strip goes in its own row once two tabs at Narrowest don't fit beside the icon either, and
//      the note search has its full width back.
// The search's width comes from the window's width and the number of tabs alone (TitleSearchFit), so
// one width always looks the same and nothing moves back and forth at a boundary. A search in use
// keeps the width it has, and one that was hidden by hand stays hidden (TitleSearch.cs).
// ============================================================
namespace KillerNotes.Shell
{
    public partial class MainWindow
    {
        private const string TabsInTitleBarSetting = "TabsInTitleBar";
        private bool _tabsInTitleSetting;
        private bool _tabsInTitle;
        private double _titleTabLeft, _titleTabWidth, _titleTabDrop, _titleTabHeight;
        private bool _titleTabsQueued;

        /// <summary>InitNoteTabs' hook: reads the setting and re-runs the fit whenever an input to it changes.</summary>
        private void BuildTitleBarTabs()
        {
            _tabsInTitleSetting = TabsInTitleOn(App.GetSetting(TabsInTitleBarSetting));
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
            DpiChanged += (_, _) => { FitTitleBar(); SizeFooter(); QueueTitleTabs(); };
            // 98SE's bar has another height, and its tabs another shape.
            ThemeManager.ThemeChanged += () =>
            {
                FitTitleBar();
                SizeFooter();
                RefreshSidebarWidth();   // the theme's fonts are wider or narrower
                Dispatcher.BeginInvoke(new Action(() => { WrapSidebarToolbar(); FitSearchHint(); UpdateTitleTabs(force: true); }), DispatcherPriority.Loaded);
            };
            FitTitleBar();
            SizeFooter();
            ApplySidebarInsets();
        }

        /// <summary>
        /// The title bar grows with the app size as one piece, in every theme: the name, the search, the tabs and the buttons
        /// (KillerUI TitleBarSize). 98SE's caption is short, so it is as tall as its tabs need, whether they are up or not, and
        /// the page doesn't move with the second note. The note search and its buttons are as tall as the window's own buttons
        /// there. Behind the lock screen only the title is left, and it has the theme's own height again.
        /// </summary>
        private void FitTitleBar()
        {
            const string barKey = "TitleBarHeight", buttonKey = "CaptionButtonHeight";
            bool classic = ThemeManager.Current == Theme.SE98;
            double scale = TitleTabs.BarScale(_appScale, classic), tall = TryFindResource(barKey) is double own ? own : 29;
            if (classic && TitleSearchSlot.Visibility == Visibility.Visible)
            {
                double tab = TryFindResource("TabBandHeight") is double band ? band : 0;
                tall = 2 * Math.Ceiling(Math.Max(TitleTabs.ClassicBar(tab), tall) / 2);   // even, so the buttons stand in the middle on whole pixels
            }
            double height = TitleBarSize.Grow(TitleBarHost, tall, _appScale, classic);
            // Smooth letters off 100%, as in the page (AppScale.cs).
            // WPF hands a visual only a stated value, so clearing alone would leave the letters gray at 100%.
            TextOptions.SetTextRenderingMode(TitleBarHost, scale == 1 ? default : TextRenderingMode.Grayscale);
            if (scale == 1) TitleBarHost.ClearValue(TextOptions.TextRenderingModeProperty);
            // The bar is laid out in its own units. Its parts leave the room that Grow gave over and under them (TitleBarHost's
            // margin), and outside 98SE its buttons are as tall as all of it.
            SetIn(barKey, (height - TitleBarHost.Margin.Top - TitleBarHost.Margin.Bottom) / scale);
            if (classic) NotesTitleBar.Resources.Remove(buttonKey); else SetIn(buttonKey, height / scale);

            double button = TitleBarHost.TryFindResource(buttonKey) is double caption ? caption : 18;
            TitleNoteSearch.Height = classic ? button : 24;
            SearchIconButton.Height = classic ? button - 4 : 22;   // inside the field's edge, and 98SE's sunken one
            foreach (var tool in new[] { SearchFilterBtn, SidebarReplaceBtn })
            {
                tool.SetResourceReference(FrameworkElement.StyleProperty, classic ? "ClassicToolButton" : "SmallGlyphButton");
                tool.Height = classic ? button : 24;
                tool.Width = classic && TitleBarHost.TryFindResource("CaptionButtonWidth") is double wide ? wide : 24;
            }
            if (height == _titleBarHeight) return;
            _titleBarHeight = height;
            QueueTitleTabs();
            if (!IsLoaded) return;
            TitleBarGrew();
            // Trash Polka pins its ink to the window, and a surface that only moved doesn't paint again by itself.
            Dispatcher.BeginInvoke(new Action(Controls.ThemeMotif.Retune), DispatcherPriority.Loaded);

            void SetIn(string key, double value)
            {
                if (!(NotesTitleBar.Resources[key] is double was && was == value)) NotesTitleBar.Resources[key] = value;
            }
        }
        private double _titleBarHeight;

        /// <summary>Windows drags the window by a strip of its own (Chrome.Extras.cs).</summary>
        partial void TitleBarGrew();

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

        /// <summary>Puts the tabs in the title bar or their own row, whichever applies at this size.</summary>
        private void UpdateTitleTabs(bool force = false)
        {
            FitTitleSearch();   // TitleSearch.cs
            bool fits = TitleTabsFit(out double left, out double width);
            double drop = fits ? TitleTabDrop() : 0, height = fits ? TitleTabHeight() : 0;
            bool moved = fits && (Math.Abs(left - _titleTabLeft) > 0.25 || Math.Abs(width - _titleTabWidth) > 0.01
                || Math.Abs(drop - _titleTabDrop) > 0.01 || Math.Abs(height - _titleTabHeight) > 0.01);
            if (!force && fits == _tabsInTitle && !moved) return;
            bool switched = fits != _tabsInTitle;
            _titleTabLeft = left;
            _titleTabWidth = width;
            _titleTabDrop = drop;
            _titleTabHeight = height;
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
            if (!TitleTabStretch(out double searchLeft, out double page, out double to)) return false;
            double titleEnd = TitleNoteSearch.IsVisible ? searchLeft + _titleSearchWidth : searchLeft;
            bool fits = FitStrip(Math.Max(titleEnd + TitleTabs.Grab, page), to, out var strip);
            (left, width) = (strip.Left, strip.Width);
            // A search that is in use may push all but the open note's tab into the list, so nothing jumps while you type.
            return fits && (TwoShow(strip) || _tabsInTitle && TitleSearchInUse);
        }

        // A lone tab tells nothing, and beside it the search was only an icon.
        private bool TwoShow(TitleTabStrip strip) => strip.Shown >= Math.Min(2, _tabs.Tabs.Count);

        // The strip runs from the first tab's foot curve to the new note button, the last tab's curve and the overflow
        // button before it. No tab gets narrower than the longest open name needs: the list takes tabs first.
        private bool FitStrip(double from, double to, out TitleTabStrip strip)
        {
            double name = NoteTabBar.NameRoom(), feet = 2 * NoteTabBar.FlareRoom();
            for (int tabs = _tabs.Tabs.Count, shown = tabs; shown > 0; shown--)
            {
                double list = shown < tabs ? NoteTabStrip.ButtonRoom : 0;
                if (!TitleTabs.Fit(from, to - list, shown, feet, NoteTabStrip.ButtonRoom, 0, out strip) || strip.TabWidth < name) continue;
                strip.Width += list;
                return true;
            }
            strip = default;
            return false;
        }

        /// <summary>The room for this many tabs that aren't crowded and have their names whole.</summary>
        private double RoomFor(int tabs, double buttons) => TitleTabs.Room(tabs, 2 * NoteTabBar.FlareRoom(), buttons)
            + Math.Max(1, tabs) * Math.Max(0, NoteTabBar.NameRoom() - TitleTabs.Narrowest);

        /// <summary>
        /// The width the note search gets beside the open tabs, by the order in the header. With fold off it is the width
        /// a search that is being opened gets, where the fit would otherwise fold it.
        /// </summary>
        private double TitleSearchFit(bool fold)
        {
            if (!NoteTabBar.IsShown || !TitleTabStretch(out double searchLeft, out double page, out double to)) return WholeSearch;
            // The widest search that lets the strip start at a point, and where the strip starts beside a search.
            double UpTo(double from) => Math.Max(SearchNarrowest,Math.Min(SearchWidest, Math.Floor(from - TitleTabs.Grab - searchLeft)));
            double Start(double search) => Math.Max(searchLeft + search + TitleTabs.Grab, page);

            double wanted = to - RoomFor(_tabs.Tabs.Count, NoteTabStrip.ButtonRoom);
            double roomy = UpTo(wanted);
            if (Start(roomy) <= wanted) return roomy;
            // Nothing narrower than this helps when the page's own edge holds the strip back.
            double small = UpTo(page);
            if (FitStrip(Start(small), to, out var strip) && TwoShow(strip) || !fold) return small;
            // The search gives up its box only for two tabs that aren't crowded.
            int tabs = _tabs.Tabs.Count;
            double two = RoomFor(Math.Min(2, tabs), NoteTabStrip.ButtonRoom * (tabs > 2 ? 2 : 1));
            return Start(SearchFolded) + two <= to ? SearchFolded : WholeSearch;
        }

        /// <summary>The search's full width, or what a narrow window has of it between the name and the notepad button.</summary>
        private double WholeSearch => TitleSearchSlot.ActualWidth <= 0 ? SearchWidest
            : Math.Max(SearchNarrowest, Math.Min(SearchWidest, Math.Floor(TitleSearchSlot.ActualWidth - TitleNoteSearch.Margin.Left - TitleNoteSearch.Margin.Right)));

        /// <summary>
        /// Where the strip may go, in the title bar's own units: the search's left edge with its margins (the wordmark's end
        /// without a search), the page's left corner and the strip's right end. False where the tabs keep their own row.
        /// </summary>
        private bool TitleTabStretch(out double searchLeft, out double page, out double to)
        {
            searchLeft = page = to = 0;
            if (!_tabsInTitleSetting || NoteTabBar.TabsAtBottom) return false;
            if (!NotesTitleBar.IsVisible || NotesTitleBar.ActualWidth <= 0 || !NotePaneFace.IsVisible || NotePaneFace.ActualWidth <= 0)
                return false;
            searchLeft = TitleNoteSearch.IsVisible
                ? TitleNoteSearch.TranslatePoint(new Point(TitleNoteSearch.Margin.Right, 0), NotesTitleBar).X
                : LogoBar.IsVisible ? LogoBar.TranslatePoint(new Point(LogoBar.ActualWidth + LogoBar.Margin.Right, 0), NotesTitleBar).X : 0;
            double buttons = DatabasesBtn.Parent is FrameworkElement caption && caption.IsVisible
                ? caption.TranslatePoint(new Point(0, 0), NotesTitleBar).X : NotesTitleBar.ActualWidth;
            // The card's full corner radius, as it is in the title bar: the tabs stand clear of both corners.
            var radius = TryFindResource("PanelCornerRadius") is CornerRadius r ? r : new CornerRadius(0);
            page = NotePaneFace.TranslatePoint(new Point(radius.TopLeft, 0), NotesTitleBar).X;
            double cardRight = NotePaneFace.TranslatePoint(new Point(NotePaneFace.ActualWidth - radius.TopRight, 0), NotesTitleBar).X;
            to = Math.Min(buttons - TitleTabs.Gap, cardRight);
            return true;
        }

        /// <summary>
        /// The band's bottom margin in the title bar: its foot ends one stroke of the card's top border below the
        /// card's top edge, as the family tab tucks one row, and one stroke more off whole device rows (KillerUI
        /// TabTuck). The band is unscaled in the title bar and the card is not, so both are checked. 98SE's reaches over
        /// the page's two edge lines, where the painter lets the open tab's foot end (NoteTabs.RetroStrip.cs).
        /// </summary>
        private double TitleTabDrop()
        {
            if (ThemeManager.Current == Theme.SE98) return -TitleTabs.ClassicFoot;
            Point edge = NotePaneFace.TranslatePoint(new Point(0, 0), NotesTitleBar);
            double stroke = NotePaneFace.TranslatePoint(new Point(0, NotePaneFace.BorderThickness.Top), NotesTitleBar).Y - edge.Y;
            bool offRows = KillerFamily.Windowing.TabTuck.OffWholeRows(NoteTabBar.Band)
                || KillerFamily.Windowing.TabTuck.OffWholeRows(NotePaneFace);
            double tuck = stroke + KillerFamily.Windowing.TabTuck.Extra(offRows, stroke);
            return NotesTitleBar.ActualHeight - (edge.Y + tuck);
        }

        /// <summary>How tall the strip is in the title bar, the room under the bar's parts included. 98SE's open tab runs on over the page.</summary>
        private double TitleTabHeight()
        {
            bool classic = ThemeManager.Current == Theme.SE98;
            return TitleTabs.Height(_titleBarHeight / TitleTabs.BarScale(_appScale, classic)) + (classic ? TitleTabs.ClassicFoot : 0);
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
                NoteTabBar.TabMin = TitleTabs.Crowded;
                NoteTabBar.TabMax = TitleTabs.Widest;
                NoteTabBar.SetTitleBarMode(true, _titleTabHeight);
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
        /// SystemMenu.Extras.cs adds this tile in the last row, before Close. It dims with the tabs at the bottom,
        /// where they keep their own row. E737 is KillerScan's glyph for the same tile.
        /// </summary>
        private KillerFamily.Controls.CardTile TabsInTitleTile()
        {
            string caption = Loc("Str_Sys_TabsInTitle");
            bool enabled = !NoteTabBar.TabsAtBottom;
            return new KillerFamily.Controls.CardTile(char.ConvertFromUtf32(0xE737), caption, null,
                () => SetTabsInTitleBar(!_tabsInTitleSetting), false, enabled)
            { Checked = _tabsInTitleSetting, Id = "TabsInTitle" };
        }
    }
}
