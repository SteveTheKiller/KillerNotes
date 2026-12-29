using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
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
            while (recordings.Where(r => r.Transcript == null).ToList() is { Count: > 0 } missing)
            {
                var ask = new ConfirmDialog(string.Format(Loc("Str_Rec_Missing"), missing.Count), problem, Loc("Str_Dict_Transcribe")) { Owner = this };
                ask.AddChoice("without", Loc("Str_Rec_Without"));
                ask.ShowDialog();
                if (ask.Choice != null) break;
                if (!ask.Confirmed) return null;
                if (!DictationRecorder.RecognizerAvailable())
                {
                    new WhisperModelDialog(this).ShowDialog();
                    if (!DictationRecorder.RecognizerAvailable()) continue;
                }
                if (await TranscribeAll(missing) is not { } said) return null;
                problem = said;
            }
            return false;
        }

        /// <summary>Transcribes them one after the other while the app stays usable. Returns what went wrong last, or
        /// null when the notepad was closed or locked meanwhile.</summary>
        private async Task<string?> TranscribeAll(List<Attachment> recordings)
        {
            string? notepad = NoteStore.DatabaseId;
            string problem = "";
            for (int i = 0; i < recordings.Count; i++)
            {
                _statusTimer.Stop();
                StatusText.Text = $"{Loc("Str_Dict_Working")} {i + 1}/{recordings.Count}";
                byte[] payload = recordings[i].Payload;
                string? error = null;
                string? text = await Task.Run(() =>
                {
                    string? heard = AudioCodec.ToPcm(payload) is { } wav ? DictationRecorder.Transcribe(wav) : null;
                    error = DictationRecorder.LastError;
                    return heard;
                });
                if (!NoteStore.IsOpen || NoteStore.DatabaseId != notepad) { StatusText.Text = ""; return null; }
                if (!string.IsNullOrWhiteSpace(text)) NoteStore.KeepTranscript(recordings[i], text!);
                else problem = text == null ? error ?? Loc("Str_Dict_Failed") : Loc("Str_Dict_NoSpeech");
            }
            StatusText.Text = "";
            return problem;
        }

        /// <summary>After a copy: other apps get what the recordings in it say, and some may not have been transcribed.</summary>
        private void SayWhatCopyLacks(IEnumerable<Attachment> copied)
        {
            if (copied.Any(a => a is { Kind: AttachmentKind.Recording, Transcript: null })) FlashStatus(Loc("Str_Rec_CopyMissing"));
        }
    }
}
