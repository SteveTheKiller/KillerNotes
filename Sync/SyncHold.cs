using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>What somebody has to decide before anything here is joined with what the others have.</summary>
    public enum SyncAsks
    {
        /// <summary>This device has just joined, and there were things on it already. <see cref="SyncChoice.Join"/>, or <see cref="SyncLoop.TurnOff"/>.</summary>
        Joining,
        /// <summary>A backup was put back here. <see cref="SyncChoice.WhatsInSync"/> or <see cref="SyncChoice.ThisBackup"/>.</summary>
        Backup,
    }
    public enum SyncChoice
    {
        /// <summary>Both keep what they have. Of two different texts, one becomes a copy beside the other.</summary>
        Join,
        /// <summary>The backup is brought up to date.</summary>
        WhatsInSync,
        /// <summary>Everybody goes back to this backup. Whatever was made or changed since is gone.</summary>
        ThisBackup,
    }

    /// <summary>
    /// "Same: 412. Only here: 3. Only on the others: 9. Different: 2, both are kept." The app makes a backup of its own before
    /// it hands the answer to <see cref="SyncLoop.Go"/>.
    /// </summary>
    public sealed class SyncQuestion
    {
        internal SyncQuestion(SyncAsks asks, int same, int onlyHere, int onlyThere, int different) { Asks = asks; Same = same; OnlyHere = onlyHere; OnlyThere = onlyThere; Different = different; }
        public SyncAsks Asks { get; }
        /// <summary>Also if a detail differs that isn't kept twice, such as a color. Then the others' stays.</summary>
        public int Same { get; }
        public int OnlyHere { get; }
        public int OnlyThere { get; }
        /// <summary>Their texts differ.</summary>
        public int Different { get; }
    }

    /// <summary>Why <c>SyncLoop.Open</c> doesn't start.</summary>
    public enum SyncOff
    {
        /// <summary>Sync was never turned on for it, or it's closed or locked.</summary>
        Off,
        /// <summary>It's a copy of one on this computer that is in sync. The copy can be paired like another device.</summary>
        Copy,
        /// <summary>It comes from another computer, or this one's keys are gone. It has to be paired here.</summary>
        NotThisDevice,
    }

    // Before a person has decided, such a device only reads. It keeps what arrives, and nothing of it is shown, nothing goes out
    // and the list stays as it is. All of that is in the file, so it's the same after a restart.
    public sealed partial class SyncLoop
    {
        /// <summary>Why this device only reads for now.</summary>
        private const string HoldNote = "loop:hold";
        private const byte Joining = 1, Restored = 2, BackupCounts = 3;
        private byte Hold => _app.Store.GetNote(HoldNote)?[0] ?? 0;
        internal static bool Holds(ISyncStore store) => store.GetNote(HoldNote) != null;
        /// <summary>For what can't wait for the answer, and would write something before it.</summary>
        private void Decided() { if (Hold != 0) throw new InvalidOperationException("SyncStatus.Question comes first."); }

        /// <summary>The app has put a backup back into this file. Without this it's noticed too, but only if something was sent since the backup.</summary>
        /// <returns>False if the calendar or notepad is closed or locked.</returns>
        public static Task<bool> PutBackABackup(ISyncApp app, CancellationToken stop) => app.Together(() => { if (app.Store.GetNote(MeNote) != null) app.Store.PutNote(HoldNote, new[] { Restored }); }, stop);

        public static Task<SyncOff> WhyOff(ISyncApp app, ISyncSecrets secrets, string file, CancellationToken stop) => WhyOff(app, secrets, file, File.Exists, stop);
        internal static async Task<SyncOff> WhyOff(ISyncApp app, ISyncSecrets secrets, string file, Func<string, bool> isThere, CancellationToken stop)
        {
            byte[]? device = null; if (!await app.Together(() => device = app.Store.GetNote(MeNote), stop).ConfigureAwait(false) || device == null) return SyncOff.Off;
            return SyncSelf.Load(secrets, SyncId.From(device)) is not { } me ? SyncOff.NotThisDevice : IsCopy(me, file, isThere) ? SyncOff.Copy : SyncOff.Off;
        }
        /// <summary>Two files of one device would write under the same name. If the first one isn't there anymore, it was only moved.</summary>
        internal static bool IsCopy(SyncSelf me, string file, Func<string, bool> isThere) => !string.Equals(me.File, file, StringComparison.OrdinalIgnoreCase) && isThere(me.File);

        /// <summary>The answer to <see cref="SyncStatus.Question"/>. The next <see cref="Pass"/> does it.</summary>
        /// <returns>False if the calendar or notepad is closed or locked.</returns>
        public async Task<bool> Go(SyncChoice choice, CancellationToken stop)
        {
            try
            {
                return await In(b =>
                {
                    byte hold = Hold; if (hold == 0 || hold == BackupCounts) return true;
                    if (hold == Joining != (choice == SyncChoice.Join)) throw new ArgumentException("That isn't an answer to this question.");
                    // Whoever wants what's in sync knows that things will go, and isn't asked once more.
                    if (choice == SyncChoice.WhatsInSync) _app.Store.PutNote(YesNote, Going().SelectMany(e => SyncBytes.FromHex(What(e))!).ToArray());
                    if (choice == SyncChoice.ThisBackup) _app.Store.PutNote(HoldNote, new[] { BackupCounts }); else Release();
                    _question = null; return true;
                }, stop).ConfigureAwait(false);
            }
            catch (ClosedException) { return false; }
        }
        /// <summary>From here on it writes again, and always above everything that it ever sent, or two different things would have the same count.</summary>
        private void Release() { _app.Store.PutNote(HoldNote, null); if (_app.Store.Count < _me.Sent) _app.Store.Count = _me.Sent; Told(); _question = null; _wrote = true; }

        private SyncQuestion? _question;
        /// <summary>In this pass, something has arrived that this device had written after the file that it has now.</summary>
        private bool _older;

        /// <returns>Whether this device takes part from now on.</returns>
        private async Task<bool> OnlyRead(List<Road> open, CancellationToken stop)
        {
            foreach (var road in open.ToArray())
                await On(road, open, async () =>
                {
                    await Make(road, stop).ConfigureAwait(false); await Learn(road, stop).ConfigureAwait(false);
                    if (!Halted) { await Fetch(road, stop).ConfigureAwait(false); road.Trouble = null; }
                }).ConfigureAwait(false);
            // What one way doesn't have, another one could.
            return !Halted && _roads.All(r => r.Way == SyncWay.Local || open.Contains(r)) && await Compare(stop).ConfigureAwait(false);
        }

        /// <summary>Everything has arrived. Now it can be compared, or done if somebody has decided.</summary>
        /// <returns>Whether this device takes part from now on.</returns>
        private async Task<bool> Compare(CancellationToken stop)
        {
            byte hold = await In(b => Hold, stop).ConfigureAwait(false); var times = new Dictionary<ItemName, int>();
            // What's here gets its place among the others' things. It stays in the file, and goes away again if sync is turned off instead.
            if (hold == Joining) while (await In(b => !Report(b, times), stop).ConfigureAwait(false)) { }
            if (hold == BackupCounts) { var showing = new SyncBook.Showing(); while (await In(b => TakeUnshown(b, showing), stop).ConfigureAwait(false)) { } return true; }
            return await In(b =>
            {
                _question = hold == Joining ? ForJoining() : ForABackup(); if (hold == Restored || _question.Same + _question.OnlyHere + _question.Different > 0) return false;
                Release(); return true;   // nobody has to be asked about an empty one
            }, stop).ConfigureAwait(false);
        }

        /// <summary>
        /// The states become the newest ones, and the rows stay as they are in the backup. From then on the rows are something
        /// that was changed here, and go out like that, also if it ends in between.
        /// </summary>
        /// <returns>Whether there's more.</returns>
        private bool TakeUnshown(SyncBook b, SyncBook.Showing showing)
        {
            var since = Spent(); Took(Take(b, null, showing, since).Count, since);
            if (showing.Done) Release();
            return !showing.Done;
        }

        private SyncQuestion ForJoining()
        {
            int same = 0, here = 0, there = 0, different = 0;
            foreach (var e in _app.Store.All())
            {
                bool now = e.State != null && Counts(e.State), then = Counts(e.Full);
                if (!now) { if (then) there++; }
                else if (!then) { }   // it's in an old copy, and was deleted since
                else if (e.Held == null && e.State!.Seen.Keys.All(d => d.Equals(_me.Keys.Id))) here++;
                else if (e.Full.InConflict) different++;
                else same++;
            }
            return new SyncQuestion(SyncAsks.Joining, same, here, there, different);
        }
        private SyncQuestion ForABackup()
        {
            int same = 0, here = 0, there = 0, different = 0; var ways = SyncBook.WaysOf(_app.Store);
            foreach (var e in _app.Store.All())
            {
                bool now = e.State != null && Counts(e.State), then = Counts(e.Full);
                if (!now) { if (then) there++; }
                else if (!then || e.Held == null && (e.Missing & ways) != 0) here++;   // deleted since, or never sent
                else if (e.Held != null) different++;
                else same++;
            }
            return new SyncQuestion(SyncAsks.Backup, same, here, there, different);
        }
    }
}
