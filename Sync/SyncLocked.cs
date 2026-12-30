using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>
    /// While a calendar or notepad is locked, this only counts what has arrived, so that the app can say it. It knows numbers and
    /// no key, so it can't read any of it, and it writes nothing. After unlocking, the loop fetches everything itself.
    /// </summary>
    public sealed class SyncLocked : IDisposable
    {
        private readonly object _door = new object();
        private readonly ISyncPlace _place; private byte[]? _mark; private readonly HashSet<string> _sent, _own, _arrived = new HashSet<string>(StringComparer.Ordinal);
        private readonly Func<TimeSpan, CancellationToken, Task> _pause; private readonly Func<int, TimeSpan> _growing;
        /// <param name="mark">How far it was read.</param>
        /// <param name="sent">What this device has sent there since. That comes back once.</param>
        /// <param name="own">The loop's own items. They come from every device every day, and nobody counts those.</param>
        internal SyncLocked(ISyncPlace place, byte[] mark, HashSet<string> sent, HashSet<string> own, Func<TimeSpan, CancellationToken, Task> pause, Func<int, TimeSpan> growing) { _place = place; _mark = mark; _sent = sent; _own = own; _pause = pause; _growing = growing; }

        /// <summary>How many things others have changed since it was locked. One that was changed five times counts once.</summary>
        public int Arrived { get { lock (_door) return _arrived.Count; } }
        /// <summary>From any thread.</summary>
        public event Action? Changed;

        /// <summary>Counts until it's stopped. Stop it before a new loop is opened, because both would write into the same folder.</summary>
        public async Task Run(CancellationToken stop)
        {
            try { await Follow(stop).ConfigureAwait(false); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        }
        /// <summary>Hangs up. Stop <see cref="Run"/> first.</summary>
        public void Dispose() => (_place as IDisposable)?.Dispose();

        private async Task Follow(CancellationToken stop)
        {
            for (int fails = 0; ;)
            {
                var heard = _place.Wait(stop);   // first, so nothing is missed in between
                try
                {
                    for (bool more = true; more;)
                    {
                        var found = await _place.Fetch(_mark, stop).ConfigureAwait(false);
                        // It has lost something, so it names everything again, and nobody can tell what's new without the key.
                        if (found.Lost) return;
                        Count(found.Items.Select(i => SyncBytes.ToHex(i.Number)).Where(n => !_sent.Remove(n)).ToArray()); _mark = found.Next; more = found.More;
                    }
                    fails = 0;
                }
                catch (SyncPlaceException) { fails++; }
                try { await heard.ConfigureAwait(false); } catch (Exception ex) when (ex is not OperationCanceledException) { fails++; }
                await _pause(_growing(fails), stop).ConfigureAwait(false);
            }
        }

        private void Count(IEnumerable<string> numbers)
        {
            bool more = false; lock (_door) foreach (string n in numbers) if (!_own.Contains(n)) more |= _arrived.Add(n);
            if (more) Changed?.Invoke();
        }
    }

    public sealed partial class SyncLoop
    {
        /// <summary>The numbers of the loop's own items, of every device and recovery code that's known.</summary>
        private HashSet<string> _own = new HashSet<string>(StringComparer.Ordinal);
        private static HashSet<string> OwnOnes(SyncBook b) => new HashSet<string>(b.List.Members.Select(m => m.Id).Concat(b.List.Removed.Select(r => r.Id)).Select(d => new ItemName(OnePass, d))
            .Concat(new[] { b.List.Recovery, b.List.Pending }.Where(c => c != null).Select(c => new ItemName(OneCode, c!.Id))).Select(n => SyncBytes.ToHex(b.Keys.NumberOf(n))), StringComparer.Ordinal);

        /// <summary>
        /// For the time in which the calendar or notepad is locked. It asks nothing of it, so whoever locks doesn't have to wait
        /// for the loop: stop <see cref="Run"/>, lock, and come here once it has ended. The way belongs to what comes back from
        /// then on. So this loop can be let go of, and the keys and texts that it holds go with it.
        /// </summary>
        /// <returns>Null if nobody can tell what's new, because no way was read to its end since the app was started.</returns>
        public SyncLocked? WhileLocked()
        {
            // One is enough, because everything goes everywhere. With two, what came from here or is known already would come back
            // over the other one, and nobody could tell without the key.
            var road = _roads.Where(r => r.Read && r.Way != SyncWay.Local && r.Mark != null && !r.Given).OrderBy(r => r.Way != SyncWay.Server).FirstOrDefault();
            if (road == null || Halted) return null;
            road.Given = true;
            // The file is closed from here on, so nothing can be looked up in it. This would also hold on to the loop, and so to its keys.
            _lets.Record = null;
            return new SyncLocked(road.Place, road.Mark!, new HashSet<string>(road.Sent, StringComparer.Ordinal), _own, Pause, AfterLooking);
        }
        private static TimeSpan AfterLooking(int fails) => fails == 0 ? Between : Growing(fails - 1);
    }
}
