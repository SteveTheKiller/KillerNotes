using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using KillerNotes.Documents;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>
    /// The dictation pad over the whole screen: records, plays and cuts. Like a drawing, a recording goes
    /// into the note when the pad is left, whichever way that happens. One that is already in the note is
    /// put back in its place, and the note's history keeps the one before.
    /// </summary>
    internal sealed class DictationPage : Page
    {
        private const double Small = 48, Big = 76;
        private const int MostUndos = 8;

        /// <summary>A longer take could be more than the phone has room for while it is put into the note.</summary>
        internal const int LongestMs = 60 * 60 * 1000;

        private readonly NotePane _pane;
        private readonly DispatcherTimer _tick;
        private readonly TextBlock _time, _status;
        private readonly Tap _embed, _left, _main, _trash, _slice, _copy, _paste, _undo, _clear, _delete;
        private readonly StackPanel _cuts;
        private readonly List<byte[]> _before = [];

        private Take? _take;          // while recording
        private bool _paused, _wentOn;
        private byte[]? _wav, _kept;  // what is on the pad, and what of it is in the note
        private byte[]? _clip;

        // The picture in the note that stands for this recording, once there is one.
        private NotePosition _at;
        private NoteNode? _picture;

        internal DictationPage(AppView app, NotePane pane, NotePosition at = default, NoteNode? picture = null, byte[]? wav = null) : base(app)
        {
            (_pane, _at, _picture, _wav, _kept) = (pane, at, picture, wav, wav);
            Wave = new SoundView(K) { Margin = new(18, 0) };
            Wave.Sought += Seek;
            Wave.Let += () => { if (_wentOn && _wav != null) App.Player.Play(_wav, _ms); _wentOn = false; };
            _time = K.Text("", 34, wrap: TextWrapping.NoWrap);
            (_time.HorizontalAlignment, _time.FlowDirection) = (HorizontalAlignment.Center, FlowDirection.LeftToRight);
            _status = K.Text("", 14.5, "MutedTextBrush");
            _status.TextAlignment = TextAlignment.Center;
            _status.Margin = new(18, 0, 18, 8);
            AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);

            _embed = K.Primary("", () => App.Close(this));
            (_embed.HorizontalAlignment, _embed.VerticalAlignment, _embed.MinHeight, _embed.Padding) = (HorizontalAlignment.Right, VerticalAlignment.Center, 40, new(14, 0));
            var top = new DockPanel { Height = 52, Margin = new(6, 0) };
            var back = K.IconButton("back", W["Ctx_NavBack"], () => App.Close(this), 18);
            var title = K.Text(W["Dict_Title"], 20, wrap: TextWrapping.NoWrap);
            title.Margin = new(6, 0);
            AutomationProperties.SetHeadingLevel(title, 1);
            DockPanel.SetDock(back, Dock.Left);
            DockPanel.SetDock(_embed, Dock.Right);
            top.Children.AddRange([back, _embed, title]);

            Tap Cut(string icon, string key, Action action) => K.IconButton(icon, W[key], action, 24, Small);
            _slice = Cut("slice", "Dict_Slice", () => { Wave.Cut(); Follow(); });
            _copy = Cut("duplicate", "Dict_CopySeg", () => { var (from, to) = Piece(); _clip = WavEdit.Extract(_wav!, from, to); Follow(); });
            _paste = Cut("paste", "Dict_PasteSeg", () => Change(WavEdit.Insert(_wav!, _ms, _clip!), _ms));
            _undo = Cut("undo", "Dict_UndoEdit", Undo);
            _clear = Cut("clearslices", "Dict_ClearCuts", () => { Wave.Cuts.Clear(); Wave.InvalidateVisual(); Follow(); });
            _delete = Cut("cutout", "Dict_DeleteSeg", () => { var (from, to) = Piece(); Change(WavEdit.Remove(_wav!, from, to), from); });
            _cuts = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 4, Margin = new(0, 8, 0, 0), Children = { _slice, _copy, _paste, _undo, _clear, _delete } };

            _left = K.Button(new Panel(), "", () => { if (_take != null) Pause(); else Transcribe(); }, 56);
            _main = K.Button(new Panel(), "", () => _ = Main(), Big);
            _main.CornerRadius = K.P.Corner().TopLeft == 0 ? default : new(Big / 2);
            K.MakePrimary(_main);
            _trash = K.IconButton("trash", W["Btn_Delete"], () => _ = Discard(), 22, 56);
            var buttons = new Grid { ColumnDefinitions = new("56,Auto,56"), ColumnSpacing = 26, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 10, 0, 16), Children = { _left, _main, _trash } };
            Grid.SetColumn(_main, 1);
            Grid.SetColumn(_trash, 2);

            var all = new Grid { RowDefinitions = new("Auto,Auto,*,Auto,Auto,Auto") };
            foreach (var part in new Control[] { top, _time, Wave, _cuts, _status, buttons })
            {
                Grid.SetRow(part, all.Children.Count);
                all.Children.Add(part);
            }
            Wave.MaxHeight = 260;
            Child = all;

            _tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _tick.Tick += (_, _) => Heard();
            if (_wav != null) { Wave.Peaks = WavEdit.Envelope(_wav, 600); Wave.Progress = 0; }
            Follow();
        }

        internal SoundView Wave { get; }
        internal byte[]? Recording => _wav;
        internal bool IsRecording => _take != null;

        private int Length => _wav == null ? 0 : WavEdit.DurationMs(_wav);

        // ---- Recording ----

        private async Task Main()
        {
            if (_take != null) { Finish(); return; }
            if (_wav != null) { Play(); return; }
            if (App.Host.Sound is not { } sound) return;
            if (!await sound.MayRecord())
            {
                if (Parent != null) App.Toast(W["Phone_MicDenied"]);
                return;
            }
            // Something else may have happened while the system asked.
            if (Parent == null || _take != null || _wav != null || App.IsAway) return;
            App.Player.Stop();
            _take = new Take();
            if (!Listen()) { _take = null; Follow(); return; }
            _tick.Start();
            Follow();
        }

        private bool Listen()
        {
            var take = _take!;
            try
            {
                if (App.Host.Sound!.Record(take.Add)) { _paused = false; return true; }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); }
            App.Toast(W["Dict_NoMic"]);
            return false;
        }

        // Pausing lets the microphone go, so that the phone does not say it is in use.
        private void Pause()
        {
            if (_take == null) return;
            if (_paused) Listen();
            else { App.Host.Sound!.StopRecording(); _paused = true; }
            Heard();
            Follow();
        }

        private void Heard()
        {
            if (_take is not { } take) return;
            _time.Text = DurationText.Format(take.Ms);
            Wave.Peaks = take.Peaks;
            // The system can take the microphone away.
            if (take.Ms >= LongestMs || (!_paused && App.Host.Sound?.IsRecording != true)) Finish();
        }

        private void Finish()
        {
            if (_take is not { } take) return;
            _tick.Stop();
            if (!_paused) App.Host.Sound?.StopRecording();
            _wav = take.ToWav();
            (_take, _paused) = (null, false);
            if (_wav == null) { App.Toast(W["Dict_Empty"]); Wave.Peaks = []; }
            else Show(0);
            Follow();
        }

        private async Task Discard()
        {
            var wav = _wav;
            if (!await Dialogs.Ask(App, $"{W["Dict_Chip"]} {DurationText.Format(Length)}", null, W["Btn_Delete"]) || !ReferenceEquals(wav, _wav) || _picture != null) return;
            App.Player.Stop();
            (_wav, _ms, Wave.Progress, Wave.Peaks) = (null, 0, -1, []);
            _before.Clear();
            Wave.Cuts.Clear();
            Follow();
        }

        // ---- Playing ----

        private int _ms;   // where the playhead is

        private void Play()
        {
            if (App.Player.Holds(_wav) && App.Player.IsPlaying) App.Player.Pause();
            else if (!App.Player.Play(_wav!, _ms < Length - 50 ? _ms : 0)) App.Toast(W["Dict_Missing"]);
        }

        private void Played()
        {
            if (_wav == null || _take != null) return;
            // Someone has a finger on the waveform, and that is where it is.
            if (!_wentOn) Place(App.Player.Holds(_wav) ? App.Player.At : 0);
            Follow();
        }

        private void Seek(double fraction)
        {
            if (_wav == null || _take != null) return;
            // It goes on from there once the finger is lifted.
            if (App.Player.IsPlaying) { _wentOn = true; App.Player.Pause(); }
            Place((int)(fraction * Length));
            Follow();
        }

        private void Place(int ms)
        {
            _ms = Math.Clamp(ms, 0, Length);
            Wave.Progress = Length == 0 ? 0 : (double)_ms / Length;
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            App.Player.Moved += Played;
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            App.Player.Moved -= Played;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || e.Key is not (Key.Left or Key.Right) || !Wave.IsFocused || _wav == null) return;
            e.Handled = true;
            Seek((double)(_ms + (e.Key == Key.Left ? -2000 : 2000)) / Length);
            if (_wentOn) { _wentOn = false; App.Player.Play(_wav, _ms); }
        }

        // ---- Cutting ----

        private (int From, int To) Piece()
        {
            var (from, to) = Wave.Piece();
            return ((int)Math.Round(from * Length), (int)Math.Round(to * Length));
        }

        private void Change(byte[]? made, int at)
        {
            if (made == null || _wav == null || ReferenceEquals(made, _wav)) return;   // nothing would be left of it
            _before.Add(_wav);
            if (_before.Count > MostUndos) _before.RemoveAt(0);
            _wav = made;
            Show(at);
            Follow();
        }

        private void Undo()
        {
            if (_before.Count == 0) return;
            _wav = _before[^1];
            _before.RemoveAt(_before.Count - 1);
            Show(0);
            Follow();
        }

        // The slices were made in another recording than this one now is.
        private void Show(int at)
        {
            App.Player.Stop();
            Wave.Cuts.Clear();
            Wave.Peaks = WavEdit.Envelope(_wav!, 600);
            Place(at);
        }

        // ---- What is on the screen ----

        private (string Icon, string Name)? _mainWas, _leftWas;

        private void Follow()
        {
            bool records = _take != null, has = _wav != null && !records, plays = App.Player.IsPlaying && App.Player.Holds(_wav);
            if (!records) _time.Text = has ? DurationText.Format(_ms) + " / " + DurationText.Format(Length) : DurationText.Format(0);
            void Face(Tap tap, (string Icon, string Name) to, ref (string, string)? was, double size, string color)
            {
                if (was == to) return;
                was = to;
                tap.Content = K.Icon(to.Icon, size, color);
                AutomationProperties.SetName(tap, W[to.Name]);
            }
            Face(_main, records ? ("stop", "Dict_Stop") : !has ? ("microphone", "Dict_Record") : plays ? ("pause", "Dict_Pause") : ("play", "Dict_Play"), ref _mainWas, 32, K.OnPrimary);
            Face(_left, has ? ("transcribe", "Dict_Transcribe") : _paused ? ("microphone", "Dict_Resume") : ("pause", "Dict_Pause"), ref _leftWas, 24, "TextBrush");
            _left.IsVisible = records || (has && App.Host.Speech != null);
            _trash.IsVisible = has && _picture == null;
            _embed.IsVisible = has && !ReferenceEquals(_wav, _kept);
            string embed = W[_picture == null ? "Dict_Embed" : "Dict_SaveChanges"];
            if (_embed.Content is TextBlock label) label.Text = embed;
            AutomationProperties.SetName(_embed, embed);
            _cuts.IsVisible = has;
            _paste.IsEnabled = _clip != null;
            _undo.IsEnabled = _before.Count > 0;
            _clear.IsEnabled = _delete.IsEnabled = Wave.Cuts.Count > 0;
            _status.Text = records ? W[_paused ? "Dict_Paused" : "Dict_Recording"] : has && _picture != null ? W["Dict_Editing"] : "";
        }

        // ---- Into the note ----

        // The text goes below the recording, so that has to be in the note first.
        private void Transcribe()
        {
            App.Close(this);
            if (App.Front == null && _picture != null && _wav != null) _pane.Transcribe(_at, _picture, _wav);
        }

        /// <summary>The pad was closed. A recording that could not be put into the note stays on the screen.</summary>
        internal void Closed()
        {
            if (!Keep(say: true)) App.Show(this, Closed);
        }

        /// <summary>Lets the microphone go and puts the recording into the note. False when that did not work.</summary>
        internal override bool Keep(bool say = false)
        {
            Finish();
            App.Player.Stop();
            if (_wav == null || ReferenceEquals(_wav, _kept) || _pane.Current is not { CanEdit: true } note || _pane.Editor is not { } editor) return true;
            try
            {
                var recording = new Attachment(AttachmentKind.Recording, AudioCodec.ForStorage(_wav), Length);
                var made = Sounds.Picture(K, _wav, recording);
                note.Hold(recording);
                bool isThere = _picture != null && ReferenceEquals(editor.PictureAt(_at), _picture);
                if (isThere)
                {
                    // What was said before can still be had from the note's history.
                    if (_pane.SaveNow()) NoteStore.Snapshot(note.Id, force: true);
                    editor.ReplacePicture(_at, made);
                }
                else
                {
                    editor.MoveTo(editor.End);   // a selection would be replaced
                    editor.InsertInline(made);
                    _at = new(editor.Caret.Block, editor.Caret.Offset - 1);
                }
                (_picture, _kept) = (made, _wav);
                Follow();
                if (say) App.Toast(W[isThere ? "Dict_Replaced" : "Dict_Embedded"]);
                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                App.Toast(W["Dict_EmbedFailed"]);
                return false;
            }
        }
    }
}
