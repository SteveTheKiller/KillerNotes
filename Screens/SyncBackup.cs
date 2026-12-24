using KillerNotes.Services;
using Microsoft.Data.Sqlite;

namespace KillerNotes.Screens
{
    /// <summary>
    /// The backup that is made by itself, right before sync lets in what other devices have. It stays in the app's own storage,
    /// because nobody may have picked a folder yet, and the newest two of each database are kept. Whatever happens to a database
    /// happens to them too, so none is left without its password or after somebody has deleted everything.
    /// </summary>
    internal static class SyncBackup
    {
        private const int Keep = 2;

        private static string Place => Path.Combine(NoteStore.DbDir, "sync-backups");
        internal static IBackupFolder Folder => new AppFolder(Place);

        /// <summary>The names, newest first.</summary>
        internal static List<string> Of(string dbFile) =>
            Directory.Exists(Place) ? PhoneBackup.Named(Directory.EnumerateFiles(Place).Select(p => Path.GetFileName(p)), dbFile) : [];

        /// <summary>From any thread, while the database is open elsewhere.</summary>
        internal static void Make(NoteStore.BackupSource source, string dbFile, DateTime now)
        {
            Directory.CreateDirectory(Place);
            PhoneBackup.ClearStaging(Place, DateTime.Now);
            string name = PhoneBackup.Free(Of(dbFile), dbFile, now);
            // The name only once it's whole, because the app can end at any time.
            Replace(Path.Combine(Place, name), half => NoteStore.BackupFrom(source, half));
            foreach (string old in Of(dbFile).Skip(Keep)) File.Delete(Path.Combine(Place, old));
        }

        /// <summary>The database has another password now, or none.</summary>
        internal static void NewPassword(string dbFile, string? was, string? now)
        {
            foreach (string path in Of(dbFile).Select(n => Path.Combine(Place, n)))
            {
                try { Replace(path, half => Copy(path, was, half, now)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
                {
                    // One that anybody could read would be worse than none.
                    if (string.IsNullOrEmpty(was)) File.Delete(path);
                }
            }
        }

        internal static void Rename(string dbFile, string to)
        {
            int stem = Path.GetFileNameWithoutExtension(dbFile).Length;
            foreach (string name in Of(dbFile)) File.Move(Path.Combine(Place, name), Path.Combine(Place, Path.GetFileNameWithoutExtension(to) + name[stem..]), overwrite: true);
        }

        internal static void Delete(string dbFile)
        {
            foreach (string name in Of(dbFile)) File.Delete(Path.Combine(Place, name));
        }

        private static void Replace(string path, Action<string> write)
        {
            string half = Path.Combine(Place, Guid.NewGuid().ToString("N"));
            try
            {
                write(half);
                File.Move(half, path, overwrite: true);
            }
            finally { File.Delete(half); }
        }

        private static void Copy(string from, string? password, string to, string? newPassword)
        {
            // What is attached opens the way the connection did, and this one has to make a file.
            var source = new SqliteConnectionStringBuilder { DataSource = from, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false };
            if (!string.IsNullOrEmpty(password)) source.Password = password;
            using var db = new SqliteConnection(source.ConnectionString);
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "ATTACH DATABASE $file AS rekeyed KEY $key";
            command.Parameters.AddWithValue("$file", to);
            command.Parameters.AddWithValue("$key", newPassword ?? "");
            command.ExecuteNonQuery();
            command.Parameters.Clear();
            foreach (string next in new[] { "SELECT sqlcipher_export('rekeyed')", "DETACH DATABASE rekeyed" })
            {
                command.CommandText = next;
                command.ExecuteNonQuery();
            }
        }

        private sealed class AppFolder(string path) : IBackupFolder
        {
            public Task<IReadOnlyList<string>> Names() => Task.FromResult<IReadOnlyList<string>>([.. Directory.EnumerateFiles(path).Select(p => Path.GetFileName(p))]);
            public Task<Stream> Create(string name) => Task.FromResult<Stream>(File.Create(Path.Combine(path, name)));
            public Task<Stream> Open(string name) => Task.FromResult<Stream>(File.OpenRead(Path.Combine(path, name)));
            public Task Delete(string name) { File.Delete(Path.Combine(path, name)); return Task.CompletedTask; }
        }
    }
}
