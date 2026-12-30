using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>What the sync window shows.</summary>
    public enum SyncPage
    {
        /// <summary>Nothing syncs. <see cref="SyncDesk.TurnOn"/>, or <see cref="Enter"/> for somebody who has a code.</summary>
        Off,
        /// <summary>The code for another device, <see cref="SyncDesk.Invitation"/>. There's none before it's made, and none once it was used or its time is up.</summary>
        Invite,
        /// <summary>"Add <see cref="SyncDesk.Guest"/>?"</summary>
        Guest,
        /// <summary>Somebody said yes to it, and it's on its way onto the list.</summary>
        Adding,
        /// <summary>The recovery code, <see cref="SyncDesk.Code"/>, which nobody can show a second time.</summary>
        Code,
        /// <summary>How it stands, and the devices.</summary>
        Status,
        /// <summary>Somebody types a code, from another device or a recovery code. It says itself which one it is.</summary>
        Enter,
        /// <summary>"Join <see cref="SyncDesk.Card"/>?"</summary>
        Card,
        /// <summary>The other device has to say yes.</summary>
        Asking,
        /// <summary><see cref="SyncStatus.Question"/></summary>
        Decide,
        /// <summary><see cref="SyncStatus.Vanished"/></summary>
        Vanished,
        /// <summary>"Lock out <see cref="SyncDesk.Leaving"/>?"</summary>
        Remove,
        /// <summary>A new recovery code, with the old one if somebody has it.</summary>
        NewCode,
        TurnOff,
        /// <summary>"Add <see cref="SyncDesk.Offered"/>?" Another device offers one that isn't here yet.</summary>
        Offered,
        /// <summary>"Are these your devices?" with <see cref="SyncDesk.Mine"/>, before the recovery code lets this one in. Only for a folder, where nobody else can tell an old list from the newest.</summary>
        Mine,
        /// <summary>Both device lists, <see cref="SyncStatus.Branches"/>. <see cref="SyncDesk.Choose"/> takes one.</summary>
        Lists,
    }

    /// <summary>
    /// Everything behind the sync window: which page comes next, and what the buttons do. It knows no controls and no words, so
    /// Windows, Linux and the phones have the same one, and tests can use it like a person.
    ///
    /// It belongs to the window's thread. Whatever takes time runs elsewhere, and <see cref="Changed"/> comes back here. The window
    /// calls <see cref="Look"/> when <see cref="SyncHost.Changed"/> says something, and <see cref="Tick"/> every 3 seconds.
    /// </summary>
    public sealed class SyncDesk : IDisposable
    {
        private sealed class ClosedException : Exception { }
        private sealed class SaysException : Exception { internal SaysException(SyncLine line, SyncPage? on = null) { Line = line; On = on; } internal SyncLine Line { get; } internal SyncPage? On { get; } }

        private readonly SyncHost _host; private readonly Func<Task<string?>> _backup; private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private SyncCode? _typed, _old, _fresh; private bool _polls, _asks, _tried;

        /// <param name="device">What the others will call this device, unless somebody writes something else.</param>
        /// <param name="link">The page that a phone's camera opens, such as <c>https://killendar.net/join</c>.</param>
        /// <param name="backup">Makes a backup before anything of other devices is let in here. Null if that worked, or why it didn't.</param>
        public SyncDesk(SyncHost host, string device, string link, Func<Task<string?>> backup) { _host = host; Device = device; Link = link; _backup = backup; Begin(); }
        public string Link { get; }
        public string Device { get; set; }
        /// <summary>The folder that somebody has chosen for turning sync on, for a code or for what's <see cref="Offered"/>. Null for the server.</summary>
        public string? Folder { get; set; }
        /// <summary>Whether this app can sync through a folder at all.</summary>
        public bool TakesFolders => _host.Means.Folders != null;

        // ---- what's to be seen ----

        /// <summary>Every <see cref="Message"/> that isn't one of <see cref="SyncSentences.Keys"/>, and how many things go into its text.</summary>
        public static IReadOnlyDictionary<string, int> Keys { get; } = new (string Key, int With)[]
        {
            ("Closed", 0), ("NoBackup", 1), ("NeedsName", 0), ("NotACode", 0), ("CodeOver", 0), ("NothingThere", 0), ("WrongCode", 0), ("CodeLater", 1), ("SaidNo", 0), ("TimeUp", 0), ("Added", 1), ("NotAdded", 0), ("NewCodeCounts", 0), ("Offered", 2), ("OfferOver", 0),
            ("FolderHasFile", 0), ("FolderNothing", 0), ("NewCodeFolder", 0),
        }.ToDictionary(k => SyncSentences.Start + k.Key, k => k.With, StringComparer.Ordinal);

        public event Action? Changed;
        public SyncPage Page { get; private set; }
        /// <summary>What came out of what somebody did just now, or why it didn't work.</summary>
        public SyncLine? Message { get; private set; }
        /// <summary>Something is being done, so no button works except the one that closes the window.</summary>
        public bool IsBusy { get; private set; }
        public SyncSentences Sentences => _host.Say();
        public SyncStatus? Status => _host.Loop?.Status;
        public SyncInvitation? Invitation { get; private set; }
        /// <summary>Until when the code can be used, on this computer's clock.</summary>
        public DateTime? Until => Invitation?.Until.ToLocalTime();
        public string? Guest => _guest?.Name;
        private SyncGuest? _guest;
        public SyncCard? Card { get; private set; }
        /// <summary>The names on the device list that a recovery code has found in a folder.</summary>
        public IReadOnlyList<string> Mine { get; private set; } = Array.Empty<string>();
        /// <summary>The folder that this one syncs through. Null for the server, and when it doesn't sync.</summary>
        public string? SyncsIn => _host.Loop?.Folder;
        public SyncDevice? Leaving { get; private set; }
        /// <summary>Devices of this person's other calendars or notepads, which can be asked without a code. For the page with the code.</summary>
        public IReadOnlyList<SyncKnown> Known { get; private set; } = Array.Empty<SyncKnown>();
        public SyncOffer? Offered { get; private set; }
        /// <summary>The open calendar's or notepad's name. After a yes it's another one than before.</summary>
        public string Title => _host.What?.Title ?? "";
        /// <summary>It came to this device here and just now, with a yes to what was <see cref="Offered"/>. So nobody can have given it a password yet, and the page says so.</summary>
        public bool IsNew { get; private set; }
        /// <summary>
        /// Makes a new, empty calendar or notepad with this name and opens it here, for one that somebody says yes to. False if
        /// that didn't work, and the app has said why. Without it, <see cref="SyncMeans.TakesOffers"/> has to be off.
        /// </summary>
        public Func<string, Task<bool>>? NewFile { get; set; }
        /// <summary>The recovery code that has to be saved now.</summary>
        public SyncCode? Code => _fresh ?? (Status?.NewCode is { } place ? _host.Tried(place) : _host.Unsaved);
        /// <summary>Whether it's one that replaces another. That one doesn't count before <see cref="Saved"/>.</summary>
        public bool IsNewCode => _fresh != null && !_tried;
        /// <summary>The same, but <see cref="Saved"/> didn't come back with an answer. So it may count already, and whoever doesn't keep it may have none.</summary>
        public bool MayCount => _fresh != null && _tried;
        /// <summary>Whether devices and the recovery code can be changed here and now.</summary>
        public bool CanChange => _host.Loop is { Removed: false } && Status is { ListIsAt: null, Question: null, Stopped: SyncStop.None } s && s.Branches.Count == 0;
        /// <summary>What goes into the picture for a phone's camera. A browser never sends what stands behind the # to a website.</summary>
        public string LinkOf(SyncCode code) => code.Kind == SyncCodeKind.Pairing ? Link + "#" + code : code.ToString();

        // ---- which page ----

        /// <summary>Sync has stopped on all of these devices, or will, so one of them starts it again and the others come to that one. The page for that has both buttons.</summary>
        private bool StartsOver => Status?.Stopped == SyncStop.UsedUp;
        private void Begin() => Page = _host.IsJoining ? SyncPage.Asking : _host.Loop == null || StartsOver ? SyncPage.Off : Code != null ? SyncPage.Code : SyncPage.Status;
        private void To(SyncPage page, SyncLine? message = null) { Page = page; Message = message; if (page != SyncPage.Invite && page != SyncPage.Guest && page != SyncPage.Adding) { _guest = null; Invitation = null; } Changed?.Invoke(); }
        /// <summary>After another device has joined, or nobody has. At the setup, the recovery code comes next.</summary>
        private SyncPage After => StartsOver ? SyncPage.Off : Code != null ? SyncPage.Code : _host.Loop != null ? SyncPage.Status : SyncPage.Off;
        private static SyncLine Fine(string key, params object[] with) => new SyncLine(key, SyncTone.Fine, SyncAct.None, with);
        private static SyncLine Asks(string key, params object[] with) => new SyncLine(key, SyncTone.Asks, SyncAct.None, with);

        /// <summary>Something has happened elsewhere, see <see cref="SyncHost.Changed"/>.</summary>
        public void Look()
        {
            if (IsBusy) return;   // it looks again when that's done
            var loop = _host.Loop;
            switch (Page)
            {
                case SyncPage.Asking when _host.Answer == SyncAnswer.Yes && loop != null: _asks = true; To(SyncPage.Status); return;
                case SyncPage.Asking when _host.Answer is SyncAnswer.No or SyncAnswer.TimeUp && !_host.IsJoining: To(SyncPage.Enter, Asks(_host.Answer == SyncAnswer.No ? "SaidNo" : "TimeUp")); return;
                case SyncPage.Adding when _guest is { } guest && Status?.Devices.Any(d => d.Id.Equals(guest.Id)) == true: To(After, Fine("Added", guest.Name)); return;
                case SyncPage.Off when loop != null && !StartsOver: To(After); return;
                case SyncPage.Lists when loop != null && Status is { } s && s.Branches.Count == 0: To(SyncPage.Status); return;   // another device's answer has come in
                case SyncPage.Status or SyncPage.Remove or SyncPage.NewCode or SyncPage.Decide or SyncPage.Vanished or SyncPage.Offered or SyncPage.Lists when StartsOver: To(SyncPage.Off); return;
                case SyncPage.Status when _asks && Status?.Question != null: _asks = false; To(SyncPage.Decide); return;
                case SyncPage.Decide when loop != null && Status?.Question == null: case SyncPage.Vanished when loop != null && Status?.Vanished == null: To(SyncPage.Status); return;
                case SyncPage.Offered when Status is { } now && now.Offers.All(o => !o.Id.Equals(Offered!.Id)): To(SyncPage.Status, Asks("OfferOver")); return;
                case SyncPage.Status when loop == null && _host.Problem is SyncSecretsException: To(SyncPage.Off); return;   // the way in with a code is there
                case SyncPage.Status or SyncPage.Remove or SyncPage.NewCode or SyncPage.TurnOff or SyncPage.Decide or SyncPage.Vanished or SyncPage.Offered or SyncPage.Lists when loop == null && _host.IsOff: To(SyncPage.Off); return;
            }
            Changed?.Invoke();
        }

        /// <summary>Every 3 seconds. It asks whether somebody has used the code.</summary>
        public async Task Tick()
        {
            if (_polls || IsBusy) return;
            if (Page == SyncPage.Adding && Invitation is { } used && _host.Now() > used.Until + TimeSpan.FromMinutes(1)) { _guest = null; Invitation = null; To(SyncPage.Invite, Asks("NotAdded")); return; }
            if (Page != SyncPage.Invite || Invitation is not { } mine || _host.Loop is not { } loop) return;
            _polls = true;
            try
            {
                SyncGuest? guest = null; SyncLine? trouble = null;
                try { guest = await Away(() => loop.Guest(mine, _stop.Token)); } catch (SyncPlaceException ex) { trouble = LineOf(ex); } catch (OperationCanceledException) { return; }
                if (Page != SyncPage.Invite || Invitation != mine || IsBusy) return;
                if (guest != null) { _guest = guest; To(SyncPage.Guest); }
                else if (_host.Now() >= mine.Until) { Invitation = null; To(SyncPage.Invite, Asks("CodeOver")); }
                else if (trouble?.Key != Message?.Key) { Message = trouble; Changed?.Invoke(); }
            }
            finally { _polls = false; }
        }

        /// <summary>What the button beside a sentence does.</summary>
        /// <returns>False for what only the app can do, such as getting an update.</returns>
        public bool Act(SyncAct act)
        {
            switch (act)
            {
                case SyncAct.Decide: To(SyncPage.Decide); break;
                case SyncAct.Answer: To(SyncPage.Vanished); break;
                case SyncAct.Pair: Folder ??= SyncsIn; To(SyncPage.Enter); break;
                case SyncAct.Offer: if (Status?.Offers.FirstOrDefault() is { } offer) { Offered = offer; Folder = offer.Way == SyncWay.Folder ? _host.Loop?.Folder : null; To(SyncPage.Offered); } break;
                case SyncAct.SaveCode: To(Code != null ? SyncPage.Code : SyncPage.NewCode); break;
                case SyncAct.NewCode: To(SyncPage.NewCode); break;
                case SyncAct.StopCode: _ = Do(async (loop, stop) => await loop.StopCode(stop)); break;
                case SyncAct.KeepCopy: _ = Do(async (loop, stop) => await loop.KeepCopy(stop)); break;
                case SyncAct.PutCopyBack: _ = Do(async (loop, stop) => await loop.PutCopyBack(stop)); break;
                case SyncAct.Forget: _ = Do(async (loop, stop) => await loop.ForgetLeftOut(stop)); break;
                case SyncAct.TryAgain: _host.TryAgain(); break;
                case SyncAct.ChooseList: To(SyncPage.Lists); break;
                case SyncAct.FillAgain: _ = Do(async (loop, stop) => { await Away(() => loop.FillAgain(stop)); return true; }); break;
                default: return false;
            }
            return true;
        }

        /// <summary>Goes to a page that only asks something.</summary>
        public void Open(SyncPage page) => To(page);
        public void Remove(SyncDevice device) { Leaving = device; To(SyncPage.Remove); }

        /// <summary>Back to where this page came from, and nothing is done.</summary>
        public void Back()
        {
            if (IsBusy) return;
            Hide(); _typed = _old = null;
            if (Page == SyncPage.Asking) { _ = Do(async stop => { await Away(() => _host.StopJoining(stop)); To(After); }); return; }
            if (Page == SyncPage.Code) { _fresh = null; To(_host.Loop != null ? SyncPage.Status : SyncPage.Off); return; }
            To(Page is SyncPage.Card or SyncPage.Mine ? SyncPage.Enter : After);
        }
        /// <summary>
        /// Nobody sees the code anymore, so it shall not work anymore either. If the app locks itself meanwhile, the file closes
        /// before the window does, and the loop's own connection ends with it. The server takes this without both of them.
        /// </summary>
        private void Hide()
        {
            if (IsBusy || Page is not (SyncPage.Invite or SyncPage.Guest) || Invitation is not { } old) return;
            var loop = _host.Loop; bool onServer = _onServer;
            _ = Quietly(async () =>
            {
                try { if (loop != null) { await loop.Close(old, CancellationToken.None).ConfigureAwait(false); return; } } catch (Exception ex) when (onServer && IsAway(ex)) { }
                if (!onServer) return;
                var boxes = _host.Means.Boxes(SyncWay.Server);
                try { await SyncLoop.Close(boxes, old, CancellationToken.None).ConfigureAwait(false); } finally { (boxes as IDisposable)?.Dispose(); }
            });
        }
        private static bool IsAway(Exception ex) => ex is SyncPlaceException or OperationCanceledException or ObjectDisposedException;
        private async Task Quietly(Func<Task> work) { try { await _host.Away(work).ConfigureAwait(false); } catch (Exception ex) when (IsAway(ex)) { } }
        /// <summary>Whether the code that's shown is on the server, and not only in a folder.</summary>
        private bool _onServer;

        // ---- turning it on, and other devices ----

        public Task TurnOn() => Do(async stop =>
        {
            Named(); var what = Opened; Apart(what); await Backup();
            var code = await Away(() => SyncLoop.TurnOn(what.App, _host.Means.Secrets, what.File, Device.Trim(), Folder, stop)) ?? throw new ClosedException();
            _host.Keep(what.File, code); _host.Restart(); To(SyncPage.Invite); await Invite(await Running(stop), stop);
        });

        /// <summary>Shows a code, also a new one after the first one's time is up.</summary>
        public Task Invite() => Do(async stop => { To(SyncPage.Invite); await Invite(await Running(stop), stop); });
        private async Task Invite(SyncLoop loop, CancellationToken stop) { string title = Opened.Title; int? items = Opened.Items?.Invoke(); Invitation = null; _onServer = loop.Uses(SyncWay.Server); Known = await Away(() => loop.Known(stop)) ?? throw new ClosedException(); Invitation = await Away(() => loop.Invite(title, stop, items)) ?? throw new ClosedException(); }

        public Task LetIn() => Do(async (loop, stop) => { await Backup(); if (!await Away(() => loop.LetIn(Invitation!, _guest!, stop))) return false; To(SyncPage.Adding); return true; });
        public Task SayNo() => Do(async (loop, stop) => { var old = Invitation!; _guest = null; Invitation = null; To(SyncPage.Invite); await Away(async () => { await loop.Close(old, stop); return 0; }); return true; });

        // ---- one more calendar or notepad for a device that is paired already ----

        /// <summary>Asks one of the <see cref="Known"/> devices. No code is needed, so the one that's shown is worth nothing anymore.</summary>
        public Task Offer(SyncKnown device) { Hide(); return Do(async (loop, stop) => { await Backup(); if (!await Away(() => loop.Offer(device, stop))) return false; To(After, Fine("Offered", device.Name, device.From)); return true; }); }

        /// <summary>Yes to what's <see cref="Offered"/>. It gets a new file here, which is open afterwards.</summary>
        public Task Take() => Do(async stop =>
        {
            var offer = Offered!; string? folder = offer.Way == SyncWay.Folder ? Folder : null; if (offer.Way == SyncWay.Folder && folder == null) return;   // the page has a place for it, and its button waits for that
            if (folder != null) Apart(Opened);
            if (NewFile == null || !await NewFile(offer.Title)) return;
            var what = Opened; if (!await Away(() => SyncLoop.Take(what.App, _host.Means.Secrets, what.File, offer, _host.IsThere, stop, folder))) throw new ClosedException();
            _host.Restart(); await Running(stop); _asks = IsNew = true; To(SyncPage.Status);
        });
        public Task Refuse() => Do(async (loop, stop) => { if (!await Away(() => loop.Refuse(Offered!, stop))) return false; To(SyncPage.Status); return true; });

        /// <summary>Somebody has written down, printed or stored the code that's shown.</summary>
        public Task Saved() => Do(async (loop, stop) =>
        {
            if (_fresh is not { } fresh) { if (!await Away(() => loop.SavedCode(stop))) return false; _host.Forget(); To(SyncPage.Status); return true; }
            // It can count without anybody here hearing so. Then the status says it later, and this is the only place that still has the code.
            string file = Opened.File; SyncNewCode? said = null; try { said = await Away(() => loop.UseCode(fresh, _old, stop)); } finally { if (said == null) { _tried = true; _host.Try(file, fresh); loop.Hurry(); } }
            if (said == null) return false;
            _old = _fresh = null; if (said == SyncNewCode.WrongOld) throw new SaysException(Asks("WrongCode"), SyncPage.NewCode);
            _host.Forget(); To(SyncPage.Status, said != SyncNewCode.Counts ? null : loop.Folder != null ? Asks("NewCodeFolder") : Fine("NewCodeCounts")); return true;
        });

        /// <summary>Shows a new recovery code. It counts once somebody says <see cref="Saved"/>.</summary>
        /// <param name="old">The one that counts now, or nothing. Then the new one waits for 7 days.</param>
        public void MakeCode(string old)
        {
            SyncCode? code = null; if (old.Trim().Length > 0 && (code = Read(old)) is not { Kind: SyncCodeKind.Recovery }) { To(SyncPage.NewCode, Asks("NotACode")); return; }
            _old = code; _fresh = SyncCode.Make(SyncCodeKind.Recovery); _tried = false; To(SyncPage.Code);
        }

        // ---- coming in with a code ----

        /// <summary>Also takes the whole link.</summary>
        internal static SyncCode? Read(string text) => SyncCode.Read(text.Substring(text.LastIndexOf('#') + 1));

        public Task Enter(string text) => Do(async stop =>
        {
            Named(); var code = Read(text) ?? throw new SaysException(Asks("NotACode")); var what = Opened; Apart(what);
            // In a folder, what belongs to a code can still be on its way, so nobody can say that it was used already.
            if (code.Kind == SyncCodeKind.Pairing) { Card = await Boxes(b => SyncJoin.Look(code, b, stop)) ?? throw new SaysException(Asks(Folder == null ? "CodeOver" : "FolderNothing")); _typed = code; To(SyncPage.Card); return; }
            await Recover(what, code, null, stop);
        });

        /// <summary>Yes, these are the <see cref="Mine"/>. If the folder has other names by now, they're asked about once more.</summary>
        public Task JoinMine() => Do(stop => Recover(Opened, _typed!, Mine, stop));

        private async Task Recover(SyncOpened what, SyncCode code, IReadOnlyList<string>? yes, CancellationToken stop)
        {
            string? folder = Folder; IReadOnlyList<string> seen = Array.Empty<string>();
            var (said, from) = await Boxes(b => SyncLoop.Recover(what.App, _host.Means.Secrets, what.File, Device.Trim(), code, b, door => _host.Means.WaysIn(folder)(door).First(w => w.Way == b.Way), _host.IsThere, stop, names => { seen = names; return Task.FromResult(yes != null && yes.SequenceEqual(names)); }, folder));
            switch (said)
            {
                case SyncRecovered.Closed: throw new ClosedException();
                case SyncRecovered.NotTheirs: Mine = seen; _typed = code; To(SyncPage.Mine); return;
                case SyncRecovered.Unclear: throw new SaysException(Asks("Lists"));   // one of the other devices has the button for it
                case SyncRecovered.NotThere: throw new SaysException(Asks(folder == null ? "NothingThere" : "FolderNothing"));
                case SyncRecovered.Replaced: throw new SaysException(Asks("WrongCode"));
                case SyncRecovered.Waits: throw new SaysException(from is { } day ? Asks("CodeLater", day) : Asks("WrongCode"));
            }
            _typed = null; _host.Restart(); await Running(stop); _asks = true; To(SyncPage.Status);
        }

        /// <summary>Yes to the <see cref="Card"/>. The other device asks its person now.</summary>
        public Task Join() => Do(async stop =>
        {
            var what = Opened; var code = _typed!; string? folder = Folder;
            // Without a connection right now, the host says it once more.
            try { if (await Boxes(b => SyncJoin.Ask(what.App, _host.Means.Secrets, what.File, Device.Trim(), code, b, _host.Now, stop, folder)) == null) throw new ClosedException(); } catch (SyncPlaceException) { }
            _typed = null; _host.Asks(); To(SyncPage.Asking);
        });

        private async Task<T> Boxes<T>(Func<ISyncPlace, Task<T>> work)
        {
            var boxes = _host.Means.BoxesIn(Folder);
            try { return await Away(() => work(boxes)); } finally { (boxes as IDisposable)?.Dispose(); }
        }

        // ---- answers ----

        public Task Decide(SyncChoice choice) => Do(async (loop, stop) => { await Backup(); if (!await Away(() => loop.Go(choice, stop))) return false; To(SyncPage.Status); return true; });
        public Task Answer(bool yes) => Do(async (loop, stop) => { if (Status?.Vanished is { } asked && !await Away(() => loop.Answer(asked, yes, stop))) return false; To(SyncPage.Status); return true; });
        /// <summary>The folder that this one syncs through is somewhere else now, such as under another drive letter. An empty one is asked about before anything goes there.</summary>
        public Task Move(string folder) => Do(async stop => { Apart(Opened, folder); var loop = await Running(stop); await Away(() => loop.Move(folder, stop)); _host.Restart(); await Running(stop); });
        /// <summary>That device list is right, and the other one counts for nothing.</summary>
        public Task Choose(SyncBranch branch) => Do(async (loop, stop) => { if (!await Away(() => loop.Choose(branch.Number, stop)) && Status is not { Branches.Count: 0 }) return false; To(SyncPage.Status); return true; });
        public Task Remove() => Do(async (loop, stop) => { if (!await Away(() => loop.Remove(Leaving!.Id, stop))) return false; To(SyncPage.Status); return true; });

        /// <summary>Sync goes off on this device, and everything stays as it is here.</summary>
        /// <param name="copy">The copy on the server goes too: at once with the recovery code, and after 7 days without it.</param>
        public Task TurnOff(bool copy = false, string code = "") => Do(async stop =>
        {
            var loop = await Running(stop); SyncCode? paper = null;
            if (copy)
            {
                if (code.Trim().Length > 0 && (paper = Read(code)) is not { Kind: SyncCodeKind.Recovery }) throw new SaysException(Asks("NotACode"));
                try { if (!await Away(() => loop.EndCopy(paper, stop))) throw new ClosedException(); } catch (SyncPlaceException ex) when (paper != null && ex.Problem == SyncProblem.LockedOut) { throw new SaysException(Asks("WrongCode")); }
            }
            if (!await Away(() => loop.TurnOff(stop))) throw new ClosedException();
            _host.Forget(); _host.Restart(); To(SyncPage.Off);
        });

        // ---- how anything is done ----

        private SyncOpened Opened => _host.What ?? throw new ClosedException();
        private void Named() { if (!SyncList.IsName(Device)) throw new SaysException(Asks("NeedsName")); }
        /// <summary>The folder mustn't be one that this file lies in.</summary>
        private void Apart(SyncOpened what) => Apart(what, Folder);
        private static void Apart(SyncOpened what, string? folder) { if (folder != null && SyncDisk.Holds(folder, what.File)) throw new SaysException(Asks("FolderHasFile")); }
        private async Task Backup() { if (await _backup() is { } why) throw new SaysException(Asks("NoBackup", why)); }
        private Task<T> Away<T>(Func<Task<T>> work) { var said = new TaskCompletionSource<T>(); return Get(); async Task<T> Get() { await _host.Away(async () => { try { said.TrySetResult(await work().ConfigureAwait(false)); } catch (Exception ex) { said.TrySetException(ex); } }); return await said.Task; } }
        private Task Away(Func<Task> work) => Away(async () => { await work().ConfigureAwait(false); return 0; });
        private async Task<SyncLoop> Running(CancellationToken stop)
        {
            while (true)
            {
                if (_host.Loop is { } loop) return loop;
                _ = Opened; if (_host.Problem is { } problem) throw problem; if (_host.IsOff) throw new ClosedException();
                await _host.Pause(TimeSpan.FromSeconds(0.1), stop);
            }
        }
        /// <summary>Something that the loop does, and then it goes on with it at once. The status knows about it before that, or the page would ask again until the server has answered.</summary>
        private Task Do(Func<SyncLoop, CancellationToken, Task<bool>> work) => Do(async stop => { var loop = await Running(stop); if (!await work(loop, stop) || !await Away(() => loop.Refresh(stop))) throw new ClosedException(); loop.Hurry(); });
        private async Task Do(Func<CancellationToken, Task> work)
        {
            if (IsBusy) return;
            IsBusy = true; Message = null; Changed?.Invoke(); SyncLine? message = null; bool was = false;
            _host.Means.AskAgain();   // somebody pressed a button, so a key ring that they refused before may ask once more
            try { await work(_stop.Token); was = true; }
            catch (SaysException says) { message = says.Line; if (says.On is { } on) Page = on; }
            catch (ClosedException) { message = Asks("Closed"); }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
            // Another question came up meanwhile, and it has to be answered first.
            catch (InvalidOperationException) when (_host.Loop != null) { Page = SyncPage.Status; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { message = LineOf(ex); }
            finally { IsBusy = false; }
            if (!was) Message = message;
            Look();
        }
        private SyncLine LineOf(Exception ex) => SyncSentences.About(ex, _host.IsOnline(), (Page is SyncPage.Off or SyncPage.Enter or SyncPage.Card or SyncPage.Mine or SyncPage.Offered || _host.Loop == null ? Folder : SyncsIn) != null).Headline;

        /// <summary>The window closes. A code that's shown is worth nothing from then on, and a recovery code that nobody has saved can be shown again.</summary>
        public void Dispose() { Hide(); _stop.Cancel(); }
    }
}
