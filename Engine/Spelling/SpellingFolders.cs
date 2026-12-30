namespace KillerNotes.Spelling
{
    /// <summary>Finds the spelling dictionaries that are installed on a Linux system. LibreOffice, Firefox and the
    /// desktops use the same ones.</summary>
    internal static class SpellingFolders
    {
        /// <summary>The folders that can have dictionaries, the user's own first.</summary>
        internal static IEnumerable<string> Places()
        {
            static string? Set(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (string own in (Set("DICPATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries)) yield return own;
            string data = Set("XDG_DATA_HOME") ?? Path.Combine(home, ".local", "share");
            foreach (string share in (Set("XDG_DATA_DIRS") ?? "/usr/local/share:/usr/share").Split(':', StringSplitOptions.RemoveEmptyEntries).Prepend(data).Append("/usr/share").Distinct())
            {
                yield return Path.Combine(share, "hunspell");
                yield return Path.Combine(share, "myspell", "dicts");
                yield return Path.Combine(share, "myspell");
            }
            // LibreOffice brings its own when it does not come from the system.
            foreach (string office in new[] { "/usr/lib/libreoffice", "/usr/lib64/libreoffice" }.Concat(Below("/opt", "libreoffice*")))
                yield return Path.Combine(office, "share", "extensions");
        }

        private static string[] Below(string folder, string pattern)
        {
            try { return Directory.Exists(folder) ? Directory.GetDirectories(folder, pattern) : []; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
        }

        /// <summary>The languages the desktop is set to, the first one first.</summary>
        internal static IEnumerable<string> Languages(Func<string, string?> setting)
        {
            static string Tag(string name) => name.Split('.', '@')[0].Replace('_', '-');
            string main = new[] { "LC_ALL", "LC_MESSAGES", "LANG" }.Select(setting).FirstOrDefault(value => !string.IsNullOrEmpty(value)) ?? "";
            if (Tag(main) is "" or "C" or "POSIX") return [];
            var list = (setting("LANGUAGE") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries).Select(Tag).Where(tag => tag is not ("C" or "POSIX")).ToList();
            return list.Count > 0 ? list : [Tag(main)];
        }

        // Where a language has many dictionaries and the country has none, the one most people write.
        private static readonly Dictionary<string, string> Usual = new() { ["en"] = "US", ["de"] = "DE", ["es"] = "ES", ["pt"] = "BR", ["fr"] = "FR", ["nb"] = "NO", ["no"] = "NO", ["nl"] = "NL" };

        /// <summary>One dictionary for each language that has any, as the path of its files without the endings.</summary>
        internal static List<string> Find(IEnumerable<string> places, IEnumerable<string> languages)
        {
            var all = new List<string>();
            foreach (string place in places)
            {
                try
                {
                    if (!Directory.Exists(place)) continue;
                    foreach (string file in Below(place, "dict-*").Prepend(place).SelectMany(folder => Directory.GetFiles(folder, "*.dic")).Order(StringComparer.Ordinal))
                        if (!Path.GetFileName(file).StartsWith("hyph", StringComparison.Ordinal) && File.Exists(Path.ChangeExtension(file, ".aff"))) all.Add(file[..^4]);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // not one to read from
            }
            var found = new List<string>();
            foreach (string language in languages)
            {
                string[] parts = language.Split('-');
                string[] names = parts[0] is "nb" or "no" ? ["nb", "no"] : [parts[0]];
                string country = parts.Length > 1 ? parts[^1] : "", usual = Usual.GetValueOrDefault(parts[0], "");
                var best = all.Select(path => (Path: path, Name: Path.GetFileName(path).Split('_', '-')))
                    .Where(d => names.Contains(d.Name[0], StringComparer.OrdinalIgnoreCase))
                    .OrderBy(d => Is(d.Name, country) ? 0 : Is(d.Name, usual) ? 1 : d.Name.Length == 1 ? 2 : 3)
                    .Select(d => d.Path).FirstOrDefault();
                if (best != null && !found.Contains(best)) found.Add(best);
            }
            return found;

            static bool Is(string[] name, string country) => country.Length > 0 && name.Skip(1).Contains(country, StringComparer.OrdinalIgnoreCase);
        }
    }
}
