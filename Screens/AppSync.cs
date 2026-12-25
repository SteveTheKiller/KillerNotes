using Avalonia.Threading;
using KillerFamily.Sync;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    // What sync needs from a phone: whether there is a network and what kind, and the code that the camera reads.
    internal sealed partial class AppView
    {
        internal const string MobileData = "SyncMobileData";

        private IDisposable? _network;
        private volatile bool _online = true, _isFree = true, _usesMobileData;

        /// <summary>Somebody lets big files use a network that can cost money.</summary>
        internal bool UsesMobileData
        {
            get => _usesMobileData;
            set
            {
                Settings.Set(MobileData, _usesMobileData = value);
                Sync.NetworkChanged(isBack: false);
            }
        }

        /// <summary>The phone tells whether big files would cost something, so there is something to set.</summary>
        internal bool KnowsNetwork => _network != null;

        private void WatchNetwork()
        {
            _usesMobileData = Settings.Is(MobileData);
            _network = Host.WatchNetwork((isThere, isFree) =>
            {
                bool isBack = isThere && !_online;
                (_online, _isFree) = (isThere, isFree);
                Sync.NetworkChanged(isBack);
            });
            if (_network != null) Sync.IsOnline = () => _online;
        }

        // Asked from any thread.
        private bool MayMoveBigFiles() => _isFree || _usesMobileData;

        // ---- While nobody looks ----

        private bool? _isChecked;

        /// <summary>The phone wakes the app now and then as long as the open notepad syncs. Not for one with a password, because
        /// nobody is there to type it.</summary>
        private void PlanChecks()
        {
            if (Sync.Host is not { IsOpen: true, Problem: null } host || host is { Loop: null, IsJoining: false, IsOff: false }) return;
            // The phone may end the app as soon as nothing wakes it anymore, so a database that has to go goes first.
            if (host.Loop?.Removed == true) return;
            bool wanted = !host.IsOff && !NoteStore.HasPassword;
            if (_isChecked == wanted) return;
            _isChecked = wanted;
            Host.CheckInBackground(wanted);
        }

        /// <summary>There is no database anymore.</summary>
        private void NoChecks()
        {
            _isChecked = null;
            Host.CheckInBackground(false);
        }

        /// <summary>The phone has woken the app, and this window may be long out of sight. From any thread.</summary>
        internal async Task Look(CancellationToken stop)
        {
            if (Sync.Host is not { IsOpen: true } host) return;   // locked, and then what arrives is only counted
            try
            {
                await host.Look(stop);
                await Dispatcher.UIThread.InvokeAsync(EraseIfRemoved, DispatcherPriority.Background, stop);
                await _erase.WaitAsync(stop);
            }
            catch (OperationCanceledException) { }
        }

        // ---- The code from another device's screen ----

        private static readonly TimeSpan LinkLasts = TimeSpan.FromMinutes(10);
        private (string Text, DateTimeOffset Since)? _link;

        /// <summary>The phone's camera has read what another device shows, and opened the app with it. It waits for the password,
        /// and nothing is joined before somebody has seen with whom.</summary>
        internal void OpenLink(string link)
        {
            if (EngineHost.SyncMeans == null) return;
            _link = (link, _now());
            // Behind whatever else happens when the app comes to the front, such as locking.
            Dispatcher.UIThread.Post(TakeLink, DispatcherPriority.Background);
        }

        private void TakeLink()
        {
            if (_link is not { } link || _isOver || IsInUse || !_erase.IsCompleted) return;
            if (_now() - link.Since >= LinkLasts) { _link = null; return; }
            // Any website can make such a link. Another device's code only leads to a question, and a recovery code would not.
            string code = SyncDesk.Read(link.Text) is { Kind: SyncCodeKind.Pairing } read ? read.ToString() : "";
            if (Front is WelcomePage) { _link = null; JoinNew(code); return; }
            if (Sync.Host is not { IsOpen: true } host || host is { Loop: null, Problem: null, IsJoining: false, IsOff: false }) return;   // it comes back here when that is known
            var open = _layers.Select(l => l.View).OfType<SyncingPage>().ToArray();
            if (open.Any(p => p.IsBusy)) return;
            _link = null;
            if (host.Loop != null) { Watch(JoinAnother(code)); return; }
            foreach (var page in open) Close(page);
            SyncingPage.Show(this, code: host.IsOff ? code : null);
        }

        private async Task JoinAnother(string code)
        {
            if (await Dialogs.Ask(this, Kit.W["Phone_SyncWith"], Kit.W["Phone_SyncAnother"], "sync", Kit.W["Phone_Continue"])) JoinNew(code);
        }

        /// <summary>Everything is on another device. It comes into a new notepad, with the code from there or the one from paper.</summary>
        /// <param name="code">What the camera has read. Null for somebody who types it.</param>
        internal void JoinNew(string? code = null) => MakeDatabase("notes", "", () => { Opened(); SyncingPage.Show(this, enter: true, code: code); });

        /// <summary>A new database, open from then on. If that fails, the one from before is.</summary>
        /// <returns>False if the open note couldn't be saved. Then everything stays.</returns>
        internal bool MakeDatabase(string name, string password, Action done)
        {
            if (NoteStore.IsOpen && !PutAway()) return false;
            string before = NoteStore.ActiveDbFile, file = Databases.Free(name);
            _ = Work(() =>
            {
                Databases.Choose(file);
                NoteStore.Open();
                if (password.Length > 0) NoteStore.SetPassword(password);
            }, done, ex =>
            {
                // Back to the one before comes first, also when what was begun cannot be removed.
                Databases.Choose(before);
                try { Databases.Delete(file); }
                catch (Exception left) when (left is IOException or UnauthorizedAccessException) { Host.Log(left); }
                if (File.Exists(NoteStore.DbPath)) { CloseAll(); OpenDatabase(); }
                Toast(Kit.W.Of("Db_CreateFailed", ex.Message));
            });
            return true;
        }
    }
}
