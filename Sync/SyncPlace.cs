using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>An encrypted item under the number that others know it by.</summary>
    public readonly struct SealedItem
    {
        public SealedItem(byte[] number, byte[] bytes) { Number = number; Bytes = bytes; }
        public byte[] Number { get; }
        public byte[] Bytes { get; }
        public void Deconstruct(out byte[] number, out byte[] bytes) { number = Number; bytes = Bytes; }
    }

    /// <summary>What a place had since the last time.</summary>
    public sealed class SyncFound
    {
        public SyncFound(IReadOnlyList<SealedItem> items, byte[] next, bool more = false, bool lost = false) { Items = items; Next = next; More = more; Lost = lost; }
        public IReadOnlyList<SealedItem> Items { get; }
        /// <summary>For the next time. Only the place understands it. <see cref="SyncBook.SetMark"/> keeps it, in the transaction that keeps the items.</summary>
        public byte[] Next { get; }
        /// <summary>There's more to fetch right away.</summary>
        public bool More { get; }
        /// <summary>What this device had put there is gone. <see cref="SyncBook.Lost"/> puts it back.</summary>
        public bool Lost { get; }
        /// <summary>How many files are there as a whole and can't be read. They're damaged, or from a newer app.</summary>
        public int Unread { get; internal set; }
        /// <summary>How many files another device says are there, and aren't yet.</summary>
        public int Late { get; internal set; }
        /// <summary>A device on the list has signed that it knows a newer device list, or another one with the same number.</summary>
        public bool Behind { get; internal set; }
        /// <summary>The devices whose files are <see cref="Unread"/>, by the start of <see cref="SyncKeys.NumberOfDevice"/>. They have to send them again.</summary>
        internal IReadOnlyCollection<string> Damaged { get; set; } = Array.Empty<string>();
        /// <summary>The devices that go by a device list that somebody here has decided against, named in the same way.</summary>
        internal IReadOnlyCollection<string> Apart { get; set; } = Array.Empty<string>();
    }

    /// <summary>A step of the device list, as it lies there.</summary>
    public readonly struct SyncListStep
    {
        public SyncListStep(byte[] bytes, DateTime arrived, byte[]? next) { Bytes = bytes; Arrived = arrived; Next = next; }
        public byte[] Bytes { get; }
        /// <summary>By the place's own clock. A place without one says now, every time.</summary>
        public DateTime Arrived { get; }
        /// <summary>The mark for what comes after this step. Null in a place without an order.</summary>
        public byte[]? Next { get; }
    }

    /// <summary>How much of a big file is there.</summary>
    public readonly struct SyncFileThere
    {
        public SyncFileThere(int parts, IReadOnlyList<int> there) { Parts = parts; There = there; }
        /// <summary>How many parts it has, or 0 if the place doesn't know the file. A device that wants it learns the number here.</summary>
        public int Parts { get; }
        public IReadOnlyList<int> There { get; }
        public bool Whole => Parts > 0 && There.Count == Parts;
    }

    public enum SyncProblem
    {
        /// <summary>No connection, or the folder isn't there. It's tried again later.</summary>
        Unreachable,
        /// <summary>The place makes no more new copies for this internet connection right now. It's tried again later.</summary>
        TooMany,
        /// <summary>No space, or a limit is reached.</summary>
        Full,
        /// <summary>The place doesn't let this device in anymore.</summary>
        LockedOut,
        /// <summary>The whole copy was deleted there. Nobody puts it back without asking.</summary>
        Gone,
        /// <summary>The place wants a newer app.</summary>
        Newer,
        /// <summary>What the place itself keeps there can't be read.</summary>
        Damaged,
        /// <summary>A folder that had this copy doesn't have it anymore. Maybe it isn't connected, so nothing goes there before somebody says so.</summary>
        Emptied,
        /// <summary>Another device knows a newer device list, or another one, so this one can't change it now and writes nothing.</summary>
        Behind,
    }

    /// <summary>Its message never says what was sent, or to where.</summary>
    public sealed class SyncPlaceException : Exception
    {
        public SyncPlaceException(SyncProblem problem, Exception? inner = null) : base("Sync: " + problem, inner) => Problem = problem;
        public SyncProblem Problem { get; }
        /// <summary>It's about a folder that couldn't even be looked for, so nothing else says that it was one.</summary>
        internal bool InFolder { get; set; }
    }

    /// <summary>
    /// One way of syncing: the server, a folder, Google Drive or a device nearby. It sees numbers and encrypted bytes, and never
    /// a key, a name or an ID. All of it may be repeated: an app that ends in the middle does the same again.
    ///
    /// A device nearby keeps nothing for this one, so both only fetch: <see cref="Fetch"/> brings what differs from this
    /// device's <see cref="SyncBook.Digest"/>, whatever the mark says. It has no steps, and nothing is ever missing there.
    /// </summary>
    public interface ISyncPlace
    {
        SyncWay Way { get; }

        // ---- items ----

        /// <param name="since">The mark from last time. Null reads from the start, as after a removal.</param>
        Task<SyncFound> Fetch(byte[]? since, CancellationToken stop);
        /// <summary>Stores items that this device made or merged after reading up to that mark.</summary>
        /// <returns>For each item whether it's there now. One that somebody changed after the mark isn't: fetch, merge and store again. A place where each device writes only its own never says that.</returns>
        Task<IReadOnlyList<bool>> Store(IReadOnlyList<SealedItem> items, byte[]? since, CancellationToken stop);

        /// <summary>
        /// This device's days for the trash are up for these, and it doesn't have them anymore. The others may. In a folder it
        /// takes them out of its own files. The server deletes them once every device that's still in use has said so.
        /// </summary>
        Task Drop(IReadOnlyList<byte[]> items, CancellationToken stop);

        // ---- big files, by their number (SyncKeys.NumberOfFile), in encrypted parts ----

        /// <summary>One answer for each file. Also for whole ones that another device put there.</summary>
        Task<IReadOnlyList<SyncFileThere>> FilesThere(IReadOnlyList<byte[]> files, CancellationToken stop);
        /// <summary>Null if it isn't there.</summary>
        /// <param name="opens">Whether it's right. In a folder several devices can have the same part, and the first that opens is taken.</param>
        Task<byte[]?> LoadPart(byte[] file, int part, CancellationToken stop, Func<byte[], bool>? opens = null);
        Task SavePart(byte[] file, int part, int parts, byte[] bytes, CancellationToken stop);
        /// <summary>No item of this device names them anymore. When they really go is up to the place, because others may still need them.</summary>
        Task Forget(IReadOnlyList<byte[]> files, CancellationToken stop);

        // ---- the device list ----

        /// <summary>
        /// Whether the steps come in the one order in which they arrived. Then each is tried once. Without an order, they're all
        /// given every time and tried until none fits anymore. <see cref="SyncBook.Learn(SyncWay, IReadOnlyList{SyncListStep}, bool)"/> does both.
        /// </summary>
        bool Ordered { get; }
        /// <summary>The steps after a mark of their own, null for all.</summary>
        Task<IReadOnlyList<SyncListStep>> Steps(byte[]? since, CancellationToken stop);
        /// <summary>Puts one behind the others. It never takes another one's place.</summary>
        Task AddStep(byte[] step, CancellationToken stop);

        // ---- who may come in (a place that lets everybody in does nothing here) ----

        /// <param name="device"><see cref="SyncKeys.NumberOfDevice"/></param>
        /// <param name="pass">What the new device said in its hello: the SHA-256 of a random token that only it has.</param>
        Task Admit(byte[] device, byte[] pass, CancellationToken stop);
        /// <summary>Before the step that removes the device.</summary>
        Task LockOut(byte[] device, CancellationToken stop);
        /// <summary>
        /// Lets a recovery code in like a device, and keeps its entry for good in a box. <see cref="LockOut"/> takes both away. On the
        /// server that takes 7 days unless the code itself asks, or a thief with an unlocked phone could do it.
        /// </summary>
        Task Paper(byte[] device, byte[] pass, byte[] box, byte[] entry, CancellationToken stop);

        // ---- boxes for pairing and recovery, under numbers that come from a code (SyncCode) ----

        /// <param name="opens">Whether it's the right one. In a folder anybody can put others under the same number, and the first that opens is taken.</param>
        Task<byte[]?> ReadBox(byte[] number, CancellationToken stop, Func<byte[], bool>? opens = null);
        /// <param name="bytes">Null takes the box away. It never touches a recovery code's entry.</param>
        /// <param name="keep">How long it stays.</param>
        Task WriteBox(byte[] number, byte[]? bytes, TimeSpan keep, CancellationToken stop);

        /// <summary>Comes back when something may be new, or after a while in any case.</summary>
        Task Wait(CancellationToken stop);
    }
}
