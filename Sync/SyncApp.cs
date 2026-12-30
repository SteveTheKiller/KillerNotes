using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>
    /// What an app does for <see cref="SyncLoop"/>. The loop knows no rows, windows or words, and the app knows no keys, marks
    /// or servers. Everything but <see cref="Together"/> is only called inside of it.
    /// </summary>
    public interface ISyncApp
    {
        /// <summary>In the calendar or notepad itself.</summary>
        ISyncStore Store { get; }
        /// <summary>Empties <see cref="Store"/>: no entry, no note, and the count is 0. The rows stay as they are. For a file that syncs with something else from now on, or with nothing.</summary>
        void Clear();

        /// <summary>
        /// Runs this where the app's data belongs, in one transaction with <see cref="Store"/>. If it throws, nothing of it
        /// stays, and the same exception comes out. Nothing in it waits for a network.
        /// </summary>
        /// <returns>False if the calendar or notepad is closed or locked. Then the loop ends.</returns>
        Task<bool> Together(Action work, CancellationToken stop);

        /// <summary>
        /// What the rows say that the states in <see cref="Store"/> don't, also if an older version wrote it. Each list is one
        /// step. It's asked again until nothing is left, so it gives out some at a time, and each of those is reported before
        /// <see cref="Together"/> ends. The loop can only stop between two calls, so what's given out at once shouldn't take
        /// longer than a twentieth of a second. Whatever follows from something that arrived belongs here too, such as two
        /// groups with one name. It leaves alone every kind that it doesn't know.
        /// </summary>
        IReadOnlyList<IReadOnlyList<ItemChange>> Changes();
        /// <summary>About how many things <see cref="Changes"/> would still name, for the status. It's asked often, so it has to be quick.</summary>
        int NotReported();
        /// <summary>Whether it can be shown now. False for one that's open with unsaved typing, or whose long text isn't here yet.</summary>
        bool Ready(SyncItem item);
        /// <summary>Writes these into the rows, or deletes them, past the undo history.</summary>
        void Write(IReadOnlyList<SyncItem> items);
        /// <summary>
        /// Whether it's one of the things that a person counts: an appointment or a note, but not a category, and not what's in
        /// the trash. When many of those would disappear at once, the loop asks first. What puts one into the trash has to be a
        /// part of type Last, because that's how it comes back out if the answer is no.
        /// </summary>
        bool Counts(SyncItem item);
        /// <summary>
        /// What this device's trash has let go of after its days, for as long as that's so. The others may still have it. If their
        /// state in <see cref="Store"/> doesn't say yet that it's in the trash, <see cref="Changes"/> says that, and never that it
        /// was deleted. If <see cref="Write"/> brings one that isn't in the trash anymore, it's back, and not one of these.
        /// </summary>
        IReadOnlyList<ItemName> Dropped();

        /// <summary>
        /// The files that aren't here and that something here names: a row, or an item in <see cref="Store"/> that waits, because it
        /// can be waiting for just that. Without those of <see cref="Dropped"/> that are still in the others' trash, which are
        /// <see cref="Ready"/> without their files too. Whether they're loaded now is <see cref="SyncLoop.BigFiles"/>.
        /// </summary>
        IReadOnlyList<SyncFile> FilesToLoad();
        /// <summary>Null if it isn't here.</summary>
        byte[]? OpenFile(SyncFile file);
        /// <summary>Only keeps them. <see cref="Write"/> comes right after for whatever waited for them.</summary>
        void TakeFiles(IReadOnlyList<KeyValuePair<SyncFile, byte[]>> files);
    }

    /// <summary>Where the system keeps this user's secrets, outside of the calendar or notepad.</summary>
    public interface ISyncSecrets
    {
        byte[]? Load(string name);
        /// <param name="secret">Null takes it away. What's saved is there after a power cut too.</param>
        void Save(string name, byte[]? secret);
    }

    /// <summary>
    /// This device's own keys and token for one calendar or notepad. They lie outside of it, so a file that's copied to another
    /// computer can't write under this device's name, and one that comes from a backup is noticed.
    /// </summary>
    public sealed class SyncSelf
    {
        private readonly ISyncSecrets _secrets;
        private SyncSelf(ISyncSecrets secrets, DeviceKeys keys, byte[] token, string file, long sent, string? folder) { _secrets = secrets; Keys = keys; Token = token; File = file; Sent = sent; Folder = folder; }

        public DeviceKeys Keys { get; }
        internal byte[] Token { get; }
        /// <summary>Where the calendar or notepad was the last time.</summary>
        public string File { get; private set; }
        /// <summary>The highest count that may have been sent. A file with a lower one is from before that.</summary>
        internal long Sent { get; private set; }
        /// <summary>
        /// The folder that somebody has chosen on this device, or null for the server. It's beside the keys and not in the file,
        /// because an app from before folders takes a record with one for none at all. So sync is off there, and it never sends a
        /// folder's calendar or notepad to the server.
        /// </summary>
        internal string? Folder { get; private set; }

        public static SyncSelf Make(ISyncSecrets secrets, string file) => Make(secrets, file, null);
        internal static SyncSelf Make(ISyncSecrets secrets, string file, string? folder) => new SyncSelf(secrets, DeviceKeys.Make(), SyncCrypto.Random(32), file, 0, folder);
        /// <summary>With a key set that was ready for this, see <see cref="SyncOffer"/>.</summary>
        internal static SyncSelf With(ISyncSecrets secrets, DeviceKeys keys, byte[] token, string file, string? folder) => new SyncSelf(secrets, keys, token, file, 0, folder);

        /// <summary>Null if this computer isn't that device.</summary>
        internal static SyncSelf? Load(ISyncSecrets secrets, SyncId device)
        {
            if (secrets.Load(NameOf(device)) is not { } bytes) return null;
            try
            {
                var from = new SyncReader(bytes); byte version = from.One(); if (version != 1 && version != 2) return null;
                var me = new SyncSelf(secrets, DeviceKeys.Read(from.Raw(2 * SyncCrypto.PairSize)), from.Raw(32), from.Text(), from.Number(), version == 2 ? from.Text() : null);
                return me.Keys.Id.Equals(device) ? me : null;
            }
            catch (SyncFormatException) { return null; }
        }
        /// <summary>For a device that isn't the one of the open file. Its keys may be there and not to be had, and that must not stop this one, so it counts as unknown.</summary>
        internal static SyncSelf? Readable(ISyncSecrets secrets, SyncId device) { try { return Load(secrets, device); } catch (SyncSecretsException) { return null; } }
        /// <summary>Whether this computer surely isn't that device anymore. Keys that can't be read right now are still there.</summary>
        internal static bool IsGone(ISyncSecrets secrets, SyncId device) { try { return Load(secrets, device) == null; } catch (SyncSecretsException) { return false; } }
        /// <summary>Takes a device's keys away without reading them.</summary>
        internal static void Forget(ISyncSecrets secrets, SyncId device) { SyncSpare.Forget(secrets, device); secrets.Save(NameOf(device), null); }
        // Not the device's own number, because a file's name can be seen by anybody.
        internal static string NameOf(SyncId device) => SyncBytes.ToHex(SyncBytes.Cut(SyncCrypto.Sha256(device.ToBytes()), 0, 16));

        internal void Save()
        {
            var to = new MemoryStream(); to.WriteByte(Folder == null ? (byte)1 : (byte)2); to.Raw(Keys.ToBytes()); to.Raw(Token); to.Text(File); to.Number(Sent); if (Folder != null) to.Text(Folder);
            _secrets.Save(NameOf(Keys.Id), to.ToArray());
        }
        internal void Moved(string file) { SyncTimes.Forget(_secrets, File); File = file; Save(); }
        /// <summary>Somebody has chosen another way since these keys were made.</summary>
        internal void In(string? folder) { if (Folder != folder) { SyncTimes.Forget(_secrets, File); Folder = folder; Save(); } }
        /// <summary>Said before anything with that count leaves, so it's never used for something else after a backup came back.</summary>
        internal void Sending(long count) { if (count > Sent) { Sent = count; Save(); } }
        internal void Forget() { SyncTimes.Forget(_secrets, File); Forget(_secrets, Keys.Id); }
        /// <summary>
        /// This file was another device before, such as one that was removed. Nothing names those keys anymore, unless this file is
        /// a copy of the one they belong to. If they can't be read, nobody knows whose they are, and they stay. Then what
        /// this computer knew of its other calendars or notepads starts again too, if that can't be read either.
        /// </summary>
        internal void Follows(SyncId old, Func<string, bool> isThere)
        {
            if (Readable(_secrets, old) is { } before) { if (!SyncLoop.IsCopy(before, File, isThere)) before.Forget(); }
            else if (!IsGone(_secrets, old)) SyncPeople.ForgetUnreadable(_secrets);
        }
    }

    /// <summary>What a way has to know to let this device in.</summary>
    public sealed class SyncDoor
    {
        internal SyncDoor(SyncKeys keys, SyncSelf me) : this(keys, me.Keys.Id, me.Token) { }
        /// <summary>For a recovery code.</summary>
        internal SyncDoor(SyncKeys keys, SyncId device, byte[] token) : this(keys.NumberOfCopy, keys.NumberOfDevice(device), token) { }
        /// <summary>For a locked phone, which has no keys to make the numbers with.</summary>
        internal SyncDoor(byte[] copy, byte[] device, byte[] token) { Copy = copy; Device = device; Token = token; }
        /// <summary><see cref="SyncKeys.NumberOfCopy"/></summary>
        public byte[] Copy { get; }
        /// <summary><see cref="SyncKeys.NumberOfDevice"/></summary>
        public byte[] Device { get; }
        /// <summary>Only for the server.</summary>
        public byte[] Token { get; }
        /// <summary>Only for a folder. Without it a folder can be read, and nothing of this device's can be put there.</summary>
        internal ISyncRecord? Record { get; set; }
    }
}
