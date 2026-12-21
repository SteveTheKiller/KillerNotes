// The desktop's own pointers, as Windows hands out its pen: a cursor theme's Xcursor files (libXcursor's format), found
// the way libXcursor finds them, and read with nothing but the files the desktop keeps.
namespace KillerNotes.Services;

internal static class CursorTheme
{
    private const uint Magic = 0x72756358, ImageType = 0xfffd0002;
    private static readonly Dictionary<(string Name, int Size, string Theme, string Folders), KillerFamily.Compat.Cursor?> Made = [];

    /// <summary>The desktop's pointer by its Xcursor name (pencil, crosshair), at the screen's own pixel size, or null
    /// where its theme has none.</summary>
    internal static KillerFamily.Compat.Cursor? Named(string name, double scale)
    {
        int size = (int)Math.Round(24 * Math.Clamp(scale, 1, 4));
        var (theme, folders) = (Theme(), Folders());
        var key = (name, size, theme, string.Join(":", folders));
        lock (Made) if (Made.TryGetValue(key, out var known)) return known;
        KillerFamily.Compat.Cursor? made = null;
        try
        {
            if (Find(name, theme, folders) is { } path && Read(File.ReadAllBytes(path), size) is { } image)
            {
                var picture = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(image.Width, image.Height), new Avalonia.Vector(96, 96),
                    Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
                using (var to = picture.Lock())
                    for (int y = 0; y < image.Height; y++)
                        System.Runtime.InteropServices.Marshal.Copy(image.Bgra, y * image.Width * 4, to.Address + y * to.RowBytes, image.Width * 4);
                made = new KillerFamily.Compat.Cursor(picture, new Avalonia.PixelPoint(image.HotX, image.HotY));
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        lock (Made) Made[key] = made;
        return made;
    }

    /// <summary>The image in an Xcursor file whose size is nearest the one asked for, as premultiplied blue, green, red
    /// and alpha bytes (the file's little-endian ARGB words), or null when the file is no cursor.</summary>
    internal static (int Width, int Height, int HotX, int HotY, byte[] Bgra)? Read(byte[] file, int size)
    {
        uint Word(int at) => at >= 0 && at + 4 <= file.Length ? BitConverter.ToUInt32(file, at) : throw new InvalidDataException();
        try
        {
            if (Word(0) != Magic) return null;
            int header = (int)Word(4), entries = (int)Word(12);
            int best = -1, distance = int.MaxValue;
            for (int i = 0; i < entries && i < 1024; i++)
            {
                int entry = header + i * 12;
                if (Word(entry) != ImageType) continue;
                int off = Math.Abs((int)Word(entry + 4) - size);
                if (off < distance) (best, distance) = ((int)Word(entry + 8), off);
            }
            if (best < 0 || Word(best + 4) != ImageType) return null;
            int width = (int)Word(best + 16), height = (int)Word(best + 20);
            if (width is <= 0 or > 256 || height is <= 0 or > 256) return null;
            int pixels = best + (int)Word(best);
            if (pixels + width * height * 4 > file.Length) return null;
            return (width, height, (int)Word(best + 24), (int)Word(best + 28), file[pixels..(pixels + width * height * 4)]);
        }
        catch (InvalidDataException) { return null; }
    }

    /// <summary>A cursor's file in a theme or what it inherits, by libXcursor's rule: folders in order, each theme's
    /// cursors folder, then its index.theme's Inherits.</summary>
    internal static string? Find(string name, string theme, IReadOnlyList<string> folders)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? Look(string at, int depth)
        {
            if (depth > 16 || !seen.Add(at)) return null;
            foreach (string folder in folders)
                if (Path.Combine(folder, at, "cursors", name) is var file && File.Exists(file)) return file;
            foreach (string folder in folders)
                if (Path.Combine(folder, at, "index.theme") is var index && File.Exists(index))
                    foreach (string line in File.ReadLines(index))
                        if (line.StartsWith("Inherits", StringComparison.Ordinal) && line.IndexOf('=') is > 0 and var eq)
                            foreach (string parent in line[(eq + 1)..].Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                                if (Look(parent, depth + 1) is { } found) return found;
            return null;
        }
        return Look(theme, 0);
    }

    // XCURSOR_THEME, then KDE's own setting, then GTK's, then the system's "default" theme.
    private static string Theme()
    {
        if (Environment.GetEnvironmentVariable("XCURSOR_THEME") is { Length: > 0 } set) return set;
        string config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c ? c
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return Setting(Path.Combine(config, "kcminputrc"), "cursorTheme") ?? Setting(Path.Combine(config, "gtk-3.0", "settings.ini"), "gtk-cursor-theme-name") ?? "default";
    }

    private static string? Setting(string file, string key)
    {
        try
        {
            if (!File.Exists(file)) return null;
            foreach (string line in File.ReadLines(file))
                if (line.IndexOf('=') is > 0 and var eq && line[..eq].Trim() == key && line[(eq + 1)..].Trim() is { Length: > 0 } value) return value;
        }
        catch (IOException) { }
        return null;
    }

    // libXcursor's path: XCURSOR_PATH, or the user's icons, ~/.icons, the data folders' icons and /usr/share/pixmaps.
    private static IReadOnlyList<string> Folders()
    {
        if (Environment.GetEnvironmentVariable("XCURSOR_PATH") is { Length: > 0 } path)
            return path.Split(':', StringSplitOptions.RemoveEmptyEntries);
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return [.. IconTheme.DataFolders().Take(1).Select(d => Path.Combine(d, "icons")), Path.Combine(home, ".icons"),
            .. IconTheme.DataFolders().Skip(1).Select(d => Path.Combine(d, "icons")), "/usr/share/pixmaps"];
    }
}
