using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>The questions before a note with recordings leaves as a file. The desktop's are in Shell\RecordingExport.cs.</summary>
    internal static class RecordingChoice
    {
        private const string Setting = "ExportRecordings";

        /// <summary>What a recording leaves where it can't be played, in the app's language.</summary>
        internal static RecordingText WordsOf(Words w, Func<string, Attachment?> stored) => new(stored, w["Rec_Length"], w["Rec_NoWords"]);

        /// <summary>Whether they go into the file as sound. Null when the export was called off.</summary>
        internal static async Task<bool?> AsSound(AppView app, List<Attachment> recordings, string ending)
        {
            var w = app.Kit.W;
            // A phone gives one file and no folder beside it, so only a page can have the sound.
            if (ending == "html")
            {
                bool before = app.Settings[Setting] != "text";
                if (await Choose(app, w["Rec_Head"], w["Rec_InPage"], (w["Rec_Sound"], "play", before), (w["Rec_Text"], "outline", !before)) is not { } answer) return null;
                app.Settings[Setting] = answer == 0 ? "sound" : "text";
                if (answer == 0) return true;
            }
            string? problem = null;
            while (app.Host.Speech != null && recordings.Where(r => r.NeedsWords).ToList() is { Count: > 0 } missing)
            {
                if (await Choose(app, w.Of("Rec_Missing", missing.Count), problem, (w["Dict_Transcribe"], "transcribe", false), (w["Rec_Without"], "out", false)) is not { } answer) return null;
                if (answer == 1) break;
                if (app.Speech.Model == null)
                {
                    var closed = new TaskCompletionSource();
                    app.Show(new SpeechPage(app, () => { }), closed.SetResult);
                    await closed.Task;
                    if (!NoteStore.IsOpen) return null;   // a lock closed it, and the password is asked for now
                }
                if (app.Speech.Model is not { } model) continue;
                (bool isDone, problem) = await Transcribe(app, missing, model);
                if (!isDone || !NoteStore.IsOpen) return null;
            }
            return false;
        }

        private static Task<int?> Choose(AppView app, string title, string? body, params (string Text, string Icon, bool IsChosen)[] choices)
        {
            var done = new TaskCompletionSource<int?>();
            int? answer = null;
            Dialog dialog = null!;
            var rows = new StackPanel();
            for (int i = 0; i < choices.Length; i++)
            {
                int me = i;
                rows.Children.Add(app.Kit.Row(choices[i].Text, () => { answer = me; app.Close(dialog); }, choices[i].Icon, choices[i].IsChosen));
            }
            dialog = Dialogs.Custom(app, title, rows, body, () => done.TrySetResult(answer));
            return done.Task;
        }

        // One after the other, with a way out that keeps the words so far. Says what went wrong with the last one that
        // has no words.
        private static async Task<(bool IsDone, string? Problem)> Transcribe(AppView app, List<Attachment> recordings, string model)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            Transcription? work = null;
            bool isStopped = false;
            string? problem = null;
            var stopped = new TaskCompletionSource();
            var status = k.Text("", 15, "MutedTextBrush");
            AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
            Dialog dialog = null!;
            var stop = k.IconButton("stop", w["Dict_StopWords"], () => app.Close(dialog), 22, 56);
            stop.HorizontalAlignment = HorizontalAlignment.Right;
            dialog = Dialogs.Custom(app, w["Dict_Transcribe"], new StackPanel { Spacing = 14, Children = { status, stop } }, null,() => { isStopped = true; work?.Stop(); stopped.TrySetResult(); });
            app.Host.StayAwake(true);
            Action? keep = null;
            void Keep() => keep?.Invoke();
            app.Keeping += Keep;
            try
            {
                for (int i = 0; i < recordings.Count; i++)
                {
                    string count = recordings.Count == 1 ? "" : $" {i + 1}/{recordings.Count}";
                    status.Text = w["Dict_Working"] + count;
                    var (recording, heard) = (recordings[i], new TaskCompletionSource());
                    var now = work = Transcription.Start(app, () => Sounds.Read(app.Host, recording), recording.DurationMs, model, app.Speech.Language);
                    now.Moved += () =>
                    {
                        status.Text = $"{w["Dict_Working"]}{count} {now.Percent}%";
                        if (now.IsDone) heard.TrySetResult();
                    };
                    keep = () =>
                    {
                        try { NoteStore.KeepTranscript(recording, now.Kept(now.Text, w)); }
                        catch (Microsoft.Data.Sqlite.SqliteException ex) { app.Host.Log(ex); }   // that must not stop a lock
                    };
                    await Task.WhenAny(heard.Task, stopped.Task);
                    keep();
                    if (isStopped) return (false, null);
                    if (now.HasFailed) problem = w["Dict_Failed"];
                    else if (now.Text.Length == 0) problem = w["Dict_NoSpeech"];
                }
            }
            finally
            {
                app.Keeping -= Keep;
                app.Host.StayAwake(false);
            }
            app.Close(dialog);
            return (true, problem);
        }
    }
}
