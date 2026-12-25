using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>
    /// Fetches and sends what has changed while nobody looks at the app. The phone wakes the app for it about every 15 minutes, as
    /// long as it's awake itself, and can end it at any moment. Then the next one goes on. The notepad's file belongs to one at a
    /// time: if there is a window, that one looks, and one that comes meanwhile gets the file at once.
    /// </summary>
    internal static class Checks
    {
        private static readonly Lock Gate = new();
        private static object? _window;   // an AppView, or what holds the place for one that is about to be made
        private static CancellationTokenSource? _stop;
        private static Task _alone = Task.CompletedTask;

        /// <summary>A window has come, and will open the notepad.</summary>
        /// <returns>When it can, because nothing else has the file open anymore.</returns>
        internal static Task Open(object window)
        {
            lock (Gate)
            {
                _window = window;
                _stop?.Cancel();
                return _alone;
            }
        }

        /// <summary>It is gone, and has closed the notepad.</summary>
        internal static void Close(object window)
        {
            lock (Gate) if (_window == window) _window = null;
        }

        /// <param name="host">What the system can do without a window.</param>
        /// <param name="stop">The phone wants the app to end, or it has taken long enough.</param>
        internal static Task Run(Host host, CancellationToken stop)
        {
            lock (Gate)
            {
                if (_window != null) return (_window as AppView)?.Look(stop) ?? Task.CompletedTask;
                if (!_alone.IsCompleted) return _alone;
                var end = _stop = CancellationTokenSource.CreateLinkedTokenSource(stop);
                return _alone = Task.Run(async () =>
                {
                    try { await Alone(host, end.Token); }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { host.Log(ex); }
                    finally { lock (Gate) { if (_stop == end) _stop = null; end.Dispose(); } }
                }, CancellationToken.None);
            }
        }

        private static async Task Alone(Host host, CancellationToken stop)
        {
            if (EngineHost.SyncMeans == null) return;
            var settings = new Settings(Path.Combine(host.DataFolder, "settings.json"), host.Log);
            lock (Gate)
            {
                if (stop.IsCancellationRequested) return;
                settings.Serve(host.DataFolder);   // a window does the same again before it opens anything
            }
            Erasing.Finish(host);
            // Without the file, opening would make a new one. And nobody is there to type a password.
            if (!File.Exists(NoteStore.DbPath) || NoteStore.IsEncrypted()) { host.CheckInBackground(false); return; }

            // One after the other, as on a window's thread.
            var thread = new ConcurrentExclusiveSchedulerPair().ExclusiveScheduler;
            Task<bool> OnIt(Func<bool> work, CancellationToken end) => Task.Factory.StartNew(work, end, TaskCreationOptions.HideScheduler, thread);
            bool online = true, isFree = true;
            using var network = host.WatchNetwork((isThere, free) => { Volatile.Write(ref online, isThere); Volatile.Write(ref isFree, free); });
            bool usesMobileData = settings.Is(AppView.MobileData);
            bool isOn = true;
            var sync = new NoteSync(OnIt) { BigFiles = () => usesMobileData || Volatile.Read(ref isFree), IsOnline = network == null ? null : () => Volatile.Read(ref online) };
            try
            {
                await OnIt(() => { NoteStore.Open(); sync.Start(); return true; }, CancellationToken.None);
                if (sync.Host is not { } it) return;
                try { isOn = await it.Look(stop); }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
                if (Erasing.IsDue(it) && await Erasing.Begin(it, host) == Erasing.Fate.Stays) await OnIt(() => { Erasing.Clean(host); return true; }, CancellationToken.None);
            }
            finally
            {
                await OnIt(() => { NoteStore.Close(); return true; }, CancellationToken.None);
                if (sync.Host is { } it) await it.Ended;
            }
            Erasing.Finish(host);
            // Last, because the phone may end the app right after it. If that happens in the middle of deleting, the next one goes on.
            if (!isOn) host.CheckInBackground(false);
        }
    }
}
