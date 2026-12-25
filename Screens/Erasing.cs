using System.Text.Json;
using System.Text.Json.Serialization;
using KillerFamily.Sync;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>A database that has to go from this phone, and what somebody reads about it afterwards.</summary>
    /// <param name="By">The device that did it, if anybody knows.</param>
    /// <param name="IsGone">Nothing is left but to say so.</param>
    internal sealed record RemovedDatabase(string File, string? By, DateTime On, bool IsGone = false);

    [JsonSerializable(typeof(RemovedDatabase))]
    internal sealed partial class RemovedTypes : JsonSerializerContext;

    /// <summary>
    /// Another device has taken this phone out of sync, because it's lost or because somebody else has it now. As soon as the phone
    /// hears of that, the database goes, with everything the app has kept from it. A computer never does this, and a backup in a
    /// folder that somebody has picked stays. What counts is the step that the other device has signed, and never what a server says.
    /// It's written down before anything goes, because the phone can end the app in the middle of it.
    /// </summary>
    internal static class Erasing
    {
        private static string FilePath(Host host) => Path.Combine(host.DataFolder, "removed.json");

        internal static RemovedDatabase? Now(Host host)
        {
            try { return File.Exists(FilePath(host)) ? JsonSerializer.Deserialize(File.ReadAllText(FilePath(host)), RemovedTypes.Default.RemovedDatabase) : null; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
        }

        private static void Write(Host host, RemovedDatabase one) =>
            AtomicFile.Write(FilePath(host), path => File.WriteAllText(path, JsonSerializer.Serialize(one, RemovedTypes.Default.RemovedDatabase)));

        internal static bool IsDue(SyncHost host) => host.Loop is { Removed: true, Status.RemovedOn: not null };

        /// <summary>While the database is still open. After this it goes, whatever happens.</summary>
        internal static async Task Begin(SyncHost sync, Host host)
        {
            if (sync.Loop is not { Status: { RemovedOn: { } on } status } loop) return;
            Write(host, new(NoteStore.ActiveDbFile, status.RemovedBy, on));
            try { await loop.TurnOff(CancellationToken.None); }   // this device's keys, which aren't in the file
            catch (Exception ex) when (ex is not OutOfMemoryException) { host.Log(ex); }
        }

        /// <summary>Once nothing has it open anymore, and before anything is opened again. If the phone ends the app in here, the next
        /// start does all of it once more, so the file itself goes last: as long as it's there, no new one can have its name.</summary>
        internal static void Finish(Host host)
        {
            if (Now(host) is not { IsGone: false } one) return;
            host.Fingerprint?.Forget(one.File);
            // The copies that were on their way to another app or into a folder.
            string shared = Path.Combine(host.CacheFolder, "shared");
            if (Directory.Exists(shared)) Directory.Delete(shared, recursive: true);
            PhoneBackup.ClearStaging(host.CacheFolder, DateTime.MaxValue);
            // What an app that was ended in the middle of something may have left beside it.
            foreach (string end in new[] { "-wal", "-shm", "-journal" }) File.Delete(Path.Combine(NoteStore.DbDir, one.File) + end);
            Databases.Delete(one.File);
            Write(host, one with { IsGone = true });
        }

        /// <summary>Somebody has read it.</summary>
        internal static void Forget(Host host) => File.Delete(FilePath(host));
    }
}
