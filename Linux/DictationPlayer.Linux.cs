// What Services/DictationPlayer.cs does with Windows' waveOut.
namespace KillerNotes.Services;

/// <summary>Plays one recording at a time, for the pad or for the note. The audio stays in memory.</summary>
internal static class DictationPlayer
{
    internal static string? LastError { get; private set; }

    /// <summary>True from Play() until Stop(), whether or not it is paused or has come to its end.</summary>
    internal static bool IsOpen => _playing != null;
    internal static bool IsPaused => _playing?.IsPaused == true;
    internal static bool IsFinished => _playing?.IsFinished == true;
    internal static int DurationMs { get; private set; }
    internal static int PositionMs => _playing?.PositionMs ?? 0;

    /// <summary>From 0 to 1, and only for this app. It goes for every recording.</summary>
    internal static double Volume { get => _volume; set => _volume = Math.Clamp(value, 0, 1); }

    private static double _volume = 0.8;
    private static Playing? _playing;
    private static byte[]? _wav;
    private static object? _owner;

    internal static bool IsOpenFor(object owner) => IsOpen && ReferenceEquals(_owner, owner);

    /// <summary>Stops only what this owner started, so closing the pad never cuts off a recording in the note.</summary>
    internal static void StopFor(object owner)
    {
        if (ReferenceEquals(_owner, owner)) Stop();
    }

    internal static bool Play(byte[] wav, int startMs = 0, object? owner = null, bool startPaused = false)
    {
        Stop();
        LastError = null;
        if (PcmWave.Normalize(wav) is not { } sound) { LastError = "That recording could not be read."; return false; }
        int rate = BitConverter.ToInt32(sound, 24), channels = BitConverter.ToInt16(sound, 22), second = rate * channels * 2;
        int length = sound.Length - WavEdit.HeaderBytes;
        // Whole samples, or everything after it would be noise.
        int from = (int)Math.Min(length, Math.Max(0, startMs) * (long)second / 1000);
        from -= from % (channels * 2);
        if (from >= length) return false;
        if (PulseAudio.Open(records: false, rate, channels, latencyMs: 80, out string? problem) is not { } speaker) { LastError = problem; return false; }
        DurationMs = (int)(length * 1000L / second);
        (_wav, _owner) = (wav, owner);
        _playing = new Playing(speaker, sound, from, second, channels * 2, startPaused);
        return true;
    }

    internal static void Pause() => _playing?.Pause(true);
    internal static void Resume() => _playing?.Pause(false);

    /// <summary>Goes on from another place. What is paused stays paused there.</summary>
    internal static void Seek(int ms)
    {
        if (_wav != null) Play(_wav, Math.Clamp(ms, 0, DurationMs), _owner, startPaused: IsPaused);
    }

    internal static void Stop()
    {
        _playing?.Stop();
        (_playing, _wav, _owner, DurationMs) = (null, null, null, 0);
    }

    /// <summary>One recording on its way to the speaker, a fiftieth of a second at a time.</summary>
    private sealed class Playing
    {
        private readonly object _gate = new();
        private readonly PulseAudio _speaker;
        private readonly byte[] _sound;
        private readonly int _second, _sample;
        private int _at;              // written up to here
        private volatile int _heard;  // and heard up to here
        private bool _paused, _stopped;
        private volatile bool _finished;

        internal Playing(PulseAudio speaker, byte[] sound, int from, int second, int sample, bool paused)
        {
            (_speaker, _sound, _second, _sample, _paused) = (speaker, sound, second, sample, paused);
            _at = _heard = from;
            new Thread(Run) { IsBackground = true, Name = "KillerNotes playback" }.Start();
        }

        internal bool IsPaused { get { lock (_gate) return _paused; } }
        internal bool IsFinished => _finished;
        internal int PositionMs => (int)(_heard * 1000L / _second);

        internal void Pause(bool paused)
        {
            lock (_gate) { _paused = paused; Monitor.PulseAll(_gate); }
        }

        internal void Stop()
        {
            lock (_gate) { _stopped = true; Monitor.PulseAll(_gate); }
        }

        private void Run()
        {
            using var speaker = _speaker;
            int length = _sound.Length - WavEdit.HeaderBytes, part = Math.Max(1, _second / _sample / 50) * _sample;
            var loud = new byte[part];
            while (true)
            {
                lock (_gate)
                {
                    if (_paused && !_stopped)
                    {
                        // What was written ahead is dropped, and written again when it goes on.
                        Listen();
                        _at = _heard;
                        speaker.Flush();
                        while (_paused && !_stopped) Monitor.Wait(_gate);
                    }
                    if (_stopped) { speaker.Flush(); return; }
                }
                if (_at >= length) break;
                int count = Math.Min(part, length - _at);
                double volume = Volume;
                for (int i = 0; i < count; i += 2)
                    BitConverter.TryWriteBytes(loud.AsSpan(i), (short)(BitConverter.ToInt16(_sound, WavEdit.HeaderBytes + _at + i) * volume));
                if (speaker.Write(loud, 0, count) != null) break;   // the sound server is gone
                _at += count;
                Listen();
            }
            speaker.Drain();
            _heard = length;
            _finished = true;
        }

        private void Listen()
        {
            int ahead = (int)(_speaker.DelayMs * _second / 1000);
            _heard = Math.Max(_heard, (_at - ahead) / _sample * _sample);
        }
    }
}
