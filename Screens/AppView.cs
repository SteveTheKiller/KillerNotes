using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KillerFamily.Sync;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>
    /// The whole app: the note over all of the screen, the panel that a swipe brings out, and whatever
    /// page or question is in front of them. On a tablet the panel stands beside the note.
    /// </summary>
    internal sealed partial class AppView : UserControl
    {
        /// <summary>From this size on there is room for the panel beside the note.</summary>
        internal const double TabletWidth = 700, TabletHeight = 560;
        internal const double PanelWidth = 350;

        private readonly Layers _root = new() { ColumnDefinitions = new("Auto,*") }, _front = new();
        private readonly Panel _grain = new(), _noteHost = new(), _beside = new(), _over = new();
        private readonly Border _scrim = new() { Background = new SolidColorBrush(Colors.Black, 0.66), IsVisible = false, Opacity = 0 };
        private readonly TranslateTransform _slide = new();
        private readonly List<Layer> _layers = [];
        private readonly Func<DateTimeOffset> _now;
        private readonly LockRules _locks;
        private Border? _toast;
        private DispatcherTimer? _toastEnds;
        private bool _panelOpen, _started;

        private sealed record Layer(Control View, Action? Closed, bool CanBack);

        internal AppView(Host host, Func<DateTimeOffset>? now = null)
        {
            Host = host;
            _ = Checks.Open(this);
            _now = now ?? (() => DateTimeOffset.Now);
            Settings = new Settings(Path.Combine(host.DataFolder, "settings.json"), host.Log);
            Settings.Serve(host.DataFolder);
            _locks = new LockRules(Settings, _now, () => host.SinceStart);
            Sheets.ForgetShared(this, atOnce: true);
            Kit = MakeKit();
            Player = new Player(host);
            Speech = new SpeechStore(this);
            Note = new NotePane(this);
            Side = new SidePanel(this);
            Sync = new NoteSync(OnScreenThread) { Busy = NotesInUse, Show = ShowArrived, Began = () => Note.Current?.TakeStamp(), BigFiles = MayMoveBigFiles };
            Sync.Changed += Side.ShowSync;
            Sync.Changed += TakeLink;
            Sync.Changed += PlanChecks;
            Sync.Changed += EraseIfRemoved;
            WatchNetwork();
            _listIsOld.Tick += (_, _) => ShowArrivedInList();

            Grid.SetColumn(_noteHost, 1);
            foreach (var layer in new Control[] { _scrim, _over, _front }) Grid.SetColumnSpan(layer, 2);
            _root.Children.AddRange([_beside, _noteHost, _scrim, _over, _front]);
            _front.Reaches = layer => ReferenceEquals(layer, Front);
            _root.Reaches = layer => ReferenceEquals(layer, _front) || ReferenceEquals(layer, _toast)
                || _layers.Count == 0 && !ReferenceEquals(layer, _scrim) && (!ReferenceEquals(layer, _noteHost) || IsWide || !_panelOpen);
            _over.HorizontalAlignment = HorizontalAlignment.Left;
            _over.RenderTransform = _slide;
            _scrim.Tapped += (_, _) => ClosePanel();
            Content = new Panel { Children = { _grain, _root } };
            AddHandler(PointerPressedEvent, SwipePressed, RoutingStrategies.Tunnel, true);
            AddHandler(PointerMovedEvent, SwipeMoved, RoutingStrategies.Tunnel, true);
            AddHandler(PointerReleasedEvent, SwipeReleased, RoutingStrategies.Tunnel, true);
            Build();
        }

        internal Host Host { get; }
        internal Settings Settings { get; }
        internal Kit Kit { get; private set; }
        internal NotePane Note { get; }
        internal SidePanel Side { get; }
        internal Player Player { get; }
        internal SpeechStore Speech { get; }

        /// <summary>Off in tests, which look at the app between two frames.</summary>
        internal static bool Moves = true;

        // ---- Start, theme and language ----

        private Kit MakeKit()
        {
            string theme = Palette.Kept(Settings, "Theme") ?? "Black";
            var palette = new Palette(theme, Palette.Kept(Settings, Palette.AccentSetting(theme)) ?? Palette.FirstAccent(theme));
            if (_ink?.IsFor(palette) != true)
            {
                _ink?.Stop();
                _ink = Ink.Has(palette) ? new Ink(palette, Host.Log) : null;
                DrawInk();
            }
            Grain.IsOn = Settings.Is(Grain.Setting, true);
            return new Kit(palette, new Words(Settings["Locale"] ?? Words.For(CultureInfo.CurrentUICulture)), _ink) { Failed = Failed, Told = Toast };
        }

        /// <summary>Something a tap started went wrong, such as writing to a disk that is full. It says so, and the app goes on.</summary>
        private void Failed(Exception problem)
        {
            Host.Log(problem);
            Toast(Kit.W.Of("Phone_SaveFailed", problem.Message));
        }

        /// <summary>The same for work that nobody waits for.</summary>
        internal async void Watch(Task work)
        {
            try { await work; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Failed(ex); }
        }

        private Ink? _ink;

        private void DrawInk()
        {
            if (TopLevel.GetTopLevel(this) is { } top) _ink?.Draw(Bounds.Size, top.RenderScaling);
        }

        /// <summary>Draws everything again after a change of theme, accent, language or a setting that shows.
        /// The open note keeps its place and its undo steps.</summary>
        internal void Restyle()
        {
            Kit = MakeKit();
            Build();
        }

        private void Build()
        {
            FontFamily = Kit.Sans;
            Foreground = Kit.Pane.P.Flat("TextBrush");
            Background = Kit.HasInk ? Kit.Ground("PaneBrush") : Kit.Pane.P.Flat("PaneBrush");
            _grain.Children.Clear();
            _grain.Children.Add(new Grain(Kit.Pane.P));
            FlowDirection = Kit.W.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            if (Application.Current is { } app) app.RequestedThemeVariant = Kit.P.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
            Note.Build();
            Side.Build();
            _noteHost.Children.Clear();
            _noteHost.Children.Add(Note);
            PlacePanel();
            ApplyFullScreen();
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            if (TopLevel.GetTopLevel(this) is not { } top) return;
            top.ScalingChanged += (_, _) => DrawInk();
            TopLevel.SetAutoSafeAreaPadding(this, false);
            if (top.InsetsManager is { } insets)
            {
                insets.DisplayEdgeToEdgePreference = true;
                // This comes after every layout. The keyboard's own event does not come when another app
                // covers this one and takes the keyboard away with it.
                var hideAgain = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
                hideAgain.Tick += (_, _) => { hideAgain.Stop(); if (Settings.Is("FullScreen")) ApplyFullScreen(); };
                insets.SafeAreaChanged += (_, _) =>
                {
                    PlaceAgain();
                    // A swipe from the edge brought the bars out, and where it also goes back they would stay.
                    if (Settings.Is("FullScreen") && Host.CanHideNavigation && insets.IsSystemBarVisible == true) hideAgain.Start();
                };
                // Android tells how high its bars are before the window knows its scale, and not again after.
                top.ScalingChanged += (_, _) => PlaceAgain();
            }
            void PlaceAgain() => PlaceKeyboard(top.InputPane?.State == InputPaneState.Open, top.InputPane?.OccludedRect ?? default);
            if (top.InputPane is { } keyboard) keyboard.StateChanged += (_, change) => PlaceKeyboard(change.NewState == InputPaneState.Open, change.EndRect);
            top.BackRequested += (_, back) => back.Handled = Back();
            PlaceSafely();
            ApplyFullScreen();
            if (_started) return;
            _started = true;
            // After the first picture, so the app shows up before it asks for a password.
            Dispatcher.UIThread.Post(() => Watch(StartUp()), DispatcherPriority.Background);
        }

        /// <summary>Has to be done before the first database opens.</summary>
        internal Func<Task>? BeforeStart { get; set; }

        internal async Task StartUp()
        {
            if (_isOver) return;
            await Checks.Open(this);
            Settings.Serve(Host.DataFolder);   // a check has its own
            if (BeforeStart != null && !_isOver) await BeforeStart();
            if (!_isOver) Start();
        }

        private double _keyboard;

        /// <summary>The parts of the screen that the system draws over: the status bar and the navigation bar. Left is where the text
        /// begins, which is the right side of the phone in a language that runs from right to left.</summary>
        internal Thickness Safe { get; private set; }

        internal bool IsKeyboardOpen => _keyboard > 0;

        /// <summary>How much of the window's height is behind the on-screen keyboard.</summary>
        internal static double Covered(double height, Rect keyboard) => keyboard.Height > 0 ? Math.Max(0, height - keyboard.Top) : 0;

        internal void PlaceKeyboard(bool open, Rect keyboard)
        {
            _keyboard = open && TopLevel.GetTopLevel(this) is { } top ? Covered(top.ClientSize.Height, keyboard) : 0;
            PlaceSafely();
        }

        private void PlaceSafely()
        {
            var top = TopLevel.GetTopLevel(this);
            Safe = (Settings.Is("FullScreen") ? Host.FullScreenEdges(top?.RenderScaling ?? 1) : null) ?? top?.InsetsManager?.SafeAreaPadding ?? default;
            // Android means the left of the phone. Here left is where the text begins.
            if (FlowDirection == FlowDirection.RightToLeft) Safe = new(Safe.Right, Safe.Top, Safe.Left, Safe.Bottom);
            Hole = FindHole(top);
            if (IsKeyboardOpen) Safe = new(Safe.Left, Safe.Top, Safe.Right, 0);
            _root.Margin = new(0, 0, 0, _keyboard);
            SizePanel();   // what a camera takes at the side comes on top of its width
            Note.Place();
            Side.Place();
            foreach (var layer in _layers) if (layer.View is Page page) page.Place();
        }

        /// <summary>The camera that the line at the top goes around in full screen, measured from where the
        /// text begins. Null where that line stays below whatever is at the top.</summary>
        internal Rect? Hole { get; private set; }

        /// <summary>How far something between these two heights has to stay from the edge where the text begins. Nothing
        /// where only a camera above or below it covers that side, as on a phone on its side.</summary>
        internal double StartBeside(double top, double bottom)
        {
            bool right = FlowDirection == FlowDirection.RightToLeft;
            if (Safe.Left <= 0 || Host.SideCamera(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1, right) is not { } camera) return Safe.Left;
            double strip = right ? Bounds.Width - camera.Left : camera.Right;
            return (camera.Top >= bottom || camera.Bottom <= top) && strip >= Safe.Left - 1 ? 0 : Safe.Left;   // a wider strip has navigation buttons in it
        }

        /// <summary>Where the line at the top begins.</summary>
        internal double HeadTop => Hole == null ? Safe.Top : 0;

        // Android counts the whole strip beside a camera as covered, as high as the status bar, also while
        // that is hidden. A small camera near the middle leaves room for buttons and a title on both sides.
        private Rect? FindHole(TopLevel? top)
        {
            if (!Settings.Is("FullScreen") || IsWide || Safe.Top <= 0 || Safe.Left + Safe.Right > 0) return null;
            if (Host.CanHideNavigation && top?.InsetsManager?.IsSystemBarVisible == true) return null;
            if (Host.CameraHole(top?.RenderScaling ?? 1) is not { } hole || hole.Bottom > 58 || hole.Width > 70) return null;
            if (hole.Left < 140 || Bounds.Width - hole.Right < 140) return null;
            return FlowDirection == FlowDirection.RightToLeft ? new(Bounds.Width - hole.Right, hole.Y, hole.Width, hole.Height) : hole;
        }

        internal void ApplyFullScreen()
        {
            bool full = Settings.Is("FullScreen");
            if (TopLevel.GetTopLevel(this)?.InsetsManager is { } insets) insets.IsSystemBarVisible = !(full && Host.CanHideNavigation);
            Host.FullScreenSet(full);   // after Avalonia, which has its own idea of what a swipe does then
            PlaceSafely();
        }

        /// <summary>Opens the database, or asks for its password first.</summary>
        internal void Start()
        {
            var removed = Erasing.All(Host).Where(r => !r.Stays).ToArray();
            if (removed.Length > 0)
            {
                try { Erasing.Finish(Host); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Host.Log(ex); }
                OpenWhatIsLeft(removed);
                return;
            }
            bool isNew = !File.Exists(NoteStore.DbPath);
            if (isNew && Databases.All().Count == 0 && !Settings.Is("Started"))
            {
                Show(new WelcomePage(this), canBack: false);
                return;
            }
            OpenDatabase();
        }

        internal void OpenDatabase()
        {
            if (_isOver) return;   // the database belongs to the next window now
            try
            {
                if (NoteStore.IsEncrypted()) { Show(new UnlockPage(this), canBack: false); TellRemoved(); return; }
                NoteStore.Open();
                Opened();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Host.Log(ex);
                // The file is there and stays as it is. Another one can be chosen.
                Show(new DatabasesPage(this), canBack: false);
                Toast(Kit.W.Of("St_OpenDbFailed", ex.Message));
            }
        }

        /// <summary>A database has just been opened: shows its last note, or the panel when none of its notes
        /// was open before. One without any notes starts on an untitled one, which the logo fades into.</summary>
        internal void Opened()
        {
            Settings.Set("Started", true);
            CloseAll();
            Host.HideFromSwitcher(NoteStore.HasPassword);
            string last = Settings["LastNote"] ?? "";
            string mine = NoteStore.ActiveDbFile + "|";
            bool found = last.StartsWith(mine, StringComparison.Ordinal) && long.TryParse(last[mine.Length..], out long id)
                && NoteStore.GetNote<NoteRecord>(id) is { IsDeleted: false } && Note.Open(id);
            if (!found) Note.Clear();
            Side.Refresh();
            StartSync();
            if (!found)
            {
                if (!NoteStore.IsReadOnly && NoteStore.List<NoteRecord>().Count == 0 && ShowNote(NoteStore.Create(""))) Note.FadeIn();
                else OpenPanel();
            }
            TellRemoved();
        }

        /// <summary>Takes the open note and the list off the screen, before the database under them
        /// changes. False when the note could not be saved, and then everything stays.</summary>
        internal bool PutAway(bool save = true)
        {
            if (save && !(KeepPages() && Note.SaveNow())) return false;
            Note.Clear();
            Side.Clear();
            return true;
        }

        /// <summary>The notepad is about to close, or the system may end the app. For work without a page of its own.</summary>
        internal event Action? Keeping;

        // What is on an open sketchpad or being recorded, into the note.
        private bool KeepPages()
        {
            Keeping?.Invoke();
            return _layers.All(layer => layer.View is not Page page || page.Keep());
        }

        private bool _working, _lockAfterwards;

        /// <summary>Does something slow with the database off the screen's own thread. Until it is done,
        /// nothing else can be touched and the app does not lock itself.</summary>
        internal async Task Work(Action work, Action done, Action<Exception> failed)
        {
            var wait = new Border { Background = new SolidColorBrush(Colors.Black, 0.6), Child = Kit.Card(Kit.Text(Kit.W["Phone_Working"], 17)) };
            ((Control)wait.Child).HorizontalAlignment = HorizontalAlignment.Center;
            ((Control)wait.Child).VerticalAlignment = VerticalAlignment.Center;
            // The work may give the database its password, so that there is something to lock afterwards.
            _working = _locks.IsOpening = true;
            Show(wait, canBack: false);
            Exception? problem = null;
            try { await Task.Run(work); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Host.Log(ex); problem = ex; }
            _working = _locks.IsOpening = false;
            Close(wait);
            try { if (problem == null) done(); else failed(problem); }
            // Nobody waits for this task, so nobody else would hear of it.
            catch (Exception ex) when (ex is not OutOfMemoryException) { Host.Log(ex); Toast(ex.Message); }
            if (_ended != null) { End(); return; }
            if (!_lockAfterwards) return;
            _lockAfterwards = false;
            Lock();
        }

        // ---- Locking ----

        /// <summary>Opens the database with its password and shows its notes. Returns what went wrong, if
        /// anything did. When the app had to lock meanwhile, it asks for the password again.</summary>
        internal async Task<Exception?> Unlock(string password)
        {
            Exception? problem = null;
            _locks.IsOpening = true;
            // Making the key from the password takes a phone a noticeable moment.
            try { await Task.Run(() => NoteStore.Open(password)); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { problem = ex; }
            finally { _locks.IsOpening = false; }
            bool locks = _lockAfterwards;
            _lockAfterwards = false;
            if (_ended != null) { End(); return null; }
            if (problem != null) return problem;
            if (!locks) { Opened(); return null; }
            NoteStore.Close();
            CloseAll();
            Show(new UnlockPage(this), canBack: false);
            return null;
        }

        /// <summary>Shows one of the system's own pickers. It covers the app like any other app would, and what
        /// is picked there has to find the notes still open.</summary>
        internal async Task<T> Pick<T>(Func<Task<T>> picker)
        {
            _locks.IsPicking = true;
            try { return await picker(); }
            finally { _locks.IsPicking = false; }
        }

        /// <summary>Saves and puts the app behind its password. Nothing of the note stays on the screen.</summary>
        internal void Lock()
        {
            if (_working || _locks.IsOpening) { _lockAfterwards = true; return; }
            if (!NoteStore.HasPassword) return;
            if (!PutAway())
            {
                // Locking would lose what was typed, so it stays open and says so.
                Toast(Kit.W["St_LockSaveFailed"]);
                return;
            }
            NoteStore.Lock();
            CloseAll();
            Note.PutCalculatorAway();
            ClosePanel(atOnce: true);
            Show(new UnlockPage(this), canBack: false);
        }

        /// <summary>The app went out of sight. The system may end it at any time from here on.</summary>
        internal void Left()
        {
            IsAway = true;
            KeepPages();
            Player.Stop();
            Note.SaveNow();
            // Before locking: the backup takes the database first and copies it through a connection of its own.
            if (!_locks.IsOpening && !_working) BackupsPage.IfDue(this);
            if (_locks.Left()) Lock();
            else Sync.Hurry();   // the system stops the app in a moment
        }

        /// <summary>The window is going away for good. Another one may follow in the same process.</summary>
        internal void Ended()
        {
            _isOver = true;
            _network?.Dispose();
            _network = null;
            if (_working || _locks.IsOpening)
            {
                // The database is in use, and closing it now would break off a change of password.
                _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
                _unfinished = _ended.Task;
                return;
            }
            End();
        }

        /// <summary>This window has ended. What it was still waiting for must not touch the database any more.</summary>
        internal bool IsOver => _isOver;

        private bool _isOver;
        private TaskCompletionSource? _ended;
        private static Task _unfinished = Task.CompletedTask;

        /// <summary>What a window that is gone still does with the database. The next one is made when it is done.</summary>
        internal static Task LastOne => _unfinished;

        /// <summary>Makes a window as soon as nothing else has the database. Everything on it may ask the database from the start.</summary>
        /// <param name="isOver">The system doesn't want it anymore.</param>
        internal static async Task<AppView?> Make(Func<AppView> make, Func<bool> isOver)
        {
            await LastOne;
            if (isOver()) return null;
            var place = new object();   // so no check starts while this waits for the one that's still at it
            await Checks.Open(place);
            if (!isOver()) return make();
            Checks.Close(place);
            return null;
        }

        private void End()
        {
            // A note that cannot be saved goes with the window. Kept, it would be saved again and again, and in
            // the end into whatever database the next window has open.
            try
            {
                if (!PutAway()) PutAway(save: false);
                CloseAll();   // a transcription ends with its page
                NoteStore.Close();
            }
            finally
            {
                Sync.End();  // a locked one is still counted for, and the next window's would wait for that
                Checks.Close(this);
                _ended?.TrySetResult();
            }
        }

        /// <summary>Nobody is looking at the app, so it asks for nothing.</summary>
        internal bool IsAway { get; private set; }

        internal void Returned()
        {
            IsAway = false;
            Sheets.ForgetShared(this, atOnce: false);
            if (_locks.Returned()) { Lock(); return; }
            (Front as UnlockPage)?.Greet();
            Sync.Hurry();
        }

        internal void ScreenLocked()
        {
            IsAway = true;
            if (_locks.ScreenLocked()) Lock();
        }

        // ---- Pages and questions in front ----

        internal void Show(Control view, Action? closed = null, bool canBack = true)
        {
            if (view is Page page) page.Place();
            _layers.Add(new(view, closed, canBack));
            _front.Children.Add(view);
            TellReaders();
        }

        // Which layers a screen reader finds has changed.
        private void TellReaders()
        {
            _front.Look();
            _root.Look();
        }

        internal void Close(Control view)
        {
            int at = _layers.FindIndex(l => ReferenceEquals(l.View, view));
            if (at < 0) return;
            var layer = _layers[at];
            _layers.RemoveAt(at);
            _front.Children.Remove(view);
            TellReaders();
            layer.Closed?.Invoke();
        }

        internal void CloseAll()
        {
            while (_layers.Count > 0) Close(_layers[^1].View);
        }

        internal Control? Front => _layers.Count > 0 ? _layers[^1].View : null;

        /// <summary>Back, from the button or the gesture. False leaves it to the system, which leaves the app.</summary>
        internal bool Back()
        {
            // Leaving can end the window, and with it the database that the work is done on.
            if (_working || _locks.IsOpening) return true;
            if (_layers.Count > 0)
            {
                if (!_layers[^1].CanBack) return false;
                if (_layers[^1].View is Page page && page.StepBack()) return true;
                Close(_layers[^1].View);
                return true;
            }
            if (Note.CloseExtras()) return true;
            if (_panelOpen && !IsWide) { ClosePanel(); return true; }
            return Note.CloseCalculator();
        }

        /// <summary>A line that says what happened and goes away by itself.</summary>
        internal void Toast(string text)
        {
            if (_toast != null) _root.Children.Remove(_toast);
            _toastEnds?.Stop();
            var toast = new Surface
            {
                Child = Kit.Text(text, 14.5, "MenuTextBrush"),
                Background = Kit.Ground("MenuBackgroundBrush"),
                BorderBrush = Kit.P["MenuBorderBrush"],
                BorderThickness = new(1),
                Padding = new(16, 10),
                Margin = new(24, 0, 24, 70 + Safe.Bottom),
                MaxWidth = 480,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false,
            };
            toast.Cover(Kit.P);
            _toast = toast;
            AutomationProperties.SetLiveSetting(_toast,AutomationLiveSetting.Polite);
            AutomationProperties.SetName(_toast, text);
            Grid.SetColumnSpan(_toast, 2);
            _root.Children.Add(_toast);
            _toastEnds = new DispatcherTimer(TimeSpan.FromSeconds(Math.Clamp(text.Length / 14.0, 3, 9)), DispatcherPriority.Background, (timer, _) =>
            {
                ((DispatcherTimer)timer!).Stop();
                if (_toast != null) _root.Children.Remove(_toast);
                _toast = null;
            });
            _toastEnds.Start();
        }

        // ---- Tips ----

        internal const string ShowTips = "ShowTips", TipsSeen = "TipsSeen";

        private bool IsNewTip(string key)
        {
            var tips = new TipState(Settings.Is(ShowTips, true), Settings[TipsSeen] ?? "");
            if (!tips.TakeTip(key)) return false;
            Settings[TipsSeen] = tips.Seen;
            return true;
        }

        /// <summary>Somebody opened the panel. The first tip that helps here and is not known yet is shown,
        /// so they come one at a time.</summary>
        internal void PanelTip(bool swiped)
        {
            // A swipe needs no explaining to whoever just made one, and beside the note there is none.
            if (!IsWide && IsNewTip("panel") && !swiped) { Toast(Kit.W["Phone_TipPanel"]); return; }
            int notes = NoteStore.List<NoteRecord>().Count;
            if (notes > 0 && !NoteStore.IsReadOnly && IsNewTip("hold")) Toast(Kit.W["Phone_TipHold"]);
            // By now there is something worth losing.
            else if (notes >= 10 && IsNewTip("copy")) Toast(Kit.W.Of("Phone_TipCopy", Kit.W["TT_Databases"], Kit.W["Phone_SaveCopy"]));
        }

        // ---- Notes ----

        internal bool ShowNote(long id)
        {
            if (!Note.Open(id)) return false;
            Remember(id);
            Side.Mark();
            if (!IsWide) ClosePanel();
            return true;
        }

        /// <summary>This note is open again after the next start.</summary>
        internal void Remember(long id) => Settings["LastNote"] = NoteStore.ActiveDbFile + "|" + id;

        internal void NewNote(int format = NoteRecord.FormatRich, string group = "")
        {
            if (NoteStore.IsReadOnly || !Note.SaveNow()) return;
            long id = NoteStore.Create("", format);
            if (group.Length > 0) NoteStore.SetNoteGroup(id, group);
            Side.Refresh();
            if (ShowNote(id)) Note.StartTyping(inBody: Settings.Is("NewNoteInBody"));
        }

        /// <summary>The open note was moved to the trash or deleted from somewhere else in the app.</summary>
        internal void NoteGone(long id)
        {
            if (Note.Current?.Id != id) return;
            Note.Clear();
            OpenPanel();
        }

        // ---- Sync ----

        /// <summary>Keeps the open database in sync, if it is one that syncs.</summary>
        internal NoteSync Sync { get; }

        // Many notes can arrive one after the other, and the list shows them together.
        private readonly DispatcherTimer _listIsOld = new() { Interval = TimeSpan.FromMilliseconds(300) };

        /// <summary>A database was opened, or it has another password.</summary>
        internal void StartSync()
        {
            Note.Current?.TakeStamp();
            Sync.Start();
        }

        // Behind taps and typing, and not while another thread has the database.
        private async Task<bool> OnScreenThread(Func<bool> work, CancellationToken stop)
        {
            while (true)
            {
                if (await Dispatcher.UIThread.InvokeAsync(() => IsInUse ? (bool?)null : work(), DispatcherPriority.Background, stop) is { } done) return done;
                await Task.Delay(100, stop);
            }
        }
        private bool IsInUse => _working || _locks.IsOpening;

        // Whatever is in front of the note can still have something for a place in it, such as a drawing.
        private IReadOnlyCollection<long> NotesInUse() => Note.Current is { } note && (Note.IsDirty || Note.IsInUse || _layers.Any(l => l.View is not Page { HoldsNote: false })) ? [note.Id] : [];

        private void ShowArrived(SyncResult arrived)
        {
            if (arrived.Notes.Count == 0 && !arrived.Lists) return;
            _listIsOld.Start();
            if (Note.Current is not { } note || !arrived.Notes.Contains(note.Id) || Note.ShowArrived()) return;
            NoteGone(note.Id);
            ShowArrivedInList();   // it is in front now
        }

        private void ShowArrivedInList()
        {
            if (IsInUse) return;   // the next tick
            _listIsOld.Stop();
            Side.Refresh();
        }

        // ---- After another device has taken this one out ----

        private Task _erase = Task.CompletedTask;

        private void EraseIfRemoved()
        {
            if (!_isOver && !IsInUse && _erase.IsCompleted && Sync.Host is { } host && Erasing.IsDue(host)) Watch(_erase = Erase(host));
        }

        private async Task Erase(SyncHost host)
        {
            string file = NoteStore.ActiveDbFile;
            var fate = await Erasing.Begin(host, Host);
            if (fate == Erasing.Fate.NotYet) return;
            while (IsInUse) await Task.Delay(50);
            if (_isOver) return;   // the next window goes on with it, before it opens anything
            if (fate == Erasing.Fate.Stays)
            {
                if (!NoteStore.IsOpen || file != NoteStore.ActiveDbFile) return;
                Erasing.Clean(Host);
                StartSync();
                TellRemoved();
                return;
            }
            PutAway(save: false);
            NoteStore.Close();
            CloseAll();
            ClosePanel(atOnce: true);
            await Work(() => { host.Ended.Wait(); Erasing.Finish(Host); }, () => OpenWhatIsLeft(Erasing.All(Host)), ex => { OpenWhatIsLeft(Erasing.All(Host)); Toast(ex.Message); });
        }

        /// <summary>Another database, or the first page as on a new phone.</summary>
        private void OpenWhatIsLeft(IEnumerable<RemovedDatabase> removed)
        {
            if (_isOver) return;
            if (removed.Any(r => !r.Stays && Settings["LastNote"]?.StartsWith(r.File + "|", StringComparison.Ordinal) == true && !File.Exists(Path.Combine(NoteStore.DbDir, r.File)))) Settings["LastNote"] = null;
            if (!File.Exists(NoteStore.DbPath))
            {
                if (Databases.All() is not [var first, ..])
                {
                    Settings.Set("Started", false);
                    Show(new WelcomePage(this), canBack: false);
                    TellRemoved();
                    if (Erasing.All(Host).All(r => r.IsDone)) NoChecks();
                    return;
                }
                Databases.Choose(first.File);
            }
            OpenDatabase();
        }

        /// <summary>Until somebody has read it, after every start and with every database that is opened.</summary>
        private void TellRemoved()
        {
            if (Erasing.All(Host).FirstOrDefault(r => r.IsDone) is not { } one) return;
            string on = SyncBrief.Writer(Kit.W.Whole).Date(one.On.ToLocalTime(), false), key = one.By == null ? "Sync_Removed" : "Sync_RemovedBy";
            object[] with = one.By == null ? [on] : [one.By, on];
            Dialogs.Say(this, Path.GetFileNameWithoutExtension(one.File), one.Stays ? Kit.W.OnComputer(key, with) : Kit.W.Of(key, with), () => { Erasing.Forget(Host, one); TellRemoved(); },
                () => Dispatcher.UIThread.Post(TakeLink, DispatcherPriority.Background));
        }

        // ---- The panel ----

        internal bool IsWide => Bounds.Width >= TabletWidth && Bounds.Height + _keyboard >= TabletHeight;
        internal bool IsPanelOpen => _panelOpen;

        /// <summary>The height of the app, also while the keyboard covers some of it.</summary>
        internal double Tall => Bounds.Height;
        /// <summary>What the keyboard leaves of it.</summary>
        internal double Room => Bounds.Height - _keyboard;

        private double Wide => Math.Min(Math.Min(PanelWidth + Safe.Left, Math.Max(300, Bounds.Width * 0.85)), Math.Max(0, Bounds.Width - 44));

        private bool _wasWide;

        private Size _measuredFor;

        // With the screen off, Android leaves a surface one pixel wide to measure for and the app is still
        // placed on the whole screen. Once the right size is back, everything has its right size again, but
        // a control that is given the same place as before does not place what is in it again.
        protected override Size MeasureOverride(Size available)
        {
            var size = base.MeasureOverride(available);
            if (available != _measuredFor)
            {
                _measuredFor = available;
                foreach (var inside in this.GetSelfAndVisualDescendants().OfType<Layoutable>()) inside.InvalidateArrange();
            }
            return size;
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property != BoundsProperty || Side == null) return;
            if (IsWide != _wasWide && Bounds.Width > 0)
            {
                _wasWide = IsWide;
                // Beside the note it is where it was last left, and over the note it starts out of the way.
                _panelOpen = IsWide ? Settings["SidebarCollapsed"] != "1" : Note.Current == null && NoteStore.IsOpen;
            }
            PlacePanel();
            PlaceSafely();   // where the camera is in the line depends on the width
            DrawInk();
        }

        private void PlacePanel()
        {
            var home = IsWide ? _beside : _over;
            if (Side.Parent is Panel other && !ReferenceEquals(other, home)) other.Children.Remove(Side);
            if (Side.Parent == null) home.Children.Add(Side);
            SizePanel();
            _beside.IsVisible = IsWide && _panelOpen;
            Slide(_panelOpen ? 0 : -Wide, animate: false);
            Note.Place();
        }

        private void SizePanel()
        {
            Side.Width = IsWide ? PanelWidth + Safe.Left : Wide;
            _over.Width = Wide;
            if (!IsWide && !_panelOpen && !_swiping) _slide.X = -Wide;   // all of it is out of sight
        }

        internal void OpenPanel()
        {
            if (!NoteStore.IsOpen) return;
            _panelOpen = true;
            if (IsWide) Settings["SidebarCollapsed"] = "0";
            else Note.HideKeyboard();
            Settle();
        }

        internal void ClosePanel(bool atOnce = false)
        {
            _panelOpen = false;
            if (IsWide) Settings["SidebarCollapsed"] = "1";
            Settle(!atOnce);
        }

        private void Settle(bool animate = true)
        {
            _beside.IsVisible = IsWide && _panelOpen;
            Slide(_panelOpen ? 0 : -Wide, animate);
            Note.Place();
        }

        // Where text runs from right to left the whole app is mirrored, and so is this.
        private void Slide(double to, bool animate)
        {
            bool shown = !IsWide && (to > -Wide || _swiping);
            bool slides = animate && Moves;
            if (shown && !_over.IsVisible && (slides || _swiping))
            {
                // The list makes only the rows that have room on the screen, and sliding doesn't make it look again.
                (double from, _slide.Transitions) = (_slide.X, null);
                (_over.IsVisible, _slide.X) = (true, 0);
                UpdateLayout();
                _slide.X = from;
            }
            _slide.Transitions = slides ? [new DoubleTransition { Property = TranslateTransform.XProperty, Duration = TimeSpan.FromMilliseconds(190), Easing = new CubicEaseOut() }] : null;
            _scrim.Transitions = slides ? [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(190) }] : null;
            if (shown) _over.IsVisible = _scrim.IsVisible = true;
            _slide.X = IsWide ? 0 : to;
            _scrim.Opacity = IsWide ? 0 : 1 + to / Wide;
            TellReaders();
            if (shown) return;
            // Out of sight it must also be out of the way of keys and screen readers.
            void Hide()
            {
                if (!_panelOpen && !_swiping || IsWide) _over.IsVisible = _scrim.IsVisible = false;
                TellReaders();
            }
            if (slides) DispatcherTimer.RunOnce(Hide, TimeSpan.FromMilliseconds(210)); else Hide();
        }

        // ---- The swipe ----

        private Point _swipeFrom;
        private ulong _swipeSince;
        private bool _swipeMayStart, _swiping;
        private double _swipeStartX;

        private void SwipePressed(object? sender, PointerPressedEventArgs e)
        {
            _swipeMayStart = e.Pointer.Type == PointerType.Touch && e.Pointer.IsPrimary && !IsWide && NoteStore.IsOpen && _layers.Count == 0
                && !(e.Source is Visual v && v.GetSelfAndVisualAncestors().Any(a => a is FormatBar or Calculator));
            (_swipeFrom, _swipeSince) = (e.GetPosition(this), e.Timestamp);
        }

        private void SwipeMoved(object? sender, PointerEventArgs e)
        {
            if (!_swipeMayStart && !_swiping) return;
            var moved = e.GetPosition(this) - _swipeFrom;
            if (!_swiping)
            {
                // Selecting text takes the finger for itself, and so does scrolling once it has begun.
                if (Note.IsSelecting || Math.Abs(moved.Y) > 14) { _swipeMayStart = false; return; }
                if (Math.Abs(moved.X) < 14 || Math.Abs(moved.X) < Math.Abs(moved.Y) * 1.5) return;
                if (moved.X > 0 == _panelOpen) { _swipeMayStart = false; return; }
                _swiping = true;
                _swipeStartX = moved.X;
                e.Pointer.Capture(this);
            }
            double x = (_panelOpen ? 0 : -Wide) + moved.X - _swipeStartX;
            Slide(Math.Clamp(x, -Wide, 0), animate: false);
            e.Handled = true;
        }

        private void SwipeReleased(object? sender, PointerReleasedEventArgs e)
        {
            _swipeMayStart = false;
            if (!_swiping) return;
            _swiping = false;
            e.Pointer.Capture(null);
            e.Handled = true;
            double moved = e.GetPosition(this).X - _swipeFrom.X, speed = moved / Math.Max(1, e.Timestamp - _swipeSince);
            // A flick is enough. A slow drag has to pass the middle.
            bool open = Math.Abs(speed) > 0.45 ? speed > 0 : _slide.X > -Wide / 2;
            bool wasOpen = _panelOpen;
            if (open) OpenPanel(); else ClosePanel();
            if (open && !wasOpen) PanelTip(swiped: true);
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            if (!_swiping) return;
            _swiping = false;
            Settle();
        }

        // ---- Keys of a real keyboard ----

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled) return;
            try { Press(e); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Failed(ex); }
        }

        private void Press(KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { e.Handled = Back(); return; }
            if (_layers.Count > 0 || !NoteStore.IsOpen) return;
            if (e.KeyModifiers == KeyModifiers.Control)
                switch (e.Key)
                {
                    case Key.N: NewNote(); e.Handled = true; break;
                    case Key.F: Note.OpenFind(); e.Handled = true; break;
                    case Key.S: Note.SaveNow(); e.Handled = true; break;
                    case Key.M: Note.OpenDictation(); e.Handled = true; break;
                }
            else if (e.Key == Key.F4) { Note.PickNext(); e.Handled = true; }
            else if (e.Key == Key.F5) { Note.ToggleCalculator(); e.Handled = true; }
            else if (e.Key == Key.F7) { Note.OpenSketchPad(); e.Handled = true; }
            else if (e.Key == Key.F9) { if (_panelOpen) ClosePanel(); else OpenPanel(); e.Handled = true; }
        }
    }
}
