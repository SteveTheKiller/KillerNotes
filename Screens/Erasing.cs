using System.Text.Json;
using System.Text.Json.Serialization;
using KillerFamily.Sync;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>A database that another device has taken out of sync, and what somebody reads about it afterwards.</summary>
    /// <param name="By">The device that did it, if anybody knows.</param>
    /// <param name="Device">What this phone was among the others.</param>
    /// <param name="IsDone">Nothing is left but to say so.</param>
    /// <param name="Stays">It never joined, so its notes are only here.</param>
    internal sealed record RemovedDatabase(string File, string? By, DateTime On, string? Device = null, bool IsDone = false, bool Stays = false);

    [JsonSerializable(typeof(RemovedDatabase[]))]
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

        /// <summary>Those that still have to go, and those that nobody has read about yet.</summary>
        internal static RemovedDatabase[] All(Host host)
        {
            try { return File.Exists(FilePath(host)) ? JsonSerializer.Deserialize(File.ReadAllText(FilePath(host)), RemovedTypes.Default.RemovedDatabaseArray) ?? [] : []; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return []; }
        }

        private static void Write(Host host, RemovedDatabase[] all)
        {
            if (all.Length == 0) File.Delete(FilePath(host));
            else AtomicFile.Write(FilePath(host), path => File.WriteAllText(path, JsonSerializer.Serialize(all, RemovedTypes.Default.RemovedDatabaseArray)));
        }

        internal static bool IsDue(SyncHost host) => host.Loop is { Removed: true, Status.RemovedOn: not null };

        internal enum Fate
        {
            /// <summary>As soon as nothing has it open anymore (<see cref="Finish"/>), and whatever happens until then.</summary>
            Goes,
            /// <summary>It doesn't sync anymore, and <see cref="Clean"/> comes next.</summary>
            Stays,
            /// <summary>It would stay, and sync is still on. The next check or start tries again.</summary>
            NotYet,
        }

        /// <summary>While the database is still open.</summary>
        internal static async Task<Fate> Begin(SyncHost sync, Host host)
        {
            if (sync.Loop is not { Status: { RemovedOn: { } on } status } loop) return Fate.NotYet;
            // As long as nobody has said that this phone's own notes join, they were never sent, and no other device has them.
            // What has arrived from the others until then isn't shown, and turning sync off takes it away.
            bool stays = status.NeverJoined;
            var one = new RemovedDatabase(NoteStore.ActiveDbFile, status.RemovedBy, on, loop.Device, IsDone: stays, stays);
            Write(host, [.. All(host).Where(r => r.File != one.File || r.IsDone && r.On != one.On), one]);
            bool isOff = false;
            try
            {
                isOff = await loop.TurnOff(CancellationToken.None);   // this device's keys, which aren't in the file
                if (!isOff) host.Log(new InvalidOperationException("The notepad was closed before sync could be turned off."));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { host.Log(ex); }
            return !stays ? Fate.Goes : isOff ? Fate.Stays : Fate.NotYet;
        }

        /// <summary>What came from the others was deleted, and a file keeps that until something else needs the room. This one is on a
        /// phone that may be lost. Only on the notepad's thread, and while nothing else uses it.</summary>
        internal static void Clean(Host host)
        {
            try { NoteStore.Rebuild(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { host.Log(ex); }
        }

        /// <summary>Once nothing has them open anymore, and before anything is opened again. If the phone ends the app in here, the next
        /// start does all of it once more, so the file itself goes last: as long as it's there, no new one can have its name.</summary>
        internal static void Finish(Host host)
        {
            foreach (var one in All(host).Where(r => !r.IsDone))
            {
                ForgetKeys(host, one);
                host.Fingerprint?.Forget(one.File);
                // The copies that were on their way to another app or into a folder.
                string shared = Path.Combine(host.CacheFolder, "shared");
                if (Directory.Exists(shared)) Directory.Delete(shared, recursive: true);
                PhoneBackup.ClearStaging(host.CacheFolder, DateTime.MaxValue);
                Databases.Delete(one.File);
                Write(host, [.. All(host).Select(r => r == one ? one with { IsDone = true } : r)]);
            }
        }

        // Turning sync off did this, unless it was cut off. A copy or a backup of the database that still finds the keys would be
        // the removed phone from then on, and go too.
        private static void ForgetKeys(Host host, RemovedDatabase one)
        {
            if (one.Device == null || EngineHost.SyncMeans is not { } means) return;
            try { means.Forget(one.Device); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { host.Log(ex); }   // the database goes all the same
        }

        /// <summary>Somebody has read it.</summary>
        internal static void Forget(Host host, RemovedDatabase one) => Write(host, [.. All(host).Where(r => r != one)]);
    }
}
