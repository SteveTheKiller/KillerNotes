using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using KillerFamily.Sync;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>The app's name, the search, the notes and the icon rail on the inner edge.</summary>
    internal sealed class SidePanel : Surface
    {
        internal const double RailWidth = 50;
        // The Killer icons are all about as large in their box. 98SE's line icons each leave another part of theirs empty, and with these all are drawn as large as the gear.
        private bool IsLined => K.P.Theme == "98SE";
        private double RailIcon => IsLined ? 40 : 39;
        private double BooksIcon => IsLined ? 44 : 41;
        private double Arrow => IsLined ? 50 : 39;
        private const double HeadHeight = 52, Apart = 60, Together = 46, UnderArrow = 12;

        private readonly AppView _app;
        private readonly ObservableCollection<Shown> _rows = [];
        private readonly DispatcherTimer _typed;
        private ScrollViewer? _scroll;
        private TextBox? _search;
        private TextBlock? _count;
        private Tap? _sign;
        private SyncBrief? _signed;   // what it shows
        private Grid? _all;
        private Tap? _about, _lock, _calculator;
        private StackPanel? _rail;
        private double _nameWidth;   // of the icon and the name in full size
        private string _searched = "";   // what the list was last made for

        /// <summary>A row and everything it shows, so that only rows that look different are made again.</summary>
        private sealed record Shown(ListRow Row, string Look);

        internal SidePanel(AppView app)
        {
            _app = app;
            _typed = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            _typed.Tick += (_, _) => { _typed.Stop(); Refresh(); };
        }

        private Kit K => _app.Kit;
        private Words W => _app.Kit.W;

        internal string Search => _search?.Text?.Trim() ?? "";
        internal string Count => _count?.Text ?? "";
        private string Sort => _app.Settings["SidebarSort"] ?? "created-desc";
        private int Density => _app.Settings.Number("SidebarDensity", 0);

        internal void Build()
        {
            string search = _searched = _search?.Text ?? "";
            Background = K.Ground("BackgroundBrush");
            BorderBrush = K.P.Flat("PaneBorderBrush");
            BorderThickness = new(0, 0, 1, 0);   // not a raised piece's edges: only the dark one would show, which nobody sees on black
            Cover(K.P);
            Cut.SetIsOn(this, K.P.Theme != "98SE");
            // What the camera takes at the side, the list, and the rail.
            _all = new Grid { ColumnDefinitions = new("0,*," + RailWidth.ToString(CultureInfo.InvariantCulture)), RowDefinitions = new("52,Auto,Auto,*,Auto") };

            // The name has the line at the top to itself, so that it keeps its full size. Only on a very narrow screen it gets
            // smaller, never cut off.
            var full = K.Brand(48, 20, 9);
            full.Measure(Size.Infinity);
            _nameWidth = full.DesiredSize.Width;
            var brand = new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Child = full };
            var about = _about = K.Button(brand, W["TT_About"], () => _app.Show(new AboutPage(_app)));
            (about.HorizontalAlignment, about.HorizontalContentAlignment) = (HorizontalAlignment.Left, HorizontalAlignment.Left);
            about.Padding = new(2, 0);
            Grid.SetColumnSpan(about, 2);
            _all.Children.Add(about);
            var close = K.IconButton("left", W.Name("TT_CollapseSidebar"), () => _app.ClosePanel(), Arrow);
            (close.VerticalAlignment, close.Margin) = (VerticalAlignment.Top, new(0, 3, 0, 0));
            Put(close, 0, 1);

            _search = K.Box(W.Name("SearchPlaceholder"));
            _search.Text = search;
            AutomationProperties.SetName(_search, W.Name("SearchPlaceholder"));
            TextInputOptions.SetReturnKeyType(_search, TextInputReturnKeyType.Search);
            // This comes a moment after the change, and after changes the app makes itself too. Reading the
            // notes then would be in the way of a database that is just being opened or given a password.
            _search.TextChanged += (_, _) =>
            {
                if ((_search.Text ?? "") == _searched) return;
                _typed.Stop();
                _typed.Start();
            };
            var filter = K.IconButton("filter", W["TT_SearchFilters"], ChooseFilter, 18, 44);
            var field = K.Field(_search, before: K.Icon("search", 17, "DimTextBrush"), after: filter, height: 44);
            field.Margin = new(12, 2, 0, 8);
            Put(field, 1, 0);

            var plus = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children = { K.Icon("plus", 15, K.OnPrimary), K.Text(W["Card_NewNote"], 17, K.OnPrimary, TextWrapping.NoWrap) } };
            // On a narrow phone long words get smaller, as a long name on a card does.
            var create = K.Button(new Viewbox { StretchDirection = StretchDirection.DownOnly, Margin = new(8, 0), Child = plus }, W["Card_NewNote"], () => _app.NewNote(), 44);
            var more = K.IconButton("down", W["TT_NewMenu"], ChooseNew, 12, 42, K.OnPrimary);
            foreach (var part in new[] { create, more }) K.MakePrimary(part);
            create.HorizontalAlignment = HorizontalAlignment.Stretch;
            more.Margin = new(Cut.GetIsOn(this) ? 6 : 1, 0, 0, 0);
            bool down = !Sort.EndsWith("asc", StringComparison.Ordinal);
            var order = new StackPanel { Orientation = Orientation.Horizontal, Children = { K.Icon(Sort.StartsWith("title", StringComparison.Ordinal) ? "letter" : Sort == "custom" ? "custom" : "clock", 20) } };
            if (Sort != "custom") order.Children.Add(K.Icon(down ? "arrowdown" : "arrowup", 14));
            var sort = K.Button(order, W["Phone_Sort"], ChooseSort);
            sort.Margin = new(8, 0, 0, 0);
            var tools = new Grid { ColumnDefinitions = new("*,Auto,Auto"), Height = 44, Margin = new(12, 0, 0, 8), IsVisible = !NoteStore.IsReadOnly, Children = { create, more, sort } };
            Grid.SetColumn(more, 1);
            Grid.SetColumn(sort, 2);
            Put(tools, 2, 0);

            var list = new ItemsControl
            {
                ItemsSource = _rows,
                ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()),
                ItemTemplate = new FuncDataTemplate<Shown>((shown, _) => shown == null ? null : Draw(shown.Row)),
            };
            _rows.Clear();
            // The list cuts off what reaches past it, so a cut row has its room inside.
            double inside = Cut.GetIsOn(this) ? 4 : 0;
            list.Margin = new(inside, 0, 0, 0);
            _scroll = new Scroller(list) { Margin = new(12 - inside, 0, 0, 0), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Put(_scroll, 3, 0);

            _count = K.Text("", 12.5, "DimTextBrush", TextWrapping.NoWrap);
            _count.Margin = new(12, 6, 0, 8);
            _sign = K.IconButton("sync", W["Sync_UpToDate"], () => SyncingPage.Show(_app), 17, 44, "DimTextBrush");
            _sign.Margin = new(0, -7);   // more for the finger, and the line stays as high as it is
            DockPanel.SetDock(_sign, Dock.Right);
            Put(new DockPanel { Children = { _sign, _count } }, 4, 0);
            ShowSync();

            var rail = _rail = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            foreach (var (icon, name, action) in new (string Icon, string, Action)[]
            {
                ("books", W["TT_Databases"], () => _app.Show(new DatabasesPage(_app))),
                ("lock", W["TT_Lock"], () => _app.Show(new PasswordPage(_app))),   // open or closed: Refresh
                ("calculator", W.Name("TT_CalcRail"), () => OverNote(_app.Note.ToggleCalculator)),
                ("sketch", W.Name("TT_SketchRail"), () => OverNote(() => _app.Note.OpenSketchPad())),
                ("microphone", W["Dict_Title"], () => OverNote(_app.Note.OpenDictation)),
                ("search", W.Name("TT_FindRail"), () => OnNote(_app.Note.OpenFind)),
                ("list-details", W.Name("TT_Outline"), () => OnNote(() => Sheets.Outline(_app))),
                ("language", W["TT_Language"], () => Sheets.Language(_app)),
                ("theme", W["TT_Theme"], () => Dialogs.Theme(_app)),
                ("settings", W["Settings_Title"], () => _app.Show(new SettingsPage(_app))),
            }.Where(entry => entry.Icon != "microphone" || _app.Host.Sound != null))
            {
                var tool = K.IconButton(icon, name, action, icon == "books" ? BooksIcon : RailIcon, Together);
                if (icon == "lock") _lock = tool;
                if (icon == "calculator") _calculator = tool;
                rail.Children.Add(tool);
            }
            ShowCalculator();
            // The room above it keeps the uppermost icon as far from the arrow as from the next one, also where the rail scrolls.
            Put(new Scroller(rail) { Fades = true, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, UnderArrow, 0, 0) }, 1, 1, 4);
            // These touch each other or an edge, and nothing of them reaches past it.
            foreach (var edge in new Control[] { close, filter, _sign, rail }) Cut.SetInset(edge, new(3));
            Cut.SetInset(about, new(4));

            Child = _all;
            Place();
            Refresh();
        }

        private void Put(Control control, int row, int column, int rows = 1)
        {
            Grid.SetRow(control, row);
            Grid.SetColumn(control, column + 1);
            Grid.SetRowSpan(control, rows);
            _all!.Children.Add(control);
        }

        internal void Place()
        {
            if (_all == null) return;
            // In full screen the line goes up beside the camera, but only where the arrow and the whole name in full size
            // fit there. Otherwise it stays below.
            double end = Width - 1 - RailWidth, top = _app.HeadTop;
            if (_app.Hole is { } hole && hole.Left < end + RailWidth && (hole.Right > end || hole.Left < Start(top, HeadHeight) + _nameWidth + 8)) top = _app.Safe.Top;
            double high = HeadHeight;
            Padding = new(0, top, 0, _app.Safe.Bottom);
            _all.RowDefinitions[0].Height = new(high);
            _all.ColumnDefinitions[0].Width = new(_app.Safe.Left);
            _about!.Margin = new(Start(top, high), 0, 6, 0);
            // At the very top of the screen the name keeps clear of the round corner.
            double Start(double from, double height) => _app.StartBeside(0, from + height) + (from < 8 ? 20 : 10);
            // The buttons grow and not the gaps, so that a finger never lands between two of them.
            var tools = _rail!.Children;
            double tall = tools.Count * Apart + UnderArrow + high + top + _app.Safe.Bottom <= _app.Room ? Apart : Together;
            foreach (var tool in tools) tool.MinHeight = tall;
        }

        private void OnNote(Action action)
        {
            if (_app.Note.Current != null) OverNote(action);
        }

        private void OverNote(Action action)
        {
            if (!_app.IsWide) _app.ClosePanel();
            action();
        }

        // ---- The list ----

        internal void Clear()
        {
            _typed.Stop();
            _rows.Clear();
            _searched = "";
            if (_search != null) _search.Text = "";
            if (_count != null) _count.Text = "";
        }

        /// <summary>Reads the notes again. Rows that look the same stay, and with them the scroll place.</summary>
        internal void Refresh()
        {
            if (!NoteStore.IsOpen || _all == null) return;
            _searched = _search?.Text ?? "";
            if (_lock != null) _lock.Content = K.Icon(NoteStore.HasPassword ? "lock" : "unlock", RailIcon);
            List<ListRow> rows;
            try { rows = NoteList.Rows(Search, Sort, _app.Settings.Is("TrashCollapsed", true), _app.Settings["SubgroupsOnTop"] != "0"); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { _app.Host.Log(ex); return; }
            _tags = NoteStore.ListTags().GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Color, StringComparer.OrdinalIgnoreCase);
            var next = rows.Select(r => new Shown(r, Look(r))).ToList();
            int start = 0, end = 0;
            while (start < next.Count && start < _rows.Count && next[start].Look == _rows[start].Look) start++;
            while (end < next.Count - start && end < _rows.Count - start && next[^(end + 1)].Look == _rows[^(end + 1)].Look) end++;
            for (int i = _rows.Count - end - 1; i >= start + (next.Count - end - start); i--) _rows.RemoveAt(i);
            for (int i = start; i < next.Count - end; i++)
                if (i < _rows.Count - end) _rows[i] = next[i]; else _rows.Insert(i, next[i]);
            int live = rows.OfType<NoteRow>().Count(r => !r.Note.IsDeleted), all = Search.Length > 0 ? live : NoteStore.List<NoteRecord>().Count;
            _count!.Text = all == 1 ? W["Card_OneNote"] : W.Of("St_NotesCount", all);
        }

        /// <summary>Another note is open now.</summary>
        internal void Mark() => Refresh();

        /// <summary>The calculator's icon has the selection's color while it is open.</summary>
        internal void ShowCalculator()
        {
            if (_calculator != null) K.ShowOpen(_calculator, "calculator", RailIcon, _app.Note.IsCalculatorOpen);
        }

        /// <summary>The small sign beside the number of notes, as in the title bar of the desktop app. Nothing for a database that doesn't sync.</summary>
        internal void ShowSync()
        {
            if (_sign == null) return;
            var brief = SyncBrief.Of(_app.Sync, W.Whole);
            _sign.IsVisible = brief != null;
            if (brief == null || AutomationProperties.GetName(_sign) == brief.Text && _signed == brief) return;
            _signed = brief;
            _sign.Content = brief.Tone == SyncTone.Asks ? K.Icon("warn", 18, "WarnBrush", K.P.Flat("WarnBrush")) : K.Icon("sync", 17, "DimTextBrush");
            ((Control)_sign.Content).Opacity = brief.Tone == SyncTone.Waits ? 0.45 : 1;
            AutomationProperties.SetName(_sign, brief.Text);
        }

        private Dictionary<string, string> _tags = [];

        private string Look(ListRow row) => string.Join("", row.Bars) + "" + row switch
        {
            GroupRow g => $"g{g.Path}{g.Count}{g.Collapsed}",
            TrashRow t => $"t{t.Count}{t.Collapsed}",
            NoteRow { Note: var n } => $"n{n.Id}{n.Title}{n.Snippet}{Date(n)}{n.Tags}{string.Join(",", NoteStore.SplitTags(n.Tags).Select(t => _tags.GetValueOrDefault(t)))}{n.TitleColor}{n.Pinned}{n.IsDeleted}{n.Format}{n.Id == _app.Note.Current?.Id}",
            _ => "",
        };

        internal static string Date(NoteRecord note) => note.Modified.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

        private Control Draw(ListRow row)
        {
            Control content = row switch { GroupRow g => DrawGroup(g), TrashRow t => DrawTrash(t), NoteRow n => DrawNote(n.Note), _ => new Panel() };
            if (row.Bars.Count == 0) return content;
            var line = new DockPanel();
            foreach (string color in row.Bars)
            {
                var bar = new Rectangle { Width = 4, Margin = new(0, 0, 6, 0), Fill = Own(color, "TreeLineBrush") };
                DockPanel.SetDock(bar, Dock.Left);
                line.Children.Add(bar);
            }
            line.Children.Add(content);
            return line;
        }

        private IBrush Own(string color, string otherwise) => Color.TryParse(color, out var own) ? new SolidColorBrush(own) : K.P.Flat(otherwise);

        private Control DrawGroup(GroupRow group)
        {
            // The name gets all the room there is, and the count stays right behind it.
            var line = new DockPanel { HorizontalSpacing = 9 };
            var arrow = K.Icon(group.Collapsed ? "right" : "down", 12, "MutedTextBrush");
            DockPanel.SetDock(arrow, Dock.Left);
            line.Children.Add(arrow);
            // A group that only holds other groups has no number, as on the desktop.
            if (group.Count > 0)
            {
                var count = Number(group.Count);
                DockPanel.SetDock(count, Dock.Right);
                line.Children.Add(count);
            }
            var name = K.Text(group.Name, NameStroke.Has(K.P) ? 22.5 : 20, wrap: TextWrapping.NoWrap);
            if (NameStroke.Has(K.P))
            {
                // Larger than a note's, and clear of the number after it.
                var stroke = NameStroke.Under(name, "group " + group.Path, K.P, group.Color, "BackgroundBrush", 30);
                stroke.Margin = new(0, 0, 8, 0);
                line.Children.Add(stroke);
            }
            else
            {
                name.Foreground = Own(group.Color, "TextBrush");
                line.Children.Add(name);
            }
            var row = new HoldTap(_app, K.Button(line, group.Count > 0 ? $"{group.Name}, {group.Count}" : group.Name, () =>
            {
                NoteStore.SetGroupCollapsed(group.Path, !group.Collapsed);
                Refresh();
            }, 40), () => Sheets.Group(_app, group));
            row.Tap.HorizontalContentAlignment = HorizontalAlignment.Left;
            row.Tap.Padding = new(2, 0);
            row.Margin = Between(default);
            AutomationProperties.SetItemStatus(row.Tap, W[group.Collapsed ? "Phone_Collapsed" : "Phone_Expanded"]);
            return row;
        }

        private Border Number(int count) => new()
        {
            Child = K.Text(count.ToString(CultureInfo.InvariantCulture), 12, "MutedTextBrush"), Background = K.Veil(0.12), CornerRadius = K.Round(9),
            Padding = new(7, 1), VerticalAlignment = VerticalAlignment.Center,
        };

        private Control DrawTrash(TrashRow trash)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, Children = { K.Icon(trash.Collapsed ? "right" : "down", 12, "MutedTextBrush"), K.Icon("trash", 17, "MutedTextBrush"), K.Text(W["Trash"], 16, "MutedTextBrush"), Number(trash.Count) } };
            var row = new HoldTap(_app, K.Button(line, $"{W["Trash"]}, {trash.Count}", () =>
            {
                _app.Settings.Set("TrashCollapsed", !trash.Collapsed);
                Refresh();
            }, 44), () => _app.Watch(Sheets.EmptyTrash(_app)));
            row.Tap.HorizontalContentAlignment = HorizontalAlignment.Left;
            row.Tap.Padding = new(2, 0);
            row.Margin = Between(new(0, 8, 0, 0));
            return row;
        }

        /// <summary>The room around a row of the list. A cut one reaches up to 4 past its place, and never into the next.</summary>
        private Thickness Between(Thickness flat) => Cut.GetIsOn(this) ? new(0, Math.Max(3, flat.Top), 4, 3) : flat;

        private Control DrawNote(NoteRecord note)
        {
            bool open = note.Id == _app.Note.Current?.Id;
            string title = note.Title.Length > 0 ? note.Title : W["Untitled"];
            var words = new StackPanel { Spacing = 1 };
            var name = K.Text(title, 16, wrap: TextWrapping.NoWrap);
            name.Foreground = open ? Color.TryParse(note.TitleColor, out var own) ? new SolidColorBrush(K.P.Readable(own, "SelectionBg")) : K.P.Flat("SelectionFg")
                : note.IsDeleted ? K.P.Flat("MutedTextBrush") : Own(note.TitleColor, "TextBrush");
            Control titleLine = name;
            // A title stands on a stroke in its color or in gray, and one nobody has typed yet only in a color. In the trash both are faint.
            if (NameStroke.Has(K.P) && (note.TitleColor.Length > 0 || title != W["Untitled"]))
            {
                titleLine = NameStroke.Under(name, "note " + note.Id, K.P, note.TitleColor, open ? "SelectionBg" : "BackgroundBrush");
                if (note.IsDeleted) titleLine.Opacity = 0.55;
            }
            if (note.Pinned)
            {
                var pin = K.Icon("pin", 13, open ? "SelectionFg" : "PrimaryBrush");
                DockPanel.SetDock(pin, Dock.Right);
                words.Children.Add(new DockPanel { HorizontalSpacing = titleLine == name ? 0 : 6, Children = { pin, titleLine } });
            }
            else words.Children.Add(titleLine);
            if (Density < 2)
            {
                if (note.Snippet.Length > 0 && Density == 0) words.Children.Add(Line(note.Snippet, 13, "MutedTextBrush", 0.91));
                words.Children.Add(Line(W.InOrder(Date(note)), 12, "DimTextBrush", 0.78));
            }
            // On the filled row of the open note these are its one text color, a little fainter than the title.
            TextBlock Line(string text, double size, string color, double onFill)
            {
                var line = K.Text(text, size, open ? "SelectionFg" : color, TextWrapping.NoWrap);
                if (open) line.Opacity = onFill;
                return line;
            }
            var tags = NoteStore.SplitTags(note.Tags);
            if (tags.Length > 0 && Density == 0)
            {
                var chips = new WrapPanel { Margin = new(0, 2, 0, 0) };
                foreach (string tag in tags) chips.Children.Add(Chip(tag));
                words.Children.Add(chips);
            }
            var tap = K.Button(words, $"{title}, {W.Of("Card_Edited", Date(note))}", () => _app.ShowNote(note.Id));
            AutomationProperties.SetItemStatus(tap, string.Join(", ", new[] { open ? W["Db_FlagActive"] : null, note.Pinned ? W["TT_PinBadge"] : null, note.IsDeleted ? W["Trash"] : null }.OfType<string>()));
            tap.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            tap.Padding = Density == 2 ? new(8, 4) : new(8, 7);
            bool cut = Cut.GetIsOn(this);
            tap.BorderThickness = new(1);
            tap.BorderBrush = open && !cut ? K.P["PrimaryBrush"] : Brushes.Transparent;
            if (open) tap.Colors(K.P["SelectionBg"], cut ? K.Pressed(K.P["SelectionBg"]) : K.Pressed(K.P.Color("SelectionBg")));
            else tap.Colors(null, K.P.Flat("RowHoverBrush"));
            return new HoldTap(_app, tap, () => Sheets.Note(_app, note)) { Margin = Between(new(0, 1, 2, 1)) };
        }

        internal Border Chip(string tag)
        {
            var color = Color.TryParse(_tags.GetValueOrDefault(tag), out var own) ? own : K.P.Color("PrimaryBrush");
            return new Border
            {
                Child = new TextBlock { Text = tag, FontSize = 11.5, Foreground = new SolidColorBrush(Palette.On(color)) },
                Background = new SolidColorBrush(color), CornerRadius = K.Round(3), Padding = new(6, 1), Margin = new(0, 0, 4, 2),
            };
        }

        // ---- What the buttons above the list offer ----

        private void ChooseSort()
        {
            string sort = Sort;
            void Set(string to) { _app.Settings["SidebarSort"] = to; Build(); }
            Dialogs.List(_app, W["Phone_Sort"],
            [
                (W["St_SortNewest"], "clock", sort == "created-desc", () => Set("created-desc")),
                (W["St_SortOldest"], "clock", sort == "created-asc", () => Set("created-asc")),
                (W["St_SortAZ"], "letter",sort == "title-asc", () => Set("title-asc")),
                (W["St_SortZA"], "letter",sort == "title-desc", () => Set("title-desc")),
                (W["Sort_Custom"], "custom", sort == "custom", () => Set("custom")),
            ]);
        }

        private void ChooseNew() => Dialogs.List(_app, W["TT_NewMenu"],
        [
            (W["Card_NewNote"], "plus", false, () => _app.NewNote()),
            (W["Ctx_NewMarkdownNote"], "markdown",false, () => _app.NewNote(NoteRecord.FormatMarkdown)),
            (W["Ctx_NewGroup"], "group", false, () => _app.Watch(Sheets.NewGroup(_app, ""))),
        ]);

        private void ChooseFilter()
        {
            var tags = NoteStore.ListTags();
            if (tags.Count == 0) { _app.Toast(W["Phone_NoTags"]); return; }
            string Term(string tag) => "tag:" + (tag.Contains(' ') ? "\"" + tag + "\"" : tag);
            // Between spaces, as the name of one tag can be how that of another begins.
            Regex Whole(string tag) => new(@"(?<!\S)" + Regex.Escape(Term(tag)) + @"(?:\s|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            Dialogs.List(_app, W["TT_TagChip"], tags.Select(t => (t.Name, (string?)"tag", Whole(t.Name).IsMatch(Search), (Action)(() =>
            {
                var whole = Whole(t.Name);
                _search!.Text = whole.IsMatch(Search) ? whole.Replace(Search, "").Trim() : (Search + " " + Term(t.Name)).Trim();
            }))));
        }

        internal void Find(string text)
        {
            if (_search != null) _search.Text = text;
            _typed.Stop();
            Refresh();
        }
    }

    /// <summary>A button that does something else when a finger rests on it, or on a right click.</summary>
    internal sealed class HoldTap : Panel
    {
        private bool _held;

        internal HoldTap(AppView app, Tap tap, Action held)
        {
            Tap = tap;
            tap.HorizontalAlignment = HorizontalAlignment.Stretch;
            Children.Add(tap);
            void Hold()
            {
                if (_held) return;
                _held = true;
                held();
                // It shows what the menu is about for as long as the menu is there.
                if (app.Front is not { } menu) return;
                tap.IsMarked = true;
                menu.DetachedFromVisualTree += (_, _) => tap.IsMarked = false;
            }
            AddHandler(PointerPressedEvent, (_, _) => _held = false, RoutingStrategies.Tunnel, true);
            AddHandler(InputElement.HoldingEvent, (_, e) => { if (e.HoldingState == HoldingState.Started) Hold(); });
            ContextRequested += (_, e) => { e.Handled = true; Hold(); };
            // The finger going up after a hold is not a tap.
            tap.AddHandler(PointerReleasedEvent, (_, e) => { if (_held) { e.Handled = true; e.Pointer.Capture(null); } }, RoutingStrategies.Tunnel, true);
        }

        internal Tap Tap { get; }
    }
}
