// whisper.cpp comes with the app here, through the same layer as on the phone (Engine/SpeechLibrary.cs). On Windows
// Services/SpeechEngine.cs downloads it, and the other half of Services/WhisperSpeech.cs calls it.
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

    private static IListener? Open(string model)
    {
        if (SpeechLibrary.Find(out string? problem) is { } speech) return speech.Open(model);
        LastError = problem;
        return null;
    }
}
