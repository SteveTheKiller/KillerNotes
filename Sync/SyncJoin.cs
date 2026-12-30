using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>What the other device said.</summary>
    public enum SyncAnswer
    {
        /// <summary>Nothing yet. Look again in 3 seconds.</summary>
        Waiting,
        /// <summary>This device belongs now. <c>SyncLoop.Open</c> starts it.</summary>
        Yes,
        No,
        TimeUp,
    }

    /// <summary>
    /// This device wants to join, with a code that another one shows. It has nothing yet, so all it can use are the boxes. The
    /// app may end while it waits, as on a phone that's put away, and goes on after its next start.
    /// </summary>
    public sealed class SyncJoin
    {
        internal const string Note = "loop:join";
        /// <summary>A yes in the last second still gets here.</summary>
        private static readonly TimeSpan After = TimeSpan.FromMinutes(2);

        private readonly ISyncApp _app; private readonly ISyncSecrets _secrets; private readonly SyncSelf _me; private readonly ISyncPlace _boxes; private readonly SyncCode _code;
        internal Func<DateTime> Now = () => DateTime.UtcNow;

        private SyncJoin(ISyncApp app, ISyncSecrets secrets, SyncSelf me, ISyncPlace boxes, SyncCode code, DateTime until) { _app = app; _secrets = secrets; _me = me; _boxes = boxes; _code = code; Until = until; }
        /// <summary>When the code's time is up (UTC).</summary>
        public DateTime Until { get; }
        public SyncWay Way => _boxes.Way;

        /// <summary>Who invites, and into what. It asks nobody anything.</summary>
        /// <param name="boxes">Where the other device may have put it: <see cref="SyncServer.ForBoxes(Uri?)"/> or <see cref="SyncFolder.ForBoxes"/>. The one with the card is the one to <c>Ask</c> with.</param>
        /// <returns>Null if the code was used already or its time is up.</returns>
        public static async Task<SyncCard?> Look(SyncCode code, ISyncPlace boxes, CancellationToken stop) => await boxes.ReadBox(code.Place, stop, b => code.OpenCard(b) != null).ConfigureAwait(false) is { } box ? code.OpenCard(box) : null;

        /// <summary>Says who this device is. The other one asks its person now.</summary>
        /// <param name="file">Where the calendar or notepad is.</param>
        /// <param name="name">What the others call this device.</param>
        /// <returns>Null if the calendar or notepad is closed or locked.</returns>
        public static Task<SyncJoin?> Ask(ISyncApp app, ISyncSecrets secrets, string file, string name, SyncCode code, ISyncPlace boxes, CancellationToken stop) => Ask(app, secrets, file, name, code, boxes, () => DateTime.UtcNow, stop);
        internal static async Task<SyncJoin?> Ask(ISyncApp app, ISyncSecrets secrets, string file, string name, SyncCode code, ISyncPlace boxes, Func<DateTime> now, CancellationToken stop, string? folder = null)
        {
            if (!SyncList.IsName(name)) throw new ArgumentException("A device has a name of up to 100 characters.");
            var me = SyncSelf.Make(secrets, file, folder); var until = now() + SyncLoop.CodeTime;
            // The note comes first. If it ends in between, Open finds no keys for it and takes it away, and keys that nothing names would stay forever.
            var to = new MemoryStream(); to.Number(until.Ticks); to.WriteByte((byte)boxes.Way); to.Text(code.ToString()); to.Text(name); to.Raw(me.Keys.Id.ToBytes());
            if (!await app.Together(() => app.Store.PutNote(Note, to.ToArray()), stop).ConfigureAwait(false)) return null;
            me.Save(); var join = new SyncJoin(app, secrets, me, boxes, code, until) { Now = now }; await join.Hello(name, stop).ConfigureAwait(false);
            return join;
        }

        /// <summary>Goes on after the app was started again.</summary>
        /// <param name="boxes">Makes the way that was used.</param>
        /// <returns>Null if nothing waits, or if the calendar or notepad is closed or locked.</returns>
        public static Task<SyncJoin?> Open(ISyncApp app, ISyncSecrets secrets, Func<SyncWay, ISyncPlace> boxes, CancellationToken stop) => Open(app, secrets, boxes, () => DateTime.UtcNow, stop);
        internal static async Task<SyncJoin?> Open(ISyncApp app, ISyncSecrets secrets, Func<SyncWay, ISyncPlace> boxes, Func<DateTime> now, CancellationToken stop, Func<string, ISyncPlace>? folders = null)
        {
            byte[]? note = null; if (!await app.Together(() => note = app.Store.GetNote(Note), stop).ConfigureAwait(false) || note == null) return null;
            var from = new SyncReader(note); var until = new DateTime(from.Number(), DateTimeKind.Utc); var way = (SyncWay)from.One(); var code = SyncCode.Read(from.Text()); string name = from.Text();
            if (code == null || SyncSelf.Load(secrets, from.Id()) is not { } me) { await app.Together(() => app.Store.PutNote(Note, null), stop).ConfigureAwait(false); return null; }
            var join = new SyncJoin(app, secrets, me, me.Folder == null ? boxes(way) : folders?.Invoke(me.Folder) ?? throw new SyncPlaceException(SyncProblem.Unreachable), code, until) { Now = now };
            // Maybe it ended before it had said anything.
            if (now() < until && await join._boxes.ReadBox(code.Place, stop, b => code.OpenCard(b) != null).ConfigureAwait(false) is { } box && code.OpenCard(box) != null) await join.Hello(name, stop).ConfigureAwait(false);
            return join;
        }

        private async Task Hello(string name, CancellationToken stop)
        {
            var left = Until - Now(); if (left > TimeSpan.Zero) await _boxes.WriteBox(_code.Place, _code.SealHello(_me.Keys.Public, name, SyncCode.PassOf(_me.Token)), left, stop).ConfigureAwait(false);
        }

        /// <summary>Whether the other device has answered. With a yes, sync is turned on here.</summary>
        public async Task<SyncAnswer> Look(CancellationToken stop)
        {
            byte[]? box = await _boxes.ReadBox(_code.Answer, stop, b => _code.OpenWelcome(b, _me.Keys, out _, out _) || _code.IsNo(b)).ConfigureAwait(false);
            if (box != null && _code.OpenWelcome(box, _me.Keys, out var list, out var keys))
            {
                // Somebody may have changed their mind in the same moment. Either the note goes first, or this does, and never only the keys.
                bool still = true; if (!await SyncLoop.Begin(_app, _me, list!, keys!, Way, stop, ask: true, still: () => still = Named(_app.Store)?.Equals(_me.Keys.Id) == true).ConfigureAwait(false)) return still ? SyncAnswer.Waiting : SyncAnswer.No;
                try { foreach (byte[] number in new[] { _code.Place, _code.Answer }) await _boxes.WriteBox(number, null, TimeSpan.Zero, stop).ConfigureAwait(false); }
                catch (SyncPlaceException) { }   // they go by themselves
                return SyncAnswer.Yes;
            }
            bool no = box != null && _code.IsNo(box); if (!no && Now() < Until + After) return SyncAnswer.Waiting;
            await Cancel(stop).ConfigureAwait(false); return no ? SyncAnswer.No : SyncAnswer.TimeUp;
        }

        /// <summary>Somebody doesn't want to wait anymore. If the other device had said yes already, it shows one that never syncs, and can remove it.</summary>
        public Task Cancel(CancellationToken stop) => Cancel(_app, _secrets, _me.Keys.Id, stop);
        /// <summary>Whatever this file waits for, also if nothing has got as far as to ask, as without a connection.</summary>
        internal static Task Cancel(ISyncApp app, ISyncSecrets secrets, CancellationToken stop) => Cancel(app, secrets, null, stop);
        /// <summary>If the note is gone, this device belongs already, or somebody has canceled it before. Its keys aren't touched then.</summary>
        private static async Task Cancel(ISyncApp app, ISyncSecrets secrets, SyncId? only, CancellationToken stop)
        {
            SyncId? asked = null;
            if (await app.Together(() => { asked = Named(app.Store); if (only != null && asked?.Equals(only.Value) != true) asked = null; if (asked != null) app.Store.PutNote(Note, null); }, stop).ConfigureAwait(false) && asked is { } me) SyncSelf.Forget(secrets, me);
        }
        /// <summary>Who asks to join, as the note says.</summary>
        private static SyncId? Named(ISyncStore store) { if (store.GetNote(Note) is not { } note) return null; var from = new SyncReader(note); from.Number(); from.One(); from.Text(); from.Text(); return from.Id(); }
    }
}
