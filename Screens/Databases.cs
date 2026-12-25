using System.Text;
using KillerNotes.Services;
using Microsoft.Data.Sqlite;

namespace KillerNotes.Screens
{
    /// <summary>The note databases in the app's folder.</summary>
    internal static class Databases
    {
        internal sealed record Entry(string File, bool IsEncrypted, bool IsActive);

        internal static List<Entry> All() =>
            !Directory.Exists(NoteStore.DbDir) ? [] :
            [.. Directory.EnumerateFiles(NoteStore.DbDir, "*.db").Select(Path.GetFileName).OfType<string>().Order(StringComparer.CurrentCultureIgnoreCase)
                .Select(file => new Entry(file, NoteStore.IsEncryptedFile(Path.Combine(NoteStore.DbDir, file)), file == NoteStore.ActiveDbFile))];

        internal static void Choose(string file)
        {
            NoteStore.Close();
            EngineHost.SetSetting("ActiveDatabase", file);
        }

        /// <summary>A file name for a new database that is not taken: notes.db, notes-2.db and so on.</summary>
        internal static string Free(string name)
        {
            string stem = Clean(Path.GetFileNameWithoutExtension(name));
            if (stem.Length == 0) stem = "notes";
            string file = stem + ".db";
            for (int i = 2; File.Exists(Path.Combine(NoteStore.DbDir, file)); i++) file = $"{stem}-{i}.db";
            return file;
        }

        // The same on every system, so that a database can go back to Windows under its name.
        private static string Clean(string name)
        {
            name = new string([.. name.Where(c => c >= ' ' && !"\\/:*?\"<>|".Contains(c))]).Trim();
            // Android and Linux take 255 bytes, and the database puts files with longer names beside its own.
            int length = 0, bytes = 0;
            foreach (var letter in name.EnumerateRunes())
            {
                if ((bytes += letter.Utf8SequenceLength) > 200) break;
                length += letter.Utf16SequenceLength;
            }
            return name[..length].TrimEnd(' ', '.');
        }

        /// <summary>Copies a picked file in as a database of its own and returns its name. Throws
        /// InvalidDataException for a file that is no note database.</summary>
        internal static async Task<string> Import(Stream source, string name)
        {
            Directory.CreateDirectory(NoteStore.DbDir);
            string incoming = Path.Combine(NoteStore.DbDir, "incoming-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (var to = File.Create(incoming)) await source.CopyToAsync(to);
                Check(incoming);
                string file = Free(name);
                File.Move(incoming, Path.Combine(NoteStore.DbDir, file));
                return file;
            }
            finally { File.Delete(incoming); }
        }

        private static void Check(string path)
        {
            using (var file = File.OpenRead(path))
            {
                byte[] start = new byte[16];
                int read = file.ReadAtLeast(start, 16, throwOnEndOfStream: false);
                // An encrypted database looks like noise. Its size is still one of whole pages, which
                // tells it from nearly anything else somebody might pick by mistake.
                if (read == 16 && Encoding.ASCII.GetString(start) != "SQLite format 3\0" && file.Length % 4096 == 0) return;
                if (read < 16 || Encoding.ASCII.GetString(start) != "SQLite format 3\0") throw new InvalidDataException(Path.GetFileName(path));
            }
            try
            {
                using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly }.ConnectionString);
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'notes'";
                if ((long)command.ExecuteScalar()! == 0) throw new InvalidDataException("no notes");
            }
            catch (SqliteException ex) { throw new InvalidDataException(ex.Message, ex); }
            finally { SqliteConnection.ClearAllPools(); }
        }

        /// <summary>Whether a password is the one of a database. The database itself stays as it is, open or not.</summary>
        internal static bool Opens(string file, string password)
        {
            if (password.Length == 0) return false;
            try
            {
                using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(NoteStore.DbDir, file), Mode = SqliteOpenMode.ReadOnly, Password = password, Pooling = false }.ConnectionString);
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "SELECT count(*) FROM sqlite_master";   // only reading checks the key
                command.ExecuteScalar();
                return true;
            }
            catch (SqliteException) { return false; }
        }

        internal static string Rename(string file, string name)
        {
            string to = Clean(name.EndsWith(".db", StringComparison.OrdinalIgnoreCase) ? name[..^3] : name);
            if (to.Length == 0) throw new ArgumentException(name, nameof(name));
            to += ".db";
            if (to == file) return file;
            string from = Path.Combine(NoteStore.DbDir, file), target = Path.Combine(NoteStore.DbDir, to);
            if (File.Exists(target)) throw new IOException(to);
            bool active = file == NoteStore.ActiveDbFile;
            if (active) NoteStore.Close();
            SyncBackup.MoveDatabase(from, target);
            if (active) EngineHost.SetSetting("ActiveDatabase", to);
            return to;
        }

        internal static void Delete(string file)
        {
            if (file == NoteStore.ActiveDbFile) NoteStore.Close();
            SyncBackup.Delete(file);   // first, because a database that's gone can't be deleted again
            // What an app that was ended in the middle of something may have left beside it, such as the whole notepad from before a
            // change of password. The file itself goes last, so whoever is ended in here can do all of it once more.
            foreach (string end in new[] { "-wal", "-shm", "-journal", ".bak", ".rekey", ".rekey-journal", "" }) File.Delete(Path.Combine(NoteStore.DbDir, file + end));
        }
    }
}
