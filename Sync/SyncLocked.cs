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
    public sealed class SyncLocked
    {
        private readonly object _door = new object();
        private readonly (ISyncPlace Place, byte[]? Mark)[] _ways; private readonly HashSet<string> _own, _arrived = new HashSet<string>(StringComparer.Ordinal);
        private readonly Func<TimeSpan, CancellationToken, Task> _pause; private readonly Func<int, TimeSpan> _growing;
        internal SyncLocked((ISyncPlace, byte[]?)[] ways, HashSet<string> own, Func<TimeSpan, CancellationToken, Task> pause, Func<int, TimeSpan> growing) { _ways = ways; _own = own; _pause = pause; _growing = growing; }

        /// <summary>How many things others have changed since it was locked. One that was changed five times counts once.</summary>
        public int Arrived { get { lock (_door) return _arrived.Count; } }
        /// <summary>From any thread.</summary>
        public event Action? Changed;

        /// <summary>Counts until it's stopped. Stop it before the loop runs again, because both use the same ways.</summary>
        public async Task Run(CancellationToken stop)
        {
            try { await Task.WhenAll(_ways.Select(w => Follow(w.Place, w.Mark, stop))).ConfigureAwait(false); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        }

        private async Task Follow(ISyncPlace place, byte[]? mark, CancellationToken stop)
        {
            for (int fails = 0; ;)
            {
                var heard = place.Wait(stop);   // first, so nothing is missed in between
                try
                {
                    for (bool more = true; more;)
                    {
                        var found = await place.Fetch(mark, stop).ConfigureAwait(false);
                        // It has lost something, so it names everything again, and nobody can tell what's new without the key.
                        if (found.Lost) return;
                        Count(found.Items.Select(i => SyncBytes.ToHex(i.Number))); mark = found.Next; more = found.More;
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
        /// <summary>For the time in which the calendar or notepad is locked. Ask for it just before that, once <see cref="Run"/> has ended.</summary>
        /// <returns>Null if it's closed or locked already.</returns>
        public async Task<SyncLocked?> WhileLocked(CancellationToken stop)
        {
            try
            {
                return await In(b =>
                {
                    // The loop's own items come from every device every day, and nobody counts those. And what was stored last comes back once.
                    var own = new HashSet<string>(_app.Store.All().Where(e => e.Name.Kind.StartsWith(Own, StringComparison.Ordinal)).Select(e => SyncBytes.ToHex(b.Keys.NumberOf(e.Name))).Concat(_roads.SelectMany(r => r.Stored).Select(s => s.Number)), StringComparer.Ordinal);
                    // One that was never read to its end would name everything.
                    return new SyncLocked(_roads.Where(r => r.Read && r.Way != SyncWay.Local && b.Mark(r.Way) != null).Select(r => (r.Place, b.Mark(r.Way))).ToArray(), own, Pause, fails => fails == 0 ? Between : Growing(fails - 1));
                }, stop).ConfigureAwait(false);
            }
            catch (ClosedException) { return null; }
        }
    }
}
