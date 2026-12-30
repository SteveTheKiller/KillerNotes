using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerFamily.Sync
{
    /// <summary>How much a line stands out.</summary>
    public enum SyncTone
    {
        /// <summary>All is well.</summary>
        Fine,
        /// <summary>Something is on its way, or waits, and nobody has to do anything.</summary>
        Waits,
        /// <summary>Somebody should read this, and usually do something.</summary>
        Asks,
    }

    /// <summary>What somebody can do about a line. The app has the button.</summary>
    public enum SyncAct
    {
        None,
        /// <summary><see cref="SyncLoop.Go"/></summary>
        Decide,
        /// <summary><see cref="SyncLoop.Answer"/></summary>
        Answer,
        /// <summary><see cref="SyncDesk.Take"/> or <see cref="SyncDesk.Refuse"/></summary>
        Offer,
        /// <summary>This device has to join again, like a new one.</summary>
        Pair,
        /// <summary>Get the newer app.</summary>
        Update,
        /// <summary><see cref="SyncLoop.PutCopyBack"/></summary>
        PutCopyBack,
        /// <summary><see cref="SyncLoop.KeepCopy"/></summary>
        KeepCopy,
        /// <summary>Show the recovery code once more, and <see cref="SyncLoop.SavedCode"/> after it.</summary>
        SaveCode,
        /// <summary><see cref="SyncLoop.UseCode"/></summary>
        NewCode,
        /// <summary><see cref="SyncLoop.StopCode"/></summary>
        StopCode,
        /// <summary><see cref="SyncLoop.ForgetLeftOut"/></summary>
        Forget,
        /// <summary>Open the loop again, and let the key ring ask once more.</summary>
        TryAgain,
        /// <summary><see cref="SyncDesk.Choose"/>, after the page with both device lists.</summary>
        ChooseList,
        /// <summary><see cref="SyncLoop.FillAgain"/></summary>
        FillAgain,
    }

    /// <summary>How an app writes things in the language that it's in.</summary>
    public sealed class SyncWriter
    {
        public SyncWriter(Func<string, string> text, Func<DateTime, bool, string> date, Func<long, string> size) { Text = text; Date = date; Size = size; }
        /// <summary>The text for a key such as <c>Str_Sync_UpToDate</c>.</summary>
        internal Func<string, string> Text { get; }
        /// <summary>A moment on this computer's own clock, and whether the time of day belongs to it.</summary>
        internal Func<DateTime, bool, string> Date { get; }
        internal Func<long, string> Size { get; }
        /// <summary>What a device, a calendar or a notepad is called. In a text that reads the other way, a window has to keep its parts in order.</summary>
        internal Func<string, string> Name { get; set; } = name => name;

        /// <summary>A size for people, on this culture's own number format. It counts in thousands, like the limits do, so 100 MB don't read as 95.4.</summary>
        public static string InBytes(long bytes)
        {
            var units = new[] { "B", "KB", "MB", "GB" }; double size = bytes; int unit = 0;
            for (; Math.Round(size, 1) >= 1000 && unit < units.Length - 1; unit++) size /= 1000;
            return size.ToString("0.#", System.Globalization.CultureInfo.CurrentCulture) + " " + units[unit];
        }
    }

    /// <summary>One sentence, as a key and what goes into it.</summary>
    public sealed class SyncLine
    {
        /// <param name="with">A count is an int, a size in bytes is a long, a day is a DateTime (UTC, or already as people have it if its Kind is Local), and a moment with the time of day is a DateTimeOffset.</param>
        internal SyncLine(string key, SyncTone tone, SyncAct act, params object[] with) { Key = SyncSentences.Start + key; Tone = tone; Act = act; With = with; }
        public string Key { get; }
        public SyncTone Tone { get; }
        public SyncAct Act { get; }
        internal object[] With { get; }

        public string Say(SyncWriter by) => string.Format(System.Globalization.CultureInfo.CurrentCulture, by.Text(Key), With.Select(w => w switch
        {
            DateTime day => by.Date(day.ToLocalTime(), false), DateTimeOffset moment => by.Date(moment.LocalDateTime, true), long bytes => by.Size(bytes), Button button => by.Text(SyncSentences.Start + button.Key), string name => by.Name(name), _ => w,
        }).ToArray());
        /// <summary>The name of a button, as it stands on it.</summary>
        internal sealed class Button { internal Button(string key) => Key = key; internal string Key { get; } public override string ToString() => Key; }
    }

    /// <summary>
    /// What an app says about sync: which sentences, in which order, and what somebody can do. There are no words in here. Each
    /// app has them in its own language files, because one says calendar and the other notepad.
    /// </summary>
    public sealed class SyncSentences
    {
        internal const string Start = "Str_Sync_";
        /// <summary>A device that wasn't here for so long is named. One on a vacation isn't.</summary>
        private static readonly TimeSpan Quiet = TimeSpan.FromDays(21);

        private SyncSentences(SyncLine headline, params SyncLine[] more) { Headline = headline; More = more; }
        /// <summary>The one sentence at the top of the page.</summary>
        public SyncLine Headline { get; }
        /// <summary>What else there is to say, the most important first.</summary>
        public IReadOnlyList<SyncLine> More { get; private set; }
        /// <summary>For the small sign: whether it's a warning.</summary>
        public SyncTone Tone => More.Select(l => l.Tone).Concat(new[] { Headline.Tone }).Max();
        /// <summary>What the small sign says: how it's going, and whatever somebody has to do, a line for each. Or it would warn and say "Up to date".</summary>
        public string Sign(SyncWriter by) => string.Join("\n", new[] { Headline }.Concat(More.Where(l => l.Tone == SyncTone.Asks)).Select(l => l.Say(by)));

        /// <summary>Every key, and how many things go into its text. An app's test looks for all of them, and for <see cref="SyncDesk.Keys"/>, in each of its languages.</summary>
        public static IReadOnlyDictionary<string, int> Keys { get; } = new (string Key, int With)[]
        {
            ("Off", 0), ("Copy", 0), ("NotThisDevice", 0), ("KeysClosed", 0), ("Asking", 0), ("Starting", 0), ("Broke", 0), ("SyncFull", 0), ("TooMany", 0),
            ("UpToDate", 0), ("Working", 0), ("OfflineWaits", 1), ("Offline", 0), ("ServerAway", 0), ("FolderAway", 0), ("LockedOut", 0), ("Full", 0), ("FullFiles", 1), ("FolderFull", 0),
            ("Damaged", 0), ("Newer", 0), ("NewerOn", 1), ("Gone", 0), ("Forked", 0), ("Removed", 1), ("RemovedBy", 2), ("Twin", 0), ("UsedUp", 2), ("Wrong", 1),
            ("Joining", 0), ("Backup", 0), ("Vanished", 2), ("VanishedBy", 3),
            ("CopyEnds", 1), ("CodeNotSaved", 0), ("CodeMissing", 0), ("CodeWaits", 1), ("LeftOut", 2), ("ToSend", 1), ("ToShow", 1), ("FilesToSend", 1), ("FilesToLoad", 1), ("QuietDevice", 2), ("ListIsAt", 1),
            ("FolderBehind", 0), ("CodeHolds", 1), ("FolderEmpty", 0), ("FolderRefill", 0), ("Lists", 0), ("FilesDamaged", 1), ("CantRead", 1), ("CodeFileGone", 0), ("RenewCode", 0),
            ("Last", 1), ("Never", 0), ("Space", 2), ("SpaceGrows", 3), ("Offer", 2), ("AskedSoon", 1), ("AskedUntil", 1),
        }.ToDictionary(k => Start + k.Key, k => k.With, StringComparer.Ordinal);

        /// <summary>For a calendar or notepad that no loop runs for.</summary>
        public static SyncSentences About(SyncOff off) => new SyncSentences(off switch
        {
            SyncOff.Copy => new SyncLine("Copy", SyncTone.Asks, SyncAct.Pair), SyncOff.NotThisDevice => new SyncLine("NotThisDevice", SyncTone.Asks, SyncAct.Pair), _ => new SyncLine("Off", SyncTone.Fine, SyncAct.None),
        });

        /// <summary>This device has asked to join, and the other one hasn't said anything yet.</summary>
        internal static SyncSentences Asking() => new SyncSentences(new SyncLine("Asking", SyncTone.Waits, SyncAct.None));

        /// <summary>When a device was here the last time, or what it's being asked. Under its name in the list of devices.</summary>
        public static SyncLine About(SyncDevice device)
        {
            SyncLine Fine(string key, params object[] with) => new SyncLine(key, SyncTone.Fine, SyncAct.None, with);
            return device.AskedIn is { } home ? Fine("AskedSoon", home) : device.Asked is { } until ? Fine("AskedUntil", until) : device.Day is { } day ? Fine("Last", DateTime.SpecifyKind(day, DateTimeKind.Local)) : Fine("Never");
        }

        /// <summary>For a loop that couldn't be opened, and not because sync is off. Also for something that somebody has tried just now.</summary>
        /// <param name="folder">It was about a folder, so a server or the internet has nothing to do with it.</param>
        public static SyncSentences About(Exception problem, bool online, bool folder = false) => Of(problem, online, folder || problem is SyncPlaceException { InFolder: true });
        private static SyncSentences Of(Exception problem, bool online, bool folder) => new SyncSentences(problem switch
        {
            SyncSecretsException => new SyncLine("KeysClosed", SyncTone.Asks, SyncAct.TryAgain),
            SyncPlaceException { Problem: SyncProblem.Unreachable } when folder => new SyncLine("FolderAway", SyncTone.Waits, SyncAct.None),
            SyncPlaceException { Problem: SyncProblem.Full } when folder => new SyncLine("FolderFull", SyncTone.Asks, SyncAct.None),
            SyncPlaceException { Problem: SyncProblem.Behind } when folder => new SyncLine("FolderBehind", SyncTone.Waits, SyncAct.None),
            SyncPlaceException { Problem: SyncProblem.Emptied } => new SyncLine("FolderEmpty", SyncTone.Asks, SyncAct.TryAgain),
            SyncPlaceException { Problem: SyncProblem.Unreachable } => new SyncLine(online ? "ServerAway" : "Offline", SyncTone.Waits, SyncAct.None),
            SyncPlaceException { Problem: SyncProblem.Full } => new SyncLine("SyncFull", SyncTone.Waits, SyncAct.None),
            SyncPlaceException { Problem: SyncProblem.TooMany } => new SyncLine("TooMany", SyncTone.Waits, SyncAct.None),
            SyncPlaceException { Problem: SyncProblem.LockedOut } => new SyncLine("LockedOut", SyncTone.Waits, SyncAct.None),
            SyncPlaceException { Problem: SyncProblem.Newer } => new SyncLine("Newer", SyncTone.Asks, SyncAct.Update),
            SyncPlaceException { Problem: SyncProblem.Behind } => new SyncLine("Working", SyncTone.Waits, SyncAct.None),
            SyncPlaceException { Problem: SyncProblem.Gone } => new SyncLine("Gone", SyncTone.Asks, SyncAct.PutCopyBack),
            SyncPlaceException => new SyncLine("Damaged", SyncTone.Waits, SyncAct.None),
            _ => Broke(),
        });

        /// <param name="status"><see cref="SyncLoop.Status"/>, which is null right after a start.</param>
        /// <param name="broke">Whether there's a <see cref="SyncLoop.Broke"/>.</param>
        /// <param name="online">Whether this computer has a network at all. Without one it isn't the server's fault.</param>
        public static SyncSentences About(SyncStatus? status, bool broke, bool online, DateTime now)
        {
            if (status is not { } s) return new SyncSentences(broke ? Broke() : new SyncLine("Starting", SyncTone.Waits, SyncAct.None));
            if (s.Stopped == SyncStop.Twin) return new SyncSentences(new SyncLine("Twin", SyncTone.Asks, SyncAct.Pair));
            if (s.Stopped == SyncStop.UsedUp) return new SyncSentences(new SyncLine("UsedUp", SyncTone.Asks, SyncAct.Pair, new SyncLine.Button("TurnOn"), new SyncLine.Button("EnterCode")));
            if (s.State == SyncState.Removed)
                return new SyncSentences(s.RemovedOn is not { } on ? new SyncLine("NotThisDevice", SyncTone.Asks, SyncAct.Pair) : s.RemovedBy is { } by ? new SyncLine("RemovedBy", SyncTone.Asks, SyncAct.Pair, by, on) : new SyncLine("Removed", SyncTone.Asks, SyncAct.Pair, on));

            var ways = s.Ways.OrderByDescending(w => w.State).ToArray(); int files = s.Ways.Select(w => w.FilesToSend).DefaultIfEmpty(0).Max();
            var lines = new List<SyncLine>();
            if (broke) lines.Add(Broke());
            if (s.Question is { } q) lines.Add(new SyncLine(q.Asks == SyncAsks.Joining ? "Joining" : "Backup", SyncTone.Asks, SyncAct.Decide));
            if (s.Vanished is { } v) lines.Add(v.By.Count > 0 ? new SyncLine("VanishedBy", SyncTone.Asks, SyncAct.Answer, v.Items, v.Of, string.Join(", ", v.By)) : new SyncLine("Vanished", SyncTone.Asks, SyncAct.Answer, v.Items, v.Of));
            foreach (string wrong in s.Wrong) lines.Add(new SyncLine("Wrong", SyncTone.Asks, SyncAct.Forget, wrong));
            // Whatever somebody has to decide comes first, and "Up to date" isn't the whole truth then.
            bool waits = false; foreach (var way in ways) if (way.State > SyncState.Working || lines.Count == 0) { var line = Of(way, s, online); if (lines.All(l => l.Key != line.Key)) lines.Add(line); waits |= line.Key == Start + "OfflineWaits"; }
            // Everything is here, but not all of it is shown yet, so nobody should think that this is how it looks elsewhere.
            bool open = s.ToShow > 0 && s.Question == null && lines[0].Key == Start + "UpToDate"; if (open) lines[0] = ToShow();
            SyncLine ToShow() => new SyncLine("ToShow", SyncTone.Waits, SyncAct.None, s.ToShow);

            // Only a folder. A file that's gone may be one that somebody deleted, and only a person can say so.
            if (ways.Any(w => w.State == SyncState.Emptied)) lines.Add(new SyncLine("FolderRefill", SyncTone.Fine, SyncAct.FillAgain));
            foreach (var d in s.Devices.Where(d => d.Apart || d.Damaged)) lines.Add(new SyncLine(d.Apart ? "CantRead" : "FilesDamaged", SyncTone.Asks, SyncAct.None, d.Name));

            if (s.Offers.Count > 0) lines.Add(new SyncLine("Offer", SyncTone.Asks, SyncAct.Offer, s.Offers[0].Device, s.Offers[0].Title));   // one after the other
            if (s.CopyEnds is { } ends) lines.Add(new SyncLine("CopyEnds", SyncTone.Asks, SyncAct.KeepCopy, ends));
            if (s.Code == SyncCodeState.NewOneWaits && s.CodeChanges is { } counts) lines.Add(new SyncLine("CodeWaits", SyncTone.Asks, SyncAct.StopCode, counts));
            if (s.Code == SyncCodeState.NotSaved) lines.Add(new SyncLine("CodeNotSaved", SyncTone.Asks, SyncAct.SaveCode));
            if (s.Code == SyncCodeState.Missing) lines.Add(new SyncLine("CodeMissing", SyncTone.Asks, SyncAct.NewCode));
            if (s.Code == SyncCodeState.NotThere) lines.Add(new SyncLine("CodeFileGone", SyncTone.Asks, SyncAct.None));
            if (s.Code == SyncCodeState.Fine && s.RenewsCode) lines.Add(new SyncLine("RenewCode", SyncTone.Asks, SyncAct.NewCode));
            foreach (var left in s.LeftOut) lines.Add(new SyncLine("LeftOut", SyncTone.Asks, SyncAct.Forget, left.Items, left.Device));
            // While there's a question, all of it waits for the answer, and the numbers stand beside that question.
            if (s.Question == null)
            {
                if (s.ToSend > 0 && !waits) lines.Add(new SyncLine("ToSend", SyncTone.Waits, SyncAct.None, s.ToSend));
                if (s.ToShow > 0 && !open) lines.Add(ToShow());
                if (files > 0) lines.Add(new SyncLine("FilesToSend", SyncTone.Waits, SyncAct.None, files));
                if (s.FilesToLoad > 0) lines.Add(new SyncLine("FilesToLoad", SyncTone.Waits, SyncAct.None, s.FilesToLoad));
            }
            foreach (var d in s.Devices.Where(d => !d.IsMe && !d.Leaving && d.Seen < now - Quiet).OrderBy(d => d.Seen)) lines.Add(new SyncLine("QuietDevice", SyncTone.Fine, SyncAct.None, d.Name, DateTime.SpecifyKind(d.Day!.Value, DateTimeKind.Local)));
            if (s.ListIsAt is { } at) lines.Add(new SyncLine("ListIsAt", SyncTone.Fine, SyncAct.None, at));
            lines.Add(s.Ways.Select(w => w.Last).Max() is { } last ? new SyncLine("Last", SyncTone.Fine, SyncAct.None, new DateTimeOffset(last, TimeSpan.Zero)) : new SyncLine("Never", SyncTone.Fine, SyncAct.None));
            if (s.Space is var (used, limit)) lines.Add(s.SpaceGrows is { } later ? new SyncLine("SpaceGrows", SyncTone.Fine, SyncAct.None, used, limit, later) : new SyncLine("Space", SyncTone.Fine, SyncAct.None, used, limit));
            return new SyncSentences(lines[0], lines.Skip(1).ToArray());
        }
        private static SyncLine Broke() => new SyncLine("Broke", SyncTone.Asks, SyncAct.None);

        private static SyncLine Of(SyncWayStatus way, SyncStatus s, bool online)
        {
            SyncLine Waits(string key, params object[] with) => new SyncLine(key, SyncTone.Waits, SyncAct.None, with);
            SyncLine Asks(string key, SyncAct act, params object[] with) => new SyncLine(key, SyncTone.Asks, act, with);
            bool folder = way.Way == SyncWay.Folder;
            return way.State switch
            {
                SyncState.UpToDate => new SyncLine("UpToDate", SyncTone.Fine, SyncAct.None),
                SyncState.Working => Waits("Working"),
                SyncState.Behind => s.HeldUntil is { } day ? Asks("CodeHolds", SyncAct.None, day) : Waits("FolderBehind"),
                SyncState.Emptied => Asks("FolderEmpty", SyncAct.TryAgain),
                SyncState.Unreachable => folder ? Waits("FolderAway") : online ? Waits("ServerAway") : s.ToSend > 0 ? Waits("OfflineWaits", s.ToSend) : Waits("Offline"),
                SyncState.LockedOut => Waits("LockedOut"),
                SyncState.TooMany => Waits("TooMany"),
                SyncState.Full => folder ? Asks("FolderFull", SyncAct.None) : s.ToSend == 0 && way.FilesToSend > 0 && s.Space is var (_, limit) ? Asks("FullFiles", SyncAct.None, limit)
                    : s.Space == null ? Waits("SyncFull") : Asks("Full", SyncAct.None),   // the server didn't make a copy at all, because it takes no new ones right now
                SyncState.Newer => s.NewerOn is { } name ? Asks("NewerOn", SyncAct.Update, name) : Asks("Newer", SyncAct.Update),
                SyncState.Gone => Asks("Gone", SyncAct.PutCopyBack),
                SyncState.Forked => s.Branches.Count > 0 ? Asks("Lists", SyncAct.ChooseList) : Asks("Forked", SyncAct.Pair),
                _ => Waits("Damaged"),
            };
        }
    }
}
