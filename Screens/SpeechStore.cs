using Avalonia.Threading;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>The speech models on this phone, and which of them is used. A download belongs to the app
    /// and goes on when its page is closed.</summary>
    internal sealed class SpeechStore(AppView app)
    {
        internal const string LanguageSetting = "SpeechLanguage", SizeSetting = "SpeechModel";

        private Task _last = Task.CompletedTask;
        private CancellationTokenSource? _stop;

        /// <summary>A download began, came further or ended, or a model was deleted.</summary>
        internal event Action? Changed;

        /// <summary>Beside the databases, so that the system does not clear it away.</summary>
        internal string Folder { get; } = Path.Combine(app.Host.DataFolder, "speech");

        /// <summary>What is spoken, as whisper calls it. The app's own language until another is chosen.</summary>
        internal string Language => SpeechModels.LanguageFor(app.Settings[LanguageSetting] ?? app.Kit.W.Tag);

        internal string Size => app.Settings[SizeSetting] is { } size && SpeechModels.Sizes.Any(s => s.Id == size) ? size : "base";

        internal bool Has(string file) => File.Exists(Path.Combine(Folder, file));

        /// <summary>The model for what is spoken now, or null when one has to be downloaded first.</summary>
        internal string? Model => SpeechModels.Choose(Size, Language, Has) is { } file ? Path.Combine(Folder, file) : null;

        /// <summary>The model that is on its way, and how much of it is there, in percent.</summary>
        internal string? Downloading { get; private set; }
        internal int Percent { get; private set; }

        /// <summary>Gets a model. Returns what went wrong, or null when it is there. One comes at a time.</summary>
        internal async Task<string?> Download(string file)
        {
            if (Downloading != null) return null;
            using var stop = new CancellationTokenSource();
            (_stop, Downloading, Percent) = (stop, file, 0);
            Changed?.Invoke();
            // One that was stopped may still be clearing up, and it would be the same file.
            var mine = _last = Receive(_last, file, stop.Token);
            string? problem = null;
            try { await mine; }
            catch (Exception) when (stop.IsCancellationRequested) { problem = app.Kit.W["Whisper_Canceled"]; }
            catch (EndOfStreamException) { problem = app.Kit.W.Of("Whisper_CutShort", file); }
            catch (InvalidDataException) { problem = app.Kit.W.Of("Whisper_BadHash", file); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { app.Host.Log(ex); problem = ex.Message; }
            if (ReferenceEquals(_stop, stop)) LetGo();
            return problem;
        }

        private async Task Receive(Task before, string file, CancellationToken stop)
        {
            try { await before; } catch (Exception ex) when (ex is not OutOfMemoryException) { }   // told to whoever asked for it
            stop.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Folder);
            var (body, length) = await app.Host.Fetch(SpeechModels.UrlFor(file), stop);
            using (body)
            // Reading waits for as long as nothing arrives, and only closing the connection ends that.
            using (stop.Register(body.Dispose))
                await Task.Run(() =>
                {
                    int said = 0;
                    SpeechModels.Receive(body, length, Path.Combine(Folder, file), got =>
                    {
                        int percent = length > 0 ? (int)(got * 100 / length.Value) : 0;
                        if (percent == said) return;
                        said = percent;
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (stop.IsCancellationRequested || Downloading != file) return;
                            Percent = percent;
                            Changed?.Invoke();
                        });
                    }, stop, SpeechModels.HashFor(file));
                }, CancellationToken.None);
        }

        internal void Stop()
        {
            if (_stop is not { } stop) return;
            LetGo();
            stop.Cancel();
        }

        private void LetGo()
        {
            (_stop, Downloading, Percent) = (null, null, 0);
            Changed?.Invoke();
        }

        /// <summary>Removes a model and says how many bytes that freed, or null when it couldn't be removed.</summary>
        internal long? Remove(string file)
        {
            long? freed = null;
            try { freed = SpeechModels.Remove(Path.Combine(Folder, file)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { app.Host.Log(ex); app.Toast(ex.Message); }
            Changed?.Invoke();
            return freed;
        }

        /// <summary>The system can end the app in the middle of a download, and what is there of it then
        /// is of no use to anybody.</summary>
        internal void Tidy()
        {
            if (!_last.IsCompleted || !Directory.Exists(Folder)) return;
            foreach (string part in Directory.GetFiles(Folder, "*.part"))
                try { File.Delete(part); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { app.Host.Log(ex); }
        }
    }
}
