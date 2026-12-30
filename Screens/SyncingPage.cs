using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KillerFamily.Sync;
using KillerNotes.Services;
using Microsoft.Data.Sqlite;

namespace KillerNotes.Screens
{
    /// <summary>
    /// Everything about sync that somebody does on the phone: turning it on, the code for another device, the recovery code, how
    /// it stands, and removing a device. What comes after what is in Sync/SyncDesk.cs, as for the desktop's sync window.
    /// </summary>
    internal sealed class SyncingPage : Page
    {
        private static readonly FontFamily Mono = new("Consolas, monospace");

        /// <summary>How often it asks whether somebody has used the code.</summary>
        internal static TimeSpan Beat = TimeSpan.FromSeconds(3);

        private readonly SyncHost _host;
        private readonly SyncDesk _desk;
        private readonly SyncWriter _writer;
        private readonly DispatcherTimer _clock = new() { Interval = Beat };
        private readonly StackPanel _page = new();
        private readonly Grid _says = new() { ColumnDefinitions = new("30,*"), Margin = new(0, 8, 0, 6) };
        private readonly Border _sign = new();
        private readonly TextBlock _spoken;   // stays the same one, or a screen reader doesn't notice that it says something new
        private SyncPage? _shown;
        private Action _refresh = () => { }, _place = () => { };
        private (string Text, SyncTone Tone)? _own;
        private IPointer? _finger;
        private SyncLine? _said;
        private bool _ended, _late;
        private string? _code;

        /// <summary>Whether there is anything to sync the open database with.</summary>
        internal static bool IsThere(AppView app) => app.Sync.Host?.IsOpen == true;

        /// <param name="app">The app it is in.</param>
        /// <param name="closed">What follows when it is closed.</param>
        /// <param name="enter">Whether somebody has a code already.</param>
        /// <param name="code">That code, if the camera has read it. Then its card comes at once.</param>
        internal static void Show(AppView app, Action? closed = null, bool enter = false, string? code = null)
        {
            if (app.Sync.Host is not { IsOpen: true } host) return;
            var page = new SyncingPage(app, host) { _code = code };
            app.Show(page, closed);
            if (enter || code != null) page._desk.Open(SyncPage.Enter);
            if (code != null) app.Watch(page._desk.Enter(code));
        }

        /// <summary>Something is being done that must not be cut off.</summary>
        internal bool IsBusy => _desk.IsBusy;

        private SyncingPage(AppView app, SyncHost host) : base(app)
        {
            _host = host;
            var writer = SyncBrief.Writer(W.Whole);
            _writer = new SyncWriter(W.Whole, (day, withTime) => W.OfRegion(writer.Date(day, withTime)), SyncWriter.InBytes);
            _spoken = K.Text("", 15);
            AutomationProperties.SetLiveSetting(_spoken, AutomationLiveSetting.Polite);
            _desk = new SyncDesk(host, app.Host.DeviceName, SyncBrief.JoinPage, Backup);
            _desk.Changed += Show;
            app.Sync.Changed += Heard;
            SizeChanged += (_, _) => _place();
            AddHandler(PointerPressedEvent, (_, e) => _finger = e.Pointer, RoutingStrategies.Tunnel, true);
            AddHandler(PointerReleasedEvent, (_, _) => { _finger = null; if (_late) Show(); }, RoutingStrategies.Bubble, true);
            _clock.Tick += (_, _) => { if (_late) Show(); App.Watch(_desk.Tick()); };
            _clock.Start();
            Grid.SetColumn(_spoken, 1);
            _says.Children.Add(_sign);
            _says.Children.Add(_spoken);
            Child = Titled(Text("Title"), new StackPanel { Children = { _says, _page } });
            Show();
        }

        // Whatever closes it, such as the lock. A code that nobody sees anymore must not work anymore either.
        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            if (_ended) return;
            _ended = true;
            _clock.Stop();
            _desk.Changed -= Show;
            App.Sync.Changed -= Heard;
            App.Host.StayAwake(false);
            _desk.Dispose();
        }

        internal override bool HoldsNote => false;

        internal override bool StepBack()
        {
            // Whoever waits for the other device's yes can go on with something else meanwhile.
            if (_desk.IsBusy || _desk.Page is SyncPage.Off or SyncPage.Status or SyncPage.Asking) return false;
            _desk.Back();
            return true;
        }

        // The notepad is closed and opened again when it gets a password, and nothing is said in between.
        private void Heard()
        {
            if (_host.IsOpen && App.Sync.Host == _host) _desk.Look();
            else App.Close(this);
        }

        /// <summary>Before anything of another device comes in. Null, or why there is none.</summary>
        private async Task<string?> Backup()
        {
            string file = NoteStore.ActiveDbFile;
            if (!App.Note.SaveNow() || NoteStore.CaptureBackupSource() is not { } source) return "";   // the note says what's wrong with it
            try
            {
                await Task.Run(() => SyncBackup.Make(source, file, DateTime.Now));
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
            {
                App.Host.Log(ex);
                return ex.Message;
            }
        }

        // ---- the page that's shown ----

        private string Text(string key, params object[] with) => with.Length == 0 ? W["Sync_" + key] : string.Format(CultureInfo.CurrentCulture, W["Sync_" + key], with);

        private void Show()
        {
            if (_ended) return;
            // How it stands can change while a finger is on a button. The button waits for it, or somebody taps and gets nothing.
            _late = _shown == _desk.Page && _finger?.Captured != null;
            if (_late) return;
            if (_shown != _desk.Page)
            {
                _shown = _desk.Page;
                _own = null;
                _refresh = _place = () => { };
                ToTop();
                _page.Children.Clear();
                switch (_desk.Page)
                {
                    case SyncPage.Off: OffPage(); break;
                    case SyncPage.Invite: InvitePage(); break;
                    case SyncPage.Guest: GuestPage(); break;
                    case SyncPage.Adding: Head(Text("Adding", _desk.Guest ?? "")); break;
                    case SyncPage.Code: CodePage(); break;
                    case SyncPage.Status: StatusPage(); break;
                    case SyncPage.Enter: EnterPage(); break;
                    case SyncPage.Card: CardPage(); break;
                    case SyncPage.Asking: Head(Text("Asking")); Add(K.Act("close", W["Btn_Cancel"], _desk.Back, "MutedTextBrush", words: true), 12); break;
                    case SyncPage.Decide: DecidePage(); break;
                    case SyncPage.Vanished: VanishedPage(); break;
                    case SyncPage.Remove: RemovePage(); break;
                    case SyncPage.NewCode: NewCodePage(); break;
                    case SyncPage.TurnOff: TurnOffPage(); break;
                }
                // A screen that goes off locks the app, and with that the code is gone.
                App.Host.StayAwake(_desk.Page is SyncPage.Invite or SyncPage.Guest or SyncPage.Adding or SyncPage.Asking);
            }
            if (_desk.IsBusy || _desk.Message != null && _desk.Message != _said) _own = null;
            _refresh();
            Say();
            _page.IsEnabled = !_desk.IsBusy;
        }

        // What came out of what somebody did just now, at the top of every page. The button for it can be so far down that the
        // top is off the screen. The same words a second time are a new line, and are shown again too.
        private void Say()
        {
            // The desk keeps its last line until the next thing is done, so what the page itself has to say is newer.
            var line = _own ?? (_desk.Message is { } message ? (message.Say(_writer), message.Tone) : _desk.IsBusy ? (Text("Busy"), SyncTone.Waits) : null);
            if (_desk.Message != null && _desk.Message != _said) ToTop();
            _said = _desk.Message;
            _says.IsVisible = line != null;
            if (line is not var (text, tone)) return;
            _sign.Child = Sign(tone);
            _spoken.Text = text;
        }

        private void Tell(string text, SyncTone tone = SyncTone.Fine)
        {
            _own = (text, tone);
            Say();
            ToTop();
        }

        private void ToTop() => _page.FindAncestorOfType<ScrollViewer>()?.Offset = default;

        // ---- the pages ----

        private void OffPage()
        {
            Head(Text("OffHead"));
            var why = new StackPanel();
            Add(why);
            Add(Points(Text("OffText")));
            var on = new StackPanel();
            if (_host.Means.OnlyRights) on.Children.Add(Words(Text("OnlyRights"), 10));
            on.Children.Add(Caption(Text("DeviceName")));
            on.Children.Add(DeviceName());
            on.Children.Add(Main("sync", Text("TurnOn"), _desk.TurnOn));
            Add(on);
            var enter = Other("key", Text("EnterCode"), () => _desk.Open(SyncPage.Enter));
            Add(enter);
            string was = "";
            _refresh = () =>
            {
                var says = _desk.Sentences.Headline;
                if (was == says.Key) return;
                was = says.Key;
                why.Children.Clear();
                bool isOff = says.Key == SyncSentences.Start + nameof(SyncOff.Off);
                if (!isOff) why.Children.Add(Marked(says.Tone, Words(says.Say(_writer)), Does(says), 0, 12));
                // It may be in sync, and only its keys can't be read. Then nothing here is turned on a second time.
                // Nobody can tell whether they'll ever come back, so whoever knows that they won't has a way in again.
                bool isClosed = says.Act == SyncAct.TryAgain;
                if (isClosed)
                {
                    var gone = Points(Text("KeysGone"));
                    gone.Margin = new(0, 0, 0, 12);
                    why.Children.Add(gone);
                }
                on.IsVisible = isOff || says.Act == SyncAct.Pair;
                enter.IsVisible = on.IsVisible || isClosed;
            };
        }

        private void InvitePage()
        {
            var text = Points(Text("InviteText", Text("EnterCode")));
            var place = new StackPanel();
            var again = Main("sync", Text("NewInvite"), _desk.Invite);
            var rest = new StackPanel { Children = { again } };
            if (_desk.Code != null) rest.Children.Add(Other("right", Text("NotNow"), _desk.Back));
            Add(Around(new StackPanel { Children = { Title(Text("InviteHead")), text } }, place, rest));
            string? was = null;
            _refresh = () =>
            {
                var code = _desk.Invitation?.Code;
                again.IsVisible = code == null && !_desk.IsBusy;
                text.IsVisible = !again.IsVisible;
                if (was == code?.ToString()) return;
                was = code?.ToString();
                place.Children.Clear();
                if (code == null) return;
                place.Children.Add(Picture(_desk.LinkOf(code)));
                place.Children.Add(CodeText(was!));
                if (_desk.Until is { } until)
                {
                    var ends = Words(Text("Until", _writer.Date(until, true)), 2, 13.5, "MutedTextBrush");
                    ends.TextAlignment = TextAlignment.Center;
                    place.Children.Add(ends);
                }
                place.Children.Add(Other("duplicate", W["Ctx_Copy"], () => Copy(code.ToString())));
            };
        }

        private void GuestPage()
        {
            Head(Text("GuestHead", _desk.Guest ?? ""));
            Add(Points(Text("GuestText")));
            Add(Main("tick", W["Btn_Add"], _desk.LetIn));
            Add(Other("close", W["Btn_No"], _desk.SayNo, "MutedTextBrush"));
        }

        private void CodePage()
        {
            if (_desk.Code is not { } code) return;
            var counts = Words("", 10);
            var text = new StackPanel { Children = { Title(Text("CodeHead")), Points(Text("CodeText")), counts } };
            _refresh = () =>
            {
                counts.Text = _desk.IsNewCode ? Text("CodeNew") : _desk.MayCount ? Text("CodeMayCount") : "";
                counts.IsVisible = counts.Text.Length > 0;
            };
            Add(Around(text,
                new StackPanel
                {
                    Children =
                    {
                        Picture(_desk.LinkOf(code)), CodeText(code.ToString()),
                        new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Children = { Other("export", W["Btn_Save"], () => Save(code)), Other("duplicate", W["Ctx_Copy"], () => Copy(code.ToString())) } },
                    },
                },
                new StackPanel { Children = { Main("tick", Text("CodeSaved"), _desk.Saved), Other("right", Text("NotNow"), _desk.Back, "MutedTextBrush") } }));
        }

        private void StatusPage()
        {
            var lines = new StackPanel { Margin = new(0, 6, 0, 0) };
            var devices = new StackPanel();
            var heading = Heading(Text("Devices"));
            var change = new StackPanel
            {
                Margin = new(-8, 10, -8, 0),   // the words of a row begin a little inside of it
                Children = { K.Row(Text("AddDevice"), () => App.Watch(_desk.Invite()), "plus"), K.Row(Text("NewCode"), () => _desk.Open(SyncPage.NewCode), "key") },
            };
            Add(lines);
            Add(heading);
            Add(devices);
            Add(change);
            Add(new StackPanel
            {
                Margin = new(-8, 0),
                Children = { K.Row(W["Bk_Title"], () => App.Show(new BackupsPage(App)), "database"), K.Row(Text("TurnOff"), () => _desk.Open(SyncPage.TurnOff), "close") },
            });
            if (App.KnowsNetwork) Add(Line(W["Phone_MobileData"], W["Phone_MobileDataHint"], K.Switch(App.UsesMobileData, W["Phone_MobileData"], on => App.UsesMobileData = on)));
            string said = "", had = "";
            _refresh = () =>
            {
                var says = _desk.Sentences;
                var status = _desk.Status;
                var all = says.More.Prepend(says.Headline).Select(l => (Line: l, Words: l.Say(_writer))).ToArray();
                var those = status is { State: not SyncState.Removed } ? status.Devices : [];
                // Only what is different, or a screen reader would lose its place.
                if (IsNew(ref said, string.Join("\n", all.Select(l => l.Words))))
                {
                    lines.Children.Clear();
                    foreach (var (line, words) in all)
                        lines.Children.Add(line == says.Headline
                            ? Marked(line.Tone, Words(words, 0, 17), Does(line))
                            : Marked(line.Tone, Words(words, 0, 14.5, line.Tone == SyncTone.Fine ? "MutedTextBrush" : "TextBrush"), Does(line), 8, mark: line.Tone == SyncTone.Asks));
                }
                if (!IsNew(ref had, _desk.CanChange + string.Concat(those.Select(d => $"\n{d.Id} {d.Name} {d.Leaving} {d.Day:d}")))) return;
                devices.Children.Clear();
                foreach (var device in those) devices.Children.Add(Device(device));
                heading.IsVisible = those.Count > 0;
                change.IsVisible = _desk.CanChange;
            };

            static bool IsNew(ref string was, string now)
            {
                if (was == now) return false;
                was = now;
                return true;
            }
        }

        private Border Device(SyncDevice device)
        {
            string more = device.Leaving ? Text("Leaving") : device.IsMe ? Text("ThisDevice") : device.Day is { } day ? Text("Last", _writer.Date(day, false)) : Text("Never");
            var remove = _desk.CanChange && !device.IsMe && !device.Leaving
                ? K.IconButton("trash", Text("RemoveDevice") + ", " + device.Name, () => _desk.Remove(device), 19) : null;
            return Line(device.Name, more, remove);
        }

        private void EnterPage()
        {
            Head(Text("EnterCode"));
            Add(Points(Text("EnterText")));
            var (field, box) = Code(Text("CodeLabel"));
            box.Text = _code;
            Add(Caption(Text("CodeLabel")));
            Add(field);
            Add(Caption(Text("DeviceName")));
            Add(DeviceName());
            void Go() => App.Watch(_desk.Enter(box.Text ?? ""));
            Enters(box, Go);
            Add(Main("right", Text("Next"), Go));
            if (string.IsNullOrEmpty(_code)) Kit.Focus(box);   // or the keyboard comes out for a page that's gone in a moment
            _code = null;
        }

        private void CardPage()
        {
            if (_desk.Card is not { } card) return;
            Head(Text("CardHead", card.Device));
            Add(Words(Text("CardItems", card.Name, card.Items), 0, 17));
            Add(Words(Text("CardText"), 8));
            var open = new StackPanel();
            Add(open);
            Add(Main("tick", Text("Join"), _desk.Join));
            _refresh = () =>
            {
                open.Children.Clear();
                if (NoteStore.HasPassword) return;
                open.Children.Add(Marked(SyncTone.Asks, Words(Text("NoPassword")), Link(W["Pw_SetHead"], () => App.Show(new PasswordPage(App, Show))), 14));
            };
        }

        private void DecidePage()
        {
            if (_desk.Status?.Question is not { } asks) return;
            bool joins = asks.Asks == SyncAsks.Joining;
            Head(Text(joins ? "JoinHead" : "BackupHead"));
            Add(Words(Text(joins ? "Joining" : "Backup")));
            var numbers = new StackPanel { Spacing = 4 };
            Add(new Border
            {
                Child = numbers, Margin = new(0, 12), Padding = new(14, 10), Background = K.P["TextFieldBrush"],
                BorderBrush = K.P["InputBorderBrush"], BorderThickness = new(1), CornerRadius = K.P.Corner("PanelCornerRadius"),
            });
            if (joins)
            {
                Add(Points(Text("JoinText")));
                Add(Main("tick", Text("JoinThem"), () => _desk.Decide(SyncChoice.Join)));
            }
            else
            {
                Add(Words(Text("WhatsInSyncText")));
                Add(Main("sync", Text("WhatsInSync"), () => _desk.Decide(SyncChoice.WhatsInSync), 10));
                Add(Points(Text("ThisBackupText"), 22));
                Add(Main("database", Text("ThisBackup"), () => _desk.Decide(SyncChoice.ThisBackup), 10));
            }
            _refresh = () =>
            {
                if (_desk.Status?.Question is not { } now) return;
                numbers.Children.Clear();
                foreach (var (key, count) in new[] { ("Same", now.Same), ("OnlyHere", now.OnlyHere), ("OnlyThere", now.OnlyThere), ("Different", now.Different) })
                    numbers.Children.Add(Words(Text(key, count)));
            };
        }

        private void VanishedPage()
        {
            Head(Text("VanishedHead"));
            var text = Words("");
            Add(text);
            Add(Main("restore", Text("BringBack"), () => _desk.Answer(false)));
            Add(Other("trash", Text("DeleteToo"), () => _desk.Answer(true)));
            _refresh = () => { if (_desk.Sentences is var says && says.More.Prepend(says.Headline).FirstOrDefault(l => l.Act == SyncAct.Answer) is { } line) text.Text = line.Say(_writer); };
        }

        private void RemovePage()
        {
            Head(Text("RemoveHead", _desk.Leaving?.Name ?? ""));
            Add(Points(Text("RemoveText")));
            Add(Main("lock", Text("LockOut"), () => _desk.Remove()));
        }

        private void NewCodePage()
        {
            Head(Text("NewCode"));
            Add(Points(Text("NewCodeText")));
            var (field, box) = Code(Text("HaveCode"));
            Add(Caption(Text("HaveCode")));
            Add(field);
            void Go() => _desk.MakeCode(box.Text ?? "");
            Enters(box, Go);
            Add(Main("right", Text("Next"), Go));
        }

        private void TurnOffPage()
        {
            Head(Text("TurnOffHead"));
            Add(Points(Text("TurnOffText")));
            var (field, box) = Code(Text("HaveCode"));
            var more = new StackPanel { IsVisible = false, Children = { Points(Text("EndCopyText"), 10), Caption(Text("HaveCode")), field } };
            bool copyToo = false;
            var line = Line(Text("EndCopy"), null, K.Switch(false, Text("EndCopy"), on => more.IsVisible = copyToo = on));
            line.Margin = new(0, 10, 0, 0);
            Add(line);
            Add(more);
            Add(Main("close", Text("TurnOff"), () => _desk.TurnOff(copyToo, copyToo ? box.Text ?? "" : "")));
        }

        // ---- what they're made of ----

        private void Add(Control part) => _page.Children.Add(part);
        private void Add(Control part, double top) { part.Margin = new(0, top, 0, 0); Add(part); }

        private void Head(string text) => Add(Title(text));

        private TextBlock Title(string text)
        {
            var head = K.Text(text, 20);
            head.Margin = new(0, 8, 0, 8);
            AutomationProperties.SetHeadingLevel(head, 2);
            return head;
        }

        /// <summary>One below the other. On a phone on its side the picture stands beside the rest, because half of it would be off the screen.</summary>
        private Grid Around(Control text, Control picture, Control rest)
        {
            var all = new Grid { ColumnDefinitions = new("*,Auto"), RowDefinitions = new("Auto,Auto,*"), Children = { text, picture, rest } };
            _place = () =>
            {
                bool isLow = App.Bounds is { Height: < 480 } b && b.Width > b.Height;
                foreach (var part in all.Children) Grid.SetColumnSpan(part, isLow ? 1 : 2);
                Grid.SetColumn(picture, isLow ? 1 : 0);
                Grid.SetRow(picture, isLow ? 0 : 1);
                Grid.SetRowSpan(picture, isLow ? 3 : 1);
                Grid.SetRow(rest, isLow ? 1 : 2);
                all.ColumnSpacing = isLow ? 24 : 0;
            };
            _place();
            return all;
        }

        private TextBlock Words(string text, double top = 0, double size = 15, string color = "TextBrush")
        {
            var words = K.Text(text, size, color);
            words.Margin = new(0, top, 0, 0);
            return words;
        }

        /// <summary>What a page has to say under its heading. Each line of it is a point with a dot, as in the sync window on a computer.</summary>
        private Control Points(string text, double top = 0)
        {
            string[] all = text.Split('\n');
            if (all.Length == 1) return Words(text, top);
            var list = new StackPanel { Margin = new(0, top, 0, 0), Spacing = 6 };
            foreach (string point in all)
            {
                var dot = Words("\u2022", color: "PrimaryBrush");
                dot.VerticalAlignment = VerticalAlignment.Top;
                AutomationProperties.SetAccessibilityView(dot, AccessibilityView.Raw);   // a screen reader says the line, not its dot
                var words = Words(point);
                Grid.SetColumn(words, 1);
                list.Children.Add(new Grid { ColumnDefinitions = new("16,*"), Children = { dot, words } });
            }
            return list;
        }

        private TextBlock Caption(string text)
        {
            var label = Words(text, 16, 13, "MutedTextBrush");
            label.Margin = new(0, 16, 0, 5);
            return label;
        }

        private Tap Main(string icon, string text, Action action, double top = 22)
        {
            var button = K.Primary(icon, text, action, words: true);
            button.Margin = new(0, top, 0, 0);
            return button;
        }

        // The same for what the desk does. It says itself what went wrong, so an error that comes out here is one of ours.
        private Tap Main(string icon, string text, Func<Task> job, double top = 22) => Main(icon, text, () => App.Watch(job()), top);
        private Tap Other(string icon, string text, Func<Task> job, string color = "PrimaryBrush") => Other(icon, text, () => App.Watch(job()), color);

        private Tap Other(string icon, string text, Action action, string color = "PrimaryBrush")
        {
            var button = K.Act(icon, text, action, color, words: true);
            button.HorizontalAlignment = HorizontalAlignment.Center;
            button.Margin = new(0, 4, 0, 0);
            return button;
        }

        // Words to touch, beginning where the text above them does.
        private Tap Link(string text, Action action)
        {
            var link = K.TextButton(text, action);
            link.Padding = default;
            link.HorizontalAlignment = HorizontalAlignment.Left;
            return link;
        }

        /// <summary>A sentence with its sign, and what can be done about it below.</summary>
        private Grid Marked(SyncTone tone, TextBlock words, Control? below = null, double top = 0, double bottom = 0, bool mark = true)
        {
            var text = new StackPanel { Children = { words } };
            if (below != null) text.Children.Add(below);
            Grid.SetColumn(text, 1);
            var line = new Grid { ColumnDefinitions = new("30,*"), Margin = new(0, top, 0, bottom), Children = { text } };
            if (mark) line.Children.Add(Sign(tone, words.FontSize > 16 ? 3 : 1));
            return line;
        }

        private Control Sign(SyncTone tone, double top = 1)
        {
            var (icon, color) = tone switch { SyncTone.Fine => ("tick", "OkBrush"), SyncTone.Waits => ("sync", "MutedTextBrush"), _ => ("warn", "WarnBrush") };
            var sign = K.Icon(icon, 18, color);
            (sign.HorizontalAlignment, sign.VerticalAlignment, sign.Margin) = (HorizontalAlignment.Left, VerticalAlignment.Top, new(0, top, 0, 0));
            return sign;
        }

        private Tap? Does(SyncLine line)
        {
            string? text = line.Act switch
            {
                SyncAct.None => null,
                SyncAct.Decide or SyncAct.Answer => Text("ActDecide"),
                SyncAct.Pair => _desk.Page == SyncPage.Off ? null : Text("EnterCode"),   // that page has the button
                SyncAct.Update => W["Btn_Update"],
                SyncAct.PutCopyBack => Text("ActPutBack"),
                SyncAct.KeepCopy => Text("ActKeep"),
                SyncAct.SaveCode => Text("ActShow"),
                SyncAct.NewCode => Text("NewCode"),
                SyncAct.StopCode => Text("ActStop"),
                SyncAct.Forget => W["Btn_OK"],
                _ => Text("ActAgain"),
            };
            return text == null ? null : Link(text, () => { if (!_desk.Act(line.Act)) Open("killernotes.net"); });
        }

        private Border DeviceName()
        {
            var box = K.Box(Text("DeviceName"));
            box.MaxLength = 100;
            box.Text = _desk.Device;
            box.TextChanged += (_, _) => _desk.Device = box.Text ?? "";
            AutomationProperties.SetName(box, Text("DeviceName"));
            return K.Field(box);
        }

        /// <summary>For a code, typed or pasted. A whole link is fine too.</summary>
        private (Border Field, TextBox Box) Code(string name)
        {
            var box = K.Box("");
            box.FlowDirection = FlowDirection.LeftToRight;
            box.FontFamily = Mono;
            box.TextWrapping = TextWrapping.Wrap;   // all of it can be checked against the paper
            box.MaxLength = 200;
            box.Margin = new(0, 12);
            AutomationProperties.SetName(box, name);
            // A keyboard learns nothing of it and suggests nothing.
            TextInputOptions.SetIsSensitive(box, true);
            TextInputOptions.SetShowSuggestions(box, false);
            TextInputOptions.SetUppercase(box, true);
            TextInputOptions.SetReturnKeyType(box, TextInputReturnKeyType.Next);
            return (K.Field(box, after: K.IconButton("paste", W["Ctx_Paste"], () => App.Watch(Paste(box)), 19)), box);
        }

        private static void Enters(TextBox box, Action go) => box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; go(); } };

        private async Task Paste(TextBox box)
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard && await clipboard.TryGetTextAsync() is { Length: > 0 } text) box.Text = text.Trim();
        }

        private async Task Copy(string code)
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
            await App.Host.CopySecret(clipboard, code);
            Tell(Text("Copied"));
        }

        /// <summary>The page to keep, right into the file that somebody picks. It's never in a file of the app. Whether the code is
        /// in a safe place now is still for them to say.</summary>
        private async Task Save(SyncCode code)
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } files) return;
            var sheet = new SyncSheet(code, "KillerNotes", Path.GetFileNameWithoutExtension(NoteStore.ActiveDbFile), _writer.Date(DateTime.Now, false), W.Whole);
            var kind = new FilePickerFileType(Text("SheetFile")) { Patterns = ["*.html"], MimeTypes = ["text/html"] };
            try
            {
                if (await App.Pick(() => App.Host.NewFile(files, new() { SuggestedFileName = "KillerNotes, " + sheet.Title, DefaultExtension = "html", FileTypeChoices = [kind] })) is not { } to) return;
                await using (to) await to.WriteAsync(System.Text.Encoding.UTF8.GetBytes(sheet.ToHtml(W.Tag, W.IsRightToLeft)));
                Tell(Text("Stored"));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                Tell(Text("NotDone", ex.Message), SyncTone.Asks);
            }
        }

        private TextBlock CodeText(string code)
        {
            var text = Words(code, 12, 16);
            (text.FontFamily, text.FlowDirection, text.TextAlignment) = (Mono, FlowDirection.LeftToRight, TextAlignment.Center);
            return text;
        }

        /// <summary>Dark on a white card in every theme, because some cameras can't read it otherwise. The card lies on four strokes
        /// of the marker, and the app's icon is where the code leaves room for it.</summary>
        private Canvas Picture(string text)
        {
            const int side = 5, size = SyncQr.StyledSize, card = size * side, icon = SyncQr.IconSize * side - 2;
            var strokes = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(SyncQr.Frame), Fill = K.P.Fill };
            var squares = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(SyncQr.Style(text)), Fill = Brush.Parse(SyncQr.StyledInk) };
            var white = new Border
            {
                Background = Brushes.White,
                Child = new Viewbox { Width = card, Height = card, Child = new Canvas { Width = size, Height = size, Children = { squares } } },
            };
            var middle = Kit.AppIcon(icon);
            Canvas.SetLeft(middle, (card - icon) / 2.0);
            Canvas.SetTop(middle, (card - icon) / 2.0);
            return new Canvas
            {
                Width = card, Height = card, Margin = new(0, 26, 0, 12), FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Center,
                Children = { strokes, white, middle },
            };
        }
    }
}
