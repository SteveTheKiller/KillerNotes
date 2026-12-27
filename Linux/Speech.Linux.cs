// whisper.cpp comes with the app here, through the same layer as on the phone (Engine/SpeechLibrary.cs). On Windows
// Services/SpeechEngine.cs downloads it, and the other half of Services/WhisperSpeech.cs calls it.
using System.Text;

namespace KillerNotes.Services;

internal static class SpeechEngine
{
    internal static bool IsInstalled => SpeechLibrary.Find(out _) != null;

    /// <summary>There is nothing to download. This only says why the one in the package does not run.</summary>
    internal static void Download(Action<long, long> progress, CancellationToken ct)
    {
        if (SpeechLibrary.Find(out string? problem) == null) throw new InvalidOperationException(problem);
    }
}

internal static partial class WhisperSpeech
{
    internal static bool Available => SpeechEngine.IsInstalled;

    internal static string? Transcribe(byte[] wav)
    {
        LastError = null;
        if (SpeechLibrary.Find(out string? problem) is not { } speech) { LastError = problem; return null; }
        if (InstalledModel() is not { } model) { LastError = "No speech model has been downloaded yet."; return null; }
        using var use = SpeechModels.Use(model);
        try
        {
            if (PcmWave.Normalize(wav) is not { } sound) { LastError = "That recording could not be read."; return null; }
            var text = new StringBuilder();
            using var listener = speech.Open(model);
            foreach (var (from, to) in SpeechModels.Pieces(sound))
                if (WavEdit.Extract(sound, from, to) is { } piece && SpeechModels.Samples(piece) is { } samples)
                    text.Append(listener.Hear(samples, Language, _ => true)?.TrimEnd());
            return text.ToString().Trim();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { LastError = ex.Message; return null; }
    }
}
