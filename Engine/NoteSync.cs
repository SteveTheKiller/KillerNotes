using System.Data;
using KillerFamily.Sync;
using Microsoft.Data.Sqlite;

namespace KillerNotes.Services
{
    /// <summary>
    /// Keeps the open notepad in sync for as long as it's open, by running KillerUI's <see cref="SyncLoop"/> for it. The app calls
    /// <see cref="Start"/> whenever a notepad is on the screen and hears of what arrived. The rest goes by itself: closing the
    /// notepad ends it, whether it's locked, switched, quit or given another password, and whatever anybody writes into it goes out.
    ///
    /// Everything here is called on the notepad's thread, and nothing waits for the loop, because that can be waiting for this thread.
    /// </summary>
    /// <param name="onItsThread">Does something on the notepad's thread, and never at once: it's also called from inside a statement.</param>
    internal sealed class NoteSync(Func<Func<bool>, CancellationToken, Task<bool>> onItsThread)
    {
        /// <summary><see cref="NoteStore.SyncedNotepad.Busy"/></summary>
        internal Func<IReadOnlyCollection<long>> Busy { get; init; } = () => [];
        /// <summary><see cref="NoteStore.SyncedNotepad.Roles"/></summary>
        internal Func<GroupRoles?> Roles { get; init; } = () => null;
        /// <summary>Right after it was written, before anybody can type another letter. So the open note has to be loaded again in here.</summary>
        internal Action<SyncResult> Arrived { get; init; } = _ => { };
        /// <summary>A loop that is about to run. On a thread of its own.</summary>
        internal Action<SyncLoop> Opened { get; init; } = _ => { };
        /// <summary>How long it waits when the loop couldn't be opened, for example because the disk was full.</summary>
        internal TimeSpan Again { get; init; } = TimeSpan.FromMinutes(1);

        private CancellationTokenSource _stop = new();
        private Task _run = Task.CompletedTask;
        private static Task _last = Task.CompletedTask;   // a phone can make a new window while the old one's loop still ends
        private volatile SyncLoop? _loop;
        private int _looks;
        private bool _waits;   // for a note that was left alone

        /// <summary>Null while nothing syncs.</summary>
        internal SyncLoop? Loop => _loop;
        internal bool HasEnded => _run.IsCompleted;
        /// <summary>What went wrong the last time with opening the loop or with showing what arrived. The rest is <see cref="SyncLoop.Broke"/>.</summary>
        internal Exception? Problem { get; private set; }

        /// <summary>
        /// A notepad was opened, or it has another password, or sync was turned on. If something was held for it, that's back in it.
        /// Does nothing for a notepad without sync.
        /// </summary>
        internal void Start()
        {
            Cancel(_stop);
            if (NoteStore.OpenSession is not SqliteConnection db || NoteStore.IsReadOnly || !NoteStore.HasSyncIds
                || EngineHost.SyncSecrets is not { } secrets || EngineHost.SyncWays is not { } ways) return;
            var stop = _stop = new();
            (Problem, _looks, _waits) = (null, 0, false);
            var notepad = new NoteStore.SyncedNotepad { Busy = () => InUse(stop.Token), Roles = Roles, Done = Show, OnItsThread = onItsThread };
            db.StateChange += (_, now) => { if (now.CurrentState != ConnectionState.Open) Cancel(stop); };
            // SQLite says so in the middle of the statement, when nothing can be asked yet. What sync writes itself is no news.
            SQLitePCL.delegate_update written = (_, _, _, _, _) => { if (!notepad.IsWriting) LookLater(notepad, stop.Token); };
            SQLitePCL.raw.sqlite3_update_hook(db.Handle, written, null);
            string file = NoteStore.DbPath;
            var before = _last;
            _last = _run = Task.Run(() => Run(before, notepad, secrets, file, ways, stop.Token), CancellationToken.None);
        }

        /// <summary>Somebody wants it now, or the computer woke up or has a connection again. From any thread.</summary>
        internal void Hurry() => _loop?.Hurry();
        /// <summary>There are other <see cref="Roles"/>, which nobody writes into the notepad.</summary>
        internal void Look() => _loop?.Saved();

        // Whoever waits for it goes on right where it's canceled, and that must not be the window's thread.
        private static void Cancel(CancellationTokenSource stop) => Task.Run(stop.Cancel);

        private IReadOnlyCollection<long> InUse(CancellationToken stop)
        {
            var notes = Busy();
            if (notes.Count > 0 && !_waits) { _waits = true; _ = GoOnWhenFree(stop); }
            return notes;
        }

        // The next pass can be 20 minutes away, and a note can be free again without anything written. So it asks, because
        // everybody who uses a note would have to think of saying so.
        private async Task GoOnWhenFree(CancellationToken stop)
        {
            try
            {
                do await Task.Delay(TimeSpan.FromSeconds(1), stop).ConfigureAwait(false);
                while (!await onItsThread(() => !(_waits = Busy().Count > 0), stop).ConfigureAwait(false));
                _loop?.Saved();
            }
            catch (OperationCanceledException) { }
        }

        private void Show(SyncResult result)
        {
            // It's in the notepad already. The loop would take an error for the opposite.
            try { Arrived(result); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Problem = ex; }
        }

        // One save writes many rows, and some of what is written, such as the place in a note, stays on this device.
        private void LookLater(NoteStore.SyncedNotepad notepad, CancellationToken stop)
        {
            if (Interlocked.Exchange(ref _looks, 1) != 0) return;
            _ = onItsThread(() =>
            {
                Volatile.Write(ref _looks, 0);
                if (notepad.HasChanges) _loop?.Saved();
                return true;
            }, stop);
        }

        private async Task Run(Task before, NoteStore.SyncedNotepad notepad, ISyncSecrets secrets, string file, Func<SyncDoor, IEnumerable<ISyncPlace>> ways, CancellationToken stop)
        {
            await before.ConfigureAwait(false);   // two at once would write into the same folder
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    using var loop = await SyncLoop.Open(notepad, secrets, file, ways, stop).ConfigureAwait(false);
                    if (loop == null) return;   // it isn't turned on, or this file is a copy
                    Opened(loop);
                    _loop = loop;
                    await loop.Run(stop).ConfigureAwait(false);
                    return;
                }
                catch (Exception) when (stop.IsCancellationRequested) { return; }
                catch (Exception ex) when (ex is not OutOfMemoryException) { Problem = ex; }
                finally { _loop = null; }
                try { await Task.Delay(Again, stop).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
            }
        }
    }
}
