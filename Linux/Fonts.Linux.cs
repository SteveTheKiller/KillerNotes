// Finding fonts for the Fonts dialog (Shell/Fonts.cs): the ones imported onto its card, and whether a font can show plain text.
using Avalonia.Media.Fonts;

namespace KillerNotes.Shell;

public partial class MainWindow
{
    private static string FontsDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "KillerNotes", "Fonts");

    private static readonly FontFiles Imported = new();

    private static FontFamily ImportedFamily(string name)
    {
        Imported.Load(FontsDir);
        return new FontFamily($"{Imported.Key}#{name}");
    }

    private static IEnumerable<FontFamily> ImportedFamilies()
    {
        Imported.Load(FontsDir);
        return Imported.Select(family => ImportedFamily(family.Name)).ToList();
    }

    /// <summary>The family a font file holds, or null when it cannot show plain text.</summary>
    private static string? ReadFontFile(string path)
    {
        using var file = File.OpenRead(path);
        return new FontFiles().TryAddGlyphTypeface(file, out var face) && IsReadable(face) ? face.FamilyName : null;
    }

    /// <summary>The system answers for a font it lacks with one it has, so the name has to match as well.</summary>
    private static bool IsReadableFamily(FontFamily family) =>
        FontManager.Current.TryGetGlyphTypeface(new Avalonia.Media.Typeface(family), out var face)
        && (string.Equals(face.FamilyName, family.Name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(face.TypographicFamilyName, family.Name, StringComparison.OrdinalIgnoreCase))
        && IsReadable(face);

    /// <summary>The font files in a folder, as a collection text can be drawn from.</summary>
    private sealed class FontFiles : FontCollectionBase
    {
        private readonly HashSet<string> _read = [];
        private bool _known;

        public override Uri Key { get; } = new("fonts:KillerNotesImported");

        /// <summary>Takes in the files that came since the last call.</summary>
        public void Load(string folder)
        {
            if (!_known) { FontManager.Current.AddFontCollection(this); _known = true; }
            if (!Directory.Exists(folder)) return;
            foreach (var path in Directory.EnumerateFiles(folder))
            {
                if (Path.GetExtension(path).ToLowerInvariant() is not (".ttf" or ".otf") || !_read.Add(path)) continue;
                try { using var file = File.OpenRead(path); TryAddGlyphTypeface(file, out _); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { _read.Remove(path); }   // tried again next time
            }
        }
    }
}
