using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using KillerNotes.Documents;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>What is spoken, and the models that turn it into text. Whoever wanted to transcribe and
    /// had no model gets back to that as soon as there is one.</summary>
    internal sealed class SpeechPage : Page
    {
        private static readonly Dictionary<string, string> Names = new() { ["tiny"] = "Whisper_Tiny", ["base"] = "Whisper_Base", ["small"] = "Whisper_Small" };

        private readonly Action? _ready;
        private readonly TextBlock _said;
        private TextBlock? _broken;   // says what to do about one that is

        internal SpeechPage(AppView app, Action? ready = null) : base(app)
        {
            _ready = ready;
            _said = K.Text("", 14, "MutedTextBrush");
            _said.Margin = new(0, 14, 0, 0);
            AutomationProperties.SetLiveSetting(_said, AutomationLiveSetting.Polite);
            app.Speech.Tidy();
            Fill();
        }

        private SpeechStore Models => App.Speech;

        private void Fill()
        {
            (_said.Parent as Panel)?.Children.Remove(_said);
            var all = new StackPanel();
            var blurb = K.Text(W["Phone_SpeechBlurb"], 14.5, "MutedTextBrush");
            blurb.Margin = new(0, 4, 0, 8);
            all.Children.Add(blurb);

            string? spoken = App.Settings[SpeechStore.LanguageSetting];
            string same = W["Phone_SpokenSame"];
            all.Children.Add(Line(W["Phone_Spoken"], null, Choice(spoken == null ? same : Words.NameOf(spoken)), () => Dialogs.List(App, W["Phone_Spoken"],
                Words.Languages.Select(l => (Words.NameOf(l.File), (string?)null, l.File == spoken, (Action)(() => Speak(l.File))))
                    .Prepend((same, null, spoken == null, () => Speak(null))))));

            all.Children.Add(Heading(W["Whisper_Title"]));
            string? used = Path.GetFileName(Models.Model);
            foreach (var (size, mb) in SpeechModels.Sizes) all.Children.Add(Model(size, mb, used));
            all.Children.Add(_said);

            // Everything on the phone, whatever language it's for. An unfinished download isn't here: Tidy clears those.
            all.Children.Add(Heading(W["Voice_Title"]));
            long total = 0;
            foreach (var (file, size, isEnglish, bytes) in SpeechModels.Stored(Models.Folder).Where(m => m.File.EndsWith(".bin", StringComparison.Ordinal)))
            {
                total += bytes;
                all.Children.Add(Stored(file, W[Names[size]], W[isEnglish ? "Voice_English" : "Voice_All"], bytes));
            }
            var sum = K.Text(total == 0 ? W["Voice_None"] : W.Of("Voice_Total", Weight(total)), 14, "MutedTextBrush");
            sum.Margin = new(0, 12, 0, 0);
            all.Children.Add(sum);
            _broken = K.Text(W["Voice_BrokenHint"], 14, "MutedTextBrush");
            _broken.Margin = new(0, 4, 0, 0);
            _broken.IsVisible = false;
            all.Children.Add(_broken);
            Child =Titled(W["Whisper_Title"], all);
        }

        private Border Stored(string file, string name, string language, long bytes)
        {
            string path = Path.Combine(Models.Folder, file), about = language + ", " + Weight(bytes);
            var hint = K.Text(about, 12.5, "DimTextBrush");
            hint.Margin = new(0, 2, 0, 0);
            Check();
            var remove = K.IconButton("trash", W["Voice_Remove"] + ": " + name + ", " + language, Remove, 20);
            DockPanel.SetDock(remove, Dock.Right);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { K.Text(name), hint } };
            return new Border { Child = new DockPanel { Children = { remove, words } }, MinHeight = 56, BorderBrush = K.P.Flat("CardBorderBrush"), BorderThickness = new(0, 0, 0, 1) };

            // Reads the whole file the first time.
            async void Check()
            {
                if (await Task.Run(() => SpeechModels.IsWhole(path)) || !File.Exists(path)) return;
                hint.Text = about + ", " + W["Voice_Broken"];
                if (_broken != null) _broken.IsVisible = true;
            }

            async void Remove()
            {
                if (IsUsed() || !await Dialogs.Ask(App, W["Voice_Ask"], name + ", " + about + "\n" + W["Voice_Again"], "trash", W["Voice_Remove"]) || IsUsed()) return;
                _said.Text = "";
                if (Models.Remove(file) is { } freed) _said.Text = W.Of("Voice_Freed", Weight(freed));
            }

            bool IsUsed()
            {
                bool used = SpeechModels.InUse(path);
                if (used) _said.Text = name + ": " + W["Voice_InUse"];
                return used;
            }
        }

        // Between marks that keep the number before its unit in right-to-left languages.
        private string Weight(long bytes) => "\u2066" + SpeechModels.Weight(bytes, System.Globalization.CultureInfo.CurrentCulture) + "\u2069";

        private Control Model(string size, int mb, string? used)
        {
            string name = W[Names[size]], file = SpeechModels.FileFor(size, Models.Language), weight = "⁦" + mb + " MB⁩";   // in that order in every language
            bool has = Models.Has(file), comes = Models.Downloading == file;
            var row = K.Row(name, () => { if (has) { App.Settings[SpeechStore.SizeSetting] = size; Fill(); } else Get(); },
                isChosen: file == used, hint: comes ? $"{weight}, {Models.Percent}%" : has ? $"{weight}, {W["Whisper_Installed"]}" : weight);
            var line = new DockPanel();
            if (!has)
            {
                var (icon, says, action) = comes ? ("close", W["Btn_Cancel"], (Action)Models.Stop) : ("import", W["Whisper_Download"], Get);
                var tap = K.IconButton(icon, says + ": " + name, action, 20);
                tap.IsEnabled = comes || Models.Downloading == null;
                DockPanel.SetDock(tap, Dock.Right);
                line.Children.Add(tap);
            }
            line.Children.Add(row);
            return new Border { Child = line, MinHeight = 56, BorderBrush = K.P.Flat("CardBorderBrush"), BorderThickness = new(0, 0, 0, 1) };

            async void Get()
            {
                if (Models.Downloading != null) return;
                _said.Text = "";
                string? problem = await Models.Download(file);
                if (problem == null) App.Settings[SpeechStore.SizeSetting] = size;
                _said.Text = problem ?? W["Whisper_Done"];
                if (Parent == null) { if (problem != null) App.Toast(problem); return; }
                Fill();
                Go();
            }
        }

        private void Speak(string? language)
        {
            App.Settings[SpeechStore.LanguageSetting] = language;
            Fill();
            Go();
        }

        private void Go()
        {
            if (_ready == null || Models.Model == null || !ReferenceEquals(App.Front, this)) return;
            App.Close(this);
            _ready();
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            Models.Changed += Fill;
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            Models.Changed -= Fill;
        }
    }

    /// <summary>A recording on its way to text, and then the text, to be put right before it goes into the
    /// note below the recording.</summary>
    internal sealed class TranscriptPage : Page
    {
        private readonly NotePane _pane;
        private readonly NotePosition _at;
        private readonly NoteNode _picture;
        private readonly Transcription _work;
        private readonly TextBlock _status;
        private readonly Border _done = new() { Height = 4, HorizontalAlignment = HorizontalAlignment.Left };
        private readonly Border _track;
        // A box lays out all of its text again for each letter, which takes seconds with an hour of it. So a long text is
        // in several, each with what stands between it and the one before.
        private const int LongPart = 1500, LongestPart = 4000;
        private readonly List<(string Before, TextBox Box)> _parts = [];
        private readonly StackPanel _text = new() { Margin = new(0, 10), Background = Brushes.Transparent };
        private readonly Border _field;
        private readonly Tap _print, _stop;
        private bool _isPrinted;
        private int _taken;   // how much of what was heard is in the box

        internal TranscriptPage(AppView app, NotePane pane, NotePosition at, NoteNode picture, Func<byte[]?> sound, int length, string model) : base(app)
        {
            (_pane, _at, _picture) = (pane, at, picture);
            _status = K.Text("", 15, "MutedTextBrush");
            _status.Margin = new(0, 6, 0, 12);
            AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
            (_done.Background, _done.CornerRadius) = (K.P.Fill, K.Round(2));
            _track = new Border { Height = 4, CornerRadius = K.Round(2), Background = K.Veil(0.15), Child = _done };
            _track.SizeChanged += (_, _) => Follow();
            _stop = K.IconButton("stop", W["Dict_StopWords"], Stop, 22, 56);
            (_stop.HorizontalAlignment, _stop.Margin) = (HorizontalAlignment.Center, new(0, 12, 0, 12));
            var first = Part("");
            _field = K.Field(first, height: 160);
            var inside = (Panel)first.Parent!;
            inside.Children.Remove(first);
            inside.Children.Add(_text);
            _text.Children.Add(first);
            // A touch anywhere in the field goes to its first box, which with several would be a jump to the beginning.
            _text.Tapped += (_, e) => e.Handled = _parts.Count > 1;
            _print = K.IconButton("tick", W["Dict_Print"], () => { if (Print()) App.Close(this); }, 22);
            Child = Titled(W["Dict_Transcribe"], new StackPanel { Children = { _status, _track, _stop, _field } }, _print);

            _work = Transcription.Start(app, sound, length, model, app.Speech.Language);
            _work.Moved += Moved;
            app.Host.StayAwake(true);
            Follow();
        }

        private TextBox Part(string before)
        {
            var box = K.Box("");
            (box.AcceptsReturn, box.TextWrapping, box.VerticalAlignment, box.VerticalContentAlignment) = (true, TextWrapping.Wrap, VerticalAlignment.Top, VerticalAlignment.Top);
            // A box moves its cursor along with a finger, and an hour of text could only be scrolled beside it. Here a
            // finger scrolls the page, unless it was held to select.
            bool isHeld = false;
            box.AddHandler(PointerPressedEvent, (_, _) => isHeld = false, RoutingStrategies.Tunnel);
            box.Holding += (_, e) => isHeld |= e.HoldingState == HoldingState.Started;
            box.AddHandler(PointerMovedEvent, (_, e) => e.Handled |= !isHeld && e.Pointer.Type != PointerType.Mouse, RoutingStrategies.Tunnel);
            if (before.Contains('\n')) box.Margin = new(0, 21, 0, 0);   // the empty line
            AutomationProperties.SetName(box, W["Dict_Transcribe"]);
            _parts.Add((before, box));
            return box;
        }

        // At the end, because what is there already may be corrected meanwhile.
        private void Add(string words)
        {
            var box = _parts[^1].Box;
            string start = words[..(words.Length - words.TrimStart().Length)];
            int length = box.Text?.Length ?? 0;
            if (length > LongestPart || length > LongPart && start.Contains('\n'))
            {
                _text.Children.Add(box = Part(start));
                box.GotFocus += (_, _) => _field.BorderBrush = K.P["PrimaryBrush"];
                box.LostFocus += (_, _) => _field.BorderBrush = K.P["InputBorderBrush"];
                words = words[start.Length..];
            }
            var (from, to) = (box.SelectionStart, box.SelectionEnd);
            box.Text += words;
            (box.SelectionStart, box.SelectionEnd) = (from, to);
        }

        private void Moved()
        {
            if (_work.Text.Length > _taken)
            {
                Add(_work.Text[_taken..]);
                _taken = _work.Text.Length;
            }
            if (_work.IsDone) { App.Host.StayAwake(false); KeepWords(); }
            Follow();
        }

        // The words so far stay. Without any there is nothing to look at.
        private void Stop()
        {
            if (Typed.Length == 0) { App.Close(this); return; }
            _work.Stop();
            App.Host.StayAwake(false);
            KeepWords();
            Follow();
        }

        // For the exports that can't carry sound, also when the text isn't printed.
        private void KeepWords()
        {
            if (Typed.Length == 0 || !NoteStore.IsOpen || !Attachments.TryParseMarker(_picture["ToolTip"], out _, out string hash)) return;
            try { if ((_pane.Current?.Held(hash) ?? NoteStore.GetAttachment(hash)) is { } recording) NoteStore.KeepTranscript(recording, _work.Kept(Typed, W)); }
            catch (Microsoft.Data.Sqlite.SqliteException ex) { App.Host.Log(ex); }
        }

        private void Follow()
        {
            bool works = !_work.IsDone, has = _taken > 0;
            _status.Text = works ? $"{W["Dict_Working"]} {_work.Percent}%" : _work.HasFailed ? W["Dict_Failed"]
                : _work.IsCut ? W.Of("Dict_Stopped", _work.Reached, _work.Length) : W[has ? "Dict_Done" : "Dict_NoSpeech"];
            _done.Width = _track.Bounds.Width * _work.Percent / 100;
            _track.IsVisible = _stop.IsVisible = works;
            _field.IsVisible = has;
            _print.IsVisible = has && !works;
        }

        private string Typed => string.Concat(_parts.Where(p => !string.IsNullOrWhiteSpace(p.Box.Text)).Select(p => p.Before + p.Box.Text)).Trim();

        // Below the line with the recording, so the text never goes into the middle of another.
        private bool Print()
        {
            if (_isPrinted) return true;
            if (Typed.Length == 0) { App.Toast(W["Dict_NoText"]); return false; }
            KeepWords();
            if (_pane.Current is not { CanEdit: true } || _pane.Editor is not { } editor) return false;
            bool isThere = ReferenceEquals(editor.PictureAt(_at), _picture);
            if (isThere) editor.MoveTo(new(_at.Block, editor.Blocks[_at.Block].Length)); else editor.MoveTo(editor.End);
            editor.Group(() => { editor.BreakParagraph(); editor.Insert(Typed); });
            _isPrinted = true;
            App.Toast(W["Dict_Printed"]);
            return true;
        }

        /// <summary>The app is left or locked. Finished text goes into the note, because the app may not be
        /// there any more when somebody comes back for it. An unfinished one goes on, and its words so far are kept
        /// with the recording in case the system ends the app.</summary>
        internal override bool Keep(bool say = false)
        {
            if (Typed.Length == 0 || _isPrinted) return true;
            if (!_work.IsDone) { KeepWords(); return true; }
            if (!Print()) return false;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => App.Close(this));
            return true;
        }

        internal void Closed()
        {
            if (!_work.IsDone) { _work.Stop(); App.Host.StayAwake(false); KeepWords(); }
            if (!_isPrinted && Typed.Length > 0 && Typed != _work.Text.Trim()) Print();
        }
    }
}
