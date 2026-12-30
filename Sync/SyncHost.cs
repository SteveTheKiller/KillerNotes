using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>What sync needs from the system and the network. As long as an app has none, nothing syncs and nothing connects.</summary>
    public sealed class SyncMeans
    {
        /// <param name="ways">Makes the ways that are turned on, for one calendar or notepad.</param>
        /// <param name="boxes">The same way for somebody who has only a code, such as <see cref="SyncServer.ForBoxes(Uri?)"/>.</param>
        public SyncMeans(ISyncSecrets secrets, Func<SyncDoor, IEnumerable<ISyncPlace>> ways, Func<SyncWay, ISyncPlace> boxes) { Secrets = secrets; Ways = ways; Boxes = boxes; }
        internal ISyncSecrets Secrets { get; }
        internal Func<SyncDoor, IEnumerable<ISyncPlace>> Ways { get; }
        internal Func<SyncWay, ISyncPlace> Boxes { get; }
        /// <summary>The files in a folder that somebody has chosen, such as <see cref="SyncDisk"/>. Null as long as the app offers no folder. Then a device with one counts as away, and never goes to the server instead.</summary>
        public Func<string, ISyncFiles>? Folders { get; set; }
        /// <summary>For tests, each folder before it's used.</summary>
        internal Action<SyncFolder> Making = _ => { };
        private ISyncPlace Made(SyncFolder folder) { Making(folder); return folder; }
        private ISyncFiles FilesIn(string folder) => Folders?.Invoke(folder) ?? throw new SyncPlaceException(SyncProblem.Unreachable) { InFolder = true };
        /// <param name="folder">Null for the server.</param>
        internal Func<SyncDoor, IEnumerable<ISyncPlace>> WaysIn(string? folder) => folder == null ? Ways : door => new[] { Made(new SyncFolder(FilesIn(folder), door)) };
        internal ISyncPlace BoxesIn(string? folder) => folder == null ? Boxes(SyncWay.Server) : Made(SyncFolder.ForBoxes(FilesIn(folder)));
        /// <summary>This system has nothing to keep a device's keys in, so only the rights of a file protect them (<see cref="SyncVault.OnlyRights"/>).</summary>
        public bool OnlyRights => Secrets is SyncVault { OnlyRights: true };
        /// <summary>Takes a device's keys away (<see cref="SyncLoop.Device"/>). Only for a file that goes too, because the app can be ended in the middle of <see cref="SyncLoop.TurnOff"/>. Once they're gone, it does nothing.</summary>
        public void Forget(string device) => SyncSelf.Forget(Secrets, SyncId.Parse(device));
        /// <summary>Lets a key ring ask once more, after somebody had said no.</summary>
        public Action AskAgain { get; set; } = () => { };
        /// <summary>The app can make a new calendar or notepad for one that another device offers (<see cref="SyncDesk.NewFile"/>). Without that, nobody can offer this device anything.</summary>
        public bool TakesOffers { get; set; }
        /// <summary>What runs with these. Two must not at once, and a phone can make a new window with a new host while the old one's still ends.</summary>
        internal Task Last = Task.CompletedTask;
    }

    /// <summary>The calendar or notepad that's open now.</summary>
    public sealed class SyncOpened
    {
        /// <param name="app">For this file as it's open now. Once that's closed or locked, it says no to everything.</param>
        /// <param name="title">What people call it.</param>
        /// <param name="items">
        /// How many appointments or notes it has, for "Join Steve-PC?" on another device. It's asked on the window's thread. Without
        /// it, only those are counted that the loop has already looked at, and right after sync was turned on that's hardly any.
        /// </param>
        public SyncOpened(ISyncApp app, string file, string title, Func<int>? items = null) { App = app; File = file; Title = title; Items = items; }
        internal Func<int>? Items { get; }
        internal ISyncApp App { get; }
        internal string File { get; }
        internal string Title { get; }
        /// <summary>Somebody has put a backup back into it since it was open the last time.</summary>
        public bool Restored { get; set; }
    }

    /// <summary>
    /// Keeps whatever is open in sync, for as long as it's open. It runs the loop, waits for another device's yes, tries again when
    /// something doesn't work, and counts what arrives while it's locked. An app has one, and tells it when a file opens and closes.
    /// What it knows can be read from any thread, and nothing waits for it.
    /// </summary>
    public sealed class SyncHost
    {
        /// <summary>One file from when it's opened until the next one is.</summary>
        private sealed class Stay
        {
            /// <summary>Only until it's closed, because the texts in it have to go then.</summary>
            internal SyncOpened? What;
            /// <summary>The first ends the loop, and the second the counting after it.</summary>
            internal readonly CancellationTokenSource Stop = new CancellationTokenSource(), End = new CancellationTokenSource();
            internal volatile bool Counts;
            internal Task Run = Task.CompletedTask;
        }

        private readonly object _door = new object();
        private Stay? _stay; private SyncOpened? _what; private TaskCompletionSource<bool>? _again;
        private volatile SyncLoop? _loop; private volatile SyncJoin? _joining; private volatile SyncLocked? _locked; private volatile Exception? _problem; private SyncOff? _off;
        private (string File, SyncCode Code)? _unsaved; private readonly List<(string File, SyncCode Code)> _tried = new List<(string, SyncCode)>();

        public SyncHost(SyncMeans means) => Means = means;
        public SyncMeans Means { get; }

        // ---- for tests, where everything runs on one thread and time goes on when they say so ----
        internal Func<Func<Task>, Task> Away = Task.Run;
        internal Func<TimeSpan, CancellationToken, Task> Pause = Task.Delay;
        internal Func<DateTime> Now = () => DateTime.UtcNow;
        internal Func<string, bool> IsThere = File.Exists;
        /// <summary>A loop that's about to run.</summary>
        internal Action<SyncLoop> Opening = _ => { };
        internal TaskCreationOptions Rings = TaskCreationOptions.RunContinuationsAsynchronously;
        private static readonly TimeSpan Soon = TimeSpan.FromSeconds(3), Again = TimeSpan.FromMinutes(1);

        /// <summary><see cref="SyncLoop.Allowed"/></summary>
        public long Allowed { get; set; } = long.MaxValue;

        // ---- what's to be seen ----

        /// <summary>Something below is different now. From any thread.</summary>
        public event Action? Changed;
        /// <summary>Null while nothing syncs. One that was removed by another device stays, so that the app can say so.</summary>
        public SyncLoop? Loop => _loop;
        /// <summary>This device has asked to join and waits for a yes.</summary>
        public bool IsJoining => _joining != null;
        /// <summary>What the other device said the last time.</summary>
        public SyncAnswer Answer { get; private set; }
        /// <summary>How many things have changed since it was locked, or null if nobody can tell.</summary>
        public int? Arrived => _locked?.Arrived;
        /// <summary>Whether anything is open that could sync.</summary>
        public bool IsOpen => What != null;
        internal SyncOpened? What { get { lock (_door) return _what; } }
        internal Exception? Problem => _problem;
        /// <summary>Whether this device waits for a yes in a folder. Nobody else knows once it doesn't work.</summary>
        private volatile bool _inFolder;
        /// <summary>It was looked at, and it doesn't sync.</summary>
        internal bool IsOff { get { lock (_door) return _off != null; } }
        /// <summary>Whether this computer has a network at all.</summary>
        internal Func<bool> IsOnline = () => { try { return NetworkInterface.GetIsNetworkAvailable(); } catch (NetworkInformationException) { return true; } };

        /// <summary>What to say about it now.</summary>
        public SyncSentences Say()
        {
            SyncOff? off; lock (_door) off = _off;
            return _loop is { } loop ? SyncSentences.About(loop.Status, loop.Broke != null, IsOnline(), Now()) : _problem is { } problem ? SyncSentences.About(problem, IsOnline(), _inFolder)
                : _joining != null ? SyncSentences.Asking() : off is { } why ? SyncSentences.About(why) : SyncSentences.About(null, false, true, Now());
        }

        /// <summary>
        /// The recovery code from the setup, until somebody has saved it. It's only in memory, and stays there when the calendar or
        /// notepad is locked in the middle of it, because nobody else could show it again.
        /// </summary>
        internal SyncCode? Unsaved { get { lock (_door) return _unsaved is { } kept && kept.File == _what?.File ? kept.Code : null; } }
        internal void Keep(string file, SyncCode code) { lock (_door) _unsaved = (file, code); }
        internal void Forget() { lock (_door) { _unsaved = null; _tried.Clear(); } }
        /// <summary>New codes that were on their way when something broke. One of them may count now, and the status knows which one.</summary>
        internal SyncCode? Tried(byte[] place) { lock (_door) return _tried.Where(t => t.File == _what?.File && SyncBytes.Compare(t.Code.Place, place) == 0).Select(t => t.Code).FirstOrDefault(); }
        internal void Try(string file, SyncCode code) { lock (_door) if (!_tried.Contains((file, code))) _tried.Add((file, code)); }

        // ---- what the app says ----

        /// <summary>A calendar or notepad was opened, or it has another password. Whatever ran before ends.</summary>
        public void Open(SyncOpened what)
        {
            var stay = new Stay { What = what }; Task before; Stay? was;
            lock (_door) { was = _stay; _stay = stay; _what = what; Nothing(); }
            End(was, false); var runs = new TaskCompletionSource<bool>(Rings); lock (Means) { before = Means.Last; Means.Last = stay.Run = runs.Task; }
            _ = Away(async () => { try { await Run(stay, before).ConfigureAwait(false); } finally { runs.TrySetResult(true); } });
        }

        /// <summary>It was closed. If that's because it was locked, whatever arrives from now on is counted, and nothing here still knows what was in it.</summary>
        public void Close(bool locked) { Stay? stay; lock (_door) { stay = _stay; _what = null; Nothing(); } End(stay, locked); Tell(); }
        private void Nothing() { _loop = null; _joining = null; _problem = null; _off = null; _inFolder = false; }

        /// <summary>Something about it is different, and it has to be opened again. Does nothing if nothing is open.</summary>
        internal void Restart() { if (What is { } what) Open(what); }
        /// <summary>This device has just asked to join.</summary>
        internal void Asks() { Answer = SyncAnswer.Waiting; Restart(); }

        /// <summary>Somebody has done something about the problem, or wants to be asked again.</summary>
        public void TryAgain() { Means.AskAgain(); TaskCompletionSource<bool>? again; lock (_door) again = _again; again?.TrySetResult(true); Hurry(); }
        /// <summary>Somebody wants it now, or the computer woke up. From any thread.</summary>
        public void Hurry() => _loop?.Hurry();
        /// <summary>The app has saved something. From any thread, and as often as it likes.</summary>
        public void Saved() => _loop?.Saved();
        /// <summary>
        /// Everything is read and sent once, now, and this comes back when that's over. For a phone, which lets an app run for a few
        /// seconds while nobody looks at it. If it's canceled, the next time goes on from there.
        /// </summary>
        /// <returns>False if nothing is open, or it doesn't sync. If it can't sync just now, that's a yes too.</returns>
        public async Task<bool> Look(CancellationToken stop)
        {
            while (true)
            {
                var different = new TaskCompletionSource<bool>(Rings); void Tell() => different.TrySetResult(true); Changed += Tell;
                try
                {
                    var loop = _loop; if (!IsOpen || IsOff || loop?.Removed == true) return false;
                    if (_problem != null || loop != null && await loop.Once(stop).ConfigureAwait(false)) return true;
                    await SyncLoop.Unless(stop, different.Task, Rings).ConfigureAwait(false);   // nobody knows yet, or it has just ended
                }
                finally { Changed -= Tell; }
            }
        }
        /// <summary>When nothing runs anymore. Whoever closes the file for good waits for this first.</summary>
        internal Task Ended { get { lock (_door) return _stay?.Run ?? Task.CompletedTask; } }

        // Whoever waits for it goes on right where it's canceled, and that must not be the window's thread.
        private void End(Stay? stay, bool counts)
        {
            if (stay == null) return;
            stay.Counts = counts && stay.What != null; bool all = !stay.Counts;
            _ = Away(() => { stay.Stop.Cancel(); if (all) stay.End.Cancel(); return Task.CompletedTask; });
        }

        /// <summary>Whatever an older one still finds out is of no use to anybody, and neither is what comes after the file was closed, except for the counting.</summary>
        private bool Say(Stay stay, Action what, bool closed = false) { lock (_door) { if (_stay != stay || _what == null && !closed) return false; what(); } Changed?.Invoke(); return true; }
        private void Tell() => Changed?.Invoke();

        private async Task Run(Stay stay, Task before)
        {
            await before.ConfigureAwait(false);   // two at once would write into the same folder
            SyncLocked? counts = null;
            try { counts = await Follow(stay).ConfigureAwait(false); }
            finally { stay.What = null; Say(stay, () => { _joining = null; if (_loop?.Removed != true) _loop = null; }); }
            if (counts == null) return;
            counts.Changed += Tell;
            try { if (Say(stay, () => _locked = counts, closed: true)) await counts.Run(stay.End.Token).ConfigureAwait(false); } finally { if (_locked == counts) _locked = null; counts.Dispose(); }
        }

        /// <returns>What counts from now on, if it was locked.</returns>
        private async Task<SyncLocked?> Follow(Stay stay)
        {
            var what = stay.What!; var stop = stay.Stop.Token;
            while (!stop.IsCancellationRequested && !stay.Counts)
            {
                var wait = Again;
                try
                {
                    if (what.Restored) { await SyncLoop.PutBackABackup(what.App, stop).ConfigureAwait(false); what.Restored = false; }
                    if (await SyncJoin.Open(what.App, Means.Secrets, Means.Boxes, Now, stop, Means.BoxesIn).ConfigureAwait(false) is { } join)
                    {
                        Say(stay, () => { Answer = SyncAnswer.Waiting; _problem = null; _joining = join; _inFolder = join.Way == SyncWay.Folder; });
                        var said = await AnswerTo(stay, join, stop).ConfigureAwait(false); Say(stay, () => { Answer = said; _problem = null; _joining = null; _inFolder = false; });
                    }
                    using var loop = await SyncLoop.Open(what.App, Means.Secrets, what.File, Means.Ways, IsThere, stop, Means.WaysIn).ConfigureAwait(false);
                    if (loop == null) { var off = await SyncLoop.WhyOff(what.App, Means.Secrets, what.File, IsThere, stop).ConfigureAwait(false); Say(stay, () => { _off = off; _problem = null; }); return null; }
                    loop.Allowed = Allowed; loop.Title = what.Title; loop.TakesOffers = Means.TakesOffers; Opening(loop); loop.StatusChanged += Tell; Say(stay, () => { _problem = null; _loop = loop; });
                    NetworkAvailabilityChangedEventHandler back = (_, now) => { if (now.IsAvailable) loop.Hurry(); Tell(); }; NetworkChange.NetworkAvailabilityChanged += back;
                    try { await loop.Run(stop).ConfigureAwait(false); } finally { NetworkChange.NetworkAvailabilityChanged -= back; }
                    return stay.Counts ? loop.WhileLocked() : null;
                }
                catch (Exception) when (stop.IsCancellationRequested) { return null; }
                catch (Exception ex) when (ex is not OutOfMemoryException) { if (ex is SyncPlaceException) wait = Soon; Say(stay, () => { _joining = null; _loop = null; _problem = ex; }); }
                await Rest(wait, stop).ConfigureAwait(false);
            }
            return null;
        }

        private async Task Rest(TimeSpan most, CancellationToken stop)
        {
            var again = new TaskCompletionSource<bool>(Rings); lock (_door) _again = again;
            using var time = CancellationTokenSource.CreateLinkedTokenSource(stop);
            await Task.WhenAny(again.Task, Pause(most, time.Token)).ConfigureAwait(false); time.Cancel(); lock (_door) _again = null;
        }

        private async Task<SyncAnswer> AnswerTo(Stay stay, SyncJoin join, CancellationToken stop)
        {
            while (true)
            {
                await Pause(Soon, stop).ConfigureAwait(false); Exception? trouble = null;
                // Without a connection it goes on waiting, because the yes stays there for a while.
                try { if (await join.Look(stop).ConfigureAwait(false) is var said && said != SyncAnswer.Waiting) return said; }
                catch (SyncPlaceException ex) { trouble = ex; }
                if (trouble != null || _problem != null) Say(stay, () => _problem = trouble);
            }
        }

        /// <summary>Somebody doesn't want to wait for the other device anymore. That's in the file, because without a connection nothing else here knows of it.</summary>
        internal async Task StopJoining(CancellationToken stop) { if (What is { } what) { await SyncJoin.Cancel(what.App, Means.Secrets, stop).ConfigureAwait(false); Restart(); } }
    }
}
