using KillerNotes.Services;
using KillerNotes.Spelling;

namespace KillerNotes.Shell;

/// <summary>The open note's spelling switch, where the RichTextBox has its SpellCheck. Windows checks in the languages it
/// has; here it is the languages of the app and the desktop, with the dictionaries that are installed.</summary>
internal sealed class SpellingSwitch(NoteView view)
{
    private static readonly Dictionary<string, Task<SpellingDictionary?>> Loaded = [];

    private static IEnumerable<string> Languages => SpellingFolders.Languages(Environment.GetEnvironmentVariable).Prepend(LocaleManager.LanguageTag);

    // Looked for each time, so one that was just installed is there at the next try.
    private static List<string> Installed() => SpellingFolders.Find(SpellingFolders.Places(), Languages);

    /// <summary>Whether there is any dictionary to check with.</summary>
    internal static bool CanCheck => Installed().Count > 0;

    /// <summary>What to look for among the system's packages. There is none for Chinese or Japanese, where the English
    /// words of a note are what can be checked.</summary>
    internal static string Package => "hunspell-" + (LocaleManager.LanguageTag.Split('-')[0] switch { "zh" or "ja" => "en", "nb" => "no", var language => language });

    /// <summary>Without a dictionary it stays off.</summary>
    internal bool IsEnabled
    {
        get;
        set
        {
            var files = value ? Installed() : [];
            field = files.Count > 0;
            view.Surface.Misspelled = null;
            if (field) _ = Check(files, view.Surface);
        }
    }

    private async Task Check(List<string> files, Surface.NoteSurface surface)
    {
        var dictionaries = new List<SpellingDictionary>();
        foreach (string file in files)
        {
            if (!Loaded.TryGetValue(file, out var load)) Loaded[file] = load = Task.Run(() => Load(file));
            if (await load is { } dictionary) dictionaries.Add(dictionary);
            else Loaded.Remove(file);
        }
        // The note may be another by now, or its switch off again.
        if (IsEnabled && ReferenceEquals(view.Surface, surface)) surface.Misspelled = new SpellingChecker(dictionaries).Misspelled;
    }

    private static SpellingDictionary? Load(string file)
    {
        try { return SpellingDictionary.Load(file + ".aff", file + ".dic"); }
        // One that can't be read or used, such as one in an unknown encoding, never takes the others with it.
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }
}
