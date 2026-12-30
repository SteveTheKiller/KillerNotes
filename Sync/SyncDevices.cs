using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>A pairing code that this device shows.</summary>
    public sealed class SyncInvitation
    {
        internal SyncInvitation(SyncCode code, DateTime until) { Code = code; Until = until; }
        public SyncCode Code { get; }
        /// <summary>When its time is up (UTC).</summary>
        public DateTime Until { get; }
    }

    /// <summary>A device that has used the code and wants to join.</summary>
    public sealed class SyncGuest
    {
        internal SyncGuest(DevicePublic device, string name, byte[] pass) { Device = device; Name = name; Pass = pass; }
        internal DevicePublic Device { get; }
        internal byte[] Pass { get; }
        public SyncId Id => Device.Id;
        public string Name { get; }
    }

    // Who belongs. What a person decides is written down first, and every pass goes on with it until it counts. An app that ends
    // in the middle does the rest after its next start, and one without a connection as soon as it has one.
    //
    // A step of the device list counts once it's read back from the one way that decides: the server if it's on, and otherwise
    // the folder. The other ways get it after that. So nobody follows a step that the rest never hears of.
    public sealed partial class SyncLoop
    {
        /// <summary>Before a device's number: somebody wants it gone.</summary>
        private const string LeavesNote = "loop:out:";
        /// <summary>Before a device's number: somebody said yes to it. It holds the pairing code for its 10 minutes, for the welcome.</summary>
        private const string JoinsNote = "loop:add:";
        /// <summary>How often one step is made again in a pass because somebody else's was first.</summary>
        private const int Tries = 5;
        internal static readonly TimeSpan CodeTime = TimeSpan.FromMinutes(10);

        /// <summary>The one way whose steps count.</summary>
        private Road? Decides => _roads.FirstOrDefault(r => r.Place.Ordered) ?? _roads.FirstOrDefault(r => r.Way != SyncWay.Local);

        /// <summary>
        /// Where the list is changed if not here: the name of a device that uses the server, while this one doesn't. A step that
        /// this one makes would count for itself, and all those with the server would pass over it. After a removal, it would
        /// write with a key that nobody else has.
        /// </summary>
        /// <returns>Null if this device can do it.</returns>
        private string? Elsewhere(SyncBook b) => _roads.Any(r => r.Place.Ordered) ? null
            : b.List.Members.Where(m => !m.Id.Equals(_me.Keys.Id) && _app.Store.Get(new ItemName(OnePass, m.Id))?.Full.Shown("ways")?.Here is { Length: 1 } ways && ((SyncWay)ways[0] & SyncWay.Server) != 0).Select(m => m.Name).FirstOrDefault();
        private void Here(SyncBook b) { if (Elsewhere(b) != null) throw new InvalidOperationException("SyncStatus.ListIsAt says where this has to be done."); }

        /// <summary>
        /// Takes a device off. It's locked out with the next <see cref="Pass"/> that has a connection, and until then
        /// <see cref="SyncDevice.Leaving"/> says that it's going to be.
        /// </summary>
        /// <returns>False if the calendar or notepad is closed or locked.</returns>
        public async Task<bool> Remove(SyncId device, CancellationToken stop)
        {
            if (device.Equals(_me.Keys.Id)) throw new ArgumentException("Another device has to do this.");
            try { return await In(b => { Here(b); if (b.List.Find(device) != null) _app.Store.PutNote(LeavesNote + device, new byte[] { 1 }); return true; }, stop).ConfigureAwait(false); }
            catch (ClosedException) { return false; }
        }

        // ---- another device joins (SyncJoin is its side) ----

        /// <summary>Shows a code for 10 minutes, and who invites and into what beside it.</summary>
        /// <param name="name">The calendar's or notepad's.</param>
        /// <param name="items">How many appointments or notes it has. Null counts those that this loop knows by now.</param>
        /// <returns>Null if the calendar or notepad is closed or locked.</returns>
        /// <exception cref="SyncPlaceException">No way works right now, so nobody could join.</exception>
        public async Task<SyncInvitation?> Invite(string name, CancellationToken stop, int? items = null)
        {
            var code = SyncCode.Make(SyncCodeKind.Pairing); byte[] card;
            try { card = await In(b => { Here(b); Decided(); return code.SealCard(b.List.NameOf(_me.Keys.Id) ?? "", name, items ?? _app.Store.All().Count(e => e.State != null && Counts(e.State))); }, stop).ConfigureAwait(false); }
            catch (ClosedException) { return null; }
            await Somewhere(p => p.WriteBox(code.Place, card, CodeTime, stop)).ConfigureAwait(false);
            return new SyncInvitation(code, Now() + CodeTime);
        }

        /// <summary>Whether somebody has used the code. Look every 3 seconds, because the server counts it.</summary>
        /// <returns>Who it says it is, for the question "Add Pixel 8a?", or null.</returns>
        public async Task<SyncGuest?> Guest(SyncInvitation invitation, CancellationToken stop)
        {
            SyncGuest? guest = null;
            await Somewhere(async p => { if (guest == null && await p.ReadBox(invitation.Code.Place, stop, b => invitation.Code.OpenHello(b, out _, out _, out _)).ConfigureAwait(false) is { } box && invitation.Code.OpenHello(box, out var device, out string name, out byte[] pass)) guest = new SyncGuest(device!, name, pass); }).ConfigureAwait(false);
            return guest;
        }

        /// <summary>Somebody said no, or doesn't show the code anymore. Whoever has used it hears that, and for anybody else it's worth nothing now.</summary>
        public Task Close(SyncInvitation invitation, CancellationToken stop) => Somewhere(p => Close(p, invitation, stop));
        /// <summary>The same without an open calendar or notepad, because only the code is needed for it.</summary>
        internal static async Task Close(ISyncPlace place, SyncInvitation invitation, CancellationToken stop)
        {
            await place.WriteBox(invitation.Code.Answer, invitation.Code.SealNo(), CodeTime, stop).ConfigureAwait(false); await place.WriteBox(invitation.Code.Place, null, TimeSpan.Zero, stop).ConfigureAwait(false);
        }
        internal bool Uses(SyncWay way) => _roads.Any(r => r.Way == way);

        /// <summary>
        /// Somebody said yes. The next <see cref="Pass"/> adds the device, and it's on <see cref="SyncStatus.Devices"/> then. If
        /// there's no connection before the code's time is up, nobody is added.
        /// </summary>
        /// <returns>False if the calendar or notepad is closed or locked.</returns>
        public async Task<bool> LetIn(SyncInvitation invitation, SyncGuest guest, CancellationToken stop)
        {
            var to = new MemoryStream(); to.Number(invitation.Until.Ticks); to.Text(invitation.Code.ToString()); to.Raw(guest.Device.ToBytes()); to.Text(guest.Name); to.Raw(guest.Pass);
            try { return await In(b => { if (!b.List.Knows(guest.Device.Id)) _app.Store.PutNote(JoinsNote + guest.Device.Id, to.ToArray()); return true; }, stop).ConfigureAwait(false); }
            catch (ClosedException) { return false; }
        }

        /// <summary>On every way, and it's enough if one works.</summary>
        private async Task Somewhere(Func<ISyncPlace, Task> work)
        {
            SyncPlaceException? trouble = null; bool worked = false;
            foreach (var road in _roads.Where(r => r.Way != SyncWay.Local)) try { await work(road.Place).ConfigureAwait(false); worked = true; } catch (SyncPlaceException ex) { trouble ??= ex; }
            if (!worked) throw trouble ?? new SyncPlaceException(SyncProblem.Unreachable);
        }

        /// <summary>
        /// Adds who was let in here: the step, then the way in, and only then the welcome. One that's on the list always gets its
        /// welcome, also after its time, because it could still be waiting.
        /// </summary>
        /// <returns>Whether the list changed.</returns>
        private async Task<bool> Join(Road by, List<Road> open, CancellationToken stop)
        {
            bool changed = false;
            foreach (string note in await In(b => _app.Store.Notes(JoinsNote).ToArray(), stop).ConfigureAwait(false))
            {
                var from = new SyncReader((await In(b => _app.Store.GetNote(note), stop).ConfigureAwait(false))!); var until = new DateTime(from.Number(), DateTimeKind.Utc); var code = SyncCode.Read(from.Text())!; var device = DevicePublic.Read(from.Raw(128)); string name = from.Text(); byte[] pass = from.Raw(32);
                changed |= await Step(by, b => !b.List.Knows(device.Id) && Now() < until ? b.Add(device, name) : null, stop).ConfigureAwait(false);
                if (Halted) return true;
                byte[]? number = null, welcome = null; await In(b => { if (b.List.Find(device.Id) == null) return 0; number = b.Keys.NumberOfDevice(device.Id); welcome = code.SealWelcome(b.List, b.Keys, device); return 0; }, stop).ConfigureAwait(false);
                if (welcome != null)
                {
                    await by.Place.Admit(number!, pass, stop).ConfigureAwait(false); await by.Place.WriteBox(code.Answer, welcome, CodeTime, stop).ConfigureAwait(false);
                    foreach (var road in open.ToArray()) if (road != by && road.Way != SyncWay.Local) await On(road, open, () => road.Place.WriteBox(code.Answer, welcome, CodeTime, stop)).ConfigureAwait(false);
                }
                await In(b => { _app.Store.PutNote(note, null); _wrote = true; return 0; }, stop).ConfigureAwait(false);
            }
            return changed;
        }

        // ---- a device leaves ----

        private SyncId[] Leaving() => _app.Store.Notes(LeavesNote).Select(n => SyncId.Parse(n.Substring(LeavesNote.Length))).ToArray();

        /// <summary>
        /// Before any item is read: whoever leaves is locked out, so nothing more of it arrives after the last look. But after the
        /// list was read, because this device could have been removed itself, and then the way tells it nothing but that.
        /// </summary>
        /// <returns>The devices that are out now.</returns>
        private async Task<IReadOnlyList<SyncId>> LockOut(Road road, CancellationToken stop)
        {
            var leaving = await In(b => Leaving().Where(d => b.List.Find(d) != null).Select(d => (Id: d, Number: b.Keys.NumberOfDevice(d))).ToArray(), stop).ConfigureAwait(false);
            foreach (var d in leaving) await road.Place.LockOut(d.Number, stop).ConfigureAwait(false);
            return leaving.Select(d => d.Id).ToArray();
        }

        /// <summary>One way's trouble stops nothing on the others.</summary>
        private static async Task<bool> On(Road road, List<Road> open, Func<Task> work)
        {
            try { await work().ConfigureAwait(false); return true; }
            catch (SyncPlaceException ex) { road.Trouble = ex.Problem; open.Remove(road); return false; }
        }

        /// <summary>After everything has arrived and was stored: whatever is still to be done with the list.</summary>
        /// <returns>Whether the list changed, so that everything has to be looked at once more.</returns>
        private async Task<bool> Settle(List<Road> open, HashSet<SyncId> lockedOut, CancellationToken stop)
        {
            bool changed = false;
            // A change to a list that's known to be old would make a second one beside the newer one.
            if (Decides is { } by && !Holds(by) && open.Contains(by) && await In(b => Elsewhere(b) == null, stop).ConfigureAwait(false))
            {
                await On(by, open, async () =>
                {
                    // What this device had changed on a list that didn't come to count comes first.
                    if (!by.Place.Ordered) { changed |= await Step(by, b => b.MakeAgain(), stop).ConfigureAwait(false); if (Halted || Forked) return; }
                    changed |= await Codes(by, stop).ConfigureAwait(false); if (Halted) return;
                    foreach (var device in lockedOut) changed |= await Step(by, b => Leaving().Contains(device) && b.List.Find(device) != null ? b.Remove(device) : null, stop).ConfigureAwait(false);
                    changed |= await Join(by, open, stop).ConfigureAwait(false); if (Halted) return;
                    changed |= await Give(by, stop).ConfigureAwait(false);
                }).ConfigureAwait(false);
                await In(b => { foreach (var d in Leaving().Where(d => b.List.Find(d) == null)) Left(b, d); return 0; }, stop).ConfigureAwait(false);
            }
            if (!Halted) changed |= await Meet(stop).ConfigureAwait(false);
            if (!Halted) foreach (var road in open.ToArray()) await On(road, open, () => PutBack(road, stop)).ConfigureAwait(false);
            return changed && !Halted;
        }

        private void Left(SyncBook book, SyncId device)
        {
            _app.Store.PutNote(LeavesNote + device, null); _wrote = true;
            var pass = new ItemName(OnePass, device); if (_app.Store.Get(pass)?.State is { Deleted: false }) book.Change(new[] { ItemChange.Delete(pass) });
        }

        /// <summary>
        /// Makes one step of the list and reads it back. If another device's was first, it's made again on that one. If it breaks
        /// after the step was sent, the next pass reads it before it gets here again.
        /// </summary>
        /// <param name="make">Null if nothing is to be done anymore.</param>
        /// <returns>Whether the list changed.</returns>
        private async Task<bool> Step(Road by, Func<SyncBook, byte[]?> make, CancellationToken stop)
        {
            bool changed = false;
            for (int i = 0; i < Tries; i++)
            {
                int number = 0; byte[]? step = await In(b => { number = b.List.Number; return make(b); }, stop).ConfigureAwait(false);
                if (step == null) return changed;
                await by.Place.AddStep(step, stop).ConfigureAwait(false); await Learn(by, stop).ConfigureAwait(false);
                if (Halted) return true;
                if (await In(b => b.List.Number == number, stop).ConfigureAwait(false)) return changed;   // nobody takes it, so there's no use in sending it again
                changed = true;
            }
            return changed;
        }
    }
}
