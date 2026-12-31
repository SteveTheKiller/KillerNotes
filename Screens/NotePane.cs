using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Surface;

namespace KillerNotes.Screens
{
    /// <summary>The open note over the whole screen, with its title as the first line of it.</summary>
    internal sealed class NotePane : Grid
    {
        private static readonly TimeSpan SaveAfter = TimeSpan.FromSeconds(2), RetryAfter = TimeSpan.FromSeconds(10);

        private readonly AppView _app;
        private readonly DispatcherTimer _save, _wake, _reread;
        private TextBox? _title;
        private NameStroke? _titleStroke;
        private string _titleColor = "";
        private Tap? _panelButton;
        private ScrollViewer? _scroll, _aside;
        private Grid? _both;   // the note, and beside it how it looks where there is room for the two
        private Border? _edge;
        private FormatBar? _bar;
        private Border? _banner, _empty;
        private FindBar? _find;
        private SelectionBar? _selection;
        private bool _dirty;
        private string _problem = "", _titleWas = "";

        internal NotePane(AppView app)
        {
            _app = app;
            RowDefinitions = new("Auto,Auto,Auto,*,Auto,Auto");
            _save = new DispatcherTimer { Interval = SaveAfter };
            _save.Tick += (_, _) => SaveNow();
            _wake = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            _wake.Tick += (_, _) => { _wake.Stop(); Dim(0.65); };
            _reread = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };   // as on the desktop
            _reread.Tick += (_, _) => ReadAgain();
            SizeChanged += (_, _) => Dispatcher.UIThread.Post(Fit);
            AddHandler(PointerPressedEvent, (_, _) => EndFade(), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        }

        private Kit K => _app.Kit;
        private Words W => _app.Kit.W;

        internal OpenNote? Current { get; private set; }
        internal NoteSurface? Surface { get; private set; }
        internal NoteEditor? Editor => Surface?.Editor;
        internal TextBox? Title => _title;
        internal FormatBar? Bar => _bar;
        internal FindBar? Find => _find;
        internal bool IsSelecting => Shown?.IsSelecting == true || _drawn?.IsSelecting == true;

        // ---- Building ----

        /// <summary>Everything around the note, in the theme and language in use. The note itself stays.</summary>
        internal void Build()
        {
            EndFade();
            Leave();
            Children.Clear();
            (_find, _selection, _banner) = (null, null, null);
            // The ground is one over the whole screen, also behind the status bar, so the app has it with its ink
            // and its grain. This still takes the finger everywhere.
            Background = Brushes.Transparent;

            _scroll = new Scroller { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            _aside = new Scroller { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            _edge = new Border { Width = 1, Background = K.P.Flat("PaneBorderBrush") };
            SetColumn(_edge, 1);
            SetColumn(_aside, 2);
            _both = new Grid { Children = { _scroll, _edge, _aside } };
            SetRow(_both, 3);
            Children.Add(_both);

            _empty = new Border { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Opacity = LogoOpacity, Child = Kit.AppIcon(96), IsVisible = Current == null, IsHitTestVisible = false };
            SetRow(_empty, 3);
            Children.Add(_empty);

            _bar = new FormatBar(_app, this) { IsVisible = false };
            SetRow(_bar, 4);
            Children.Add(_bar);

            // Small and out of the way, and still there for whoever cannot swipe or has the screen read out.
            // It is on the panel's side, before the title, and scrolls away with that, or it would cover the
            // beginning of the lines.
            _panelButton = Round("right", W.Name("TT_ExpandSidebar"), OpenPanel, 15);
            _panelButton.HorizontalAlignment = HorizontalAlignment.Left;
            _panelButton.VerticalAlignment = VerticalAlignment.Top;
            _panelButton.Margin = new(ButtonEdge, 8, 0, 0);
            var scrolled = new TranslateTransform();
            _panelButton.RenderTransform = scrolled;
            _scroll.PropertyChanged += (_, change) => { if (change.Property == ScrollViewer.OffsetProperty) { scrolled.Y = -((Vector)change.NewValue!).Y; MoveViews(); } };
            _aside.PropertyChanged += (_, change) => { if (change.Property == ScrollViewer.OffsetProperty) MoveViews(); };
            // Across from it, Markdown and HTML as they look, and their source again.
            _views = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = ButtonGap, Margin = new(0, 8, ButtonEdge, 0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, RenderTransform = new TranslateTransform(),
            };
            _views.Children.AddRange(Views.Select(v => Round(v.Icon, W["Preview_" + v.View], () => Pick(v.View), 19)));
            var beside = new Panel { ClipToBounds = true, Children = { _panelButton, _views } };
            SetRow(beside, 3);
            Children.Add(beside);
            BuildLine();
            if (_calculator != null) { _calculator = null; OpenCalculator(); }

            if (_drawn != null) Draw();   // it has colors of the theme in it
            Dress();
            ShowBanner();
            Place();
        }

        private Tap Round(string icon, string name, Action action, double size)
        {
            var tap = K.IconButton(icon, name, action, size);
            tap.Width = tap.Height = tap.MinWidth = tap.MinHeight = ButtonWide;
            (tap.CornerRadius, tap.BorderThickness, tap.BorderBrush) = (K.Round(ButtonWide / 2), new(1), K.Veil(0.3));
            tap.Colors(K.Over(K.P.Color("TextBrush"), 0.09), K.P.Flat("RowHoverBrush"));
            (tap.Focusable, tap.Opacity) = (false, 0.65);
            if (AppView.Moves) tap.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(220) }];
            return tap;
        }

        // The round buttons step back while somebody types.
        private void Dim(double opacity)
        {
            _panelButton?.Opacity = opacity;
            if (_views != null) foreach (var tap in _views.Children) tap.Opacity = opacity;
        }

        private static readonly (string Icon, Preview View)[] Views = [("split", Preview.Split), ("eye", Preview.Rendered), ("code", Preview.Source)];
        private StackPanel? _views;
        private Tap[] _lineViews = [];

        // Offers the looks that the note does not have now, and both beside each other where they fit.
        private void FollowView()
        {
            if (_views == null) return;
            for (int i = 0; i < Views.Length; i++)
                _views.Children[i].IsVisible = _lineViews[i].IsVisible = Kind != Reads.Plain && Views[i].View != View && (Views[i].View != Preview.Split || FitsSplit);
            _views.IsVisible = !HasLine;
            MoveViews();
            TurnTitle();
        }

        // They scroll away with what is under them, which is the rendered half where there are two.
        private void MoveViews() => ((TranslateTransform)_views!.RenderTransform!).Y = -(View == Preview.Split ? _aside! : _scroll!).Offset.Y;

        private void OpenPanel()
        {
            _app.OpenPanel();
            _app.PanelTip(swiped: false);
        }

        // ---- The line at the top in full screen ----

        private const double ButtonEdge = 8, ButtonWide = 42, ButtonGap = 8, PageEdge = 18, LineTall = 50, LineTool = 44;
        private DockPanel? _line;
        private Tap? _linePanel, _undo, _redo, _findButton, _newNote;

        // Three buttons before a camera and up to three behind it. The note scrolls under the line.
        private void BuildLine()
        {
            _line = new DockPanel { Margin = new(6, 0), LastChildFill = false, IsVisible = false };
            Tap Put(string icon, string name, Action action, Dock side, double size = 19)
            {
                var tap = K.IconButton(icon, name, action, size, LineTool);
                tap.Focusable = false;   // the keyboard stays for whoever is typing
                DockPanel.SetDock(tap, side);
                _line.Children.Add(tap);
                return tap;
            }
            _linePanel = Put("right", W.Name("TT_ExpandSidebar"), OpenPanel, Dock.Left, 15);
            _undo = Put("undo", W["Phone_Undo"], () => Editor?.Undo(), Dock.Left);
            _redo = Put("redo", W["Phone_Redo"], () => Editor?.Redo(), Dock.Left);
            _newNote = Put("plus", W["Card_NewNote"], () => _app.NewNote(), Dock.Right, 18);
            _findButton = Put("search", W.Name("TT_FindRail"), () => { if (_find == null) OpenFind(); else CloseExtras(); }, Dock.Right);
            _lineViews = [.. Views.Reverse().Select(v => Put(v.Icon, W["Preview_" + v.View], () => Pick(v.View), Dock.Right)).Reverse()];   // docked from the end inward
            Children.Insert(0, _line);
        }

        // A phone on its side has no height to give away.
        private bool HasLine => _app.Settings.Is("FullScreen") && NoteStore.IsOpen && _app.Tall >= 480;

        private void FollowLine()
        {
            if (_line == null) return;
            bool writes = Current?.CanEdit == true && !IsRendered;
            _undo!.IsEnabled = writes && Editor!.CanUndo;
            _redo!.IsEnabled = writes && Editor!.CanRedo;
            _findButton!.IsEnabled = Current != null;
            _newNote!.IsVisible = !NoteStore.IsReadOnly;
        }

        // Puts the note in, with a title line and the colors of the theme.
        private void Dress()
        {
            if (Surface == null || Current == null || _scroll == null) return;
            string color = NoteStore.IsOpen ? NoteStore.GetNote<NoteRecord>(Current.Id)?.TitleColor ?? "" : "";
            string text = _title?.Text ?? Current.Title;
            CheckTitle();
            _titleWas = text;
            _title = K.Box(W["Untitled"], 23);
            _title.Text = text;
            _title.TextWrapping = TextWrapping.Wrap;
            _title.IsReadOnly = !Current.CanEdit;
            _titleStroke = new NameStroke(_title, "note " + Current.Id);
            ColorTitle(color);
            TurnTitle();
            _title.Margin = new(0, 0, 0, 14);
            _title.SizeChanged += (_, _) => TurnTitle();   // the numbers of the lines take some of its width
            _title.Cursor = new Cursor(StandardCursorType.Ibeam);
            AutomationProperties.SetName(_title, W["A11y_NoteTitle"]);
            AutomationProperties.SetHeadingLevel(_title, 1);
            TextInputOptions.SetReturnKeyType(_title, TextInputReturnKeyType.Next);
            TextInputOptions.SetAutoCapitalization(_title, true);
            _title.TextChanged += (_, _) => { TurnTitle(); CheckTitle(); ColorTitle(_titleColor); };
            _title.KeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Enter or Key.Down) || Shown is not { } shown) return;
                e.Handled = true;
                shown.Focus();
                shown.Editor.MoveTo(default);
            };
            // It wraps and never scrolls. Cutting it at its edge only cuts letters, as in a full line that reads
            // right to left, which the space at its end pushes out a little.
            _title.Loaded += (box, _) => { foreach (var part in ((TextBox)box!).GetSelfAndVisualDescendants()) part.ClipToBounds = false; };
            // While it is typed in it looks like any other field.
            _title.GotFocus += (_, _) => { PlaceBar(); ColorTitle(_titleColor); };
            _title.LostFocus += (_, _) => { PlaceBar(); ColorTitle(_titleColor); };
            Shown!.Header = new Panel { Children = { _titleStroke, _title } };
            Dress(Surface);
            Surface.IsReadOnly = !Current.CanEdit;
            NumberLines();
            Arrange();
        }

        private void Dress(NoteSurface surface)
        {
            surface.FontFamily = Kit.Sans;
            surface.FontSize = 16;
            surface.Foreground = K.P.Flat("TextBrush");
            surface.Accent = K.P.Color("PrimaryBrush");
            surface.SelectionInk = K.P.HasInk ? K.P.FillColor : null;
            surface.NameOf = part => part.Kind == NodeKind.Table ? "" : W[RecordingOf(part) != null ? "Dict_Chip" : "SketchCard_Image"];
        }

        // Puts one or both of them on the screen. One that is there already stays, and keeps the keyboard.
        private void Arrange()
        {
            if (_both == null) return;
            if (_drawn != null)
            {
                Dress(_drawn);
                _drawn.IsReadOnly = true;
            }
            NameSurface();
            bool isSplit = View == Preview.Split;
            _scroll!.Content = Shown;
            _aside!.Content = isSplit ? _drawn : null;
            _both.ColumnDefinitions = new(isSplit ? "*,Auto,*" : "*,Auto,0");
            _edge!.IsVisible = _aside.IsVisible = isSplit;
        }

        /// <summary>Numbers the lines of the note, or not. Markdown has them beside its source only.</summary>
        internal void NumberLines() => Surface?.LineNumbers = _app.Settings.Is("LineNumbers") ? K.P.Flat("DimTextBrush") : null;

        // The title reads the way of its first letter, like the lines under it. The room for the round
        // buttons stays on their sides.
        private void TurnTitle()
        {
            if (_title == null) return;
            var direction = ParagraphLayout.Reading(_title.Text ?? "") ?? FlowDirection;
            _title.FlowDirection = direction;
            _titleStroke?.FlowDirection = direction;
            // Beside the open panel there is no button. Under the panel the title stays where it is.
            bool isBeside = !HasLine && !(_app.IsWide && _app.IsPanelOpen);
            double room = isBeside && Shown is { } shown ? Math.Max(0, ButtonEdge + ButtonWide + ButtonGap - shown.Left) : 0;
            // Beside each other, those of the looks stand over the rendered half, which has no title.
            int views = HasLine || View == Preview.Split ? 0 : _views?.Children.Count(tap => tap.IsVisible) ?? 0;
            double end = views == 0 ? 0 : ButtonEdge + views * (ButtonWide + ButtonGap) - PageEdge;
            _title.Padding = direction == FlowDirection ? new(room, 0, end, 0) : new(end, 0, room, 0);
        }

        /// <summary>Follows the safe parts of the screen, the keyboard and the panel.</summary>
        internal void Place()
        {
            if (_panelButton == null) return;
            var safe = _app.Safe;
            double left = _app.IsWide && _app.IsPanelOpen ? 0 : safe.Left;
            Margin = new(left, HasLine ? _app.HeadTop : safe.Top, safe.Right, 0);
            _panelButton.IsVisible = !HasLine && !_app.IsPanelOpen && NoteStore.IsOpen;
            _line!.IsVisible = HasLine;
            _line.Height = Math.Max(LineTall, _app.Hole?.Bottom ?? 0);
            _linePanel!.IsVisible = !(_app.IsWide && _app.IsPanelOpen);
            FollowLine();
            PlaceBar();
            FollowView();
        }

        private void PlaceBar()
        {
            if (_bar == null) return;
            bool typing = Surface is { IsFocused: true } && Current?.CanEdit == true && _find == null;
            _bar.IsVisible = typing && (_app.IsKeyboardOpen || _app.Host.HasKeyboard);
            // The calculator makes room for the on-screen keyboard and is back when that is gone.
            bool counts = _calculator != null && !_app.IsKeyboardOpen;
            _calculator?.IsVisible = counts;
            _calculator?.Place(_app.Bounds.Height, _app.Safe.Bottom);
            // With a real keyboard it stands at the bottom of the screen, where the system draws its own bar.
            double below = counts ? 0 : _app.Safe.Bottom;
            _bar.Padding = new(0, 0, 0, below);
            _bar.Height = FormatBar.Tall + below;
            // What stands below the note keeps clear of the system's bar. With nothing there, the note does.
            // The rendered half has no title beside the round buttons, so it begins under them.
            foreach (var surface in new[] { Shown, _drawn })
                surface?.Page = new(PageEdge, HasLine ? 6 : surface == Shown ? 12 : 8 + ButtonWide + 6, PageEdge, 40 + (_bar.IsVisible || counts ? 0 : _app.Safe.Bottom));
        }

        // ---- The calculator ----

        private Calculator? _calculator;
        private CalcEngine _counting = new();

        internal bool IsCalculatorOpen => _calculator != null;

        internal void ToggleCalculator()
        {
            if (CloseCalculator()) return;
            HideKeyboard();
            OpenCalculator();
            Kit.Focus(_calculator!);
        }

        private void OpenCalculator()
        {
            _calculator = new Calculator(_app, this, _counting);
            SetRow(_calculator, 5);
            Children.Add(_calculator);
            PlaceBar();
            _app.Side.ShowCalculator();
        }

        /// <summary>True when it was open. Its number is there again next time.</summary>
        internal bool CloseCalculator()
        {
            if (_calculator == null) return false;
            Children.Remove(_calculator);
            _calculator = null;
            PlaceBar();
            _app.Side.ShowCalculator();
            return true;
        }

        /// <summary>Forgets what was counted too, when the notes are locked.</summary>
        internal void PutCalculatorAway()
        {
            CloseCalculator();
            _counting = new();
        }

        // ---- The sketchpad ----

        /// <summary>Opens a new sheet, or a picture of the note to draw on.</summary>
        internal void OpenSketchPad(NotePosition at = default, NoteNode? picture = null)
        {
            if (!TakesPictures()) return;
            if (picture != null && Current?.HeldBy(picture) == null && NoteStore.IsOnTheWay(picture["ToolTip"], picture.Picture?.Bytes))
            {
                _app.Toast(W["Sync_PictureWaits"]);
                return;
            }
            HideKeyboard();
            try
            {
                var page = new SketchPage(_app, this, at, picture);
                _app.Show(page, page.Closed);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { _app.Host.Log(ex); _app.Toast(W["St_OnlyImages"]); }
        }

        // Says why when the open note cannot hold a drawing or a recording.
        private bool TakesPictures()
        {
            string no = Current == null ? W["St_CalcNoNote"] : Current.IsMarkdown ? W["St_MarkdownNoObjects"] : Current.CanEdit ? "" : Reason();
            if (no.Length > 0) _app.Toast(no);
            return no.Length == 0;
        }

        // ---- Dictation ----

        internal void OpenDictation()
        {
            if (_app.Host.Sound == null || !TakesPictures()) return;
            HideKeyboard();
            _app.Player.Stop();
            var page = new DictationPage(_app, this);
            _app.Show(page, page.Closed);
        }

        /// <summary>Puts a recording of the note on the pad.</summary>
        internal async Task EditRecording(NotePosition at, NoteNode picture, Attachment recording)
        {
            if (!TakesPictures() || await Heard(recording) is not { } wav) return;
            // Reading a long one takes a moment, and something else may be open by then.
            if (_app.Front != null || Editor is not { } editor || !ReferenceEquals(editor.PictureAt(at), picture)) return;
            HideKeyboard();
            _app.Player.Stop();
            var page = new DictationPage(_app, this, at, picture, wav);
            _app.Show(page, page.Closed);
        }

        /// <summary>Turns a recording of the note into text, once there is a model for what is spoken.</summary>
        internal void Transcribe(NotePosition at, NoteNode picture, Attachment recording)
        {
            if (!TakesPictures()) return;
            // The page is there at once, however long it takes to read the recording.
            byte[]? known = _heard?.Hash == recording.Hash ? _heard.Value.Wav : null;
            Transcribe(at, picture, () => known ?? Sounds.Read(_app.Host, recording), recording.DurationMs);
        }

        internal void Transcribe(NotePosition at, NoteNode picture, byte[] wav) => Transcribe(at, picture, () => wav, WavEdit.DurationMs(wav));

        private void Transcribe(NotePosition at, NoteNode picture, Func<byte[]?> sound, int length)
        {
            if (_app.Host.Speech == null) return;
            HideKeyboard();
            _app.Player.Stop();
            if (_app.Speech.Model is not { } model) { _app.Show(new SpeechPage(_app, () => Transcribe(at, picture, sound, length))); return; }
            var page = new TranscriptPage(_app, this, at, picture, sound, length, model);
            _app.Show(page, page.Closed);
        }

        private (string Hash, byte[] Wav)? _heard;   // the one that was played last

        // A recording as sound. Says so when it cannot be had.
        private async Task<byte[]?> Heard(Attachment recording)
        {
            if (_heard?.Hash == recording.Hash) return _heard.Value.Wav;
            var wav = await Sounds.Open(_app.Host, recording);
            if (wav == null) _app.Toast(W["Dict_Missing"]);
            else if (Current != null) _heard = (recording.Hash, wav);
            return wav;
        }

        /// <summary>The recording that a picture in the note stands for, also in a note that can only be read.</summary>
        internal Attachment? RecordingOf(NoteNode picture) =>
            !Attachments.TryParseMarker(picture["ToolTip"], out var kind, out string hash) || kind != AttachmentKind.Recording ? null
                : Current?.Held(hash) ?? NoteStore.GetAttachment(hash);

        internal bool IsPlaying(Attachment recording) => _app.Player.IsPlaying && IsOn(recording);

        /// <summary>It is this one that plays or was paused.</summary>
        internal bool IsOn(Attachment recording) => _heard?.Hash == recording.Hash && _app.Player.Holds(_heard.Value.Wav);

        internal async Task PlayOrPause(Attachment recording)
        {
            if (IsPlaying(recording)) { _app.Player.Pause(); return; }
            int from = IsOn(recording) ? _app.Player.At : 0;
            var note = Current;
            if (await Heard(recording) is not { } wav || _app.IsAway || _app.Front != null || !ReferenceEquals(note, Current)) return;
            if (!_app.Player.Play(wav, from)) _app.Toast(W["Dict_Missing"]);
        }

        /// <summary>The picture that is selected, if nothing else is.</summary>
        internal (NotePosition At, NoteNode Picture)? PictureHere() =>
            Touched?.Editor is { HasSelection: true } editor && editor.Start.Block == editor.End.Block && editor.End.Offset - editor.Start.Offset == 1
                && editor.PictureAt(editor.Start) is { Picture: not null } picture ? (editor.Start, picture) : null;

        private bool PictureTapped(NotePosition at, NoteNode picture, Rect place)
        {
            if (picture.Picture == null) return false;
            HideKeyboard();
            Editor!.Select(at, new(at.Block, at.Offset + 1));
            return true;   // its bar comes with the tap itself, below
        }

        // ---- Opening and closing ----

        /// <summary>Saves what is open and shows another note. False when either did not work.</summary>
        internal bool Open(long id)
        {
            if (Current?.Id == id && Current.CanEdit) return true;
            if (!SaveNow()) return false;
            OpenNote? note;
            try { note = OpenNote.Load(id); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _app.Host.Log(ex);
                _app.Toast(W.Of("St_NoteLoadFailed", ex.Message));
                return false;
            }
            if (note == null) return false;
            Clear();
            Current = note;
            Surface = new NoteSurface(note.Note);
            Listen(Surface);
            Editor!.Changed += EditorChanged;
            _title = null;
            if (_empty != null) _empty.IsVisible = false;
            // Markdown and HTML open as they were looked at last. One with nothing in it is there to be written.
            Kind = Read();
            _wanted = Kind != Reads.Plain && !string.IsNullOrWhiteSpace(Source) && Enum.TryParse(_app.Settings["PreviewMode"], out Preview last) && Enum.IsDefined(last) ? last : Preview.Source;
            View = Fitting;
            if (View != Preview.Source) Draw();
            Dress();
            ShowBanner();
            Place();
            _bar?.Follow();
            return true;
        }

        private const double LogoOpacity = 0.35;
        private IDisposable? _fade;

        internal bool ShowsLogo => _empty?.IsVisible == true;

        /// <summary>Holds the logo of an empty pane for a moment, then fades it into the open note. A touch
        /// shows the note at once.</summary>
        internal void FadeIn()
        {
            if (!AppView.Moves || _empty is not { } logo || _scroll is not { } page) return;
            EndFade();
            page.Opacity = 0;
            logo.IsVisible = true;
            _fade = DispatcherTimer.RunOnce(() =>
            {
                static Transitions Slowly() => [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(500) }];
                (logo.Transitions, page.Transitions) = (Slowly(), Slowly());
                (logo.Opacity, page.Opacity) = (0, 1);
                _fade = DispatcherTimer.RunOnce(EndFade, TimeSpan.FromMilliseconds(550));
            }, TimeSpan.FromMilliseconds(1000));
        }

        private void EndFade()
        {
            if (_fade == null) return;
            _fade.Dispose();
            _fade = null;
            (_empty!.Transitions, _scroll!.Transitions) = (null, null);
            (_empty.Opacity, _scroll.Opacity) = (LogoOpacity, 1);
            _empty.IsVisible = Current == null;
        }

        /// <summary>Takes the note off the screen. Whoever calls it has saved or given up what was in it.</summary>
        internal void Clear()
        {
            EndFade();
            _save.Stop();
            CloseExtras();
            _dirty = false;
            _problem = "";
            _seen = null;
            _app.Player.Stop();
            _heard = null;
            Leave();
            _reread.Stop();
            (Surface, _drawn, Current, _title, _touched, Kind) = (null, null, null, null, null, Reads.Plain);
            View = _wanted = Preview.Source;
            Arrange();
            if (_empty != null) _empty.IsVisible = true;
            ShowBanner();
            PlaceBar();
        }

        /// <summary>Loads the open note again after something else changed it in the database.</summary>
        internal void Reload()
        {
            if (Current is not { } note) return;
            long id = note.Id;
            Clear();
            Open(id);
        }

        /// <summary>Something of the open note arrived from another device, and nothing in it is unsaved. Whoever reads or
        /// writes in it stays where they are. False when the note is gone.</summary>
        internal bool ShowArrived()
        {
            if (Current is not { } note || Shown is not { } shown) return true;
            if (NoteStore.GetNote<NoteRecord>(note.Id) is not { } row) return false;
            if (row.IsDeleted == (note.Why == OpenNote.State.InTrash) && NoteStore.StampNow(note.Id) == note.Stamp)
            {
                // Another color or group is no reason to lose the undo steps.
                ColorTitle(row.TitleColor);
                return true;
            }
            var (anchor, caret, page) = (Editor!.Anchor, Editor.Caret, shown.Offset);
            var (inNote, inTitle, letter, view, beside, sought) = (shown.IsFocused, _title?.IsFocused == true, _title?.CaretIndex ?? 0, _wanted, _drawn?.Offset ?? default, _find?.Sought);
            Reload();
            if (Current == null) return true;   // it said why
            Show(view);
            Editor!.Select(anchor, caret);
            if (sought != null) { OpenFind(); _find!.Look(sought); }
            else if (inTitle) { Kit.Focus(_title!); _title!.CaretIndex = Math.Min(letter, _title.Text?.Length ?? 0); }
            else if (inNote) Kit.Focus(Shown!);
            UpdateLayout();   // it goes to the caret first
            Shown!.Offset = page;
            _drawn?.Offset = beside;
            return true;
        }

        internal void StartTyping(bool inBody)
        {
            if (Surface == null || Current?.CanEdit != true) return;
            Kit.Focus(inBody ? Surface : _title!);
        }

        internal void HideKeyboard()
        {
            HideSelectionBar();
            if (TopLevel.GetTopLevel(this)?.FocusManager is { } focus && (Shown?.IsFocused == true || _drawn?.IsFocused == true || _title?.IsFocused == true || _find != null)) focus.Focus(null);
        }

        /// <summary>Gives the title its note's color, or the theme's gray: a stroke in it, or in 98SE letters in it.</summary>
        internal void ColorTitle(string color)
        {
            _titleColor = color;
            if (_title == null) return;
            bool has = Color.TryParse(color, out var own);
            _titleStroke!.Ink = null;
            if (!NameStroke.Has(K.P)) _title.Foreground = has ? new SolidColorBrush(own) : K.P.Flat("TextBrush");
            else if (_title.IsFocused || string.IsNullOrEmpty(_title.Text) || !has && _title.Text == W["Untitled"]) _title.Foreground = K.P.Flat("TextBrush");
            else
            {
                var (ink, letters) = K.P.Stroke(has ? own : K.P.PlainStroke, "PaneBrush");
                (_titleStroke.Ink, _title.Foreground) = (ink, new SolidColorBrush(letters));
            }
        }

        /// <summary>The note was renamed in its menu.</summary>
        internal void Retitle(string title)
        {
            if (_title != null) _title.Text = title;
            SaveNow();
        }

        // ---- Markdown and HTML as they look ----

        internal enum Reads { Plain, Markdown, Html }

        /// <summary>What the note's text reads as. Not what it is stored as: a note stored as Markdown always reads as
        /// that, and any other by what is in it, unless that was switched off. The desktop apps have the same rule
        /// (Shell/Preview.cs).</summary>
        internal Reads Kind { get; private set; }

        private string Source => Editor is not { } editor ? "" : Current?.IsMarkdown == true ? MarkdownNote.TextOf(editor.Note) : NoteText.Of(editor.Note);

        private Reads Read()
        {
            if (Current?.IsMarkdown == true) return Reads.Markdown;
            if (_app.Settings["DetectMarkdown"] == "off") return Reads.Plain;
            string text = Source;
            return MarkdownDetection.HasHtml(text) ? Reads.Html : MarkdownDetection.IsMarkdown(text) ? Reads.Markdown : Reads.Plain;
        }

        /// <summary>The text or the setting changed. A note that no longer reads as anything is its source again.</summary>
        internal void ReadAgain()
        {
            _reread.Stop();
            var kind = Read();
            if (kind == Reads.Plain) Show(Preview.Source);
            bool isNew = kind != Kind;
            Kind = kind;
            if (View == Preview.Split) DrawAgain();
            if (isNew) FollowView();
        }

        /// <summary>By the names the desktop apps save them under.</summary>
        internal enum Preview { Source, Rendered, Split }

        /// <summary>From this width on there is room for the source and how it looks beside each other. It is the note's
        /// own width, without the panel: a phone on its side has it, and a tablet when the panel leaves it. Each half is
        /// then about as wide as a small phone.</summary>
        internal const double SplitWidth = 600;

        internal bool FitsSplit => Bounds.Width >= SplitWidth;

        private Preview _wanted;   // what was picked. Where only one of the two fits, that is the source.
        private Preview Fitting => _wanted == Preview.Split && !FitsSplit ? Preview.Source : _wanted;

        /// <summary>What is on the screen.</summary>
        internal Preview View { get; private set; }

        // What the source describes. Nothing is ever saved from it: Surface and Editor stay the source's, whichever
        // is on the screen.
        private NoteSurface? _drawn;

        /// <summary>The source is out of sight.</summary>
        internal bool IsRendered => View == Preview.Rendered;

        /// <summary>The note as it is on the screen, with the title over it. Beside each other, that is the source.</summary>
        internal NoteSurface? Shown => IsRendered ? _drawn : Surface;

        private NoteSurface? _touched;

        /// <summary>The one a finger was on last, where there are two.</summary>
        internal NoteSurface? Touched => View == Preview.Split && _touched == _drawn ? _drawn : Shown;

        /// <summary>Shows Markdown or HTML as it looks, or its source again.</summary>
        internal void Show(bool rendered) => Show(rendered ? Preview.Rendered : Preview.Source);

        internal void Show(Preview view)
        {
            if (Kind == Reads.Plain) return;
            _wanted = view;
            Fit();
        }

        /// <summary>The same, and every such note opens like that from then on.</summary>
        internal void Pick(Preview view)
        {
            _app.Settings["PreviewMode"] = view.ToString();
            Show(view);
        }

        /// <summary>One after the other, as F4 does it on the desktop.</summary>
        internal void PickNext()
        {
            if (Kind != Reads.Plain) Pick(View switch { Preview.Source => Preview.Rendered, Preview.Rendered when FitsSplit => Preview.Split, _ => Preview.Source });
        }

        // The phone was turned, the panel came or went, or another one was picked.
        private void Fit()
        {
            if (Current == null) return;
            var view = Fitting;
            if (view != View)
            {
                // Beside each other or alone, the source stays as it is, with the keyboard and what is found in it.
                bool staysPut = !IsRendered && view != Preview.Rendered;
                if (staysPut) HideSelectionBar();
                else
                {
                    CloseExtras();
                    HideKeyboard();
                    Leave();
                }
                View = view;
                if (view == Preview.Source) _drawn = null; else Draw();
                if (staysPut) Arrange(); else Dress();
                Place();
            }
            FollowView();
        }

        // After typing. It stays where it was scrolled to.
        private void DrawAgain()
        {
            if (_drawn is not { } was) return;
            if (was.IsInUse) { _reread.Start(); return; }
            if (Touched == was) HideSelectionBar();
            long began = Environment.TickCount64;
            Draw();
            Arrange();
            PlaceBar();
            UpdateLayout();
            _drawn.Offset = was.Offset;
            // A long note on a slow phone takes a moment, which typing must not have to wait for all the time.
            _reread.Interval = TimeSpan.FromMilliseconds(Math.Max(250, 4 * (Environment.TickCount64 - began)));
        }

        /// <summary>Goes to a heading in whatever is on the screen.</summary>
        internal void GoTo(int block)
        {
            if (Editor is not { } editor) return;
            string Text(NoteEditor of, int at) => of.Blocks[at].IsParagraph ? Headings.PlainHeading(NoteInlines.Text(of.Blocks[at].Node)) : "";
            string wanted = Text(editor, block);
            // The same words can be a heading twice.
            int before = Enumerable.Range(0, block).Count(b => Text(editor, b) == wanted);
            int twin = _drawn == null ? -1 : Enumerable.Range(0, _drawn.Editor.Blocks.Count).Where(b => Text(_drawn.Editor, b) == wanted).Skip(before).DefaultIfEmpty(-1).First();
            if (twin >= 0) _drawn!.Editor.MoveTo(new(twin, 0));
            else if (IsRendered) Show(rendered: false);
            if (!IsRendered) editor.MoveTo(new(block, 0));
        }

        [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_drawn))]
        private void Draw()
        {
            string source = Source;
            NoteNode note;
            try { note = PreviewDocument.Themed(PreviewDocument.Render(source), Shade("CardBorderBrush"), Shade("TextBrush")); }
            // Such as quotes in quotes a few hundred times. The words are still there to read.
            catch (Exception ex) when (ex is not OutOfMemoryException) { note = MarkdownNote.ToNote(source); }
            _drawn = new NoteSurface(note) { LiveColors = true };
            Listen(_drawn);
            string Shade(string key) => FormattableString.Invariant($"#{K.P.Color(key).ToUInt32():X8}");
        }

        // The title stands on the one that is on the screen.
        private void Leave()
        {
            Surface?.Header = null;
            _drawn?.Header = null;
            _scroll?.Content = null;
            _aside?.Content = null;
        }

        private void Listen(NoteSurface surface)
        {
            surface.AddHandler(PointerPressedEvent, (_, _) =>
            {
                if (Touched != surface) HideSelectionBar();   // it was the other one's
                _touched = surface;
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            surface.GotFocus += (_, _) => { _touched = surface; PlaceBar(); };
            surface.LostFocus += (_, _) => PlaceBar();
            surface.Held += ShowSelectionBar;
            surface.Tapped += SurfaceTapped;
            // Once the new size is settled: the phone was turned, or the keyboard came or went.
            surface.SizeChanged += (_, _) => Dispatcher.UIThread.Post(PlaceSelectionBar);
            surface.PictureTapped = PictureTapped;
            surface.TextOnly = () => Current?.IsMarkdown == true;
            surface.Holding = hash => Current?.Held(hash) ?? (NoteStore.IsOpen ? NoteStore.GetAttachment(hash) : null);
            surface.TakeIn = attachment => Current?.Hold(attachment);
            surface.CopyFailed = () => _app.Toast(W["St_ClipBusy"]);
            surface.GoingOut = note => Current is { IsMarkdown: false } ? RecordingChoice.WordsOf(W, hash => surface.Holding(hash)).InPlaceOf(note) : note;
            surface.Copied = held =>
            {
                if (_app.Host.Speech != null && held.Any(a => a is { Kind: AttachmentKind.Recording, Transcript: null })) _app.Toast(W["Rec_CopyMissing"]);
            };
        }

        // ---- Saving ----

        private NoteNode? _seen;

        private void EditorChanged()
        {
            if (Editor is not { } editor) return;
            _bar?.Follow();
            FollowLine();
            if (!editor.HasSelection && !IsSelecting) HideSelectionBar();
            if (ReferenceEquals(editor.Note, _seen ?? Current?.Note)) return;   // only the caret moved
            _seen = editor.Note;
            Changed();
            // The calculator writes into the source while its looks are on the screen.
            if (IsRendered) ReadAgain();
            else { _reread.Stop(); _reread.Start(); }
            if (!IsRendered) return;
            Leave();
            Draw();
            Dress();
            Place();
        }

        // The text box tells of a change a moment later, and of the text it was made with too.
        private void CheckTitle()
        {
            if (_title == null || Current == null || (_title.Text ?? "") == _titleWas) return;
            _titleWas = _title.Text ?? "";
            NameSurface();
            Changed();
        }

        // A screen reader calls the note by its title.
        private void NameSurface()
        {
            string name = _title?.Text is { Length: > 0 } title ? title : W["Untitled"];
            if (Shown is { } shown) AutomationProperties.SetName(shown, name);
            if (View == Preview.Split && _drawn != null) AutomationProperties.SetName(_drawn, name + ", " + W["Preview_Rendered"]);
        }

        private void Changed()
        {
            _dirty = true;
            Dim(0.12);
            _wake.Stop();
            _wake.Start();
            _save.Interval = SaveAfter;
            _save.Stop();
            _save.Start();
        }

        internal bool IsDirty => _dirty;

        /// <summary>True while a finger or an input method has something in it that isn't in the note yet.</summary>
        internal bool IsInUse => Shown?.IsInUse == true || _drawn?.IsInUse == true || NoteSurface.IsComposing(this);

        /// <summary>True when nothing is left unsaved. A failure keeps the text on the screen, says so, and
        /// is tried again by itself.</summary>
        internal bool SaveNow()
        {
            CheckTitle();
            _save.Stop();
            if (!_dirty || Current == null || Editor == null) return true;
            try
            {
                long was = Current.Id;
                Current.Save((_title?.Text ?? "").Trim(), Editor.Note);
                _dirty = false;
                if (Current.Id != was) _app.Remember(Current.Id);
                if (_problem.Length > 0) { _problem = ""; ShowBanner(); }
                _app.Side.Refresh();
                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _app.Host.Log(ex);
                _problem = W.Of("Phone_SaveFailed", ex.Message);
                ShowBanner();
                _save.Interval = RetryAfter;
                _save.Start();
                return false;
            }
        }

        // ---- What has to be said above the note ----

        // Why the open note cannot be changed.
        private string Reason() => Current is { } note ? W.Reason(note) : "";

        private void ShowBanner()
        {
            if (_banner != null) Children.Remove(_banner);
            _banner = null;
            string text = Current == null ? "" : _problem.Length > 0 ? _problem : Reason();
            if (text.Length == 0) { Place(); return; }
            var line = K.Text(text, 13.5, "MenuTextBrush");
            var banner = new Surface { Child = line, Background = K.P["MenuBackgroundBrush"], BorderBrush = K.P["WarnBrush"], BorderThickness = new(3, 0, 0, 0), Padding = new(14, 9) };
            banner.Cover(K.P);
            _banner = banner;
            AutomationProperties.SetLiveSetting(_banner, AutomationLiveSetting.Polite);
            SetRow(_banner, 1);
            Children.Insert(0, _banner);
            Place();
        }

        // ---- Selection, links and checkboxes ----

        private void ShowSelectionBar()
        {
            if (Touched == null) return;
            HideSelectionBar();
            _selection = new SelectionBar(_app, this);
            SetRow(_selection, 3);
            Children.Add(_selection);
            PlaceSelectionBar();
        }

        private void PlaceSelectionBar()
        {
            if (_selection == null || Touched is not { } shown) return;
            var first = shown.CaretRect(shown.Editor.Start);
            var last = shown.CaretRect(shown.Editor.End);
            _selection.Margin = default;   // or where it stood before counts as part of its height
            _selection.Measure(new(Math.Max(0, shown.Bounds.Width - 24), double.PositiveInfinity));
            double tall = _selection.DesiredSize.Height, room = shown.Bounds.Height;
            // A keyboard on a phone held sideways leaves less room than it needs.
            if (tall > room) { HideSelectionBar(); return; }
            double above = first.Y - 12 - tall, below = last.Bottom + 12;
            // Where it fits on neither side, it stands on the side that has more room.
            double y = above >= 4 ? above : below + tall <= room - 4 || room - last.Bottom >= first.Y ? below : 4;
            // Over its own half where there are two.
            var half = (View == Preview.Split && shown == _drawn ? _aside! : _scroll!).Bounds;
            _selection.Margin = new(half.X + 12, Math.Clamp(y, 4, Math.Max(4, room - tall - 4)), _both!.Bounds.Width - half.Right + 12, 0);
        }

        internal void ShowSelection() => ShowSelectionBar();

        internal void HideSelectionBar()
        {
            if (_selection != null) Children.Remove(_selection);
            _selection = null;
        }

        private void SurfaceTapped(object? sender, TappedEventArgs e)
        {
            HideSelectionBar();
            if (Touched?.Editor is not { } editor || !ReferenceEquals(e.Source, Touched)) return;
            if (editor.HasSelection ? PictureHere() != null : LinkHere() != null) ShowSelectionBar();
            // The arrow at the start of a recording plays it. The rest of it only brings up the bar.
            var at = e.GetPosition(Surface);
            if (_app.Host.Sound != null && PictureHere() is { } here && RecordingOf(here.Picture) is { } recording
                && Surface!.PictureAt(at) is { Rect: var rect } && at.X < rect.X + rect.Height * Sounds.ArrowPart) _ = PlayOrPause(recording);
        }

        /// <summary>The address or the note that a link at the caret leads to.</summary>
        internal (string Text, Action Open)? LinkHere()
        {
            if (Touched?.Editor is not { } editor) return null;
            if (editor.LinkAtCaret()?["NavigateUri"] is { } address)
                return (address, () => Browse(address));
            var block = editor.Blocks[editor.Start.Block];
            if (block.IsParagraph && WikiLinks.TargetAt(NoteInlines.Text(block.Node), editor.Start.Offset) is { } title)
                return (title, () => _app.Watch(Follow(title)));
            return null;
        }

        private async void Browse(string address)
        {
            HideSelectionBar();
            if (LinkPolicy.AllowedHref(Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri : null) is not { } href
                || TopLevel.GetTopLevel(this)?.Launcher is not { } launcher || !await launcher.LaunchUriAsync(new Uri(href)))
                _app.Toast(W["St_LinkFailed"]);
        }

        private async Task Follow(string title)
        {
            HideSelectionBar();
            long id = NoteStore.ResolveTitle(title);
            if (id > 0) { _app.ShowNote(id); return; }
            if (NoteStore.IsReadOnly || !await Dialogs.Ask(_app, W.Of("Dlg_WikiNewHead", title), W["Dlg_WikiNewBody"], "plus", W["Btn_Create"]) || !SaveNow()) return;
            id = NoteStore.Create(title);
            _app.Side.Refresh();
            if (_app.ShowNote(id)) StartTyping(inBody: true);
        }

        // ---- Find ----

        internal void OpenFind()
        {
            if (Surface == null || _find != null) return;
            if (IsRendered) Show(rendered: false);   // what is found is marked in the source
            HideSelectionBar();
            _find = new FindBar(_app, this);
            SetRow(_find, 2);
            Children.Add(_find);
            Place();
            _find.Start();
        }

        /// <summary>Closes what stands over the note. True when there was something.</summary>
        internal bool CloseExtras()
        {
            bool any = _find != null || _selection != null;
            if (_find != null) Children.Remove(_find);
            _find = null;
            HideSelectionBar();
            Place();
            return any;
        }
    }

    /// <summary>Cut, copy and paste over the selected text, and the way into a link. A recording has a
    /// list of what can be done with it above them.</summary>
    internal sealed class SelectionBar : Surface
    {
        internal SelectionBar(AppView app, NotePane pane)
        {
            var (k, w, surface) = (app.Kit, app.Kit.W, pane.Touched!);
            var row = new WrapPanel();
            var list = new StackPanel();
            void Add(string key, Action action, string? text = null)
            {
                var tap = k.TextButton(text ?? w[key], action, "MenuTextBrush");
                tap.Focusable = false;   // the note keeps the keyboard
                row.Children.Add(tap);
            }
            (Tap Tap, Border Icon, TextBlock Text) AddRow(string icon, string text, Action action, Control? end = null)
            {
                var front = new Border { Width = 22, Margin = new(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Child = k.Icon(icon, 20, "MenuTextBrush") };
                var words = k.Text(text, 16, "MenuTextBrush");
                var line = new DockPanel { Children = { front } };
                if (end != null) { DockPanel.SetDock(end, Dock.Right); line.Children.Add(end); }
                line.Children.Add(words);
                var tap = k.Button(line, text, action);
                (tap.Focusable, tap.HorizontalAlignment, tap.HorizontalContentAlignment, tap.Padding) = (false, HorizontalAlignment.Stretch, HorizontalAlignment.Stretch, new(14, 0));
                list.Children.Add(tap);
                return (tap, front, words);
            }
            bool some = surface.Editor.HasSelection, writable = !surface.IsReadOnly;
            if (pane.LinkHere() is { } link) Add("Btn_Open", link.Open, w["Btn_Open"] + ": " + (link.Text.Length > 28 ? link.Text[..27] + "…" : link.Text));
            if (pane.PictureHere() is { } here)
            {
                bool isSound = Attachments.TryParseMarker(here.Picture["ToolTip"], out var kind, out _) && kind == AttachmentKind.Recording;
                if (isSound && app.Host.Sound != null && pane.RecordingOf(here.Picture) is { } recording)
                {
                    var time = k.Text("", 14, "MenuTextBrush", TextWrapping.NoWrap);
                    (time.FlowDirection, time.Opacity, time.Margin) = (FlowDirection.LeftToRight, 0.7, new(20, 0, 0, 0));
                    var play = AddRow("play", w["Dict_Play"], () => _ = pane.PlayOrPause(recording), time);
                    bool isPlaying = false;
                    _follow = () =>
                    {
                        bool plays = pane.IsPlaying(recording);
                        string name = w[plays ? "Dict_Pause" : "Dict_Play"];
                        if (plays != isPlaying) play.Icon.Child = k.Icon(plays ? "pause" : "play", 20, "MenuTextBrush");
                        isPlaying = plays;
                        play.Text.Text = name;
                        time.Text = (pane.IsOn(recording) ? DurationText.Format(app.Player.At) + " / " : "") + DurationText.Format(recording.DurationMs);
                        AutomationProperties.SetName(play.Tap, name);
                    };
                    _follow();
                    if (writable) AddRow("edit", w["Dict_EditRec"].TrimEnd('.', '…'), () => _ = pane.EditRecording(here.At, here.Picture, recording));
                    if (writable && app.Host.Speech != null) AddRow("transcribe", w["Dict_Transcribe"], () => pane.Transcribe(here.At, here.Picture, recording));
                    if (app.Host.Share != null) AddRow("share", w["Dict_Share"], () => Sheets.Share(app, recording));
                    list.Children.Add(new Border { Height = 1, Background = k.P["MenuBorderBrush"], Margin = new(0, 4) });
                    list.MinWidth = 264;   // so it does not get wider when the time does
                }
                else if (writable && !isSound) Add("Sketch_Title", () => pane.OpenSketchPad(here.At, here.Picture));
            }
            if (some && writable) Add("Ctx_Cut", () => { _ = surface.Cut(); pane.HideSelectionBar(); });
            if (some) Add("Ctx_Copy", () => { _ = surface.Copy(); pane.HideSelectionBar(); });
            if (writable) Add("Ctx_Paste", () => { _ = surface.Paste(); pane.HideSelectionBar(); });
            if (list.Children.Count == 0) Add("Ctx_SelectAll", () => { surface.Editor.SelectAll(); pane.HideSelectionBar(); pane.ShowSelection(); });
            else Padding = new(0, 4);
            list.Children.Add(row);
            Child = list;
            Background = k.Ground("MenuBackgroundBrush");
            BorderBrush = k.P["MenuBorderBrush"];
            BorderThickness = new(1);
            Cover(k.P);
            BoxShadow = k.Lift("0 4 16 0 #90000000");
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Top;
            if (_follow == null) return;
            AttachedToVisualTree += (_, _) => app.Player.Moved += _follow;
            DetachedFromVisualTree += (_, _) => app.Player.Moved -= _follow;
        }

        private readonly Action? _follow;   // keeps the time of a recording right
    }

    /// <summary>Looks for words in the open note.</summary>
    internal sealed class FindBar : Surface
    {
        private readonly AppView _app;
        private readonly NotePane _pane;
        private readonly TextBox _box;
        private readonly TextBlock _count;
        private List<(NotePosition Start, NotePosition End)> _found = [];
        private int _at = -1;
        private NoteNode? _searched;   // the note as it was when they were found

        internal FindBar(AppView app, NotePane pane)
        {
            (_app, _pane) = (app, pane);
            var (k, w) = (app.Kit, app.Kit.W);
            _box = k.Box(w.Name("TT_FindRail"));
            AutomationProperties.SetName(_box, w.Name("TT_FindRail"));
            TextInputOptions.SetReturnKeyType(_box, TextInputReturnKeyType.Search);
            _box.TextChanged += (_, _) => Look();
            _box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Go(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1); e.Handled = true; } };
            _count = k.Text("", 13, "DimTextBrush", TextWrapping.NoWrap);
            _count.Margin = new(8, 0);
            AutomationProperties.SetLiveSetting(_count, AutomationLiveSetting.Polite);
            var row = new DockPanel();
            foreach (var (icon, name, action) in new (string, string, Action)[]
                { ("close", w.Name("TT_FindClose"), () => pane.CloseExtras()), ("down", w.Name("TT_FindNext"), () => Go(1)), ("up", w.Name("TT_FindPrev"), () => Go(-1)) })
            {
                var tap = k.IconButton(icon, name, action, 16, 44);
                tap.Focusable = false;
                DockPanel.SetDock(tap, Dock.Right);
                row.Children.Add(tap);
            }
            DockPanel.SetDock(_count, Dock.Right);
            row.Children.Add(_count);
            row.Children.Add(k.Field(_box, before: k.Icon("search", 16, "DimTextBrush"), height: 44));
            Child = row;
            Padding = new(10, 6, 4, 6);
            Background = k.Ground("BackgroundBrush");
            Cover(k.P);
        }

        internal string Count => _count.Text ?? "";
        internal string Sought => _box.Text ?? "";

        internal void Start()
        {
            if (_pane.Editor is { HasSelection: true } editor && editor.Start.Block == editor.End.Block && editor.Blocks[editor.Start.Block].IsParagraph)
                _box.Text = NoteInlines.Text(editor.Blocks[editor.Start.Block].Node)[editor.Start.Offset..editor.End.Offset];
            Kit.Focus(_box);
        }

        internal void Look(string? text = null)
        {
            if (text != null) _box.Text = text;
            if (_pane.Editor is not { } editor) return;
            _found = Matches(editor, _box.Text ?? "");
            _searched = editor.Note;
            _at = -1;
            Go(0);
        }

        internal static List<(NotePosition, NotePosition)> Matches(NoteEditor editor, string text)
        {
            var found = new List<(NotePosition, NotePosition)>();
            if (text.Length == 0) return found;
            for (int b = 0; b < editor.Blocks.Count; b++)
            {
                if (!editor.Blocks[b].IsParagraph) continue;
                string line = NoteInlines.Text(editor.Blocks[b].Node);
                // What is found can be longer or shorter than what was typed, as signs that nobody sees do not
                // count. Typed alone, such a sign is found everywhere with no length at all.
                for (int at = 0, length; at < line.Length; at += length)
                {
                    int next = CultureInfo.CurrentCulture.CompareInfo.IndexOf(line.AsSpan(at), text, CompareOptions.IgnoreCase, out length);
                    if (next < 0 || length == 0) break;
                    at += next;
                    found.Add((new(b, at), new(b, at + length)));
                }
            }
            return found;
        }

        private void Go(int way)
        {
            if (_pane.Editor is not { } editor) return;
            var w = _app.Kit.W;
            // The note was changed since, so what was found may be somewhere else by now.
            bool isNew = !ReferenceEquals(editor.Note, _searched);
            if (isNew) (_found, _searched) = (Matches(editor, _box.Text ?? ""), editor.Note);
            if (_found.Count == 0) { _count.Text = string.IsNullOrEmpty(_box.Text) ? "" : w["St_FindNoMatches"]; return; }
            // The first one from where the reader is, then one after another and around the end.
            if (_at < 0) _at = Math.Max(0, _found.FindIndex(f => f.Start >= editor.Start));
            else if (isNew && way < 0) _at = _found.FindLastIndex(f => f.End <= editor.Start) is >= 0 and int before ? before : _found.Count - 1;
            else if (isNew) _at = Math.Max(0, _found.FindIndex(f => f.Start >= editor.End));
            else _at = (_at + way + _found.Count) % _found.Count;
            editor.Select(_found[_at].Start, _found[_at].End);
            _count.Text = w.Of("St_FindMatches", _at + 1, _found.Count);
        }
    }
}
