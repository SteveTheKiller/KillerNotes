using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerFamily.Accessibility;
using KillerFamily.Sync;

// The sync window: turning sync on, the code for another device, the recovery code, how it stands, and removing a device. What
// comes after what is in Sync/SyncDesk.cs, which has no controls. This file has only the controls, so it stays the same in every
// app that syncs. It's built in code because its pages come and go.
//
// ---- Wiring it up -------------------------------------------------------------------------
//   1. The app has the shared Sync folder, a SyncHost for the open file, and every key of SyncSentences.Keys, SyncDesk.Keys,
//      SyncDialog.Keys and SyncSheet.Keys in its language files.
//   2. new SyncDialog(owner, host, desk, app).ShowDialog(). The window ends the desk when it closes.
//   3. SyncSign.Show on a title bar button, whenever SyncHost.Changed says something. It comes from any thread.
//   4. SyncMeans.TakesOffers and SyncDesk.NewFile, once the app can make a new, empty calendar or notepad and open it while this
//      window stays. Then a device that's paired already can be asked to take another one, without a code.
//   5. A Linux app also needs Linux/Kit/Compat/Printing.cs.
// ============================================================
namespace KillerNotes.Controls
{
    /// <summary>What the sync window has to know from its app.</summary>
    internal sealed class SyncDialogApp
    {
        internal SyncDialogApp(SyncWriter writer) => Writer = InOrder(writer);
        /// <summary>
        /// Names, times and sizes with English letters in an Arabic or Hebrew text. Without this "Laptop (2)" stands there with one of
        /// its brackets at the wrong end, and "1:34 AM" as "AM 1:34".
        /// </summary>
        internal static SyncWriter InOrder(SyncWriter by) => new SyncWriter(by.Text, (day, time) => Turned ? Services.BidiText.Date(by.Date(day, time))! : by.Date(day, time), bytes => Turned ? Services.BidiText.LeftToRight(by.Size(bytes))! : by.Size(bytes)) { Name = InOrder };
        /// <summary>A name that reads the other way than the app does. Any other stays as it is, because the marks are in the text for whoever reads or looks for it.</summary>
        internal static string InOrder(string name) => Services.BidiText.ReadsRightToLeft(name) is { } its && its != Turned ? Services.BidiText.Isolate(name)! : name;
        private static bool Turned => Services.LayoutDirection.Current == FlowDirection.RightToLeft;
        /// <summary>For an app that still gives the name. It isn't needed, because the window takes the open file's.</summary>
        internal SyncDialogApp(string title, SyncWriter writer) : this(writer) { }
        internal SyncWriter Writer { get; }
        /// <summary>Gets a newer version of the app.</summary>
        internal Action Update { get; set; } = () => { };
        /// <summary>If it has no password: why that matters, and a button that asks for one. Null if it has one.</summary>
        internal Func<(string Why, string Button, Action Ask)?> Unprotected { get; set; } = () => null;
        /// <summary>Other places that have to do with it, such as the backups. The window closes before one opens.</summary>
        internal IReadOnlyList<(string Button, Action Open)> Places { get; set; } = Array.Empty<(string, Action)>();
    }

    /// <summary>The small sign in the title bar: whether it syncs, and whether somebody has to look.</summary>
    internal static class SyncSign
    {
        /// <param name="locked">What to say if so many things have arrived while it's locked. The number stands for {0}.</param>
        internal static void Show(Button sign, SyncHost host, SyncWriter by, string locked)
        {
            var now = host.Say(); var line = now.Headline; int? arrived = host.IsOpen ? null : host.Arrived;
            sign.Visibility = host.IsOpen || arrived != null ? Visibility.Visible : Visibility.Collapsed;
            bool asks = host.IsOpen && now.Tone == SyncTone.Asks;
            // Sync is E895 and Warning is E7BA, in the title bar's own color, because amber is hard to see on a light one. Without
            // sync the sign stays there, a little back, because that's where it's turned on. Only the glyph, or 98SE's bar would
            // show through the button.
            if (sign.Content is not Glyph glyph) sign.Content = glyph = new Glyph();
            glyph.Text = ((char)(asks ? 0xE7BA : 0xE895)).ToString();
            glyph.Opacity = host.IsOpen && line.Key == SyncDialog.Off ? 0.55 : 1;
            string says = arrived is { } count ? string.Format(locked, count) : now.Sign(SyncDialogApp.InOrder(by));
            sign.ToolTip = SyncDialog.Text("Title") + "\n" + says;
            System.Windows.Automation.AutomationProperties.SetName(sign, SyncDialog.Text("Title") + ". " + SyncDialog.Spoken(says).Replace("\n", " "));
        }
    }

    internal sealed class SyncDialog : Window
    {
        internal const string Off = "Str_Sync_Off";

        /// <summary>Every text that only this window has, and how many things go into it.</summary>
        internal static IReadOnlyDictionary<string, int> Keys { get; } = new (string Key, int With)[]
        {
            ("Title", 0), ("Busy", 0), ("Back", 0), ("NotNow", 0), ("Next", 0),
            ("OffHead", 0), ("OffText", 0), ("OnlyRights", 0), ("DeviceName", 0), ("TurnOn", 0), ("EnterCode", 0),
            ("InviteHead", 0), ("InviteText", 1), ("Until", 1), ("NewInvite", 0), ("GuestHead", 1), ("GuestText", 0), ("Adding", 1),
            ("Known", 0), ("KnownFrom", 1), ("OfferHead", 1), ("OfferFrom", 2), ("OfferText", 0),
            ("CodeHead", 0), ("CodeText", 0), ("CodeNew", 0), ("CodeMayCount", 0), ("KeysGone", 0), ("CodeSaved", 0), ("Print", 0), ("Printed", 0), ("NoPrinter", 0), ("Copied", 0), ("Stored", 0), ("SheetFile", 0), ("NotDone", 1),
            ("Devices", 0), ("ThisDevice", 0), ("Leaving", 0), ("RemoveDevice", 0), ("AddDevice", 0), ("NewCode", 0), ("TurnOff", 0),
            ("ActDecide", 0), ("ActPutBack", 0), ("ActKeep", 0), ("ActShow", 0), ("ActStop", 0), ("ActAgain", 0),
            ("EnterText", 0), ("CodeLabel", 0), ("CardHead", 1), ("CardItems", 2), ("CardText", 0), ("Join", 0),
            ("JoinHead", 0), ("JoinThem", 0), ("JoinText", 0), ("BackupHead", 0), ("Same", 1), ("OnlyHere", 1), ("OnlyThere", 1), ("Different", 1), ("WhatsInSync", 0), ("WhatsInSyncText", 0), ("ThisBackup", 0), ("ThisBackupText", 0),
            ("VanishedHead", 0), ("DeleteToo", 0), ("BringBack", 0), ("RemoveHead", 1), ("RemoveText", 0), ("RemoveAlso", 1), ("LockOut", 0),
            ("NewCodeText", 0), ("HaveCode", 0), ("TurnOffHead", 0), ("TurnOffText", 0), ("EndCopy", 0), ("EndCopyText", 0),
            // Only for a folder.
            ("WayGoes", 0), ("WayIs", 0), ("WayServer", 1), ("WayFolder", 0), ("FolderText", 0), ("FolderNoPassword", 0), ("FolderLabel", 0), ("FolderIs", 1), ("InviteFolder", 0), ("OfferFolder", 1), ("RemoveFolder", 0), ("TurnOffFolder", 0), ("SheetFolder", 1),
            ("MineHead", 0), ("MineText", 0), ("ActChoose", 0), ("ActRefill", 0), ("ListsHead", 0), ("ListsText", 0), ("ListRemoved", 2), ("ListAdded", 2), ("ListCode", 1), ("ByCode", 0), ("ListUse", 0), ("ListNotMine", 0),
        }.ToDictionary(k => "Str_Sync_" + k.Key, k => k.With, StringComparer.Ordinal);

        private static string Word(string key) => Application.Current?.TryFindResource(key) as string ?? key;
        internal static string Text(string key, params object[] with) => with.Length == 0 ? Word("Str_Sync_" + key) : string.Format(Word("Str_Sync_" + key), with.Select(w => w is string name ? SyncDialogApp.InOrder(name) : w).ToArray());
        /// <summary>For a screen reader, which reads the words in the order they're in.</summary>
        internal static string Spoken(string text) => text.Replace("\u200E", "").Replace("\u200F", "");

        private readonly SyncHost _host; private readonly SyncDesk _desk; private readonly SyncDialogApp _app;
        private readonly DispatcherTimer _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        private readonly StackPanel _body = new StackPanel(), _page = new StackPanel(); private readonly Grid _foot = new Grid { Margin = new Thickness(8, 0, 8, 8) };
        private readonly StackPanel _says = new StackPanel(); private readonly Glyph _mark = new Glyph(); private readonly TextBlock _spoken = Words("", 12);
        private readonly ContentControl _card = new ContentControl { Opacity = 0 };
        /// <summary>The same for every page. It is the least at which no page's buttons go on in a second row, in any language.</summary>
        private const double Wide = 392;
        private SyncPage? _shown; private Action _refresh = () => { }, _escape = () => { }; private FrameworkElement? _first; private bool _wasBusy, _ended; private (string Text, SyncTone Tone)? _own;

        internal SyncDialog(Window? owner, SyncHost host, SyncDesk desk, SyncDialogApp app)
        {
            _host = host; _desk = desk; _app = app;
            Title = Text("Title"); SizeToContent = SizeToContent.WidthAndHeight; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display); TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
            Owner = owner; WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            System.Windows.Automation.AutomationProperties.SetAutomationId(this, "SyncDialog");

            var caption = new DialogTitleBar { Subtitle = Text("Title") }; caption.CloseRequested += (_, _) => Close();
            LiveText.Announce(_spoken); _says.Children.Add(Marked(_mark, _spoken)); _says.Margin = new Thickness(0, 0, 0, 8);
            _body.Margin = new Thickness(8); _body.Children.Add(_says); _body.Children.Add(_page);
            // The card and not the window, because the shadow around it isn't the same in every theme.
            var inside = new Grid { Width = Wide }; foreach (var height in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) inside.RowDefinitions.Add(new RowDefinition { Height = height });
            // Many devices or a small screen: the page scrolls, and the buttons stay.
            var scrolls = new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, MaxHeight = Math.Max(240, SystemParameters.WorkArea.Height / Math.Max(1, KillerFamily.Windowing.DialogScale.Of(owner)) - 140) };
            // At 125% a page that fits can still be a fraction of a pixel too tall, and an automatic bar would take its width then.
            _body.SizeChanged += (_, e) => scrolls.VerticalScrollBarVisibility = e.NewSize.Height + 16 > scrolls.MaxHeight + 1 ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
            Grid.SetRow(scrolls, 1); Grid.SetRow(_foot, 2); inside.Children.Add(caption); inside.Children.Add(scrolls); inside.Children.Add(_foot);
            _card.SetResourceReference(StyleProperty, "DialogCard"); _card.Content = inside; Content = _card;

            Loaded += (_, _) => { Anim.FadeIn(_card); _clock.Start(); }; _clock.Tick += (_, _) => _ = _desk.Tick();
            KeyDown += (_, e) => { if (e.Key != Key.Escape || e.Handled) return; e.Handled = true; if (_desk.IsBusy) Close(); else _escape(); };
            // Taller and lower pages stay in the middle, and a taller one keeps its title bar below the top of the window behind it.
            SizeChanged += (_, e) =>
            {
                if (!IsLoaded || !e.HeightChanged || e.PreviousSize.Height <= 0) return;
                double to = Top - Math.Round((e.NewSize.Height - e.PreviousSize.Height) / 2 * Pixels);
                Top = to < Top && Owner is { WindowState: WindowState.Normal } behind ? Math.Max(to, Math.Min(Top, behind.Top)) : to;
            };
            _desk.Changed += Show; _host.Changed += Heard; Closed += (_, _) => End();
            Closing += (_, e) => { if (e.Cancel || !Anim.FadeOutAndClose(this, ref _leaving)) return; e.Cancel = true; _card.IsHitTestVisible = false; };
            Show();
            KillerFamily.Windowing.DialogScale.Apply(this);
        }

        private bool _leaving;

        /// <summary>Closes this window, and then opens what comes after it. Closing takes as long as the fade.</summary>
        private void CloseThen(Action next)
        {
            Close();
            if (_ended) next(); else Closed += (_, _) => Dispatcher.BeginInvoke(next, DispatcherPriority.Input);
        }

        /// <summary>What <see cref="Window.Top"/> counts for each unit of a height. On Linux it's in the screen's own pixels.</summary>
#if NET48 || WINDOWS
        private static double Pixels => 1;
#else
        private double Pixels => VisualTreeHelper.GetDpi(this).DpiScaleY;
#endif

        /// <summary>From any thread. What somebody does with a calendar or notepad right now, such as giving it a password, closes and opens it, so this comes after that.</summary>
        private void Heard() => Dispatcher.BeginInvoke(new Action(() => { if (_ended) return; if (_host.IsOpen) _desk.Look(); else Close(); }), DispatcherPriority.Background);
        private void End() { if (_ended) return; _ended = true; _clock.Stop(); _desk.Changed -= Show; _host.Changed -= Heard; _desk.Dispose(); }

        // ---- the page that's shown ----

        private new void Show()
        {
            if (_ended) return;
            bool isNew = _shown != _desk.Page;
            if (isNew)
            {
                _shown = _desk.Page; if (_shown is not (SyncPage.Enter or SyncPage.Mine)) _code = ""; _own = null; _page.Children.Clear(); _foot.Children.Clear(); _refresh = () => { }; _escape = _desk.Back; _first = null;
                switch (_desk.Page)
                {
                    case SyncPage.Off: OffPage(); break;
                    case SyncPage.Invite: InvitePage(); break;
                    case SyncPage.Guest: GuestPage(); break;
                    case SyncPage.Adding: Head(Text("Adding", _desk.Guest ?? "")); Foot(BackButton()); break;
                    case SyncPage.Code: CodePage(); break;
                    case SyncPage.Status: StatusPage(); break;
                    case SyncPage.Enter: EnterPage(); break;
                    case SyncPage.Card: CardPage(); break;
                    case SyncPage.Asking: Head(Word("Str_Sync_Asking")); Foot(Push(Word("Str_Btn_Cancel"), _desk.Back)); break;
                    case SyncPage.Decide: DecidePage(); break;
                    case SyncPage.Vanished: VanishedPage(); break;
                    case SyncPage.Remove: RemovePage(); break;
                    case SyncPage.NewCode: NewCodePage(); break;
                    case SyncPage.TurnOff: TurnOffPage(); break;
                    case SyncPage.Offered: OfferedPage(); break;
                    case SyncPage.Mine: MinePage(); break;
                    case SyncPage.Lists: ListsPage(); break;
                }
            }
            if (_desk.Message != null || _desk.IsBusy) _own = null;
            _refresh(); Says();
            // Nothing can be pressed while something is being done, and the keyboard comes back to where it was needed.
            _page.IsEnabled = _foot.IsEnabled = !_desk.IsBusy;
            if (isNew || _wasBusy && !_desk.IsBusy) Dispatcher.BeginInvoke(new Action(() => { if (!_ended && !_desk.IsBusy) _first?.Focus(); }), DispatcherPriority.Input);
            _wasBusy = _desk.IsBusy;
        }

        private void Says()
        {
            (string Text, SyncTone Tone)? line = _desk.Message is { } m ? (m.Say(_app.Writer), m.Tone) : _desk.IsBusy ? (Text("Busy"), SyncTone.Waits) : _own;
            _says.Visibility = line == null ? Visibility.Collapsed : Visibility.Visible; if (line is not { } says) return;
            Mark(_mark, says.Tone); _spoken.Text = says.Text;
        }
        private void Tell(string text, SyncTone tone = SyncTone.Fine) { _own = (text, tone); Says(); }

        // ---- the pages ----

        private void OffPage()
        {
            _escape = Close; var why = new StackPanel(); Head(Text("OffHead")); Add(why); var on = new StackPanel(); var open = new StackPanel(); Action ready = () => { }; if (!_desk.TakesFolders) Add(Lines(Text("OffText"))); else { Choice(on, true, () => ready()); on.Children.Add(open); }
            if (_host.Means.OnlyRights) on.Children.Add(Words(Text("OnlyRights"), top: 8)); on.Children.Add(Label(Text("DeviceName"))); var name = Name(); on.Children.Add(name); Add(on);
            Button enter = Push(Text("EnterCode"), () => _desk.Open(SyncPage.Enter)), turn = Push(Text("TurnOn"), () => _desk.TurnOn(), true); Foot(enter, turn); string was = "", bare = "";
            ready = () =>
            {
                turn.IsEnabled = HasWay; var none = _wantsFolder ? _app.Unprotected() : null; if (bare == (none?.Button ?? "")) return; bare = none?.Button ?? ""; open.Children.Clear();
                if (none is { } no) open.Children.Add(Row(Words(Text("FolderNoPassword")), Push(no.Button, () => { no.Ask(); Show(); }), SyncTone.Asks, 8));
            };
            _refresh = () =>
            {
                ready(); var says = _desk.Sentences.Headline; if (was == says.Key) return; was = says.Key; why.Children.Clear(); bool off = says.Key == Off;
                if (!off) why.Children.Add(Row(Words(says.Say(_app.Writer)), Does(says), says.Tone));
                why.Margin = new Thickness(0, 0, 0, off ? 0 : 8);
                // It may be in sync, and only its keys can't be read. Then nothing here is turned on a second time. Nobody can tell
                // whether they'll ever come back, so whoever knows that they won't has a way in again.
                bool can = off || says.Act == SyncAct.Pair, closed = says.Act == SyncAct.TryAgain; if (closed) why.Children.Add(Lines(Text("KeysGone"), 8));
                on.Visibility = turn.Visibility = can ? Visibility.Visible : Visibility.Collapsed; enter.Visibility = can || closed ? Visibility.Visible : Visibility.Collapsed; if (can) _first ??= name;
            };
        }

        // ---- the server or a folder ----

        /// <summary>Somebody wants a folder, and maybe hasn't said yet which one. It stays from one page to the next, and so does the folder while they look at the server.</summary>
        private bool _wantsFolder; private string? _folder;
        private bool HasWay => !_wantsFolder || _desk.Folder != null;
        private void Choice(StackPanel to, bool says, Action changed)
        {
            to.Children.Add(Label(Text(says ? "WayGoes" : "WayIs"))); var all = new StackPanel(); to.Children.Add(all); _folder = _desk.Folder ?? _folder; _wantsFolder |= _desk.Folder != null;
            var folder = new StackPanel(); if (says) folder.Children.Add(Lines(Text("FolderText"))); var place = Place(_folder, path => { _desk.Folder = _folder = path; changed(); }); place.Margin = new Thickness(0, says ? 6 : 0, 0, 0); folder.Children.Add(place);
            One(false, Text("WayServer", SyncServer.Home.Host), says ? Lines(Text("OffText")) : null); One(true, Text("WayFolder"), folder);

            void One(bool isFolder, string name, FrameworkElement? about)
            {
                var pick = new RadioButton { Content = new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap, MaxWidth = Wide - 16 - 22 }, GroupName = "way", IsChecked = _wantsFolder == isFolder, FontSize = 12, Margin = new Thickness(0, 2, 0, 2) }; pick.SetResourceReference(ForegroundProperty, "TextBrush");
                System.Windows.Automation.AutomationProperties.SetName(pick, name); all.Children.Add(pick); void Look() { if (about != null) about.Visibility = pick.IsChecked == true ? Visibility.Visible : Visibility.Collapsed; }
                if (about != null) { about.Margin = new Thickness(22, 2, 0, 6); all.Children.Add(about); } Look();
                pick.Checked += (_, _) => { _wantsFolder = isFolder; _desk.Folder = isFolder ? _folder : null; Look(); changed(); }; pick.Unchecked += (_, _) => Look();
            }
        }
        /// <summary>A folder, and the button that looks for another one.</summary>
        private Grid Place(string? now, Action<string> chosen)
        {
            var box = Box(Text("FolderLabel")); box.IsReadOnly = true; box.MaxLength = 0; box.Text = now ?? ""; return Beside(box, Push(Word("Str_Btn_Browse"), () => { if (Pick(box.Text) is not { } path) return; box.Text = path; chosen(path); }));
        }
        private string? Pick(string? now)
        {
            var dialog = new FileDialog(FileDialogMode.Folder) { Title = Text("FolderLabel"), AcceptHighlightedFolder = true, InitialDirectory = now ?? "" }; return dialog.ShowDialog(this) == true && dialog.FileName is { Length: > 0 } path ? path : null;
        }
        /// <summary>A path is written from left to right, also in a text that isn't.</summary>
        private string InText(string path) => FlowDirection == FlowDirection.RightToLeft ? "\u200E" + path + "\u200E" : path;
        /// <summary>One more line for whoever syncs through a folder.</summary>
        private string With(string text, string key) => _desk.SyncsIn == null ? text : text + "\n" + Text(key);

        private void InvitePage()
        {
            Head(Text("InviteHead")); var known = new StackPanel(); Add(known); IReadOnlyList<SyncKnown>? had = null;
            var text = Lines(With(Text("InviteText", Text("EnterCode")), "InviteFolder")); Add(text); var place = new StackPanel { Margin = new Thickness(0, 8, 0, 0) }; Add(place);
            bool setup = _desk.Code != null; string now = ""; string? was = null; if (setup && _host.Means.OnlyRights) Add(Words(Text("OnlyRights"), top: 8));   // only now is it known for sure, because the keys are saved
            Button back = setup ? Push(Text("NotNow"), _desk.Back) : BackButton(), copy = Drawn("\uE8C8", Push(Word("Str_Ctx_Copy"), () => Copy(now))), again = Push(Text("NewInvite"), () => _desk.Invite(), true); Foot(back, copy, again); _first = back;
            _refresh = () =>
            {
                if (!_desk.IsBusy && had != _desk.Known) { had = _desk.Known; known.Children.Clear(); if (had.Count > 0) KnownList(known, had); }
                var code = _desk.Invitation?.Code; now = code?.ToString() ?? ""; copy.Visibility = code != null ? Visibility.Visible : Visibility.Collapsed; again.Visibility = code == null && !_desk.IsBusy ? Visibility.Visible : Visibility.Collapsed; if (again.Visibility == Visibility.Visible) _first = again;
                text.Visibility = code == null && !_desk.IsBusy ? Visibility.Collapsed : Visibility.Visible; if (was == now) return; was = now; place.Children.Clear(); if (code == null) return;
                place.Children.Add(Styled(_desk.LinkOf(code))); place.Children.Add(CodeText(now)); if (_desk.Until is { } until) place.Children.Add(Middle(Words(Text("Until", _app.Writer.Date(until, true)), brush: "MutedTextBrush", top: 4)));
            };
        }

        /// <summary>Devices from this person's other calendars or notepads. They need no code.</summary>
        private void KnownList(StackPanel place, IReadOnlyList<SyncKnown> all)
        {
            var list = new StackPanel { Margin = new Thickness(4) }; place.Children.Add(Label(Text("Known"), 4)); var pane = Pane(list); pane.Margin = new Thickness(0, 0, 0, 8); place.Children.Add(pane);
            foreach (var one in all) { var add = Push(Word("Str_Btn_Add"), () => _desk.Offer(one)); System.Windows.Automation.AutomationProperties.SetName(add, Word("Str_Btn_Add") + ", " + one.Name + ", " + one.From); list.Children.Add(Named(one.Name, Text("KnownFrom", one.From), add)); }
        }

        private void OfferedPage()
        {
            if (_desk.Offered is not { } offer) { Foot(BackButton()); return; }
            Head(Text("OfferHead", offer.Title)); Add(Words(Text("OfferFrom", offer.Device, offer.Items))); var add = Push(Word("Str_Btn_Add"), () => _desk.Take(), true);
            if (offer.Way != SyncWay.Folder) { Add(Lines(Text("OfferText"), 8)); Add(Words(Text("CardText"), top: 8)); }
            // The other device knows its folder under a path of its own, so only this person can say where it is here.
            else { Add(Lines(Text("OfferFolder", offer.Device), 8)); Add(Label(Text("FolderLabel"))); Add(Place(_desk.Folder, path => { _desk.Folder = path; add.IsEnabled = true; })); add.IsEnabled = _desk.Folder != null; }
            Foot(Push(Text("NotNow"), _desk.Back), Push(Word("Str_Btn_No"), () => _desk.Refuse()), add);
        }

        private void GuestPage() { Head(Text("GuestHead", _desk.Guest ?? "")); Add(Lines(Text("GuestText"))); Foot(Push(Word("Str_Btn_No"), () => _desk.SayNo()), Push(Word("Str_Btn_Add"), () => _desk.LetIn(), true)); }

        private void CodePage()
        {
            if (_desk.Code is not { } code) { Foot(BackButton()); return; }
            Head(Text("CodeHead")); Add(Lines(Text("CodeText"))); var counts = Words("", top: 8); Add(counts);
            _refresh = () => { counts.Text = _desk.IsNewCode ? Text("CodeNew") : _desk.MayCount ? Text("CodeMayCount") : ""; counts.Visibility = counts.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; };
            var place = new StackPanel { Margin = new Thickness(0, 8, 0, 0) }; Add(place); place.Children.Add(Styled(_desk.LinkOf(code))); place.Children.Add(CodeText(code.ToString()));
            Button print = null!; print = Drawn("\uE749", Push(Text("Print"), () => Print(Sheet(code), print)));
            place.Children.Add(Middle(Tools(print, Drawn("\uE74E", Push(Word("Str_Btn_Save"), () => Store(Sheet(code)))), Drawn("\uE8C8", Push(Word("Str_Ctx_Copy"), () => Copy(code.ToString()))))));
            Foot(Push(Text("NotNow"), _desk.Back), Push(Text("CodeSaved"), () => _desk.Saved(), true)); _first = print;
        }
        private SyncSheet Sheet(SyncCode code) => new SyncSheet(code, Services.AppInfo.DisplayName, _desk.Title, _app.Writer.Date(DateTime.Now, false), Word, _desk.SyncsIn is { } folder ? InText(folder) : null);

        private void StatusPage()
        {
            _escape = Close; var lines = new StackPanel(); Add(lines); var devices = new StackPanel { Margin = new Thickness(4) }; var list = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            list.Children.Add(Label(Text("Devices"), 0)); list.Children.Add(Pane(devices)); Add(list);
            Button add = Push(Text("AddDevice"), () => _desk.Invite()), code = Push(Text("NewCode"), () => _desk.Open(SyncPage.NewCode)), off = Push(Text("TurnOff"), () => _desk.Open(SyncPage.TurnOff));
            var tools = Tools(add, code); Add(tools);
            var close = Push(Word("Str_Sys_Close"), Close, true); Foot(new[] { off }.Concat(_app.Places.Select(p => Push(p.Button, () => CloseThen(p.Open)))).Concat(new[] { close }).ToArray()); _first = close; string was = "";
            _refresh = () =>
            {
                var says = _desk.Sentences; var status = _desk.Status; bool can = _desk.CanChange;
                var all = new[] { says.Headline }.Concat(says.More).Select(l => (Line: l, Words: l.Say(_app.Writer))).ToArray(); var those = status is { State: not SyncState.Removed } ? status.Devices : Array.Empty<SyncDevice>();
                // Only if something is different, or whatever has the keyboard would lose it every time.
                string now = string.Join("\n", all.Select(l => l.Words)) + "\n" + can + string.Concat(those.Select(d => $"\n{d.Id} {d.Name} {d.Leaving} {(d.IsMe ? "" : SyncSentences.About(d).Say(_app.Writer))}"));
                // One that came with a yes has no password yet, whatever the others here have.
                var bare = _desk.IsNew ? _app.Unprotected() : null; bool rights = _host.Means.OnlyRights && _host.Loop != null; string? folder = _desk.SyncsIn; now += "\n" + bare?.Why + rights + "\n" + folder; if (was == now) return; was = now;
                lines.Children.Clear(); foreach (var (line, words) in all) lines.Children.Add(line == says.Headline ? Row(Words(words), Does(line), line.Tone) : Row(Words(words, brush: line.Tone == SyncTone.Fine ? "MutedTextBrush" : "TextBrush"), Does(line), line.Tone, 4, mark: line.Tone == SyncTone.Asks));
                if (folder != null) lines.Children.Add(Row(Words(Text("FolderIs", InText(folder)), brush: "MutedTextBrush"), Push(Word("Str_Btn_Browse"), () => { if (Pick(folder) is { } to) _ = _desk.Move(to); }), SyncTone.Fine, 4, mark: false));
                if (bare is { } open) lines.Children.Add(Row(Words(open.Why), Push(open.Button, () => { open.Ask(); Show(); }), SyncTone.Asks, 4));
                if (rights) lines.Children.Add(Row(Words(Text("OnlyRights"), brush: "MutedTextBrush"), null, SyncTone.Fine, 4, mark: false));
                devices.Children.Clear(); foreach (var device in those) devices.Children.Add(Device(device, can)); list.Visibility = those.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                tools.Visibility = can ? Visibility.Visible : Visibility.Collapsed; if (!close.IsFocused) _first = close;
            };
        }

        private UIElement Device(SyncDevice device, bool can)
        {
            string more = device.Leaving ? Text("Leaving") : device.IsMe ? Text("ThisDevice") : SyncSentences.About(device).Say(_app.Writer);
            Button? remove = null; if (can && !device.IsMe && !device.Leaving) { remove = Push(Text("RemoveDevice"), () => _desk.Remove(device)); System.Windows.Automation.AutomationProperties.SetName(remove, Text("RemoveDevice") + ", " + device.Name); }
            return Named(device.Name, more, remove);
        }
        /// <summary>A device in a list, with one line about it.</summary>
        private static Grid Named(string device, string more, Button? button)
        {
            var name = Words(SyncDialogApp.InOrder(device)); name.TextTrimming = TextTrimming.CharacterEllipsis; name.TextWrapping = TextWrapping.NoWrap;
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(name); words.Children.Add(Words(more, 11, "MutedTextBrush"));
            var row = Beside(words, button); row.Margin = new Thickness(6, 4, 4, 4); return row;
        }

        private void EnterPage()
        {
            var code = CodeBox(Text("CodeLabel")); code.Text = _code; _code = "";
            Head(Text("EnterCode")); Add(Lines(Text("EnterText"))); var next = NextButton(() => _ = _desk.Enter(_code = code.Text ?? "")); if (_desk.TakesFolders) { var way = new StackPanel(); Add(way); Choice(way, false, () => next.IsEnabled = HasWay); next.IsEnabled = HasWay; }
            Add(Label(Text("CodeLabel"))); Add(code); Add(Label(Text("DeviceName"))); Add(Name()); Foot(BackButton(), next); _first = code;
        }
        /// <summary>What somebody has typed, in case they come back because of the folder.</summary>
        private string _code = "";

        /// <summary>What the folder says about whose devices these are. An old copy of one has an old list, and only a person can see that.</summary>
        private void MinePage()
        {
            Head(Text("MineHead")); Add(Lines(Text("MineText"))); var list = new StackPanel { Margin = new Thickness(4) }; var pane = Pane(list); pane.Margin = new Thickness(0, 8, 0, 0); Add(pane);
            foreach (string device in _desk.Mine) { var name = Words(SyncDialogApp.InOrder(device)); name.Margin = new Thickness(6, 4, 4, 4); list.Children.Add(name); }
            var back = BackButton(); Foot(back, Push(Text("Join"), () => _desk.JoinMine(), true)); _first = back;
        }

        private void ListsPage()
        {
            Head(Text("ListsHead")); Add(Lines(Text("ListsText"))); var all = new StackPanel(); Add(all); Add(Words(Text("ListNotMine"), top: 8)); var back = BackButton(); Foot(back); _first = back; string was = "";
            _refresh = () =>
            {
                var lists = (_desk.Status?.Branches ?? Array.Empty<SyncBranch>()).Select(b => (List: b, Words: About(b))).ToArray(); string now = string.Join("\n\n", lists.Select(l => l.Words)); if (was == now) return; was = now; all.Children.Clear();
                foreach (var (list, words) in lists)
                {
                    var use = Push(Text("ListUse"), () => _desk.Choose(list)); System.Windows.Automation.AutomationProperties.SetName(use, Text("ListUse") + ", " + Spoken(words).Replace("\n", ", "));
                    var row = Beside(Words(words), use); row.Margin = new Thickness(10, 8, 8, 8); var pane = Pane(row); pane.Margin = new Thickness(0, 8, 0, 0); all.Children.Add(pane);
                }
            };
            static string About(SyncBranch list)
            {
                string by = list.By ?? Text("ByCode"); var all = list.Removed.Select(d => Text("ListRemoved", by, d)).Concat(list.Added.Select(d => Text("ListAdded", by, d))).ToArray();
                return all.Length > 0 ? string.Join("\n", all) : Text("ListCode", by);   // neither, so it's about the recovery code
            }
        }

        private void CardPage()
        {
            if (_desk.Card is not { } card) { Foot(BackButton()); return; }
            Head(Text("CardHead", card.Device)); Add(Words(Text("CardItems", card.Name, card.Items))); Add(Words(Text("CardText"), top: 8));
            var open = new StackPanel(); Add(open); Foot(BackButton(), Push(Text("Join"), () => _desk.Join(), true));
            _refresh = () => { open.Children.Clear(); if (_app.Unprotected() is not { } bare) return; open.Children.Add(Row(Words(bare.Why), Push(bare.Button, () => { bare.Ask(); Show(); }), SyncTone.Asks, 8)); };
        }

        private void DecidePage()
        {
            if (_desk.Status?.Question is not { } asks) { Foot(BackButton()); return; }
            bool joins = asks.Asks == SyncAsks.Joining; Head(Text(joins ? "JoinHead" : "BackupHead")); Add(Words(Word(joins ? "Str_Sync_Joining" : "Str_Sync_Backup"))); var numbers = new StackPanel { Margin = new Thickness(10, 6, 10, 6) }; var pane = Pane(numbers); pane.Margin = new Thickness(0, 8, 0, 8); Add(pane); string was = "";
            if (joins) { Add(Lines(Text("JoinText"))); Foot(BackButton(), Push(Text("JoinThem"), () => _desk.Decide(SyncChoice.Join), true)); }
            else
            {
                Add(Beside(Words(Text("WhatsInSyncText")), Push(Text("WhatsInSync"), () => _desk.Decide(SyncChoice.WhatsInSync)))); var other = Beside(Lines(Text("ThisBackupText")), Push(Text("ThisBackup"), () => _desk.Decide(SyncChoice.ThisBackup))); other.Margin = new Thickness(0, 8, 0, 0); Add(other);
                Foot(BackButton());
            }
            _refresh = () =>
            {
                if (_desk.Status?.Question is not { } q) return; string now = $"{q.Same} {q.OnlyHere} {q.OnlyThere} {q.Different}"; if (was == now) return; was = now;
                numbers.Children.Clear(); foreach (var (key, count) in new[] { ("Same", q.Same), ("OnlyHere", q.OnlyHere), ("OnlyThere", q.OnlyThere), ("Different", q.Different) }) numbers.Children.Add(Words(Text(key, count)));
            };
        }

        private void VanishedPage()
        {
            // The answer that deletes is red and alone on the left, and the two that don't are together on the right.
            Head(Text("VanishedHead")); var text = Words(""); Add(text); Add(Tools(Push(Text("DeleteToo"), () => { _ = _desk.Answer(true); }, deletes: true))); Foot(null, BackButton(), Push(Text("BringBack"), () => _desk.Answer(false), true));
            _refresh = () => { if (_desk.Sentences is var says && new[] { says.Headline }.Concat(says.More).FirstOrDefault(l => l.Act == SyncAct.Answer) is { } line) text.Text = line.Say(_app.Writer); };
        }

        private void RemovePage()
        {
            Head(Text("RemoveHead", _desk.Leaving?.Name ?? "")); Add(Lines(With(Text("RemoveText"), "RemoveFolder"))); if (_desk.Leaving?.Also is { Count: > 0 } also) Add(Words(Text("RemoveAlso", string.Join(", ", also)), top: 8)); var back = BackButton(); Foot(back, Push(Text("LockOut"), () => _desk.Remove(), true)); _first = back;
        }

        private void NewCodePage()
        {
            Head(Text("NewCode")); Add(Lines(Text("NewCodeText"))); Add(Label(Text("HaveCode"))); var old = CodeBox(Text("HaveCode")); Add(old); Foot(BackButton(), NextButton(() => _desk.MakeCode(old.Text ?? ""))); _first = old;
        }

        private void TurnOffPage()
        {
            Head(Text("TurnOffHead")); Add(Lines(With(Text("TurnOffText"), "TurnOffFolder"))); if (_desk.SyncsIn != null) { var no = BackButton(); Foot(no, Push(Text("TurnOff"), () => _desk.TurnOff(), true)); _first = no; return; }
            var too = new CheckBox { Content = Words(Text("EndCopy")), Margin = new Thickness(0, 8, 0, 0) }; too.SetResourceReference(StyleProperty, "ThemeCheck"); too.SetResourceReference(ForegroundProperty, "TextBrush"); Add(too);
            var more = new StackPanel { Visibility = Visibility.Collapsed }; more.Children.Add(Lines(Text("EndCopyText"), 4)); more.Children.Add(Label(Text("HaveCode"))); var code = CodeBox(Text("HaveCode")); more.Children.Add(code); Add(more);
            // Not Click, because a screen reader changes the box without one.
            too.Checked += (_, _) => more.Visibility = Visibility.Visible; too.Unchecked += (_, _) => more.Visibility = Visibility.Collapsed;
            var back = BackButton(); Foot(back, Push(Text("TurnOff"), () => _desk.TurnOff(too.IsChecked == true, too.IsChecked == true ? code.Text ?? "" : ""), true)); _first = back;
        }

        // ---- what they're made of ----

        private static TextBlock Words(string text, double size = 12, string brush = "TextBrush", double top = 0)
        {
            var words = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0), VerticalAlignment = VerticalAlignment.Center }; words.SetResourceReference(TextBlock.ForegroundProperty, brush); return words;
        }
        /// <summary>One fact stays a line. Several are a list, drawn like the What's New card's (Shell/WhatsNew.cs).</summary>
        private static FrameworkElement Lines(string text, double top = 0)
        {
            var all = text.Split('\n'); if (all.Length == 1) return Words(text, top: top);
            var list = new StackPanel { Margin = new Thickness(0, top, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < all.Length; i++)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, i == all.Length - 1 ? 0 : 5) }; row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) }); row.ColumnDefinitions.Add(new ColumnDefinition());
                var dot = Words("\u2022", brush: "PrimaryBrush"); dot.VerticalAlignment = VerticalAlignment.Top; var words = Words(all[i]); Grid.SetColumn(words, 1); row.Children.Add(dot); row.Children.Add(words); list.Children.Add(row);
            }
            return list;
        }
        private static TextBlock Label(string text, double top = 8) { var label = Words(text, 11, "DimTextBrush", top); label.Margin = new Thickness(0, top, 0, 4); return label; }
        private void Add(UIElement part) => _page.Children.Add(part);
        private void Head(string text)
        {
            // In Killer Sans, as on the phone. 98SE keeps its own heading font.
            var head = Words(text, 18); if (Services.ThemeManager.Current == Services.Theme.SE98) head.SetResourceReference(TextBlock.FontFamilyProperty, "HeadingFont"); else head.FontFamily = Services.ThemeManager.KillerSansUiStack;
            TextOptions.SetTextFormattingMode(head, TextFormattingMode.Ideal); head.Margin = new Thickness(0, 0, 0, 4); Add(head);
        }

        private static Button Push(string text, Action run, bool main = false, bool deletes = false)
        {
            var button = new Button { Content = text, MinWidth = 80, Padding = new Thickness(14, 2, 14, 2), FontSize = 12, IsDefault = main };
            if (deletes) KillerFamily.Theming.DangerButton.Paint(button); else button.SetResourceReference(StyleProperty, main ? "PrimaryButton" : "SurfaceButton");
            button.SetResourceReference(HeightProperty, "DialogButtonHeight");
            System.Windows.Automation.AutomationProperties.SetName(button, text); button.Click += (_, _) => run(); return button;
        }
        private static Button Push(string text, Func<Task> run, bool main = false) => Push(text, () => { _ = run(); }, main);
        /// <summary>The same button with an icon before its word, or after it. <paramref name="mirrored"/> takes its place in a right-to-left language.</summary>
        private static Button Drawn(string icon, Button button, string? mirrored = null, bool after = false)
        {
            var both = new StackPanel { Orientation = Orientation.Horizontal }; var word = new TextBlock { Text = $"{button.Content}",Margin = after ? new Thickness(0, 0, 7, 0) : new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var glyph = new Glyph { FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
#if NET48 || WINDOWS
            var style = new Style(typeof(Glyph)); style.Setters.Add(new Setter(TextBlock.TextProperty, icon));
            if (mirrored != null) { var turned = new Trigger { Property = FlowDirectionProperty, Value = FlowDirection.RightToLeft }; turned.Setters.Add(new Setter(TextBlock.TextProperty, mirrored)); style.Triggers.Add(turned); }
            glyph.Style = style;
#else
            void Point() => glyph.Text = mirrored != null && glyph.FlowDirection == FlowDirection.RightToLeft ? mirrored : icon;
            glyph.PropertyChanged += (_, e) => { if (e.Property == FrameworkElement.FlowDirectionProperty) Point(); }; Point();
#endif
            var picture = new KillerFamily.Controls.CutIcon { Size = 20, Child = glyph, VerticalAlignment = VerticalAlignment.Center };
            // The Killer icon is 8 wider than the font's and takes that from the empty room on its two sides, or three buttons need a second row in some languages.
            if (Application.Current?.TryFindResource("CutPaper") is true || Application.Current?.TryFindResource("OneColorIcons") is true) picture.Margin = after ? new Thickness(-3, 0, -5, 0) : new Thickness(-5, 0, -3, 0);
            foreach (var part in after ? new UIElement[] { word, picture } : new UIElement[] { picture, word }) both.Children.Add(part); button.Content = both; return button;
        }
        private Button BackButton() => Drawn("\uE72B", Push(Text("Back"), new Action(_desk.Back)), "\uE72A");
        private static Button NextButton(Action run) => Drawn("\uE72A", Push(Text("Next"), run, true), "\uE72B", after: true);

        /// <summary>The first one stands on the left if there are more, and nothing does where it's null. They go below each other where a language needs the room.</summary>
        private void Foot(params Button?[] buttons)
        {
            _foot.ColumnDefinitions.Clear(); _foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); _foot.ColumnDefinitions.Add(new ColumnDefinition());
            // Both sides are the same kind of row, or one stands a pixel lower than the other at 125%.
            WrapPanel Side(int column, HorizontalAlignment to) { var row = Wraps(); row.HorizontalAlignment = to; row.VerticalAlignment = VerticalAlignment.Bottom; row.Margin = new Thickness(0, -4, 0, 0); Grid.SetColumn(row, column); _foot.Children.Add(row); return row; }
            WrapPanel left = Side(0, HorizontalAlignment.Left), right = Side(1, HorizontalAlignment.Right);
            foreach (var button in buttons) { if (button == null) continue; bool goesLeft = buttons.Length > 1 && button == buttons[0]; button.VerticalAlignment = VerticalAlignment.Bottom; if (!goesLeft) button.Margin = new Thickness(8, 0, 0, 0); (goesLeft ? left : right).Children.Add(button); }
        }
        private static WrapPanel Tools(params Button[] buttons) { var row = Wraps(); row.Margin = new Thickness(0, 4, 0, 0); foreach (var button in buttons) { button.Margin = new Thickness(0, 0, 8, 0); button.VerticalAlignment = VerticalAlignment.Bottom; row.Children.Add(button); } return row; }
        /// <summary>Each line is 4 higher than a button. With a margin above it instead, a button of a fixed height loses its lower edge at 125%.</summary>
        private static WrapPanel Wraps() => new ButtonRow { ItemHeight = (Application.Current?.TryFindResource("DialogButtonHeight") as double? ?? 26) + 4 };
        /// <summary>Its own width is rounded to whole pixels, and so is each button's. At 125% the sum can come out a fraction wider, and the last button would go to a second row that nobody sees.</summary>
        private sealed class ButtonRow : WrapPanel
        {
            protected override Size ArrangeOverride(Size finalSize) { base.ArrangeOverride(new Size(finalSize.Width + 1, finalSize.Height)); return finalSize; }
        }
        private static T Middle<T>(T part) where T : FrameworkElement { part.HorizontalAlignment = HorizontalAlignment.Center; return part; }

        private static Grid Beside(UIElement words, Button? button)
        {
            var row = new Grid(); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); row.Children.Add(words);
            if (button != null) { button.Margin = new Thickness(8, 0, 0, 0); button.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(button, 1); row.Children.Add(button); } return row;
        }

        /// <summary>A sentence with its sign and what can be done about it.</summary>
        private static Grid Row(TextBlock words, Button? button, SyncTone tone, double top = 0, bool mark = true)
        {
            var glyph = new Glyph { Visibility = mark ? Visibility.Visible : Visibility.Hidden }; Mark(glyph, tone); var row = Beside(Marked(glyph, words), button); row.Margin = new Thickness(0, top, 0, 0); return row;
        }
        /// <summary>The sign stands beside the first line, however many there are.</summary>
        private static Grid Marked(Glyph glyph, TextBlock words)
        {
            var both = new Grid { VerticalAlignment = VerticalAlignment.Center }; both.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) }); both.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(words, 1); both.Children.Add(glyph); both.Children.Add(words);
            glyph.FontFamily = new FontFamily("Segoe MDL2 Assets"); glyph.FontSize = 14; glyph.VerticalAlignment = VerticalAlignment.Top; glyph.Margin = new Thickness(0, words.FontSize > 12 ? 3 : 1, 0, 0); return both;
        }
        /// <summary>CheckMark, Sync and Warning.</summary>
        private static void Mark(Glyph glyph, SyncTone tone) { glyph.Text = ((char)(tone == SyncTone.Fine ? 0xE73E : tone == SyncTone.Waits ? 0xE895 : 0xE7BA)).ToString(); glyph.SetResourceReference(TextBlock.ForegroundProperty, tone == SyncTone.Fine ? "OkBrush" : tone == SyncTone.Waits ? "MutedTextBrush" : "WarningAmber"); }

        private Button? Does(SyncLine line)
        {
            string? text = line.Act switch
            {
                SyncAct.None => null, SyncAct.Decide or SyncAct.Answer or SyncAct.Offer => Text("ActDecide"), SyncAct.Pair => _desk.Page == SyncPage.Off ? null : Text("EnterCode"), SyncAct.Update => Word("Str_Btn_Update"), SyncAct.PutCopyBack => Text("ActPutBack"),
                SyncAct.KeepCopy => Text("ActKeep"), SyncAct.SaveCode => Text("ActShow"), SyncAct.NewCode => Text("NewCode"), SyncAct.StopCode => Text("ActStop"), SyncAct.ChooseList => Text("ActChoose"), SyncAct.FillAgain => Text("ActRefill"), SyncAct.Forget => Word("Str_Btn_OK"), _ => Text("ActAgain"),
            };
            return text == null ? null : Push(text, () => { if (_desk.Act(line.Act)) return; CloseThen(_app.Update); });
        }

        /// <summary>The list as every pane is drawn: its shadow behind it, its grain under what lies on it, and the bevels.</summary>
        private static Grid Pane(UIElement inside)
        {
            var pane = new Grid(); KillerFamily.Theming.PaneColors.SetOn(pane, "Pane"); Border Layer(string? face, string? edge, object thickness, string corner = "ControlCornerRadius")
            {
                var layer = new Border(); if (face != null) layer.SetResourceReference(Border.BackgroundProperty, face); if (edge != null) layer.SetResourceReference(edge == "PaneBorderBrush" ? PaneEdge.LineProperty : Border.BorderBrushProperty, edge);
                if (thickness is double all) layer.BorderThickness = new Thickness(all); else layer.SetResourceReference(Border.BorderThicknessProperty, thickness); if (corner != "") layer.SetResourceReference(Border.CornerRadiusProperty, corner); pane.Children.Add(layer); return layer;
            }
            var shadow = Layer("PaneBrush", null, 0.0); shadow.IsHitTestVisible = false; shadow.SetResourceReference(EffectProperty, "PaneShadowEffect"); var grain = new Border { IsHitTestVisible = false }; grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush"); grain.SetResourceReference(OpacityProperty, "GrainOpacity");
            Layer("PaneBrush", "PaneBorderBrush", 1.0).Child = new Grid { Children = { grain, inside } };
            Layer(null, "PaneBevelDarkBrush", "BevelLightThickness", "").IsHitTestVisible = false; Layer(null, "PaneBevelLightBrush", "BevelDarkThickness", "").IsHitTestVisible = false;
            return pane;
        }

        private static TextBox Box(string name) { var box = new TextBox { FlowDirection = FlowDirection.LeftToRight, MaxLength = 200 }; box.SetResourceReference(StyleProperty, "DarkTextBox"); System.Windows.Automation.AutomationProperties.SetName(box, name); return box; }
        private new TextBox Name() { var box = Box(Text("DeviceName")); box.ClearValue(FlowDirectionProperty); box.SetResourceReference(FontFamilyProperty, "UiFont"); box.MaxLength = 100; box.Text = _desk.Device; box.TextChanged += (_, _) => _desk.Device = box.Text; return box; }

        /// <summary>The one for paper, black on white.</summary>
        private static FrameworkElement Picture(string text, double module = 5)
        {
            var (path, size) = SyncQr.Draw(text); var square = new Canvas { Width = size, Height = size }; square.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(path), Fill = Brushes.Black });
            return new Border { Background = Brushes.White, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Center, Child = new Viewbox { Width = size * module, Height = size * module, Child = square } };
        }
        /// <summary>The one for a screen: on a card in four strokes of the marker, with the app's icon where the code leaves room for it.</summary>
        private static FrameworkElement Styled(string text)
        {
            const int Side = 5, Card = SyncQr.StyledSize * Side; const double Icon = SyncQr.IconSize * Side - 2;
            var card = new Canvas { Width = Card, Height = Card, Margin = new Thickness(0, 12, 0, 12), FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Center };
            var frame = new System.Windows.Shapes.Path { Data = Geometry.Parse(SyncQr.Frame) }; frame.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "AccentFillBrush"); card.Children.Add(frame);
            var squares = new Canvas { Width = SyncQr.StyledSize, Height = SyncQr.StyledSize }; squares.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(SyncQr.Style(text)), Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(SyncQr.StyledInk)) });
            card.Children.Add(new Border { Background = Brushes.White, Child = new Viewbox { Width = Card, Height = Card, Child = squares } });
            var icon = new AppIcon { Width = Icon, Height = Icon };
            if (DialogChrome.SetTitleIcon(icon))
            {
                // The icon with the border it has in a title bar, small enough that its shadow stays off the code as well.
                AppMark.SetPlain(icon, true);
                var mark = new AppMark { Shows = AppMarkPart.Icon, Scale = AppMark.IconScale(Icon), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { icon } };
                var room = new Grid { Width = Icon, Height = Icon, Children = { mark } };
                Canvas.SetLeft(room, (Card - Icon) / 2); Canvas.SetTop(room, (Card - Icon) / 2); card.Children.Add(room);
            }
            return card;
        }
        /// <summary>In the app's own font S and 5 look nearly the same. On Linux the app puts an installed one in its place (Linux/Kit/CodeFont.cs).</summary>
        private static readonly FontFamily CodeFont = new FontFamily("Consolas, Courier New");
        private static TextBox CodeBox(string name) { var box = Box(name); box.FontFamily = CodeFont; return box; }
        private static TextBlock CodeText(string code) { var text = Middle(Words(code, 16, top: 8)); text.FlowDirection = FlowDirection.LeftToRight; text.TextAlignment = TextAlignment.Center; text.FontFamily = CodeFont; return text; }

        // ---- the code on the clipboard, in a file and on paper. It's never in a temporary file. ----

        /// <summary>Without a trace in the clipboard's history, and it doesn't go to other computers by itself.</summary>
        private async void Copy(string code)
        {
            try
            {
#if NET48 || WINDOWS
                var data = new DataObject(DataFormats.UnicodeText, code); foreach (string name in new[] { "ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" }) data.SetData(name, new MemoryStream(new byte[4]));
                System.Windows.Clipboard.SetDataObject(data, true); await Task.CompletedTask;
#else
                // Plasma's clipboard goes by this name. GNOME keeps no history.
                var item = new Avalonia.Input.DataTransferItem(); item.SetText(code); item.Set(Avalonia.Input.DataFormat.CreateBytesPlatformFormat("x-kde-passwordManagerHint"), Encoding.ASCII.GetBytes("secret"));
                var data = new Avalonia.Input.DataTransfer(); data.Add(item); if (Avalonia.Controls.TopLevel.GetTopLevel(this)?.Clipboard is { } board) await board.SetDataAsync(data);
#endif
                Tell(Text("Copied"));
            }
            // Another program can have the clipboard open just now.
            catch (Exception ex) when (ex is not OutOfMemoryException) { Tell(Text("NotDone", ex.Message), SyncTone.Asks); }
        }

        private void Store(SyncSheet sheet)
        {
            var dialog = new FileDialog(FileDialogMode.Save) { Title = sheet.Title, Filter = Text("SheetFile") + "|*.html", FileName = Services.AppInfo.DisplayName + ", " + sheet.Title + ".html", DefaultExt = ".html" };
            if (dialog.ShowDialog(this) != true) return;
            try { File.WriteAllText(dialog.FileName, sheet.ToHtml(System.Globalization.CultureInfo.CurrentUICulture.Name, FlowDirection == FlowDirection.RightToLeft), new UTF8Encoding(false)); Tell(Text("Stored")); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Tell(Text("NotDone", ex.Message), SyncTone.Asks); }
        }

        /// <summary>The sheet as it's printed, black on white.</summary>
        internal static FrameworkElement Paper(SyncSheet sheet, double width, double height, FlowDirection direction)
        {
            var all = new StackPanel { Margin = new Thickness(72) }; void Line(string text, double size, bool bold = false, double top = 8) => all.Children.Add(new TextBlock { Text = text, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Black, Margin = new Thickness(0, top, 0, 0) });
            Line(sheet.Title, 28, true, 0); Line(sheet.About, 15); var picture = Picture(sheet.Code); picture.Margin = new Thickness(0, 24, 0, 8); all.Children.Add(picture);
            var code = CodeText(sheet.Code); code.FontSize = 19; code.Foreground = Brushes.Black; code.Margin = new Thickness(0, 0, 0, 24); all.Children.Add(code); foreach (string text in sheet.Texts) Line(text, 15);
            var paper = new Border { Background = Brushes.White, Width = width, Height = height, Child = all, FlowDirection = direction }; paper.Measure(new Size(width, height)); paper.Arrange(new Rect(0, 0, width, height)); paper.UpdateLayout(); return paper;
        }

#if NET48 || WINDOWS
        private void Print(SyncSheet sheet, Button from)
        {
            try
            {
                var dialog = new PrintDialog(); if (dialog.ShowDialog() != true) return;
                // The list of a printer's jobs says only which app it was.
                dialog.PrintVisual(Paper(sheet, dialog.PrintableAreaWidth, dialog.PrintableAreaHeight, FlowDirection), Services.AppInfo.DisplayName); Tell(Text("Printed"));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Tell(Text("NotDone", ex.Message), SyncTone.Asks); }
        }
#else
        private ContextMenu? _printers;
        private async void Print(SyncSheet sheet, Button from)
        {
            try
            {
                var (all, first) = await Task.Run(() => { using var server = new System.Printing.LocalPrintServer(); return (server.GetPrintQueues([]).ToArray(), server.DefaultPrintQueue); });
                if (all.Length == 0) { Tell(Text("NoPrinter"), SyncTone.Asks); return; }
                // One printer is asked about too: with this page, somebody reads everything, so it never lies in a printer by surprise.
                // The button keeps its menu, or a second click would close the list and open it again.
                if (_printers?.PlacementTarget != from) { _printers = new ContextMenu { PlacementTarget = from }; FlyoutPlacement.CloseOnSecondClick(_printers, from); }
                var menu = _printers; menu.Items.Clear(); foreach (var queue in all.OrderBy(q => q != first)) { var one = new MenuItem { Header = queue.FullName }; one.Click += async (_, _) => await PrintOn(sheet, queue); menu.Items.Add(one); }
                menu.IsOpen = true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Tell(Text("NotDone", ex.Message), SyncTone.Asks); }
        }

        /// <summary>The page goes to CUPS from memory, drawn at 300 dots an inch.</summary>
        private async Task PrintOn(SyncSheet sheet, System.Printing.PrintQueue queue)
        {
            try
            {
                var ticket = await Task.Run(() => queue.DefaultPrintTicket); double width = ticket.PageMediaSize?.Width ?? 816, height = ticket.PageMediaSize?.Height ?? 1056; const double Dots = 300;
                int across = (int)Math.Round(width * Dots / 96), down = (int)Math.Round(height * Dots / 96); var page = new RenderTargetBitmap(across, down, Dots, Dots, PixelFormats.Pbgra32); page.Render(Paper(sheet, width, height, FlowDirection));
                byte[] pixels = new byte[across * down * 4]; page.CopyPixels(pixels, across * 4, 0);
                byte[] pdf = await Task.Run(() => { using var packed = new MemoryStream(); PagePdf.Write(packed, pixels, across, down, width, height); return packed.ToArray(); });
                await System.Printing.Cups.Print(queue.FullName, ticket, pdf); Tell(Text("Printed"));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Tell(Text("NotDone", ex.Message), SyncTone.Asks); }
        }
#endif
    }
}
