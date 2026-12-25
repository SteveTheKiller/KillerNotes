using System.Data;
using KillerFamily.Sync;
using Microsoft.Data.Sqlite;

namespace KillerNotes.Services
{
    /// <summary>
    /// Keeps the open notepad in sync for as long as it's open, through KillerUI's <see cref="SyncHost"/>. The app calls
    /// <see cref="Start"/> whenever a notepad is on the screen and hears of what arrived. The rest goes by itself: closing the
    /// notepad ends it, whether it's locked, switched, quit or given another password, and whatever anybody writes into it goes out.
    ///
    /// Everything here is called on the notepad's thread, and nothing waits for the host, because that can be waiting for this thread.
    /// </summary>
    /// <param name="onItsThread">Does something on the notepad's thread, and never at once: it's also called from inside a statement.</param>
    internal sealed class NoteSync(Func<Func<bool>, CancellationToken, Task<bool>> onItsThread)
    {
        /// <summary>What <see cref="EngineHost.SyncMeans"/> needs, with our server as the one way. It connects only for a notepad that
        /// somebody has turned sync on for, or for a code that somebody enters.</summary>
        /// <param name="folder">Where this device's keys lie. Never beside the notepads, whose folder can be in a cloud.</param>
        internal static SyncMeans Means(string folder, ISyncSeal seal) =>
            new(new SyncVault(folder, seal), door => [new SyncServer(door.Copy, door.Token)], _ => SyncServer.ForBoxes());

        /// <summary><see cref="NoteStore.SyncedNotepad.Busy"/></summary>
        internal Func<IReadOnlyCollection<long>> Busy { get; init; } = () => [];
        /// <summary><see cref="NoteStore.SyncedNotepad.Roles"/></summary>
        internal Func<GroupRoles?> Roles { get; init; } = () => null;
        /// <summary><see cref="NoteStore.SyncedNotepad.NoTitle"/></summary>
        internal Func<string> NoTitle { get; init; } = () => "";
        /// <summary>Right after it was written, before anybody can type another letter. So the open note has to be loaded again in here.</summary>
        internal Action<SyncResult> Show { get; init; } = _ => { };
        /// <summary><see cref="NoteStore.SyncedNotepad.Began"/></summary>
        internal Action Began { get; init; } = () => { };
        /// <summary>A new host, before it does anything.</summary>
        internal Action<SyncHost> Made { get; set; } = _ => { };
        /// <summary><see cref="SyncLoop.BigFiles"/>. After it says something else, call <see cref="NetworkChanged"/>.</summary>
        internal Func<bool> BigFiles { get; init; } = () => true;
        /// <summary>Where .NET can't tell whether there is a network.</summary>
        internal Func<bool>? IsOnline { get; set; }

        private CancellationTokenSource _stop = new();
        private NoteStore.SyncedNotepad? _notepad;
        private Exception? _notShown;
        private int _looks, _tells;
        private bool _waits;   // for a note that was left alone

        /// <summary>What a sync window works with. Null as long as this app has nothing to sync with.</summary>
        internal SyncHost? Host { get; private set; }
        /// <summary>Null while nothing syncs.</summary>
        internal SyncLoop? Loop => Host?.Loop;
        internal bool HasEnded => Host?.Ended.IsCompleted != false;
        /// <summary>What went wrong with showing what arrived, or with opening the loop. The rest is <see cref="SyncLoop.Broke"/>.</summary>
        internal Exception? Problem => _notShown ?? Host?.Problem;

        /// <summary>Something below is different, or in the <see cref="Host"/>. On the notepad's thread, and once for many.</summary>
        internal event Action? Changed;
        /// <summary>What there is to say about sync, for the small sign. Null for a notepad that doesn't sync, and as long as nobody knows whether it does.</summary>
        internal SyncSentences? Says => Host is { IsOpen: true } host && (host.Loop != null || host.IsJoining || host.IsOff || host.Problem != null)
            && host.Say() is var say && say.Headline.Key != SyncSentences.Start + nameof(SyncOff.Off) ? say : null;
        /// <summary>How many things others have changed since it was locked. Null if nobody counts.</summary>
        internal int? Arrived => Host is { IsOpen: false } host ? host.Arrived : null;

        /// <summary>
        /// A notepad was opened, or it has another password. If something was held for it, that's back in it. A notepad that has
        /// never synced is only looked at, and stays as it is until somebody turns sync on.
        /// </summary>
        internal void Start()
        {
            if (Host?.Means != EngineHost.SyncMeans)
            {
                End();
                Host = null;
            }
            // While it's locked, the host counts what arrives, so it must not hear of this.
            if (EngineHost.SyncMeans is not { } means || NoteStore.OpenSession is not SqliteConnection db || NoteStore.IsReadOnly) return;
            if (Host == null)
            {
                Host = new SyncHost(means);
                Host.Changed += Tell;
                Made(Host);
                if (IsOnline != null) Host.IsOnline = IsOnline;
                Host.Opening += loop => { if (!BigFiles()) loop.BigFiles = false; };
            }
            Cancel(_stop);
            var (stop, host) = (_stop = new(), Host);
            (_notShown, _looks, _waits) = (null, 0, false);
            var notepad = _notepad = new NoteStore.SyncedNotepad { Busy = () => InUse(stop.Token), Roles = Roles, NoTitle = NoTitle, Done = Written, Began = Began, OnItsThread = onItsThread };
            db.StateChange += (_, now) =>
            {
                // Once is all, because a second one would end the counting.
                if (now.CurrentState == ConnectionState.Open || _notepad != notepad) return;
                _notepad = null;
                Cancel(stop);
                host.Close(NoteStore.IsLocking);
            };
            // SQLite says so in the middle of the statement, when nothing can be asked yet. What sync writes itself is no news.
            SQLitePCL.delegate_update written = (_, _, _, _, _) => { if (!notepad.IsWriting && host.Loop != null) LookLater(notepad, stop.Token); };
            SQLitePCL.raw.sqlite3_update_hook(db.Handle, written, null);
            host.Open(new SyncOpened(notepad, NoteStore.DbPath, Path.GetFileNameWithoutExtension(NoteStore.ActiveDbFile), notepad.NotesToShare));
        }

        /// <summary>The window goes for good. If its notepad is locked, nothing is counted for it anymore, and the next window can start.</summary>
        internal void End() => Host?.Close(locked: false);

        /// <summary>Somebody wants it now, or the computer woke up. From any thread.</summary>
        internal void Hurry() => Host?.Hurry();
        /// <summary>There is another kind of network, or none, or somebody has allowed more on it. From any thread.</summary>
        /// <param name="isBack">There was none before. What waited for one goes out now.</param>
        internal void NetworkChanged(bool isBack)
        {
            if (Loop is { } loop && loop.BigFiles != BigFiles()) loop.BigFiles = BigFiles();
            if (isBack) Hurry();
            Tell();
        }
        /// <summary>There are other <see cref="Roles"/>, which nobody writes into the notepad.</summary>
        internal void Look() => Host?.Saved();

        // Whoever waits for it goes on right where it's canceled, and that must not be the window's thread.
        private static void Cancel(CancellationTokenSource stop) => Task.Run(stop.Cancel);

        private void Tell()
        {
            if (Interlocked.Exchange(ref _tells, 1) != 0) return;
            _ = onItsThread(() =>
            {
                Volatile.Write(ref _tells, 0);
                Changed?.Invoke();
                return true;
            }, CancellationToken.None);
        }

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
                Look();
            }
            catch (OperationCanceledException) { }
        }

        private void Written(SyncResult result)
        {
            // It's in the notepad already. The loop would take an error for the opposite.
            try { Show(result); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { _notShown = ex; }
        }

        // One save writes many rows, and some of what is written, such as the place in a note, stays on this device.
        private void LookLater(NoteStore.SyncedNotepad notepad, CancellationToken stop)
        {
            if (Interlocked.Exchange(ref _looks, 1) != 0) return;
            _ = onItsThread(() =>
            {
                Volatile.Write(ref _looks, 0);
                if (notepad.HasChanges) Look();
                return true;
            }, stop);
        }
    }
}
