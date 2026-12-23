using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using KillerNotes.Services;

namespace KillerNotes;

/// <summary>
/// The menu entry a copy run from a folder or an AppImage keeps in the person's applications folder. The desktop knows a program
/// by such an entry: the right-click list on the dock or taskbar icon is in it, and the global shortcuts portal takes no app
/// without one. The entry is hidden from the menu and starts this copy. The list is the one in the packages' own entry.
/// </summary>
internal static partial class MenuEntry
{
    private const string Name = PortalHotkeys.AppId + ".desktop", Packaged = "/opt/KillerNotes/KillerNotes";
    private const string Check = "X-KillerNotes-Check=", Icon = "X-KillerNotes-Icon=";

    /// <summary>Brings this copy's entry up to date. A packaged copy only takes away one that an earlier folder copy left.</summary>
    internal static void Keep()
    {
        try
        {
            // An AppImage runs from a folder that is gone when it ends, so the command is the AppImage file.
            if ((LinuxUpdate.AppImage() ?? Environment.ProcessPath) is not { } program || Path.GetFileName(program) == "dotnet") return;
            string home = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } set ? set
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
            var (packaged, icon) = Carried();
            if (Keep(home, Shared(Environment.GetEnvironmentVariable("XDG_DATA_DIRS"), home), packaged, Quote(program), icon))
                _ = Task.Delay(GnomeKnows).ContinueWith(_ => Again(home), TaskScheduler.Default);
        }
        catch (Exception error) { System.Diagnostics.Trace.WriteLine("KillerNotes: the menu entry wasn't written. " + error.Message); }
    }

    // GNOME reads a new entry five seconds after it is written.
    private static readonly TimeSpan GnomeKnows = TimeSpan.FromSeconds(12);

    /// <summary>Writes the entry once more as it is, after GNOME has read it, so GNOME goes over the windows that opened before it
    /// knew the program. A dialog open at that moment would otherwise keep a gear for its icon.</summary>
    private static void Again(string home)
    {
        string own = Path.Combine(home, "applications", Name);
        try { if (File.ReadAllText(own) is var written && Ours(written)) Put(own, Encoding.UTF8.GetBytes(written)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The folders a package can have its entry in. Some terminals leave the system's own out of XDG_DATA_DIRS.</summary>
    private static IEnumerable<string> Shared(string? dirs, string home) =>
        $"{dirs}:/usr/local/share:/usr/share".Split(':', StringSplitOptions.RemoveEmptyEntries)
            // Some desktops search the person's own folder here too, and the file in it is no package's.
            .Where(dir => Path.TrimEndingDirectorySeparator(dir) != Path.TrimEndingDirectorySeparator(home));

    /// <summary>The packages' entry and the icon it names, which the app has in it.</summary>
    internal static (string Packaged, byte[] Icon) Carried()
    {
        using var entry = new StreamReader(typeof(MenuEntry).Assembly.GetManifestResourceStream(Name)!);
        using var picture = typeof(MenuEntry).Assembly.GetManifestResourceStream("killernotes.png")!;
        using var icon = new MemoryStream();
        picture.CopyTo(icon);
        return (entry.ReadToEnd(), icon.ToArray());
    }

    /// <summary>A path of plain characters needs no quotes. Inside quotes these four still mean something.</summary>
    internal static string Quote(string path) => path.All(c => char.IsLetterOrDigit(c) || "/._-+,:@%".Contains(c)) ? path
        : "\"" + string.Concat(path.Select(c => c is '\\' or '"' or '`' or '$' ? "\\" + c : c.ToString())) + "\"";

    private static string Text(string packaged, string command, byte[] icon)
    {
        // The file format reads each backslash twice, and % starts a field.
        string exec = command.Replace("\\", "\\\\").Replace("%", "%%");
        packaged = packaged.Replace("\r\n", "\n");
        string actions = packaged.Split('\n').First(line => line.StartsWith("Actions=", StringComparison.Ordinal));
        string list = packaged[packaged.IndexOf("\n[Desktop Action ", StringComparison.Ordinal)..].Replace("Exec=" + Packaged, "Exec=" + exec);
        string text = "[Desktop Entry]\nType=Application\nName=KillerNotes\nComment=Searchable, encrypted notes in one file\n" +
            $"Exec={exec} %f\nIcon=killernotes\nCategories=Office;\nStartupWMClass=KillerNotes\nNoDisplay=true\n{actions}\n{Icon}{Sum(icon)}\n";
        return $"{text}{Check}{Sum(text + list)}\n{list}";
    }

    /// <summary>Writes this copy's entry and its icon, or brings them up to date after the copy moved or was updated. The entry goes once
    /// a package has its own, whose place in the menu it would take. One the person wrote or changed is left alone.</summary>
    /// <param name="home">The person's data folder.</param>
    /// <param name="shared">The system's data folders.</param>
    /// <param name="packaged">The packages' entry.</param>
    /// <param name="command">What starts this copy, as a shell reads it.</param>
    /// <param name="icon">The picture the entry names. Only a package puts it among the system's icons.</param>
    /// <returns>Whether the desktop had no entry for this program until now.</returns>
    internal static bool Keep(string home, IEnumerable<string> shared, string packaged, string command, byte[] icon)
    {
        string folder = Path.Combine(home, "applications"), own = Path.Combine(folder, Name);
        string pictures = Path.Combine(home, "icons", "hicolor", "256x256", "apps"), picture = Path.Combine(pictures, "killernotes.png");
        try
        {
            string? written = File.Exists(own) ? File.ReadAllText(own) : null;
            if (written != null && !Ours(written)) return false;
            if (shared.Any(dir => File.Exists(Path.Combine(dir, "applications", Name))))
            {
                if (written == null) return false;
                // The icon goes first, so the desktop finds the package's when it sees the entry go.
                try { if (Wrote(picture, written, icon)) { File.Delete(picture); Tell(home); } }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                File.Delete(own);
                return false;
            }
            // The icon goes first, so it's there when the desktop reads the entry.
            byte[] there = icon;   // the entry names an older icon that can't be replaced, so a later start still knows it
            try
            {
                if (!File.Exists(picture))
                {
                    Directory.CreateDirectory(pictures);
                    Put(picture, icon);
                    Tell(home);
                }
                else if (Wrote(picture, written, icon) && !(there = File.ReadAllBytes(picture)).AsSpan().SequenceEqual(icon))
                {
                    Put(picture, icon);
                    there = icon;
                    Tell(home);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* The list works without it. */ }
            string entry = Text(packaged, command, there);
            if (written == entry) return false;
            Directory.CreateDirectory(folder);
            Put(own, Encoding.UTF8.GetBytes(entry));
            return written == null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    // GNOME reads its icons again only once the date of this folder changes, and a file further down leaves it alone.
    private static void Tell(string home) => Directory.SetLastWriteTimeUtc(Path.Combine(home, "icons", "hicolor"), DateTime.UtcNow);

    // A disk that fills up leaves no half-written file, which a later start would take for the person's own.
    private static void Put(string file, byte[] content)
    {
        string part = file + ".part";
        try
        {
            File.WriteAllBytes(part, content);
            File.Move(part, file, overwrite: true);
        }
        catch { File.Delete(part); throw; }
    }

    // Whether the icon is one KillerNotes put there: this version's, or the one the entry was written with.
    private static bool Wrote(string picture, string? written, byte[] icon) => File.Exists(picture) && Sum(File.ReadAllBytes(picture)) is var sum
        && (sum == Sum(icon) || written?.Contains($"\n{Icon}{sum}\n") == true);

    // An entry carries the sum of its own text, so one the person changed, or wrote, doesn't match. 2.0.1 and older wrote
    // one without a sum, for the shortcuts portal alone.
    private static bool Ours(string written) => Older().IsMatch(written) ||
        written.Split('\n').FirstOrDefault(line => line.StartsWith(Check, StringComparison.Ordinal)) is { } check
            && check == Check + Sum(written.Replace(check + "\n", ""));

    [GeneratedRegex("""\A\[Desktop Entry\]\nType=Application\nName=KillerNotes\nExec="[^\n]*"\nIcon=killernotes\nCategories=Office;\nStartupWMClass=KillerNotes\nNoDisplay=true\n\z""")]
    private static partial Regex Older();

    private static string Sum(string text) => Sum(Encoding.UTF8.GetBytes(text));
    private static string Sum(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes))[..16];
}
