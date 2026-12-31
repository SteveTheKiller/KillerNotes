using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using KillerFamily.Controls;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // Note tabs, as KillerPDF's document tabs. Every note the editor opens gets a tab, and a note
    // that already has one switches to it, so a note is never open twice. The tabs are note ids
    // only: the one editor loads the active tab's note from the database (OpenNote), so a background
    // tab never holds text that could go stale. Sidebar rows of notes open in a background tab carry
    // a selection-color dot at the right side (MainWindow.xaml, OpenTabDot); the active one keeps the selection highlight.
    public partial class MainWindow
    {
        private const string NoteTabsSetting = "NoteTabs";
        private const string TabsAtBottomSetting = "TabsAtBottom";
        /// <summary>App Settings' "Open notes in tabs". On unless it was cleared ("0").</summary>
        private const string TabbedViewSetting = "TabbedView";
        private readonly NoteTabSet _tabs = new();
        /// <summary>The database the tabs belong to.</summary>
        private string _tabsDb = "";
        /// <summary>The tab to show after the active one closed with its note (trash, delete).</summary>
        private long _tabToOpen = -1;

        private void InitNoteTabs()
        {
            NoteTabBar.Set = _tabs;
            NoteTabBar.FootEdge = NotePaneFace;
            NoteTabBar.TabSelected += SwitchToTab;
            NoteTabBar.TabClosed += CloseTab;
            NoteTabBar.NewNoteRequested += () => CreateNewNote(focusTitle: true);
            NoteTabBar.TabMoved += (id, index) => { _tabs.Move(id, index); AfterTabsChanged(); };
            NoteTabBar.CardRequested += ShowTabCard;
            NoteTabBar.BandChanged += () => { ApplySidebarInsets(); UpdateTabChrome(); };
            NoteTabBar.SetPlacement(App.GetSetting(TabsAtBottomSetting) == "1");
            NoteTabBar.Off = App.GetSetting(TabbedViewSetting) == "0";
            FormatBar.IsVisibleChanged += (_, _) => UpdateTabChrome();
            Services.ThemeManager.ThemeChanged += UpdateTabChrome;
            InitTabBarSeal();
            BuildTitleBarTabs();   // TitleBarTabs.cs (the window card's Tabs in title bar)
        }

        /// <summary>OpenNote's hook: the note now in the editor gets its tab, or its tab comes forward.</summary>
        private void OnNoteOpenedInEditor(Note meta)
        {
            _tabsDb = NoteStore.ActiveDbFile;
            _tabToOpen = -1;
            // Without tabs the note replaces the one in the editor, so its tab is the only one.
            if (NoteTabBar.Off) CloseTabsBut(meta.Id);
            var opened = _tabs.Open(meta.Id);
            opened.Title = DisplayTitle(meta.Title);
            CopyNoteLook(opened, meta);
            AfterTabsChanged();
        }

        /// <summary>The tab's label takes the note's title color, and its card and hover text its format.</summary>
        private static void CopyNoteLook(NoteTab tab, Note note)
        {
            tab.TitleColor = note.TitleColor;
            tab.IsMarkdown = note.IsMarkdown;
        }

        private static string DisplayTitle(string? title)
            => string.IsNullOrWhiteSpace(title) ? LocaleManager.Loc("Str_Untitled") : title!;

        /// <summary>The title box renames the active tab as it is typed.</summary>
        private void RenameActiveTab(string title)
        {
            if (_tabs.Find(_currentId) is not { } tab || tab.Title == DisplayTitle(title)) return;
            tab.Title = DisplayTitle(title);
            NoteTabBar.Refresh();   // the tabs are as wide as the longest name needs
            QueueTitleTabs();
        }

        /// <summary>The strip's new width and, in the title bar, its new place in the same layout pass, so the tabs slide from
        /// where they were.</summary>
        private void FitTabStrip()
        {
            NoteTabBar.Refresh();
            if (_tabsInTitle) UpdateTitleTabs();   // TitleBarTabs.cs
        }

        private void AfterTabsChanged()
        {
            FitTabStrip();
            SyncOpenInTabFlags();
            SaveTabs();
            UpdateTabChrome();
        }

        private void SaveTabs()
        {
            // Demo sessions must never touch real settings.
            if (NoteStore.DemoDbFile != null || string.IsNullOrEmpty(_tabsDb)) return;
            string value = _tabs.Serialize(_tabsDb);
            if (App.GetSetting(NoteTabsSetting) != value) App.SetSetting(NoteTabsSetting, value);
        }

        /// <summary>Marks every sidebar row whose note has a tab. The rows on screen and the freshly
        /// listed notes are separate objects (ReconcileSidebar keeps unchanged rows), so both get it.</summary>
        private void SyncOpenInTabFlags()
        {
            // Without tabs no row is "open in a tab", so none carries the dot.
            bool Open(long id) => !NoteTabBar.Off && _tabs.Contains(id);
            foreach (var n in _sidebarItems.OfType<Note>()) n.IsOpenInTab = Open(n.Id);
            foreach (var n in _notes) n.IsOpenInTab = Open(n.Id);
            foreach (var n in _trashNotes) n.IsOpenInTab = Open(n.Id);
        }

        /// <summary>Closes every tab but the given note's. Its tab, if it has one, stays where it is.</summary>
        private void CloseTabsBut(long keep)
        {
            foreach (long id in _tabs.Tabs.Select(t => t.NoteId).Where(id => id != keep).ToList())
                _tabs.Close(id);
        }

        /// <summary>
        /// App Settings' "Open notes in tabs". Off, the note in the editor keeps the only tab, the strip
        /// hides, and opening another note replaces it, as before tabs. Back on, that note is the first tab.
        /// </summary>
        internal void SetTabbedView(bool on)
        {
            App.SetSetting(TabbedViewSetting, on ? "1" : "0");
            if (NoteTabBar.Off == !on) return;
            NoteTabBar.Off = !on;
            if (!on)
            {
                if (_currentId >= 0) CloseTabsBut(_currentId);
                else _tabs.Clear();
            }
            AfterTabsChanged();
            // The strip leaves the title bar with its tabs and returns with them (TitleBarTabs.cs).
            UpdateTitleTabs(force: true);
        }

        /// <summary>RefreshList's hook, before the sidebar is rebuilt: drops tabs whose note is gone or
        /// was moved to the trash, renames the rest from the database and flags their rows. A trashed
        /// note stays tabbed only while it is the one being read.</summary>
        private void SyncTabsWithList()
        {
            if (_tabs.Tabs.Count > 0)
            {
                var (activeRemoved, next) = _tabs.Prune(id =>
                    id == _currentId || NoteStore.GetNote(id) is { IsDeleted: false });
                if (activeRemoved && _currentId < 0) _tabToOpen = next;
                foreach (var tab in _tabs.Tabs)
                {
                    if (NoteStore.GetNote(tab.NoteId) is not { } note) continue;
                    // The title box renames the active tab as it is typed, so only its color and format come from here.
                    if (tab.NoteId != _currentId) tab.Title = DisplayTitle(note.Title);
                    CopyNoteLook(tab, note);
                }
                NoteTabBar.Refresh();
                SaveTabs();
            }
            SyncOpenInTabFlags();
            UpdateTabChrome();
        }

        /// <summary>OpenStartupNote's first choice: the neighbor of a tab that just closed with its note.</summary>
        private bool OpenNeighborTab()
        {
            long id = _tabToOpen;
            _tabToOpen = -1;
            if (id < 0 || !_tabs.Contains(id)) return false;
            OpenNote(id);
            if (_currentId != id) return false;
            SelectNoteInList(id);
            return true;
        }

        /// <summary>LoadNotes' hook, before the list is built: the tabs stay through a lock or a
        /// round trip on the same database, and come back from the setting for another one.</summary>
        private void RestoreTabsForDatabase()
        {
            string db = NoteStore.ActiveDbFile;
            if (string.Equals(_tabsDb, db, StringComparison.OrdinalIgnoreCase) && _tabs.Tabs.Count > 0) return;
            _tabsDb = db;
            _tabToOpen = -1;
            if (NoteStore.DemoDbFile != null) _tabs.Clear();
            else _tabs.Restore(NoteTabSet.Parse(App.GetSetting(NoteTabsSetting), db));
            NoteTabBar.Refresh();
        }

        private void HoldTabs(bool held)
        {
            if (NoteTabBar.Held == held) return;
            NoteTabBar.Held = held;
            NoteTabBar.Refresh();
            UpdateTabChrome();
        }

        private void SwitchToTab(long id)
        {
            if (id == _currentId) return;
            OpenNote(id);
            if (_currentId == id) SelectNoteInList(id);
        }

        private void CloseTab(long id)
        {
            if (_tabs.Find(id) is not { } tab) return;
            var (pad, dictation) = (_sketchPad, _dictation);
            NoteTabBar.FadeOut(tab, () =>
            {
                // While it faded the notepad can have been locked, and then the tab stays, or another one opened, which
                // has tabs of its own.
                if (NoteTabBar.Held || !ReferenceEquals(_tabs.Find(id), tab)) return;
                // Something begun in the note meanwhile needs it open: a dialog with an answer for it, a drag or a word being
                // composed, or a sketch or dictation. Typing doesn't, because closing saves it.
                if (id == _currentId && (ComponentDispatcher.IsThreadModal || EditorIsHeld
                    || _sketchPad != null && _sketchPad != pad || _dictation != null && _dictation != dictation)) return;
                RemoveTab(id);
            });
        }

        private void RemoveTab(long id)
        {
            if (id != _currentId)
            {
                _tabs.Close(id);
                AfterTabsChanged();
                return;
            }
            // Again after the fade: the note could still be typed in.
            if (!SaveCurrentNote(refreshList: false)) return;
            SaveNotePosition();
            long? next = _tabs.Close(id);
            FitTabStrip();   // before anything lays it out
            CloseCurrentNote();   // Trash.cs: the editor lets go of the note
            if (next is long n)
            {
                OpenNote(n);
                if (_currentId == n) SelectNoteInList(n);
            }
            else
            {
                ShowEditor(false);
                _syncingSelection = true;
                NotesList.SelectedItem = null;
                _syncingSelection = false;
            }
            AfterTabsChanged();
        }

        private void CloseOtherTabs(long keep)
        {
            CloseTabsBut(keep);
            if (keep != _currentId) SwitchToTab(keep);
            AfterTabsChanged();
        }

        private void StepTab(int step)
        {
            var tabs = _tabs.Tabs;
            if (tabs.Count < 2) return;
            int at = tabs.IndexOf(_tabs.Find(_currentId)!);
            SwitchToTab(tabs[((at < 0 ? 0 : at) + step + tabs.Count) % tabs.Count].NoteId);
        }

        /// <summary>Ctrl+W closes the active tab; Ctrl+Tab steps along the strip and Ctrl+Shift+Tab steps back,
        /// as in KillerPDF. An open overlay keeps Ctrl+Tab for cycling its own controls (OverlayFocus). With
        /// one tab or none, Ctrl+Tab still moves focus out of the editor; F3 does that at any count.</summary>
        private bool HandleTabShortcut(Key key, bool ctrl, bool shift)
        {
            if (!ctrl || NoteTabBar.Off || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return false;
            switch (key)
            {
                case Key.W when !shift && _tabs.Contains(_currentId): CloseTab(_currentId); return true;
                case Key.Tab when _tabs.Tabs.Count > 1 && _overlayFocus.ActiveOverlay == null: StepTab(shift ? -1 : 1); return true;
            }
            return false;
        }

        internal void SetTabPlacement(bool bottom)
        {
            if (bottom == NoteTabBar.TabsAtBottom) return;
            App.SetSetting(TabsAtBottomSetting, bottom ? "1" : "0");
            NoteTabBar.SetPlacement(bottom);
            // Tabs at the bottom leave the title bar; back on top they return to it if it is on (TitleBarTabs.cs).
            UpdateTitleTabs(force: true);
        }

        private CardTile[] TabPlacementTiles() =>
        [
            new("\uE70E", Loc("Str_Layout_TabsTop"), null, () => SetTabPlacement(false)) { Checked = !NoteTabBar.TabsAtBottom, Icon = "pane-top" },
            new("\uE70D", Loc("Str_Layout_TabsBottom"), null, () => SetTabPlacement(true)) { Checked = NoteTabBar.TabsAtBottom, Icon = "pane-bottom" },
        ];

        // A tab's right-click card: its title after the note's format mark, Close as the X in the header's
        // corner, then Close others and the strip's placement. The blank band only places the strip.
        private void ShowTabCard(long? id, UIElement target, bool keyboard)
        {
            ContextMenu menu;
            if (id is long noteId && _tabs.Find(noteId) is { } tab)
            {
                // Close is the header's corner X.
                var close = new CardTile("\uE8BB", Loc("Str_KS_CloseTab"),
                    "Ctrl+W", () => CloseTab(noteId));
                var others = new CardTile("\uEA39", Loc("Str_KS_CloseOthers"), null, () => CloseOtherTabs(noteId),
                    Enabled: _tabs.Tabs.Count > 1);
                menu = NoteCards.Menu();
                menu.Items.Add(NoteCards.Header(menu, tab.Title, deleteName: close.Caption, deleteKeys: close.Keys,
                    delete: close.Run, titleBrush: tab.TitleBrush, deleteGlyph: close.Glyph, icon: FormatMark(tab.IsMarkdown)));
                menu.Items.Add(NoteCards.Grid(menu, new[] { others }, TabPlacementTiles()));
            }
            else menu = NoteCards.Build(null, TabPlacementTiles());
            menu.PlacementTarget = target;
            menu.Placement = keyboard ? PlacementMode.Bottom : PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        /// <summary>
        /// The tab card's format mark: the Killer icon for markdown or for rich text. 98SE has the sidebar's markdown mark
        /// (MainWindow.xaml, FormatBadgeVisibility) and Segoe MDL2's Font glyph. Named and tipped with the format.
        /// </summary>
        internal static FrameworkElement FormatMark(bool markdown)
        {
            string name = LocaleManager.Loc(markdown ? "Str_Card_Markdown" : "Str_Card_Rich");
            FrameworkElement mark;
            if (markdown)
            {
                var path = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M2,18 V2 L10,10 L18,2 V18 M28,2 V18 M22,12 L28,18 L34,12"),
                    StrokeThickness = 4, StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = PenLineCap.Square, StrokeEndLineCap = PenLineCap.Square,
                };
                path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "TextBrush");
                var canvas = new Canvas { Width = 36, Height = 20 };
                canvas.Children.Add(path);
                mark = new Viewbox { Width = 22, Height = 12, Child = canvas };
            }
            else
            {
                var glyph = new TextBlock { Text = "\uE8D2", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16 };
                glyph.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                mark = glyph;
            }
            mark = new KillerFamily.Controls.CutIcon { Icon = markdown ? "markdown" : "rich-text", Size = 20, Child = mark, Background = Brushes.Transparent };
            mark.ToolTip = name;
            System.Windows.Automation.AutomationProperties.SetName(mark, name);
            return mark;
        }

        // ---- The card under the strip ----

        /// <summary>
        /// Lays the card out for the strip: its inset grows by the band's height on the strip's side
        /// (ApplySidebarInsets), its corner under an edge tab goes square so the tab's side runs straight
        /// into the card's border, and the active tab wears what it opens onto. Docked under a top strip,
        /// that is the format bar; otherwise the note page.
        /// </summary>
        private void UpdateTabChrome()
        {
            bool shown = NoteTabBar.IsShown;
            bool bottom = NoteTabBar.TabsAtBottom;
            // On 98SE's painted top strip the selected tab opens onto the gray strip along the page's top
            // (NoteTabs.RetroStrip.cs). Below the card it opens straight onto the white page and wears it.
            bool onBar = shown && !bottom && (FormatBarDocked && FormatBar.IsVisible || RetroPaintedStrip());
            NoteTabBar.ActiveBlend = onBar ? 0 : 1;
            NoteTabBar.ActiveInkBrush = onBar ? "BgFlyout" : "ContentPaneBrush";
            UpdateFormatBarFrame();

            var (leading, trailing) = NoteTabBar.ActiveCorners();
            var radius = TryFindResource("PanelCornerRadius") is CornerRadius r ? r : new CornerRadius(0);
            var card = !shown ? radius : bottom
                ? new CornerRadius(radius.TopLeft, radius.TopRight, trailing ? 0 : radius.BottomRight, leading ? 0 : radius.BottomLeft)
                : new CornerRadius(leading ? 0 : radius.TopLeft, trailing ? 0 : radius.TopRight, radius.BottomRight, radius.BottomLeft);
            foreach (var pane in new[] { ContentPane, NotePaneFace })
            {
                if (card == radius) pane.SetResourceReference(Border.CornerRadiusProperty, "PanelCornerRadius");
                else if (pane.CornerRadius != card) pane.CornerRadius = card;
            }
            ApplyTabBevels(shown && bottom);
            UpdateFormatBarCorners();
            UpdateTabBarSeal();
            UpdateRetroTabTopJoin();
            UpdateRetroTabFoot();
        }

        // The card's sunken edge flips with a bottom strip, so the light still falls the way it does
        // above (KillerPDF's ApplyTabPlacementChrome). 98SE keeps its single light source instead: the
        // card stays raised along the top and left and only its right side carries the shadow.
        private (string Key, Border Bevel)[]? _tabBevels;
        private void ApplyTabBevels(bool bottom)
        {
            _tabBevels ??=
            [
                ("PaneBevelLightThickness", PaneBevelOuterDark), ("PaneBevelDarkThickness", PaneBevelOuterLight),
                ("PaneBevel2LightThickness", PaneBevelInnerDark), ("PaneBevel2DarkThickness", PaneBevelInnerLight),
            ];
            bool retro = bottom && ThemeManager.Current == Theme.SE98;
            foreach (var (key, bevel) in _tabBevels)
            {
                if (!bottom) { bevel.SetResourceReference(Border.BorderThicknessProperty, key); continue; }
                Thickness value;
                if (retro)
                    value = bevel == PaneBevelOuterLight ? new Thickness(0, 0, 1, 0)
                        : bevel == PaneBevelInnerLight ? new Thickness(0) : new Thickness(1, 1, 0, 0);
                else
                {
                    var t = TryFindResource(key) is Thickness k ? k : new Thickness(0);
                    value = new Thickness(t.Left, t.Bottom, t.Right, t.Top);
                }
                if (bevel.BorderThickness != value) bevel.BorderThickness = value;
            }
        }

        /// <summary>The card's inset with the strip in place: the band's height on the strip's side,
        /// less the tuck that slides the card's border under the active tab (KillerUI TabTuck).</summary>
        private Thickness WithTabBand(Thickness inset)
        {
            // In the title bar the strip takes no room above the card (TitleBarTabs.cs).
            if (_tabsInTitle || !NoteTabBar.IsShown || NoteTabBar.Band.ActualHeight <= 0) return inset;
            double band = TabBandRoom();
            return NoteTabBar.TabsAtBottom
                ? new Thickness(inset.Left, inset.Top, inset.Right, inset.Bottom + band)
                : new Thickness(inset.Left, inset.Top + band, inset.Right, inset.Bottom);
        }

        /// <summary>The room the strip takes beside the card: the band's height less the tuck.</summary>
        private double TabBandRoom()
        {
            double tuck = 1 + KillerFamily.Windowing.TabTuck.Extra(
                KillerFamily.Windowing.TabTuck.OffWholeRows(NoteTabBar.Band), NotePaneFace.BorderThickness.Top);
            return NoteTabBar.Band.ActualHeight - tuck;
        }

        /// <summary>98SE's sunken card has a black row under its gray border (Win32's EDGE_SUNKEN), which the
        /// tabs on top stand on. Its offset into the card and its height; zero on every other theme.</summary>
        private (double Offset, double Height) RetroInnerRow()
        {
            if (NoteTabBar.TabsAtBottom || ThemeManager.Current != Theme.SE98 || RetroOpenTop()) return (0, 0);
            double gap = TryFindResource("PaneBevelInnerMargin") is Thickness m ? m.Top : 0;
            double row = TryFindResource("PaneBevel2LightThickness") is Thickness t ? t.Top : 0;
            return (gap, row);
        }

        /// <summary>The strip sits in the card's inset on its side, as wide as the card.</summary>
        private void PlaceTabBand(Thickness inset)
        {
            // In the title bar the strip's place comes from the bar's free stretch (TitleBarTabs.cs).
            if (_tabsInTitle) return;
            bool bottom = NoteTabBar.TabsAtBottom;
            NoteTabBar.VerticalAlignment = bottom ? VerticalAlignment.Bottom : VerticalAlignment.Top;
            var margin = bottom ? new Thickness(inset.Left, 0, inset.Right, inset.Bottom)
                                : new Thickness(inset.Left, inset.Top, inset.Right, 0);
            if (NoteTabBar.Margin != margin) NoteTabBar.Margin = margin;
        }
    }
}
