// What Services/DictationRecorder.cs does with Windows' waveIn and its speech engine.
using KillerNotes.Screens;

namespace KillerNotes.Services;

/// <summary>Records the microphone in memory, 16 kHz with one channel, which is what the speech engine hears.</summary>
internal static class DictationRecorder
{
    private static Take _take = new();
    private static Thread? _reader;
    private static volatile bool _stop, _paused, _drop;

    internal static bool IsRecording { get; private set; }

    /// <summary>The microphone stays open through a pause, and what it hears is dropped.</summary>
    internal static bool IsPaused => _paused;
    internal static bool HoldsDevice => _reader?.IsAlive == true;
    internal static string? LastError { get; private set; }
    internal static long ElapsedMs => _take.Ms;
    internal static float[] EnvelopeSnapshot() => _take.Peaks;

    internal static void Pause() => _paused = IsRecording;
    internal static void Resume() => _paused = false;

    /// <summary>The microphone, or why there is none.</summary>
    internal static Func<(IMicrophone? Microphone, string? Problem)> OpenMicrophone { get; set; } =
        () => (PulseAudio.Open(records: true, WavEdit.SampleRate, 1, latencyMs: 50, out string? problem), problem);

    internal static bool Start()
    {
        if (IsRecording) return true;
        LastError = null;
        if (HoldsDevice && !Release()) return false;
        var (microphone, problem) = OpenMicrophone();
        if (microphone == null) { LastError = problem; return false; }
        var take = _take = new Take();
        (_stop, _paused, _drop) = (false, false, false);
        _reader = new Thread(() => Read(microphone, take)) { IsBackground = true, Name = "KillerNotes dictation" };
        IsRecording = true;
        _reader.Start();
        return true;
    }

    private static void Read(IMicrophone microphone, Take take)
    {
        using (microphone)
        {
            int parts = int.MaxValue;
            for (; parts > 0; parts--)
            {
                var heard = new byte[WavEdit.SampleRate * 2 / 20];
                if (microphone.Read(heard) is { } problem) { LastError = problem; return; }   // it was unplugged, and what it heard is kept
                if (_drop) return;
                if (!_paused) take.Add(heard);
                // The last words are still on their way here when Stop is pressed.
                if (_stop && parts > 20) parts = 1 + (int)Math.Min(10, Math.Ceiling(microphone.DelayMs / 50));
            }
        }
    }

    /// <summary>The take as a WAV, or null when there is nothing in it.</summary>
    internal static byte[]? Stop()
    {
        if (!IsRecording) return null;
        if (_paused) _drop = true;   // what the pause still holds is not part of it
        Release();   // when the sound server does not answer, what was heard so far is still the take
        return _take.ToWav();
    }

    internal static void Cancel()
    {
        _drop = true;
        Release();
        _take = new Take();
    }

    private static bool Release()
    {
        IsRecording = false;
        _stop = true;
        if (_reader?.Join(TimeSpan.FromSeconds(3)) == false)
        {
            _drop = true;   // the take is over, whatever still arrives
            LastError = "The sound server does not answer.";
            return false;
        }
        _reader = null;
        _paused = false;
        return true;
    }

    internal static float[] EnvelopeOf(byte[] wav, int buckets = 96) => WavEdit.Envelope(wav, buckets);

    internal static Heard? Transcribe(byte[] wav, Action<string, int>? said = null, Func<int, bool>? step = null)
    {
        var heard = WhisperSpeech.Transcribe(wav, said, step);
        LastError = WhisperSpeech.LastError;
        return heard;
    }

    internal static bool RecognizerAvailable() => WhisperSpeech.Ready;
    internal static bool CanOfferBetterRecognition() => !WhisperSpeech.Ready;

    /// <summary>A recording is never written to a file here on its way to the text.</summary>
    internal static void SweepTempRecordings(string tempRoot, string legacyDir) { }
}
