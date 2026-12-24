using System.Globalization;
using System.Text.RegularExpressions;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>A folder outside the app that backups go into. On a phone it is the one somebody picked,
    /// which Android lets the app keep writing to; the app's own storage goes when the app is uninstalled.</summary>
    internal interface IBackupFolder
    {
        Task<IReadOnlyList<string>> Names();
        Task<Stream> Create(string name);
        Task<Stream> Open(string name);
        Task Delete(string name);
    }

    /// <summary>Backups of the open database: a full copy, keyed like the original, under a name the
    /// Windows app also reads as a backup of that database (its older naming, which it still lists).</summary>
    internal static class PhoneBackup
    {
        internal const string FolderSetting = "BackupFolder";      // the folder, as the system lets the app find it again
        internal const string FolderNameSetting = "BackupFolderName";
        internal const string DaysSetting = "BackupEveryDays";     // 0 = only by hand
        internal const string KeepSetting = "BackupKeep";
        internal const int DefaultDays = 1;
        internal const int DefaultKeep = 5;
        internal static readonly int[] DayChoices = [1, 7, 0];
        internal static readonly int[] KeepChoices = [3, 5, 7];
        internal const string Ending = ".kndb";

        internal static string LastSetting(string dbFile) => "LastBackup|" + dbFile;

        internal static int Keep(string? setting) =>
            int.TryParse(setting, NumberStyles.Integer, CultureInfo.InvariantCulture, out int keep) && KeepChoices.Contains(keep) ? keep : DefaultKeep;

        internal static int Days(string? setting) =>
            int.TryParse(setting, NumberStyles.Integer, CultureInfo.InvariantCulture, out int days) && DayChoices.Contains(days) ? days : DefaultDays;

        internal static bool IsDue(DateTime? last, int days, DateTime now) =>
            days > 0 && (last == null || now - last.Value >= TimeSpan.FromDays(days));

        internal static string FileName(string dbFile, DateTime when) =>
            Path.GetFileNameWithoutExtension(dbFile) + "-" + when.ToString("yyyy-MM-dd-HHmm", CultureInfo.InvariantCulture) + Ending;

        // Files that were begun and not finished yet. When the app is ended during a copy, the name stays here,
        // as the half of a file under it looks like any other backup. No file name can have a slash in it.
        private static string PendingSetting(string dbFile) => "BackupPending|" + dbFile;

        private static List<string> Pending(string dbFile) => [.. (EngineHost.GetSetting(PendingSetting(dbFile)) ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries)];

        private static void SetPending(string dbFile, List<string> names)
        {
            if (names.Count == 0) EngineHost.RemoveSetting(PendingSetting(dbFile));
            else EngineHost.SetSetting(PendingSetting(dbFile), string.Join('/', names));
        }

        /// <summary>The whole backups of one database among the names in a folder, newest first.</summary>
        internal static List<string> Of(IEnumerable<string> names, string dbFile)
        {
            var half = Pending(dbFile);
            return Named(names.Where(n => !half.Contains(n, StringComparer.OrdinalIgnoreCase)), dbFile);
        }

        /// <summary>All that have a name like a backup of this database, newest first.</summary>
        internal static List<string> Named(IEnumerable<string> names, string dbFile)
        {
            var mine = new Regex("^" + Regex.Escape(Path.GetFileNameWithoutExtension(dbFile)) + @"-\d{4}-\d{2}-\d{2}-\d{4}(?:-\d{2,})?" + Regex.Escape(Ending) + "$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return [.. names.Where(n => mine.IsMatch(n)).OrderByDescending(n => n[..^Ending.Length], StringComparer.Ordinal)];
        }

        /// <summary>A name for a new one that none of these has.</summary>
        internal static string Free(IReadOnlyCollection<string> names, string dbFile, DateTime now)
        {
            string name = FileName(dbFile, now);
            for (int i = 2; names.Contains(name, StringComparer.OrdinalIgnoreCase); i++)
                name = FileName(dbFile, now)[..^Ending.Length] + "-" + i.ToString("00", CultureInfo.InvariantCulture) + Ending;
            return name;
        }

        /// <summary>Removes the copies that were on their way into a folder or a file when the app was ended.
        /// They have the names that this app gives them, and a new one may be in use.</summary>
        internal static void ClearStaging(string cacheFolder, DateTime now)
        {
            if (!Directory.Exists(cacheFolder)) return;
            foreach (string file in Directory.EnumerateFiles(cacheFolder))
                if (Guid.TryParseExact(Path.GetFileName(file), "N", out _) && now - File.GetLastWriteTime(file) > TimeSpan.FromHours(1)) File.Delete(file);
        }

        /// <summary>Writes a backup of the open database into the folder, then deletes all but the newest
        /// `keep` of its backups there. Returns the name written.</summary>
        internal static Task<string> Run(IBackupFolder folder, string cacheFolder, DateTime now, int keep) =>
            NoteStore.CaptureBackupSource() is { } source ? Run(folder, cacheFolder, now, keep, source, NoteStore.ActiveDbFile)
                : throw new InvalidOperationException("No database is open.");

        /// <summary>The same with the database taken beforehand, so the app can lock and close it meanwhile:
        /// the copy reads the file through a connection of its own.</summary>
        internal static async Task<string> Run(IBackupFolder folder, string cacheFolder, DateTime now, int keep, NoteStore.BackupSource source, string dbFile)
        {
            IReadOnlyList<string> names = await folder.Names();
            // What was cut off the last time goes first. Where that does not work, it stays marked.
            var pending = Pending(dbFile);
            pending.RemoveAll(half => !names.Contains(half, StringComparer.OrdinalIgnoreCase));
            foreach (string half in pending.ToList())
            {
                try { await folder.Delete(half); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
                pending.Remove(half);
                names = [.. names.Where(n => !string.Equals(n, half, StringComparison.OrdinalIgnoreCase))];
            }
            string name = Free(names, dbFile, now);

            // A copy through its own connection, so changes not yet in the file are in it and the app can go on.
            string staging = Path.Combine(cacheFolder, Guid.NewGuid().ToString("N"));
            try
            {
                await Task.Run(() => NoteStore.BackupFrom(source, staging));
                SetPending(dbFile, [.. pending, name]);
                try
                {
                    await using var to = await folder.Create(name);
                    await using var from = File.OpenRead(staging);
                    await from.CopyToAsync(to);
                }
                catch
                {
                    try { await folder.Delete(name); SetPending(dbFile, pending); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                    throw;
                }
                SetPending(dbFile, pending);
            }
            finally { File.Delete(staging); }

            foreach (string old in Of([.. names, name], dbFile).Skip(Math.Max(1, keep)))
            {
                try { await folder.Delete(old); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // the next backup tries again
            }
            return name;
        }

        /// <summary>Brings a backup back as a database of its own, beside the others. The one in use is never
        /// replaced. Throws InvalidDataException for a file that is no note database.</summary>
        internal static async Task<string> Restore(IBackupFolder folder, string name)
        {
            string stem = Regex.Replace(name.EndsWith(Ending, StringComparison.OrdinalIgnoreCase) ? name[..^Ending.Length] : name,
                @"-\d{4}-\d{2}-\d{2}-\d{4}(?:-\d{2,})?$", "");
            await using var from = await folder.Open(name);
            return await Databases.Import(from, stem + ".db");
        }
    }
}
