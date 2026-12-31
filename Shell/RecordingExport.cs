using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using KillerNotes.Controls;
using KillerNotes.Controls.Dictation;
using KillerNotes.Documents;
using KillerNotes.Services;

namespace KillerNotes.Shell
{
    // A note with recordings on its way out of the app. A web page can play them, and a Markdown file has them beside it.
    // Everything else gets what they say, and so do those two if somebody wants that.
    public partial class MainWindow
    {
        private const string RecordingsSetting = "ExportRecordings";

        /// <summary>What transcribes instead of the installed engine, for tests.</summary>
        internal static Recognizer? Recognize;

        private static RecordingText WordsOf(Func<string, Attachment?> stored) =>
            new(stored, LocaleManager.Loc("Str_Rec_Length"), LocaleManager.Loc("Str_Rec_NoWords"));

        private static bool CanCarrySound(string ext) => ext is ".html" or ".md";

        /// <summary>Writes a rich note with recordings. True when something in it was left out.</summary>
        private bool WriteWithRecordings(NoteNode note, string path, string title, bool asSound, Func<string, Attachment?> stored)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (!asSound) note = WordsOf(stored).InPlaceOf(note);
            switch (ext)
            {
                case ".md":
                    return MarkdownExport.Write(note, path, stored);
                case ".html":
                    string page = NoteHtmlFile.Page(NoteHtmlFile.Of(note, colors: true, stored), title,
                        BrushHex("PaneBrush", "#1c1c1c"), BrushHex("TextBrush", "#e0e0e0"), BrushHex("PrimaryBrush", "#B982E3"), BrushHex("CardBorderBrush", "#3a3a3a"));
                    AtomicFile.Write(path, staged => File.WriteAllText(staged, page, Encoding.UTF8));
                    return false;
                case ".rtf":
                    AtomicFile.Write(path, staged =>
                    {
                        using var file = File.Create(staged);
#if NET48
                        NoteRtf.Write(note, file, RtfPng);
#else
                        NoteRtf.Write(note, file, PictureFile.ToPng);
#endif
                    });
                    return false;
                default:
                    AtomicFile.Write(path, staged => File.WriteAllText(staged, Documents.NoteText.Of(note), Encoding.UTF8));
                    return false;
            }
        }

        /// <summary>Asks how the recordings go into the file, where it can take them both ways, and offers to transcribe
        /// those that have no words yet. Null when the export was called off.</summary>
        private async Task<bool?> RecordingsAsSound(List<Attachment> recordings, string ext)
        {
            if (CanCarrySound(ext))
            {
                bool before = App.GetSetting(RecordingsSetting) != "text";
                string sound = Loc("Str_Rec_Sound"), text = Loc("Str_Rec_Text");
                var ask = new ConfirmDialog(Loc("Str_Rec_Head"), Loc(ext == ".html" ? "Str_Rec_InPage" : "Str_Rec_Beside"), before ? sound : text) { Owner = this };
                ask.AddChoice("other", before ? text : sound);
                ask.ShowDialog();
                if (!ask.Confirmed && ask.Choice == null) return null;
                bool asSound = ask.Confirmed == before;
                App.SetSetting(RecordingsSetting, asSound ? "sound" : "text");
                if (asSound) return true;
            }
            string problem = "";
            while (recordings.Where(r => r.NeedsWords).ToList() is { Count: > 0 } missing)
            {
                if (_jobCancel != null) { StatusText.Text = Loc("Str_St_JobBusy"); return null; }   // its Stop is the footer's one button
                var ask = new ConfirmDialog(string.Format(Loc("Str_Rec_Missing"), missing.Count), problem, Loc("Str_Dict_Transcribe")) { Owner = this };
                ask.AddChoice("without", Loc("Str_Rec_Without"));
                ask.ShowDialog();
                if (ask.Choice != null) break;
                if (!ask.Confirmed) return null;
                if (Recognize == null && !DictationRecorder.RecognizerAvailable())
                {
                    new WhisperModelDialog(this).ShowDialog();
                    if (!DictationRecorder.RecognizerAvailable()) continue;
                }
                if (await TranscribeAll(missing) is not { } said) return null;
                problem = said;
            }
            return false;
        }

        /// <summary>Transcribes them one after the other while the app stays usable, with Stop in the footer. Returns what
        /// went wrong last, or null when it was stopped, or the notepad was closed or locked meanwhile. The words that
        /// were heard until then are kept.</summary>
        private async Task<string?> TranscribeAll(List<Attachment> recordings)
        {
            string? notepad = NoteStore.DatabaseId;
            string problem = "", says = "";
            var cancel = new CancellationTokenSource();
            var stopped = new TaskCompletionSource<bool>();
            // Right here, because a lock or the end of the app closes the notepad before what waits below goes on.
            Action? keep = null;
            using var stops = cancel.Token.Register(() => { keep?.Invoke(); stopped.TrySetResult(true); });
            (_jobCancel, _jobCancelingKey) = (cancel, "Str_Dict_Working");
            JobCancelBtn.SetResourceReference(ContentProperty, "Str_Dict_StopWords");
            JobCancelBtn.Visibility = Visibility.Visible;
            try
            {
                for (int i = 0; i < recordings.Count; i++)
                {
                    string count = recordings.Count == 1 ? "" : $" {i + 1}/{recordings.Count}";
                    void Show(int percent)
                    {
                        if (_jobCancel != cancel || cancel.IsCancellationRequested) return;
                        _statusTimer.Stop();
                        StatusText.Text = $"{Loc("Str_Dict_Working")}{count} {percent}%";
                    }
                    Show(0);
                    byte[] payload = recordings[i].Payload;
                    string? error = null;
                    int shown = 0;
                    var so = (Words: "", Reached: 0);
                    var gate = new object();
                    var recording = recordings[i];
                    string length = DurationText.Format(recording.DurationMs);
                    keep = () =>
                    {
                        var heard = so;
                        lock (gate) heard = so;
                        if (heard.Words.Length == 0) return;
                        try { NoteStore.KeepTranscript(recording, LongSpeech.Cut(heard.Words, string.Format(Loc("Str_Dict_CutAt"), DurationText.Format(heard.Reached), length))); }
                        catch (Microsoft.Data.Sqlite.SqliteException ex) { says = ex.Message; }   // that must not stop a lock
                    };
                    var work = Task.Run(() =>
                    {
                        var heard = AudioCodec.ToPcm(payload) is not { } wav ? null : (Recognize ?? DictationRecorder.Transcribe)(wav,
                            (words, to) => { lock (gate) so = (so.Words + words, to); },
                            percent =>
                            {
                                if (percent > shown) { shown = percent; Dispatcher.BeginInvoke(new Action(() => Show(percent))); }
                                return !cancel.IsCancellationRequested;
                            });
                        error = DictationRecorder.LastError;
                        return heard;
                    });
                    await Task.WhenAny(work, stopped.Task);   // the engine may need a moment longer to stop
                    if (!NoteStore.IsOpen || NoteStore.DatabaseId != notepad) return null;
                    var known = so;
                    lock (gate) known = so;
                    bool isWhole = work.Status == TaskStatus.RanToCompletion && work.Result is { IsWhole: true };
                    if (work.IsFaulted) error = work.Exception!.InnerException!.Message;
                    if (isWhole && known.Words.Length > 0) NoteStore.KeepTranscript(recording, known.Words);
                    else keep();
                    if (cancel.IsCancellationRequested)
                    {
                        if (known.Words.Length > 0 && says.Length == 0) says = string.Format(Loc("Str_Dict_Stopped"), DurationText.Format(known.Reached), length);
                        return null;
                    }
                    if (!isWhole) problem = error ?? Loc("Str_Dict_Failed");
                    else if (known.Words.Length == 0) problem = Loc("Str_Dict_NoSpeech");
                }
                return problem;
            }
            finally
            {
                if (_jobCancel == cancel) _jobCancel = null;
                JobCancelBtn.Visibility = Visibility.Collapsed;
                JobCancelBtn.SetResourceReference(ContentProperty, "Str_Btn_Cancel");
                StatusText.Text = says;
            }
        }

        /// <summary>After a copy: other apps get what the recordings in it say, and some may not have been transcribed.</summary>
        private void SayWhatCopyLacks(IEnumerable<Attachment> copied)
        {
            if (copied.Any(a => a is { Kind: AttachmentKind.Recording, Transcript: null })) FlashStatus(Loc("Str_Rec_CopyMissing"));
        }
    }
}
