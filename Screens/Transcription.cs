using System.Text;
using Avalonia.Threading;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>One recording on its way to text. The engine can take some seconds to notice that it should
    /// stop, so whoever stops it is let go at once, and the next recording waits until it is free.</summary>
    internal sealed class Transcription
    {
        private static Task _last = Task.CompletedTask;

        private volatile bool _stopped;

        private Transcription() { }

        /// <summary>It came further or ended. Never after it was stopped.</summary>
        internal event Action? Moved;

        internal int Percent { get; private set; }
        internal string Text { get; private set; } = "";
        internal bool IsDone { get; private set; }
        internal bool HasFailed { get; private set; }

        internal static Transcription Start(AppView app, byte[] wav, string model, string language)
        {
            var work = new Transcription();
            var speech = app.Host.Speech;
            _last = _last.ContinueWith(_ =>
            {
                if (work._stopped) return;
                string? text = null;
                // Whatever goes wrong here, a screen is waiting to hear of it.
                try { text = work.Hear(speech!, wav, model, language); }
                catch (Exception ex) { work.Post(() => { app.Host.Log(ex); work.End("", failed: true); }); return; }
                if (text != null) work.Post(() => work.End(text, failed: false));
            }, CancellationToken.None, TaskContinuationOptions.LongRunning, TaskScheduler.Default);
            return work;
        }

        internal void Stop()
        {
            _stopped = true;
            IsDone = true;
        }

        private string? Hear(ISpeech speech, byte[] wav, string model, string language)
        {
            var text = new StringBuilder();
            double length = Math.Max(1, WavEdit.DurationMs(wav));
            using var use = SpeechModels.Use(model);
            using var listener = speech.Open(model);
            foreach (var (from, to) in SpeechModels.Pieces(wav))
            {
                if (_stopped) return null;
                if (WavEdit.Extract(wav, from, to) is not { } piece || SpeechModels.Samples(piece) is not { } samples) continue;
                string? heard = listener.Hear(samples, language, percent =>
                {
                    int now = (int)((from + (to - from) * (percent / 100.0)) * 100 / length);
                    Post(() => { if (now > Percent) { Percent = now; Moved?.Invoke(); } });
                    return !_stopped;
                });
                if (heard == null) return null;
                // Each part starts with the space that belongs before it, in languages that have spaces.
                text.Append(heard.TrimEnd());
            }
            return text.ToString().Trim();
        }

        private void End(string text, bool failed)
        {
            (Text, HasFailed, IsDone) = (text, failed, true);
            Moved?.Invoke();
        }

        private void Post(Action action) => Dispatcher.UIThread.Post(() => { if (!_stopped) action(); });
    }
}
