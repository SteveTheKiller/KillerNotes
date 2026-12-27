using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerNotes.Services;

namespace KillerNotes.Controls.Dictation
{
    /// <summary>
    /// The speech models on this computer, for App Settings: what each is for, its real size on disk and a button
    /// that removes it after a question. The one dictation works with stays until it's done.
    /// </summary>
    internal sealed class VoiceModelList : StackPanel
    {
        private readonly string _folder;
        private readonly Func<string, bool> _isUsed, _isWhole;
        private readonly StackPanel _rows = new();
        private readonly TextBlock _total, _broken, _said;
        private readonly DispatcherTimer _watch;

        internal VoiceModelList() : this(WhisperSpeech.ModelDir,
            path => SpeechModels.InUse(path) || DictationRecorder.IsRecording && path == WhisperSpeech.InstalledModel(),
            path => SpeechModels.IsWhole(path)) { }

        internal VoiceModelList(string folder, Func<string, bool> isUsed, Func<string, bool> isWhole)
        {
            (_folder, _isUsed, _isWhole) = (folder, isUsed, isWhole);
            _total = Text("MutedTextBrush");
            _broken = Text("MutedTextBrush");
            _broken.Text = L("Str_Voice_BrokenHint");
            _said = Text("MutedTextBrush");
            _said.Visibility = Visibility.Collapsed;
            KillerFamily.Accessibility.LiveText.Announce(_said);
            Children.Add(_rows);
            Children.Add(_total);
            Children.Add(_broken);
            Children.Add(_said);
            Fill();
            // Dictation has a window of its own, so it can start and end while this list is open.
            _watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _watch.Tick += (_, _) => { foreach (var row in _rows.Children.OfType<Row>()) row.Show(_isUsed(row.Path)); };
            Loaded += (_, _) => _watch.Start();
            Unloaded += (_, _) => _watch.Stop();
        }

        private void Fill()
        {
            _rows.Children.Clear();
            _broken.Visibility = Visibility.Collapsed;
            long all = 0;
            foreach (var (file, size, isEnglish, bytes) in SpeechModels.Stored(_folder))
            {
                all += bytes;
                var row = new Row(Path.Combine(_folder, file), WhisperModelDialog.NameOf(size), L(isEnglish ? "Str_Voice_English" : "Str_Voice_All") + ", " + Weight(bytes));
                row.Remove.Click += (_, _) => Remove(row);
                row.Show(_isUsed(row.Path));
                _rows.Children.Add(row);
                _ = Check(row);
            }
            _total.Text = all == 0 ? L("Str_Voice_None") : string.Format(L("Str_Voice_Total"), Weight(all));
        }

        // Reads the whole file, so not on the window's thread.
        private async Task Check(Row row)
        {
            // One that was removed meanwhile can't be read either.
            if (await Task.Run(() => _isWhole(row.Path)) || !_rows.Children.Contains(row)) return;
            row.IsBroken = true;
            _broken.Visibility = Visibility.Visible;
            row.Show(_isUsed(row.Path));
        }

        private void Remove(Row row)
        {
            var question = new ConfirmDialog(L("Str_Voice_Ask"), row.Says + "\n" + L("Str_Voice_Again"), L("Str_Voice_Remove")) { Owner = Window.GetWindow(this) };
            question.Destructive();
            question.ShowDialog();
            if (!question.Confirmed) return;
            if (_isUsed(row.Path)) { row.Show(true); return; }   // dictation can have started meanwhile
            int at = _rows.Children.IndexOf(row);
            try { _said.Text = string.Format(L("Str_Voice_Freed"), Weight(SpeechModels.Remove(row.Path))); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { _said.Text = ex.Message; }
            _said.Visibility = Visibility.Visible;
            Fill();
            // The keyboard goes to the next model's button, since its own is gone.
            if (_rows.Children.Count > 0) ((Row)_rows.Children[Math.Min(at, _rows.Children.Count - 1)]).Remove.Focus();
            else (Window.GetWindow(this) as AppSettingsDialog)?.CloseBtn.Focus();
        }

        // Between marks that keep the number before its unit in right-to-left languages.
        private static string Weight(long bytes) => "\u2066" + SpeechModels.Weight(bytes, CultureInfo.CurrentCulture) + "\u2069";

        private static string L(string key) => Application.Current.TryFindResource(key) as string ?? key;

        private static TextBlock Text(string brush, double size = 11)
        {
            var text = new TextBlock { FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            text.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return text;
        }

        private sealed class Row : DockPanel
        {
            private readonly string _about;
            private readonly TextBlock _line = Text("MutedTextBrush");

            internal Row(string path, string name, string about)
            {
                (Path, Says, _about) = (path, name + ", " + about, about);
                Margin = new Thickness(0, 4, 0, 0);
                Remove = new Button
                {
                    Content = L("Str_Voice_Remove"), ToolTip = L("Str_Voice_Remove") + ": " + name + ", " + about,
                    FontSize = 12, Padding = new Thickness(12, 2, 12, 2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    Style = Application.Current.TryFindResource("SurfaceButton") as Style,
                };
                SetDock(Remove, Dock.Right);
                Children.Add(Remove);
                var title = Text("TextBrush", 12);
                title.Text = name;
                title.Margin = _line.Margin = new Thickness(0);
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                words.Children.Add(title);
                words.Children.Add(_line);
                Children.Add(words);
            }

            internal string Path { get; }
            internal string Says { get; }
            internal Button Remove { get; }
            internal bool IsBroken { get; set; }

            internal void Show(bool isUsed)
            {
                Remove.IsEnabled = !isUsed;
                _line.Text = _about + (IsBroken ? ", " + L("Str_Voice_Broken") : "") + (isUsed ? ", " + L("Str_Voice_InUse") : "");
            }
        }
    }
}
