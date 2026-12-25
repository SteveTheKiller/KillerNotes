using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    // When the passes come: soon after something was saved here, at once when a way says that there's something new, and otherwise
    // every quarter of an hour. A way in trouble is left alone for longer and longer, and the others go on without it.
    public sealed partial class SyncLoop : IDisposable
    {
        /// <summary>
        /// The server takes 60 calls a minute. A pass makes up to five, and those for the parts of a file come on top. So while
        /// somebody types, there's a longer pause after a pass with parts, and it stays below 50 either way.
        /// </summary>
        private static readonly TimeSpan Between = TimeSpan.FromSeconds(5), BetweenParts = TimeSpan.FromSeconds(8);
        private static readonly TimeSpan AfterSaving = TimeSpan.FromSeconds(2), Shortest = TimeSpan.FromSeconds(10), Longest = TimeSpan.FromMinutes(15);

        [Flags] private enum Bell { None = 0, Saved = 1, News = 2, Now = 4 }
        private readonly object _door = new object();
        private Bell _rang; private TaskCompletionSource<bool>? _ring;
        /// <summary>Whoever rings must not have to do the work, because it can be the window. Only a test wants that.</summary>
        internal TaskCreationOptions Rings = TaskCreationOptions.RunContinuationsAsynchronously;
        /// <summary>For pauses, because the computer's clock can be set to something else meanwhile. And how to wait. Only a test does that in no time.</summary>
        internal Func<TimeSpan> Clock = Watch;
        internal Func<TimeSpan, CancellationToken, Task> Pause = Task.Delay;
        private static readonly System.Diagnostics.Stopwatch Time = System.Diagnostics.Stopwatch.StartNew();
        private static TimeSpan Watch() => Time.Elapsed;
        /// <summary>For tests: a pass is about to ask this way.</summary>
        internal Action<SyncWay>? Tried { get; set; }

        /// <summary>
        /// What went wrong in the last pass, if it wasn't a way's trouble. The disk may be full, for example. It's tried again
        /// later, and <see cref="StatusChanged"/> says when this changes.
        /// </summary>
        public Exception? Broke { get; private set; }

        /// <summary>The app has saved something. From any thread, and as often as it likes.</summary>
        public void Saved() => Ring(Bell.Saved);
        /// <summary>Somebody wants it now. Also for when the computer wakes up or has a connection again. From any thread.</summary>
        public void Hurry() => Ring(Bell.Now);

        private void Ring(Bell why)
        {
            _called = true; TaskCompletionSource<bool>? ring; lock (_door) { _rang |= why; ring = _ring; _ring = null; }
            ring?.TrySetResult(true);
        }

        /// <summary>For whoever waits until the next pass that begins from now on is over.</summary>
        private TaskCompletionSource<bool>? _looks; private bool _ended;
        /// <summary>The same as <see cref="Hurry"/>, and it comes back when everything was read and sent once, as far as that's possible now.</summary>
        /// <returns>False if nothing runs anymore.</returns>
        internal async Task<bool> Once(CancellationToken stop)
        {
            Task<bool> pass; lock (_door) { if (_ended) return false; pass = (_looks ??= new TaskCompletionSource<bool>(Rings)).Task; }
            Hurry(); return await Unless(stop, pass, Rings).ConfigureAwait(false);
        }
        /// <summary>What comes of it, unless the time is up first.</summary>
        internal static async Task<bool> Unless(CancellationToken stop, Task<bool> what, TaskCreationOptions rings)
        {
            var over = new TaskCompletionSource<bool>(rings);
            using (stop.Register(() => over.TrySetCanceled())) return await (await Task.WhenAny(what, over.Task).ConfigureAwait(false)).ConfigureAwait(false);
        }

        /// <summary>Syncs until it's stopped, until the calendar or notepad is closed or locked, or until this device was taken off the list.</summary>
        public async Task Run(CancellationToken stop)
        {
            using var end = CancellationTokenSource.CreateLinkedTokenSource(stop); var ears = new List<Task>(); TaskCompletionSource<bool>? looks = null; lock (_door) _ended = false;
            try
            {
                if (!await Refresh(stop).ConfigureAwait(false)) return;
                TimeSpan due = Clock(), free = due; bool all = true; int broke = 0;
                while (true)
                {
                    Bell rang; Task ring; lock (_door) { rang = _rang; _rang = Bell.None; ring = (_ring ??= new TaskCompletionSource<bool>(Rings)).Task; if ((rang & Bell.Now) != 0) { looks = _looks; _looks = null; } }
                    var now = Clock();
                    if ((rang & Bell.Now) != 0) { due = now; all = true; foreach (var r in _roads) { r.Until = null; r.Fails = 0; } }
                    if ((rang & Bell.Saved) != 0) { due = Min(due, Max(now + AfterSaving, free)); all = true; }
                    if ((rang & Bell.News) != 0) due = Min(due, Max(now, free));
                    try
                    {
                        if ((rang & Bell.Saved) != 0 && due > now && !await Refresh(stop).ConfigureAwait(false)) return;
                        if (due > now) { await Sleep(due - now, ring, stop).ConfigureAwait(false); continue; }
                        foreach (var r in _roads)
                        {
                            if (r.Until <= now) r.Until = null;
                            if (r.Until != null) continue;
                            // If only another way has something new, this one isn't asked too.
                            r.Rests = !all && !r.News && r.Read && r.Trouble == null && now - r.Passed < Longest;
                            // It listens before anything is read, or whatever comes in between would wait for a quarter of an hour.
                            if (!r.Rests) Tried?.Invoke(r.Way); if (r.News) Heard(r); r.News = false; if (!r.Listens) { r.Listens = true; ears.Add(Listen(r, end.Token)); }
                        }
                        ears.RemoveAll(e => e.IsCompleted);
                        all = false; if (!await Pass(stop).ConfigureAwait(false) || Removed) return;
                        broke = 0; if (Broke != null) { Broke = null; StatusChanged?.Invoke(); }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException || !stop.IsCancellationRequested) { all = true; Broke = ex; StatusChanged?.Invoke(); broke++; }
                    var ended = Clock(); free = ended + (_moved && _roads.Any(IsSlow) ? BetweenParts : Between); due = ended + (broke > 0 ? Growing(broke - 1) : Longest);
                    if (broke == 0) foreach (var r in _roads)
                    {
                        if (r.Until == null && r.Trouble != null) r.Until = ended + Growing(r.Fails++);
                        else if (r.Until == null) { r.Fails = 0; if (!r.Rests) r.Passed = ended; }
                        due = Min(due, r.Until ?? r.Passed + Longest);
                    }
                    looks?.TrySetResult(true); looks = null;
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            finally
            {
                end.Cancel(); await Task.WhenAll(ears).ConfigureAwait(false);   // or one of them could ring in the next run
                foreach (var r in _roads) { r.Until = null; r.Rests = r.Listens = r.News = false; r.Fails = 0; }
                looks?.TrySetResult(false); lock (_door) { looks = _looks; _looks = null; _ended = true; } looks?.TrySetResult(false);
            }
        }
        private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;
        private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
        private static TimeSpan Growing(int fails) => Min(Longest, TimeSpan.FromTicks(Shortest.Ticks << Math.Min(fails, 10)));

        /// <summary>Until something rings, but not longer than this.</summary>
        private async Task Sleep(TimeSpan most, Task ring, CancellationToken stop)
        {
            using var time = CancellationTokenSource.CreateLinkedTokenSource(stop);
            await Task.WhenAny(ring, Pause(most, time.Token)).ConfigureAwait(false); time.Cancel(); stop.ThrowIfCancellationRequested();
        }
        /// <summary>
        /// One way comes back when something may be new there. If it can't listen now, the next pass finds out why. A server that
        /// hangs up because this device was removed, or because the copy is gone, has something new to say.
        /// </summary>
        private async Task Listen(Road road, CancellationToken stop)
        {
            try { await road.Place.Wait(stop).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
            catch (SyncPlaceException ex) when (ex.Problem is SyncProblem.LockedOut or SyncProblem.Gone) { }
            catch (Exception) { try { await Pause(Longest, stop).ConfigureAwait(false); } catch (OperationCanceledException) { return; } }
            if (stop.IsCancellationRequested) return;
            // Before it rings, because the pass that comes of it may start right here, and has to listen again.
            road.Listens = false; road.News = true; Ring(Bell.News);
        }

        /// <summary>There may be a file now that wasn't there the last time.</summary>
        private static void Heard(Road road) => road.Asked = null;
        internal void Heard() { foreach (var road in _roads) Heard(road); }

        /// <summary>Hangs up on every way, but not on the one that <see cref="WhileLocked"/> gave away. Stop <see cref="Run"/> first.</summary>
        public void Dispose() { foreach (var road in _roads) if (!road.Given) (road.Place as IDisposable)?.Dispose(); }
    }
}
