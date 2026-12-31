using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using KillerNotes.Controls;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // App-wide hotkeys + the F1 shortcuts overlay. Family preference: single keys first,
    // but bare letters type into notes here, so F-keys carry the single-key roles and
    // Ctrl+ combos cover the conventions other apps set (Ctrl+N, Ctrl+F, Ctrl+S).
    public partial class MainWindow
    {
        private readonly OverlayFocusScope _overlayFocus = new();

        private void InitShortcuts()
        {
            PreviewKeyDown += Shortcuts_PreviewKeyDown;
            PreviewMouseDown += (_, _) => FinishOverlayFades();   // About.Extras.cs
            new KillerFamily.Accessibility.OverlayFocus(this).Track(ShortcutsOverlay, AboutOverlay, FontsOverlay, WhatsNewOverlay);
            PreviewTextInput += (_, e) =>
            {
                if (_overlayFocus.ActiveOverlay != null && _overlayFocus.ActiveOverlay != FontsOverlay &&
                    !ShortcutSearchBox.IsKeyboardFocused) e.Handled = true;   // the F1 search box takes typing (ShortcutSearch.cs)
            };
            PreviewKeyUp += (_, _) => KbSyncLayerFromModifiers();   // KeyboardMap.cs
#if NET48
            InitSizeResetKey();
            // Redo's second key, beside Ctrl+Y. On Linux the note and every text box have it already.
            if (!ApplicationCommands.Redo.InputGestures.OfType<KeyGesture>().Any(g => g.Key == Key.Z))
                ApplicationCommands.Redo.InputGestures.Add(new KeyGesture(Key.Z, ModifierKeys.Control | ModifierKeys.Shift));
#endif
            InitializeActionShortcutSurfaces();
            Services.ThemeManager.ThemeChanged += RenewShortcutViews;   // KeyboardMap.cs
            Closed += (_, _) => Services.ThemeManager.ThemeChanged -= RenewShortcutViews;
#if NET48
            // A contrast theme of Windows that is turned on or off changes no theme of the app.
            KillerFamily.Accessibility.HighContrastResources.SystemColorsRefreshed += RenewShortcutViews;
            Closed += (_, _) => KillerFamily.Accessibility.HighContrastResources.SystemColorsRefreshed -= RenewShortcutViews;
#endif
        }

#if NET48
        private bool _zeroKeyDown, _ctrlShiftDown;

        /// <summary>Windows keeps Ctrl+Shift+0 for switching the input language and takes its key-down,
        /// so only the key-up arrives. The missing press is raised then, and goes where a press would.
        /// Ctrl or Shift can come up before the 0, so the last key-down tells whether both were held.</summary>
        private void InitSizeResetKey()
        {
            const ModifierKeys both = ModifierKeys.Control | ModifierKeys.Shift;
            AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler((_, e) =>
            {
                _zeroKeyDown |= e.Key == Key.D0;
                _ctrlShiftDown = Keyboard.Modifiers == both;
            }), handledEventsToo: true);
            AddHandler(Keyboard.PreviewKeyUpEvent, new KeyEventHandler((_, e) =>
            {
                if (e.Key != Key.D0) return;
                bool arrived = _zeroKeyDown, held = Keyboard.Modifiers == both, wasHeld = _ctrlShiftDown;
                _zeroKeyDown = false;
                _ctrlShiftDown = held;
                if (arrived) return;
                var press = new KeyEventArgs(e.KeyboardDevice, e.InputSource, e.Timestamp, Key.D0) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                if (held) (e.OriginalSource as IInputElement ?? this).RaiseEvent(press);
                // The shortcut handler reads the keyboard, where the two are no longer both down, so the size is
                // reset here, behind the same checks.
                else if (wasHeld && !WhatsNewOwnsKey(press) && !HandleKeyboardOverlay(press) && !HandleLockedKey(press))
                    ApplyAppScale(1.0, persist: true);
                _zeroKeyDown = false;
            }), handledEventsToo: true);
            // The key-up of a key held while another window comes up goes to that window.
            Deactivated += (_, _) => _zeroKeyDown = _ctrlShiftDown = false;
        }
#endif

        /// <summary>Category order for the list, the same order the keyboard map reads.</summary>
        private static readonly string[] ShortcutCatOrder = ["File", "Note", "Format", "Edit", "Search", "View", "Help"];

        private void BuildShortcutRows() => BuildShortcutRows(ShortcutSearchBox?.Text ?? "");

        /// <summary>Fills both columns, keeping only rows whose name or keys match the filter (the
        /// F1 search box, ShortcutSearch.cs). A main-window row carries its keys in its Tag, which
        /// is what Enter replays to run it.</summary>
        private void BuildShortcutRows(string filter)
        {
            ShortcutColLeft.Items.Clear();
            ShortcutColRight.Items.Clear();
            _ksOld = false;
            bool filtering = !string.IsNullOrWhiteSpace(filter);
            // Main-window bindings are grouped by category, each under a heading in that
            // category's KnCat* color, the color its keys carry on the keyboard map (KillerPDF's
            // list). Tool and dialog sections retain their category colors as well.
            var items = new List<(string Keys, string Label, string? Cat)>();   // empty Keys = heading
            int split = Array.FindIndex(KsTable, b => b.Keys.Length == 0 && b.Label.Length > 0);
            var main = (split < 0 ? KsTable : KsTable.Take(split))
                .Where(b => b.Listed && b.Keys.Length > 0 && (!filtering || CommandSearch.Matches(Loc(b.Label), b.Keys, filter))).ToList();
            foreach (string cat in ShortcutCatOrder.Concat(main.Select(b => b.Cat)).Distinct())
            {
                var rows = main.Where(b => b.Cat == cat).ToList();
                if (rows.Count == 0) continue;
                items.Add(("", KbSectionKeyFor(cat), cat));
                items.AddRange(rows.Select(b => (b.Keys, b.Label, (string?)cat)));
            }
            if (split >= 0)
            {
                // Tool and dialog sections: a heading is kept only when one of its rows matches.
                var tools = KsTable.Skip(split).Where(b => b.Listed && (b.Keys.Length > 0 || b.Label.Length > 0)).ToList();
                for (int t = 0; t < tools.Count; t++)
                {
                    var b = tools[t];
                    if (!filtering) { items.Add((b.Keys, b.Label, b.Cat)); continue; }
                    if (b.Keys.Length == 0)
                    {
                        var section = tools.Skip(t + 1).TakeWhile(r => r.Keys.Length > 0).ToList();
                        if (section.Any(r => CommandSearch.Matches(Loc(r.Label), r.Keys, filter))) items.Add((b.Keys, b.Label, b.Cat));
                    }
                    else if (CommandSearch.Matches(Loc(b.Label), b.Keys, filter)) items.Add((b.Keys, b.Label, b.Cat));
                }
            }
            if (filtering && items.Count == 0)
            {
                var none = new TextBlock { Text = string.Format(Loc("Str_KS_NoMatch"), filter.Trim()), FontSize = 12, TextWrapping = TextWrapping.Wrap };
                none.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
                ShortcutColLeft.Items.Add(new ListBoxItem { Content = none, IsEnabled = false, Focusable = false });
                return;
            }

            // Two columns so the list fits the card; the left takes the extra row when odd.
            int perCol = (items.Count + 1) / 2;
            (string Label, string? Cat)? open = null;   // the heading the current row sits under
            bool findSection = false;
            static TextBlock KeyText(string keys)
            {
                var key = new TextBlock { Text = keys, FontSize = 12, TextWrapping = TextWrapping.Wrap };
                key.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
                key.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
                return key;
            }
            // Every row's keys, so that the column stays put while the filter hides some.
            var listed = KsTable.Where(b => b.Listed && b.Keys.Length > 0).Select(b => b.Keys);
            bool cut = Controls.PaperKey.Cut(this);
            int place = 0;   // says how a piece is cut
            // A row such as "Alt+S then arrows (saturation/value)" is a sentence and not keys, so it stays text.
            static bool Sentence(string keys) => keys.Contains('(') || keys.Contains(" then ");
            // "V P L" is three keys, each by itself. "Alt+Space, R" is two shortcuts one after the other.
            static string[] Pieces(string keys) => System.Text.RegularExpressions.Regex.Split(
                keys.Length > 1 && keys.Split(' ').All(name => name.Length == 1 && name != "/") ? keys.Replace(" ", " / ") : keys, "( / |, | through )");
            FrameworkElement PaperKeys(string keys)
            {
                string[] pieces = Pieces(keys);
                if (!pieces.Any(piece => piece is ", " or " through ")) return Controls.PaperKey.Keys(this, string.Concat(pieces), place);
                var all = new WrapPanel { VerticalAlignment = VerticalAlignment.Top, FlowDirection = FlowDirection.LeftToRight };
                for (int p = 0; p < pieces.Length; p++)
                {
                    if (p % 2 == 0) { all.Children.Add(Controls.PaperKey.Keys(this, pieces[p], place++)); continue; }
                    var between = KeyText(pieces[p] == " through " ? "-" : pieces[p].Trim());
                    between.Margin = new Thickness(0, 2, 5, 0);
                    between.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                    all.Children.Add(between);
                }
                return all;
            }
            double keyWidth = cut ? Controls.PaperKey.KeysWidth(this, listed.Where(keys => !Sentence(keys)).SelectMany(Pieces).Where(piece => piece.Trim().Length > 1), least: 130)
                : KeyColumn.Width(ShortcutListHost, KeyText(""), listed, least: 130);
            for (int i = 0; i < items.Count; i++)
            {
                var (keys, label, cat) = items[i];
                if (keys.Length == 0) findSection = label == "Str_KS_Find";
                ListBox column = i < perCol || findSection ? ShortcutColLeft : ShortcutColRight;

                if (keys.Length == 0)
                {
                    open = (label, cat);
                    AddSectionHeader(label, cat, column, first: i == 0 || i == perCol);
                    continue;
                }
                // A section split across the fold repeats its title at the top of the second
                // column, the way a newspaper does, rather than stranding half its rows.
                if (i == perCol && open is { } o)
                    AddSectionHeader(o.Label, o.Cat, ShortcutColRight, first: true);

                var row = new Grid { Margin = new Thickness(0, 0, 0, cut ? 3 : 6) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(keyWidth) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                FrameworkElement key = cut && !Sentence(keys) ? PaperKeys(keys) : KeyText(keys);
                place += 5;
                var desc = new TextBlock { Text = Loc(label), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(cut ? 6 : 0, cut ? 2 : 0, 0, 0) };
                desc.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                Grid.SetColumn(desc, 1);

                row.Children.Add(key);
                row.Children.Add(desc);
                string section = open is { } heading ? Loc(heading.Label) + ": " : "";
                var item = CreateShortcutItem(row, section + keys + ": " + Loc(label));
                // Only main-window rows run from here; a SketchPad or dialog key needs its own window.
                if (main.Any(b => b.Keys == keys && b.Label == label)) item.Tag = keys;
                column.Items.Add(item);
            }
        }

        private static ListBoxItem CreateShortcutItem(UIElement row, string name)
        {
            var item = new ListBoxItem { Content = row };
            AutomationProperties.SetName(item, name);
            return item;
        }

        /// <summary>A section title in the shortcuts list, in its category's KnCat* color and
        /// spaced above, so it reads as a break rather
        /// than as another binding with a missing key.</summary>
        private void AddSectionHeader(string labelKey, string? cat, ListBox column, bool first)
        {
            if (Controls.PaperKey.Cut(this))
            {
                var stroke = Controls.PaperKey.Stroke(this, Loc(labelKey), cat != null ? "KnCat" + cat : "PrimaryBrush");
                stroke.Margin = new Thickness(0, first ? 0 : 12, 0, 7);
                column.Items.Add(new ListBoxItem { Content = stroke, IsEnabled = false, Focusable = false });
                return;
            }
            var head = new TextBlock
            {
                Text = Loc(labelKey),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, first ? 0 : 10, 0, 6),
            };
            head.SetResourceReference(TextBlock.ForegroundProperty, cat != null ? "KnCat" + cat : "PrimaryBrush");
            column.Items.Add(new ListBoxItem { Content = head, IsEnabled = false, Focusable = false });
        }

        private void Shortcuts_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            FinishOverlayFades();   // About.Extras.cs
            // Quitting works over a card and on the locked screen too, as Alt+F4 does.
            if (e.Key == Key.Q && Keyboard.Modifiers == ModifierKeys.Control && HandleActionShortcut(e)) return;
            // The What's new card is modal: Esc closes it and the app's shortcuts wait behind it.
            if (WhatsNewOwnsKey(e)) return;   // WhatsNew.cs
            if (HandleKeyboardOverlay(e)) return;
            if (HandleLockedKey(e)) return;   // LockNow.cs
            KbSyncLayerFromModifiers();   // KeyboardMap.cs (holding Ctrl/Shift previews a layer)
            bool ctrl  = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

            // AltGr arrives as Ctrl+Alt on Windows, so on international layouts
            // AltGr+O (ó on Polish) looked like Ctrl+O and hijacked the keystroke (#5).
            // Let every Ctrl+Alt combo pass through to the editor untouched so dead keys and
            // AltGr characters type normally. This guard is also what keeps the Alt bindings
            // below safe on those layouts: they are reached only with Alt and NOT Ctrl, so
            // AltGr can never trigger one.
            if (ctrl && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return;
            if (HandleActionShortcut(e)) return;
            if (Keyboard.Modifiers == ModifierKeys.Shift && e.Key == Key.F12)
            {
                if (!e.IsRepeat) _about.OpenReleaseNotes();
                e.Handled = true;
                return;
            }

            // Alt+Shift+Left / Right: which side the sidebar docks to (SidebarDock.cs). The arrow
            // of the side it is already on collapses or expands it instead.
            if (Keyboard.Modifiers == (ModifierKeys.Alt | ModifierKeys.Shift)
                && e.SystemKey is Key.Left or Key.Right)
            {
                // The arrow of the side you see: mirrored, the "left" sidebar shows on the right.
                if (!e.IsRepeat) SidebarSideShortcut(Services.MirroredKeys.Logical(e.SystemKey, FlowDirection) == Key.Right);
                e.Handled = true;
                return;
            }

            // Alt+Shift+Plus, Minus and 0: the icon rail's size (RailSizes.cs).
            if (RailSizes.HandleKey(e)) return;

            // ── The Alt layer ────────────────────────────────────────────────────────────
            //
            // Alt+key arrives as Key.System with the real key in SystemKey (Alt traditionally
            // reaches for the window menu bar), so none of these can be cased on e.Key in the
            // switch below - they have to be handled up here, and handled to swallow the menu.
            // Linux never reports Key.System and repeats the key itself in SystemKey, so the tests
            // here read SystemKey and the modifiers only, which holds on both.
            //
            // Alt exists as a layer at all because the F row filled up. Line numbers held F11
            // while being the most minor toggle in the app, and a bare F key is worth more than
            // that - it went to Alt+L and gave F11 back for fullscreen.
            if (!ctrl && !shift && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            {
                switch (e.SystemKey)
                {
                    // Browser back/forward, on the keys every browser uses (NoteHistory.cs).
                    case Key.Left:  NavBack();    e.Handled = true; return;
                    case Key.Right: NavForward(); e.Handled = true; return;
                    case Key.L:
                        LineNumbers_Click(this, new RoutedEventArgs());   // LineNumbers.cs
                        e.Handled = true; return;
                    case Key.M:
                        ToggleBacklinkBar();   // Backlinks.cs (the linked-from / mentions strip)
                        e.Handled = true; return;
                    case Key.P:
                        PinShortcut();   // Pin.cs (the selected notes, else the open one)
                        e.Handled = true; return;
                    case Key.C:
                        ToggleChecklist();   // Checklist.cs (a box on the current lines)
                        e.Handled = true; return;
                    case Key.D:
                        OpenTodayNote();   // DailyNote.cs (today's note, made if need be)
                        e.Handled = true; return;
                    case Key.H:
                        HistoryShortcut();   // History.cs (earlier versions of the open note)
                        e.Handled = true; return;
                    // Headings (Headings.cs): Alt+1..3 set the level, Alt+0 is normal text.
                    case Key.D1 or Key.NumPad1: SetHeadingLevel(1); e.Handled = true; return;
                    case Key.D2 or Key.NumPad2: SetHeadingLevel(2); e.Handled = true; return;
                    case Key.D3 or Key.NumPad3: SetHeadingLevel(3); e.Handled = true; return;
                    case Key.D0 or Key.NumPad0: SetHeadingLevel(0); e.Handled = true; return;
                    case Key.O:
                        ToggleOutline();   // Headings.cs (the outline pane)
                        e.Handled = true; return;
                    case Key.T:
                        TemplateShortcut();   // Templates.cs (a flyout of the templates group)
                        e.Handled = true; return;
                    case Key.B:
                        ToggleFormatBarPlacement();   // FormatBar.cs: docked or floating
                        e.Handled = true; return;
                    case Key.Delete:
                        GoToTrash();   // Trash.cs (open the Trash section on its first note)
                        e.Handled = true; return;
                }
            }

            // F10 arrives as a SystemKey (like Alt it traditionally opens the window menu bar),
            // so it never reaches the e.Key switch below - handle it here and swallow the menu.
            //
            // F10 is DICTATION. The F row was full, and dictation - a whole recording, waveform and
            // transcription pad - was the only major surface reachable by chord alone (Ctrl+M) while
            // its two sibling pads sat on F7 and F5. Sort cycling gave up the key because it is the
            // most redundant thing on the row: the three sort buttons are always visible in the
            // sidebar and the sort context menu offers the same modes. It keeps Ctrl+F10 below.
            if (e.SystemKey == Key.F10 && !ctrl && !shift
                && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            {
                OpenDictation();   // Editor.Dictation.cs (modeless mic + transcription window)
                e.Handled = true;
                return;
            }
#if !NET48
            // Everything below reads e.Key, which Windows sets to Key.System while Alt is down. Here the plain key
            // would come through, and Alt+F6 would do what F6 does.
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return;
#endif

            // Ctrl+Enter prints the Killculator readout into the note; Ctrl+Shift+Enter prints the
            // whole running equation (Killculator.cs).
            if (_kalcOpen && KalcPanel.IsKeyboardFocusWithin && ctrl && e.Key == Key.Return)
            {
                if (shift) KalcPrintEquation(); else KalcPrint();
                e.Handled = true;
                return;
            }

            // While the Killculator HAS FOCUS, number/operator keys type into it
            // (Killculator.cs). Focus decides who gets the keyboard: opening the pad (or
            // clicking it) focuses it, clicking into the note gives typing back to the
            // editor with the pad still open. F5 and Esc are not calc keys, so they fall
            // through to the switch below and still close it; Ctrl/Alt combos pass through.
            if (_kalcOpen && KalcPanel.IsKeyboardFocusWithin
                && !ctrl && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)
                && TryKalcKey(e.Key))
            {
                e.Handled = true;
                return;
            }

            // Formatting combos first (Ctrl+Shift+letter; plain Ctrl+B/I/U and the list
            // combos Ctrl+Shift+L/N are RichTextBox built-ins and pass through).
            if (ctrl && shift && _currentId >= 0)
            {
                switch (e.Key)
                {
                    case Key.S: Strike_Click(this, new RoutedEventArgs()); e.Handled = true; return;
                    case Key.M: Mono_Click(this, new RoutedEventArgs()); e.Handled = true; return;
                    case Key.H:
                        // A REAL highlighter: it sets the text color as well as the ground, and
                        // that pairing is what lets the ground be an actual yellow.
                        //
                        // It used to paint #7A6A00 - a dark olive - and leave the text alone. That
                        // was the only way ONE background could work everywhere, because the body
                        // text is near-white on eleven of the thirteen themes and anything bright
                        // behind it made the words vanish. The cost was a highlighter that was not
                        // yellow on any theme and did not match its own caption.
                        //
                        // Pinning both removes the constraint: black on #FFEB3B is about 14:1 and
                        // reads the same on Light, 98SE and every dark theme. The background
                        // SWATCH row is deliberately left alone - those six are a general
                        // background-color palette, tuned dark on purpose, not highlighter presets.
                        ApplyToSelection(TextElement.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0xFF, 0xEB, 0x3B)));
                        ApplyToSelection(TextElement.ForegroundProperty, Brushes.Black);
                        e.Handled = true; return;
                    case Key.R: InsertRule_Click(this, new RoutedEventArgs()); e.Handled = true; return;
                    case Key.J: ConvertSelectionToList(); e.Handled = true; return;
                    case Key.W: WordWrap_Click(this, new RoutedEventArgs()); e.Handled = true; return;   // Editor.cs (moved off F9)
                    case Key.C: TitleColorPick_Click(this, new RoutedEventArgs()); e.Handled = true; return;   // Notes.cs (selected note)
                    case Key.P: Spell_Click(this, new RoutedEventArgs()); e.Handled = true; return;   // Editor.cs (per-note spell check)
                    case Key.E: SyntaxHighlight_Click(this, new RoutedEventArgs()); e.Handled = true; return;
                    case Key.T: InsertTable(3, 3); e.Handled = true; return;   // Editor.cs (default size; the drag picker still sizes freely)
#if NET48
                    // Paste as plain text (Links.cs). Linux's note surface takes the key itself.
                    case Key.V when Editor.IsKeyboardFocusWithin: PastePlain(); e.Handled = true; return;
#endif
                    // Explicit rather than relying on the RichTextBox built-ins, so the
                    // combo works with focus anywhere (title box, sidebar), like the rest.
                    case Key.OemPeriod: EditingCommands.IncreaseFontSize.Execute(null, Editor); e.Handled = true; return;
                    case Key.OemComma:  EditingCommands.DecreaseFontSize.Execute(null, Editor); e.Handled = true; return;
                }
            }

            // Ctrl+W closes the note's tab; Ctrl+Tab and Ctrl+Shift+Tab step along the strip (NoteTabs.cs).
            if (HandleTabShortcut(e.Key, ctrl, shift)) { e.Handled = true; return; }

            switch (e.Key)
            {
                case Key.F1:
                    ToggleShortcutsOverlay();
                    e.Handled = true;
                    break;
                case Key.F2:
                    if (_currentId >= 0) { TitleBox.Focus(); TitleBox.SelectAll(); e.Handled = true; }
                    break;
                // Ctrl+F opens in-note Find. F3 steps the active search across notes;
                // Shift+F3 steps backward. With no query, F3 focuses all-notes search.
                case Key.F when ctrl:
                    OpenFindBar();                       // FindBar.cs
                    e.Handled = true;
                    break;
                case Key.H when ctrl:
                    OpenReplaceBar();                    // FindBar.cs (#14): find bar + replace row
                    e.Handled = true;
                    break;
                case Key.F3:
                    NavigateSearch(shift ? -1 : 1);
                    e.Handled = true;
                    break;
                case Key.F4:
                    if (PreviewMenuItem.Visibility == Visibility.Visible)
                    {
                        CyclePreviewMode();   // Preview.cs - Source -> Rendered -> Split -> Source
                        e.Handled = true;
                    }
                    break;
                case Key.F6:
                    if (shift && !ctrl) BackupNowShortcut();   // Backup.cs (a copy now, schedule or not)
                    else ToggleFormatBar();                  // FormatBar.cs
                    e.Handled = true;
                    break;
                case Key.F7:
                    OpenSketchPad();     // Editor.cs (open the modeless SketchPad companion window)
                    e.Handled = true;
                    break;
                case Key.F8:
                    ExportOpenNote();                    // ImportExport.cs
                    e.Handled = true;
                    break;
                // F9 is the family's sidebar key (KillerShell alone keeps Alt+B, its F9 is Task Manager).
                case Key.F9:
                    if (!e.IsRepeat) ToggleSidebar();    // Sidebar.cs
                    e.Handled = true;
                    break;
                // Ctrl+M kept as the chord alias for dictation (M for microphone). The primary
                // gesture is F10, handled above as Key.System - plain F10 opens the menu bar in WPF
                // and never reaches this switch, so a `case Key.F10` here would be dead code.
                case Key.M when ctrl && !shift:
                    OpenDictation();   // Editor.Dictation.cs (modeless mic + transcription window)
                    e.Handled = true;
                    break;
                // Ctrl+F10 keeps sort cycling, which gave up the bare key to dictation. WITH a
                // modifier F10 is an ordinary key, so unlike plain F10 this case really does fire.
                case Key.F10 when ctrl && !shift:
                    CycleSortShortcut();   // Notes.cs (time -> A-Z -> custom)
                    e.Handled = true;
                    break;
                // F11 is fullscreen everywhere else on the machine, so it needs no teaching. Plain
                // fullscreen: the chrome stays put and the window covers the monitor, taskbar
                // included. Chrome.cs owns it, because the window message that clamps a maximized
                // window is what implements it.
                case Key.F11:
                    ToggleFullscreen();                  // Chrome.cs
                    e.Handled = true;
                    break;
                case Key.F5:
                    ToggleKalc();   // Killculator.cs (slide-up sidebar calculator)
                    e.Handled = true;
                    break;
                case Key.F12:
                    if (AboutOverlay.Visibility == Visibility.Visible) FadeOverlayOut(AboutOverlay);
                    else { HideShortcutsOverlay(); ShowAboutOverlay(); }   // About.cs
                    e.Handled = true;
                    break;
                // Ctrl+, opens App Settings, from a text box too: this is the window's
                // PreviewKeyDown, so it runs before the focused field sees the key. While the
                // notepad is locked, HandleLockedKey above has already swallowed it.
                case Key.OemComma when ctrl && !shift:
                    if (!e.IsRepeat) ShowAppSettings();                    // AppSettings.cs
                    e.Handled = true;
                    break;
                case Key.N when ctrl:
                    NewNote_Click(this, new RoutedEventArgs());             // Notes.cs
                    e.Handled = true;
                    break;
                case Key.O when ctrl:
                    OpenFilesDialog();                   // ImportExport.cs
                    e.Handled = true;
                    break;
                // App-wide accessibility zoom (distinct from the per-note editor zoom above):
                // Ctrl+Shift +/- steps the whole-app size, Ctrl+Shift+0 resets it. Works with no
                // note open. AppScale.cs.
                // Deliberately OUTSIDE the ctrl+shift block above, which is gated on a note being
                // open: the graph is about the notebook, not the note, and it should open from a
                // sidebar selection with no note loaded at all.
                case Key.B when ctrl && shift:
                    GraphShortcut();   // Backlinks.cs - the selected group, or everything
                    e.Handled = true;
                    break;
                case Key.OemPlus when ctrl && shift:
                case Key.Add when ctrl && shift:
                    ApplyAppScale(_appScale + 0.05, persist: true);
                    e.Handled = true;
                    break;
                case Key.OemMinus when ctrl && shift:
                case Key.Subtract when ctrl && shift:
                    ApplyAppScale(_appScale - 0.05, persist: true);
                    e.Handled = true;
                    break;
                case Key.D0 when ctrl && shift:
                case Key.NumPad0 when ctrl && shift:
                    ApplyAppScale(1.0, persist: true);
                    e.Handled = true;
                    break;
                // Group actions on the selected note's group (mirrors the header right-click
                // menu, Groups.cs): Ctrl+Shift+G adds a subgroup, Ctrl+Shift+K colors the group.
                case Key.G when ctrl && shift:
                    NewSubgroupShortcut();
                    e.Handled = true;
                    break;
                case Key.K when ctrl && shift:
                    GroupColorShortcut();
                    e.Handled = true;
                    break;
                case Key.D0 when ctrl:
                case Key.NumPad0 when ctrl:
                    SetEditorZoom(1.0);                  // Editor.cs
                    e.Handled = true;
                    break;
                // Ctrl+Z: if the last thing done was a sidebar action (group move, color, tag,
                // assignment) it wins - a group drag leaves the editor focused with its own undo
                // history, but the user means "undo that drag". Otherwise text editing keeps
                // Ctrl+Z while the editor has focus and edits left; once its history is spent the
                // key falls through to the remaining organizational actions. (ActionUndo.cs)
                case Key.Z when ctrl && !shift:
                    // One press, one organizational undo. A held key auto-repeats, and each repeat
                    // popped another entry, so a slightly long press restored several deleted notes
                    // or moves at once. Text undo in the editor keeps the normal repeat.
                    bool orgFirst = _lastActionWasOrg && _actionUndo.Count > 0;
                    bool editorOwns = !orgFirst && Editor.IsKeyboardFocusWithin && Editor.CanUndo;
                    if (e.IsRepeat && !editorOwns) { e.Handled = true; break; }
                    if (orgFirst) { PerformActionUndo(); e.Handled = true; break; }
                    if (editorOwns) break;   // fall through to the RichTextBox
                    if (PerformActionUndo()) e.Handled = true;
                    break;
                // Ctrl+D: cycle sidebar row density (moved off F10 when the calculator took it).
                case Key.D when ctrl && !shift:
                    Density_Click(this, new RoutedEventArgs());   // Density.cs
                    e.Handled = true;
                    break;
                // Ctrl+G: new top-level group; files the selected notes into it (Groups.cs).
                case Key.G when ctrl && !shift:
                    NewGroupShortcut();
                    e.Handled = true;
                    break;
                // Ctrl+T: Manage tags (moved off F7 when SketchPad took it; tags beat the
                // theme picker for the bare key). Ctrl+1-9 still toggle individual tags.
                case Key.T when ctrl && !shift:
                    if (NoteStore.IsOpen) OpenTagsDialog();   // Tags.cs (needs a db, not a note)
                    e.Handled = true;
                    break;
                // Ctrl+Shift+D (also F7): open the modeless SketchPad companion window (Editor.cs).
                case Key.D when ctrl && shift:
                    OpenSketchPad();
                    e.Handled = true;
                    break;
                // Ctrl+K: insert / edit a hyperlink on the selection (Links.cs).
                case Key.K when ctrl && !shift:
                    LinkShortcut();
                    e.Handled = true;
                    break;
                // Ctrl+1..9: toggle the Nth defined tag on the open note (Tags.cs).
                case >= Key.D1 and <= Key.D9 when ctrl && !shift:
                    ToggleTagByIndex(e.Key - Key.D1);
                    e.Handled = true;
                    break;
                case >= Key.NumPad1 and <= Key.NumPad9 when ctrl && !shift:
                    ToggleTagByIndex(e.Key - Key.NumPad1);
                    e.Handled = true;
                    break;
                case Key.Delete when NotesList.IsKeyboardFocusWithin && NotesList.SelectedItems?.Count > 0:
                    DeleteNotesWithConfirm([.. NotesList.SelectedItems.Cast<Note>()]);   // Notes.cs
                    e.Handled = true;
                    break;
                case Key.Escape:
                    e.Handled = HandleEscape();
                    break;
            }
        }

        // ---- Overlay show/hide (mutually exclusive with About, like KillerPDF) ----

        // The "?" rail button (same as F1).
        private void ShortcutHelp_Click(object sender, RoutedEventArgs e) => ToggleShortcutsOverlay();

        private void ToggleShortcutsOverlay()
        {
            if (_overlayFocus.ActiveOverlay == ShortcutsOverlay) { HideShortcutsOverlay(); return; }
            if (AboutOverlay.Visibility == Visibility.Visible) FadeOverlayOut(AboutOverlay);
            ApplyPersistedShortcutView();   // KeyboardMap.cs (LIST or KEYBOARD, remembered)
            _overlayFocus.Open(RootGrid, ShortcutsOverlay, OverlayOpener());
            FadeOverlayIn(ShortcutsOverlay);
            FocusKeyboardOverlay();
        }

        private void HideShortcutsOverlay()
        {
            if (ShortcutsOverlay.Visibility == Visibility.Visible) FadeOverlayOut(ShortcutsOverlay);
        }

        private void FocusKeyboardOverlay()
        {
            if (_overlayFocus.ActiveOverlay == ShortcutsOverlay && ShortcutListHost.Visibility == Visibility.Visible)
            {
                // Straight into the search box: typing finds an action, Down goes to the rows.
                ShortcutSearchBox.Focus();
                return;
            }
            if (_overlayFocus.ActiveOverlay == ShortcutsOverlay)
            {
                if (_ksSwitch?.Visibility == Visibility.Visible) _ksKeyboardChoice!.Focus();
                else KsViewListBtn.Focus();
            }
            else if (_overlayFocus.ActiveOverlay == AboutOverlay) AboutCloseButton.Focus();
            else if (_overlayFocus.ActiveOverlay == FontsOverlay) FontHeaderCombo.Focus();
        }

        private void FocusAfterOverlay(IInputElement? previous)
        {
            if (OverlayFocusScope.CanRestore(previous))
            {
                Keyboard.Focus(previous);
                if (Keyboard.FocusedElement == previous) return;
            }
            if (_previewViewer?.IsVisible == true) _previewViewer.Focus();
            else if (Editor.IsVisible) Editor.Focus();
            else NotesList.Focus();
        }

        private bool HandleKeyboardOverlay(KeyEventArgs e)
        {
            var overlay = _overlayFocus.ActiveOverlay;
            if (overlay == null) return false;
            var modifiers = Keyboard.Modifiers;
            if (modifiers == ModifierKeys.None && e.Key is Key.F1 or Key.F12 or Key.Escape)
            {
                if (!e.IsRepeat)
                {
                    if (e.Key == Key.Escape || e.Key == Key.F1 && overlay == ShortcutsOverlay ||
                        e.Key == Key.F12 && overlay == AboutOverlay) FadeOverlayOut(overlay);
                    else if (e.Key == Key.F1) { FadeOverlayOut(overlay); ToggleShortcutsOverlay(); }
                    else { FadeOverlayOut(overlay); ShowAboutOverlay(); }
                }
                e.Handled = true;
            }
            else if (overlay == ShortcutsOverlay && modifiers == (ModifierKeys.Control | ModifierKeys.Shift) &&
                e.Key is Key.F1 or Key.F2)
            {
                HandleActionShortcut(e);
                FocusKeyboardOverlay();
            }
            else if (overlay == AboutOverlay && modifiers == ModifierKeys.Control && e.Key == Key.F1)
                HandleActionShortcut(e);
            else if (overlay == FontsOverlay && modifiers == ModifierKeys.Control && e.Key == Key.F12)
                HandleActionShortcut(e);
            else if (modifiers == ModifierKeys.Shift && e.Key == Key.F12)
            {
                if (!e.IsRepeat) _about.OpenReleaseNotes();
                e.Handled = true;
            }
            else if (overlay == ShortcutsOverlay && HandleShortcutSearchKey(e)) { }   // ShortcutSearch.cs
            else if (!_overlayFocus.Contains(Keyboard.FocusedElement as DependencyObject))
            {
                FocusKeyboardOverlay();
                e.Handled = true;
            }
            else if (overlay != FontsOverlay && !OverlayFocusScope.IsNavigationKey(e.Key, modifiers)) e.Handled = true;
            return true;
        }

        private void ShortcutOverlay_Click(object sender, MouseButtonEventArgs e) => HideShortcutsOverlay();
        private void ShortcutCard_Click(object sender, MouseButtonEventArgs e) => e.Handled = true;
        private void ShortcutClose_Click(object sender, RoutedEventArgs e) => HideShortcutsOverlay();

        // Handle the wheel at the overlay viewer itself. This keeps the shortcuts list scrolling
        // even when the pointer is over a generated row or the keyboard view rather than over the
        // scrollbar gutter.
        private void ShortcutScroller_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (sender is not ScrollViewer viewer || viewer.ScrollableHeight <= 0) return;
            viewer.ScrollToVerticalOffset(viewer.VerticalOffset - e.Delta);
            e.Handled = true;
        }

        // Esc: close whichever overlay is up; otherwise clear an active search.
        // Returns false when nothing consumed it, so the key still reaches the editor.
        private bool HandleEscape()
        {
            if (TableSizePopup is { IsOpen: true })
            {
                TableSizePopup.IsOpen = false;
                TableBtn.Focus();
                return true;
            }
            if (_kalcOpen) { CloseKalc(); return true; }   // Killculator.cs
            if (FontsOverlay.Visibility == Visibility.Visible) { HideFontsOverlay(); return true; }   // Fonts.cs
            if (ShortcutsOverlay.Visibility == Visibility.Visible) { HideShortcutsOverlay(); return true; }
            if (AboutOverlay.Visibility == Visibility.Visible) { FadeOverlayOut(AboutOverlay); return true; }
            // BEFORE the SearchBox branch, and it has to stay there. Both boxes can hold text at
            // once, and if the sidebar's came first then Esc with the find bar open would clear
            // the cross-note search and leave the find bar sitting there.
            if (_findOpen) { CloseFindBar(); return true; }   // FindBar.cs
            if (_sidebarReplaceOpen) { SidebarReplace_Click(this, new RoutedEventArgs()); return true; }
            if (OutlineList.IsKeyboardFocusWithin) { FocusEditorFromOutline(); return true; }
            if (SearchBox.IsKeyboardFocusWithin || SearchBox.Text is { Length: > 0 })
            {
                SearchBox.Text = "";
                Editor.Focus();
                return true;
            }
            // LAST, so Esc never leaves fullscreen while it still has a panel or a box to clear -
            // the window resizing under an open find bar is not what that press asked for. Esc is
            // the second way out that every fullscreen has, on top of F11 itself.
            if (_fullscreen) { LeaveFullscreen(); return true; }   // Chrome.cs
            return false;
        }
    }
}
