using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace KillerNotes.Services
{
    /// <summary>
    /// The backup that is made by itself, right before sync lets in what other devices have. It stays beside the notepad, because
    /// nobody may have picked a folder for backups yet, and the newest two of each are kept. Whatever happens to a notepad happens
    /// to them too, so none is left without its password or after somebody has deleted everything. A notepad is named by its file
    /// in the data folder, or by its whole path.
    /// </summary>
    internal static class SyncBackup
    {
        private const int Keep = 2;
        private const string Ending = ".kndb";

        internal static string Place(string database) => Path.Combine(Path.GetDirectoryName(Path.Combine(NoteStore.DbDir, database))!, "sync-backups");

        /// <summary>The files, newest first.</summary>
        internal static List<string> Of(string database)
        {
            string place = Place(database);
            if (!Directory.Exists(place)) return [];
            var mine = new Regex("^" + Regex.Escape(Path.GetFileNameWithoutExtension(database)) + @"-\d{4}-\d{2}-\d{2}-\d{4}(?:-\d{2,})?" + Regex.Escape(Ending) + "$",
                RegexOptions.CultureInvariant | (NoteStore.FileCase == StringComparison.Ordinal ? RegexOptions.None : RegexOptions.IgnoreCase));
            return [.. Directory.GetFiles(place).Where(p => mine.IsMatch(Path.GetFileName(p))).OrderByDescending(p => Path.GetFileNameWithoutExtension(p), StringComparer.Ordinal)];
        }

        /// <summary>From any thread, while the notepad is open elsewhere.</summary>
        internal static void Make(NoteStore.BackupSource source, string database, DateTime now)
        {
            string place = Directory.CreateDirectory(Place(database)).FullName;
            // Those that were on their way when the app was ended.
            foreach (string half in Directory.GetFiles(place).Where(p => !p.EndsWith(Ending, StringComparison.OrdinalIgnoreCase)))
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(half) > TimeSpan.FromHours(1)) Try(() => File.Delete(half));
            string stem = Path.Combine(place, Path.GetFileNameWithoutExtension(database) + "-" + now.ToString("yyyy-MM-dd-HHmm", CultureInfo.InvariantCulture)), path = stem + Ending;
            for (int i = 2; File.Exists(path); i++) path = stem + "-" + i.ToString("00", CultureInfo.InvariantCulture) + Ending;
            AtomicFile.Write(path, half => { NoteStore.BackupFrom(source, half); BackupService.VerifyCopy(half, source.Password); });
            foreach (string old in Of(database).Skip(Keep)) Try(() => File.Delete(old));   // the next one tries again
        }

        /// <summary>The notepad has another password now, or none. How many still open with an earlier one.</summary>
        internal static int NewPassword(IReadOnlyList<string> backups, string? was, string? now)
        {
            int left = 0;
            foreach (string path in backups)
                // One that anybody could read would be worse than none.
                if (BackupService.Rekey(path, was, now) == false && !(!string.IsNullOrEmpty(now) && AnybodyCanRead(path) && Try(() => File.Delete(path)))) left++;
            return left;
        }

        private static bool AnybodyCanRead(string path)
        {
            byte[] head = [];
            return Try(() => { using var file = new BinaryReader(File.OpenRead(path)); head = file.ReadBytes(15); }) && Encoding.ASCII.GetString(head) == "SQLite format 3";
        }

        /// <summary>Gives a closed notepad another name or another folder, and its backups with it. All of it or nothing.</summary>
        internal static void MoveDatabase(string from, string to)
        {
            if (File.Exists(to)) throw new IOException(to);
            try { Move(from, to); File.Move(from, to); }
            catch { Move(to, from); throw; }
        }

        private static void Move(string from, string to)
        {
            foreach (string path in Of(from))
            {
                string target = Path.Combine(Directory.CreateDirectory(Place(to)).FullName, Path.GetFileNameWithoutExtension(to) + Path.GetFileName(path).Substring(Path.GetFileNameWithoutExtension(from).Length));
                File.Delete(target);   // of a notepad that is gone
                File.Move(path, target);
            }
            Tidy(Place(from));
        }

        internal static void Delete(string database)
        {
            foreach (string path in Of(database)) File.Delete(path);
            Tidy(Place(database));
        }

        // Without a backup in it, all that can be there is a half one.
        private static void Tidy(string place)
        {
            if (Directory.Exists(place) && Directory.GetFiles(place, "*" + Ending).Length == 0) Try(() => Directory.Delete(place, recursive: true));
        }

        private static bool Try(Action work)
        {
            try { work(); return true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }
    }
}
