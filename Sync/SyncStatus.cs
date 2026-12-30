using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerFamily.Sync
{
    /// <summary>How sync is doing, in the order of how much somebody should care.</summary>
    public enum SyncState
    {
        /// <summary>The way has confirmed the last change, and everything that's there has been read. Never said because nothing seems to be left.</summary>
        UpToDate,
        /// <summary>Something is still on its way, or the way wasn't read to its end since the app was started.</summary>
        Working,
        /// <summary>Only a folder: another device knows a newer device list, and it isn't here yet. Nothing is sent until it is.</summary>
        Behind,
        /// <summary>No connection, or the folder isn't there. It's tried again.</summary>
        Unreachable,
        /// <summary>The way doesn't let this device in right now. That alone doesn't mean it was removed.</summary>
        LockedOut,
        /// <summary>The server has made too many new copies for this internet connection lately, so this one isn't there yet. It's tried again.</summary>
        TooMany,
        /// <summary>No room is left there. Usually only pictures and recordings wait then, see <see cref="SyncWayStatus.FilesToSend"/>.</summary>
        Full,
        Damaged,
        /// <summary>Another device uses a newer app, and this one can't read all of it.</summary>
        Newer,
        /// <summary>The folder is empty or isn't connected. Only a person says that it's to be filled again, with <see cref="SyncLoop.FillAgain"/>.</summary>
        Emptied,
        /// <summary>The whole copy was deleted there. Only a person puts it back.</summary>
        Gone,
        /// <summary>Without a server, there are two device lists, see <see cref="SyncStatus.Branches"/>. Nothing is sent until somebody has chosen.</summary>
        Forked,
        /// <summary>Another device took this one off the list.</summary>
        Removed,
    }

    /// <summary>One way, for the status page.</summary>
    public sealed class SyncWayStatus
    {
        internal SyncWayStatus(SyncWay way, SyncState state, DateTime? last, int filesToSend) { Way = way; State = state; Last = last; FilesToSend = filesToSend; }
        public SyncWay Way { get; }
        public SyncState State { get; }
        /// <summary>When it was up to date the last time (UTC), or null if it never was. After a restart it can be a few hours too early.</summary>
        public DateTime? Last { get; }
        /// <summary>Pictures, recordings and long texts that it doesn't have yet. If it's <see cref="SyncState.Full"/>, they stay here until there's room, and the texts go on.</summary>
        public int FilesToSend { get; }
    }

    /// <summary>A device on the list.</summary>
    public sealed class SyncDevice
    {
        internal SyncDevice(SyncId id, string name, bool isMe, bool leaving, DateTime? seen, DateTime? day = null) { Id = id; Name = name; IsMe = isMe; Leaving = leaving; Seen = seen; Day = day ?? seen?.ToLocalTime().Date; }
        public SyncId Id { get; }
        public string Name { get; }
        public bool IsMe { get; }
        /// <summary>Somebody removed it here, and that doesn't count yet, because there was no connection since.</summary>
        public bool Leaving { get; }
        /// <summary>When it synced the last time, to compare with. Exact (UTC) if something from it came in since this app was started, and otherwise only its <see cref="Day"/>. Null if it never did.</summary>
        public DateTime? Seen { get; }
        /// <summary>The day of that, as people had it there. This is the one to show.</summary>
        public DateTime? Day { get; }
        /// <summary>It was offered this calendar or notepad here and hasn't said yes yet: until when it can (UTC). Null for all others.</summary>
        public DateTime? Asked { get; internal set; }
        /// <summary>The question hasn't left this device, because it goes out with this calendar or notepad, which has to be open here for that. Null once it's out.</summary>
        public string? AskedIn { get; internal set; }
        /// <summary>Only a folder: that device goes by a device list that somebody here has decided against, so what it sends can't be read here.</summary>
        public bool Apart { get; internal set; }
        /// <summary>Only a folder: files of that device are there and can't be read, also not a while later. It has to send them again.</summary>
        public bool Damaged { get; internal set; }
        /// <summary>What else it got or was offered from here because it's on this list. If it's removed here, it loses that too.</summary>
        public IReadOnlyList<string> Also { get; internal set; } = Array.Empty<string>();
    }

    /// <summary>Many things would disappear here at once, because they were deleted elsewhere. They wait for <see cref="SyncLoop.Answer"/>.</summary>
    public sealed class SyncVanished
    {
        internal SyncVanished(int items, int of, IReadOnlyList<string> by, byte[] what) { Items = items; Of = of; By = by; What = what; }
        /// <summary>Exactly which ones, as they came. An answer is for these and for nothing that arrives after them.</summary>
        internal byte[] What { get; }
        public int Items { get; }
        /// <summary>How many there are in all.</summary>
        public int Of { get; }
        /// <summary>The names of the devices that did it.</summary>
        public IReadOnlyList<string> By { get; }
    }

    /// <summary>Everything that the app says about sync. It never changes, so any thread may read it.</summary>
    public sealed class SyncStatus
    {
        internal SyncStatus(IReadOnlyList<SyncWayStatus> ways, int toSend, int toShow, IReadOnlyList<SyncDevice> devices, SyncVanished? vanished, IReadOnlyList<SyncLeftOut> leftOut)
        {
            Ways = ways; ToSend = toSend; ToShow = toShow; Devices = devices; Vanished = vanished; LeftOut = leftOut;
        }
        /// <summary>The worst one of all ways.</summary>
        public SyncState State => Ways.Select(w => w.State).DefaultIfEmpty(SyncState.UpToDate).Max();
        public IReadOnlyList<SyncWayStatus> Ways { get; }
        public SyncWayStatus? Of(SyncWay way) => Ways.FirstOrDefault(w => w.Way == way);
        /// <summary>How many changes here aren't everywhere yet.</summary>
        public int ToSend { get; }
        /// <summary>How many have arrived and wait, for example until a note is closed. Without those in <see cref="Vanished"/>.</summary>
        public int ToShow { get; }
        /// <summary>Pictures, recordings and long texts that aren't here yet. Some device may still have to send them.</summary>
        public int FilesToLoad { get; internal set; }
        public IReadOnlyList<SyncDevice> Devices { get; }
        /// <summary>Null if there's no such question.</summary>
        public SyncVanished? Vanished { get; }
        /// <summary>What removed devices sent too late. <see cref="SyncLoop.ForgetLeftOut"/> once somebody has read it.</summary>
        public IReadOnlyList<SyncLeftOut> LeftOut { get; }
        public SyncCodeState Code { get; internal set; }
        /// <summary>Where the code lies that <see cref="SyncCodeState.NotSaved"/> is about, if it's a new one that has replaced another. Empty if nobody knows.</summary>
        internal byte[]? NewCode { get; set; }
        /// <summary>From when on the new recovery code counts, if one waits.</summary>
        public DateTime? CodeChanges { get; internal set; }
        /// <summary>Only a folder, with <see cref="SyncState.Behind"/>: the list has gone on behind a new recovery code that this device can't take before that day (UTC). Until then it sends nothing.</summary>
        public DateTime? HeldUntil { get; internal set; }
        /// <summary>
        /// Null if devices and the recovery code can be changed here. Otherwise the name of a device where they can, because it uses
        /// the server and this one doesn't. Turning on the server here helps too.
        /// </summary>
        public string? ListIsAt { get; internal set; }
        /// <summary>The space that everything takes on the server, at most a few hours old. Null without a server.</summary>
        public (long Used, long Limit)? Space { get; internal set; }
        /// <summary>What the limit in <see cref="Space"/> becomes after the first week, once there's a second device. Null if it stays as it is.</summary>
        public long? SpaceGrows { get; internal set; }
        /// <summary>Somebody has to decide something before this device sends or shows anything (<see cref="SyncLoop.Go"/>). Null if there's no such question, or not everything has arrived yet.</summary>
        public SyncQuestion? Question { get; internal set; }
        /// <summary>When the whole copy on the server is deleted, because a device asked for it. <see cref="SyncLoop.KeepCopy"/> stops that.</summary>
        public DateTime? CopyEnds { get; internal set; }
        /// <summary>For <see cref="SyncState.Removed"/>: the device that did it, or null if nobody knows, and when (UTC).</summary>
        public string? RemovedBy { get; internal set; }
        public DateTime? RemovedOn { get; internal set; }
        /// <summary>
        /// For <see cref="SyncState.Removed"/>: nobody had said yet that this device's own things join the others'. So they were
        /// never sent, and they're nowhere but here. An app that deletes what was removed keeps these.
        /// </summary>
        public bool NeverJoined { get; internal set; }
        /// <summary>For <see cref="SyncState.Removed"/>: this device isn't removed. It has stopped by itself, and it has to join again like a new one.</summary>
        public SyncStop Stopped { get; internal set; }
        /// <summary>The names of devices that sent a count nobody ever gets to. What they sent was refused, and everything else goes on.</summary>
        public IReadOnlyList<string> Wrong { get; internal set; } = Array.Empty<string>();
        /// <summary>For <see cref="SyncState.Newer"/>: a device with a newer app, or null if none has said so.</summary>
        public string? NewerOn { get; internal set; }
        /// <summary>For <see cref="SyncState.Forked"/>: the device lists that don't match. A person says which one is right (<see cref="SyncLoop.Choose"/>).</summary>
        public IReadOnlyList<SyncBranch> Branches { get; internal set; } = Array.Empty<SyncBranch>();
        /// <summary>Only a folder: a device was removed since the recovery code was made, and there should be a new one.</summary>
        public bool RenewsCode { get; internal set; }
        /// <summary>What another device of this one offers to this device (<see cref="SyncDesk.Take"/>, <see cref="SyncDesk.Refuse"/>).</summary>
        public IReadOnlyList<SyncOffer> Offers { get; internal set; } = Array.Empty<SyncOffer>();
    }

    /// <summary>Why a device has stopped by itself. It neither reads nor writes anymore, and everything stays as it is here.</summary>
    public enum SyncStop
    {
        None,
        /// <summary>Somebody else writes under this device's name, because the whole computer was copied.</summary>
        Twin,
        /// <summary>The counts in this file are used up, because a device sent one that can't be real before anybody refused that.</summary>
        UsedUp,
    }

    /// <summary>How it stands with the recovery code.</summary>
    public enum SyncCodeState
    {
        Fine,
        /// <summary>It was shown on this device, and nobody has said that it's saved (<see cref="SyncLoop.SavedCode"/>).</summary>
        NotSaved,
        /// <summary>No device knows how to put it back if a way loses everything. A new one helps.</summary>
        Missing,
        /// <summary>Somebody has made a new one without the old one. Any device can stop it (<see cref="SyncLoop.StopCode"/>).</summary>
        NewOneWaits,
        /// <summary>Only a folder: the file that the code opens isn't there and couldn't be written, so right now the code opens nothing. It's tried again in every pass.</summary>
        NotThere,
    }
}
