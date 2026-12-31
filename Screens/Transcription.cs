using Avalonia.Threading;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>One recording on its way to text. The words are there as they are recognized. The engine can take
    /// some seconds to notice that it should stop, so whoever stops it is let go at once, and the next recording
    /// waits until it is free.</summary>
    internal sealed class Transcription
    {
        private static Task _last = Task.CompletedTask;

        private volatile bool _stopped;
        private readonly int _length;
        private int _heard;

        private Transcription(int length) => _length = length;

        /// <summary>It came further or ended. Never after it was stopped.</summary>
        internal event Action? Moved;

        internal int Percent { get; private set; }

        /// <summary>What was heard so far. It stays when the rest is stopped or fails.</summary>
        internal string Text { get; private set; } = "";
        internal bool IsDone { get; private set; }
        internal bool HasFailed { get; private set; }

        /// <summary>It ended before the recording did.</summary>
        internal bool IsCut { get; private set; }

        /// <param name="sound">Gives the recording as a WAV, on a thread that may take its time, or null when it can't be read.</param>
        /// <param name="length">How long it is, in milliseconds.</param>
        internal static Transcription Start(AppView app, Func<byte[]?> sound, int length, string model, string language)
        {
            var work = new Transcription(length);
            var speech = app.Host.Speech;
            _last = _last.ContinueWith(_ =>
            {
                if (work._stopped) return;
                // Whatever goes wrong here, a screen is waiting to hear of it.
                try
                {
                    using var use = SpeechModels.Use(model);
                    if (sound() is not { } wav) { work.Post(() => work.End(failed: true)); return; }
                    if (work._stopped) return;
                    using var listener = speech!.Open(model);
                    if (LongSpeech.Hear(listener, wav, language, work.Said, work.Went)) work.Post(() => work.End(failed: false));
                }
                catch (Exception ex) { work.Post(() => { app.Host.Log(ex); work.End(failed: true); }); }
            }, CancellationToken.None, TaskContinuationOptions.LongRunning, TaskScheduler.Default);
            return work;
        }

        internal void Stop()
        {
            if (IsDone) return;
            _stopped = IsDone = IsCut = true;
        }

        /// <summary>The words as they are kept with the recording, which say so when they aren't all of it.</summary>
        internal string Kept(string words, Words w) => IsDone && !IsCut || words.Length == 0 ? words : LongSpeech.Cut(words, w.Of("Dict_CutAt", Reached, Length));

        /// <summary>How far it came, and how long the recording is, as times.</summary>
        internal string Reached => DurationText.Format(_heard);
        internal string Length => DurationText.Format(_length);

        private void Said(string words, int to) => Post(() => { Text += words; _heard = to; Moved?.Invoke(); });

        private bool Went(int percent)
        {
            Post(() => { if (percent > Percent) { Percent = percent; Moved?.Invoke(); } });
            return !_stopped;
        }

        private void End(bool failed)
        {
            (HasFailed, IsCut, IsDone) = (failed, failed, true);
            Moved?.Invoke();
        }

        private void Post(Action action) => Dispatcher.UIThread.Post(() => { if (!_stopped) action(); });
    }
}
