using System.Collections.Concurrent;
using System.Diagnostics;
using KillerFamily.Sync;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>The loop runs by itself for the notepad that is open, and the app only hears what arrived.</summary>
    [Collection(nameof(NoteStore))]   // one notepad is open at a time
    public sealed class NoteSyncTests : IDisposable
    {
        private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "kn-running-" + Guid.NewGuid().ToString("N"))).FullName;
        private readonly BlockingCollection<Action> _todo = [];   // the window's thread, which is the test's
        private readonly NoteSync _sync;
        private readonly List<SyncResult> _arrived = [];
        private IReadOnlyCollection<long> _busy = [];
        private Action<SyncResult> _show = _ => { };
        private int _passes, _began;
        private OtherDevice? _other;
        private SecondDevice? _second;

        /// <summary>The thread belongs to a window. Only for the length of a test, because xunit would wait on it for good.</summary>
        private sealed class Window : SynchronizationContext, IDisposable
        {
            private readonly SynchronizationContext? _before = Current;
            private readonly BlockingCollection<Action> _todo;
            internal Window(BlockingCollection<Action> todo) { _todo = todo; SetSynchronizationContext(this); }
            public override void Post(SendOrPostCallback work, object? state) => _todo.Add(() => work(state));
            public void Dispose() => SetSynchronizationContext(_before);
        }

        public NoteSyncTests()
        {
            NoteStore.DbDirOverride = _folder;
            NoteStore.Open();
            _sync = new NoteSync((work, stop) =>
            {
                var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _todo.Add(() => { try { if (stop.IsCancellationRequested) done.SetCanceled(); else done.SetResult(work()); } catch (Exception ex) { done.SetException(ex); } }, CancellationToken.None);
                return done.Task;
            })
            {
                Busy = () => _busy,
                Show = r => { _arrived.Add(r); _show(r); },
                Began = () => _began++,
                Made = host =>
                {
                    SecondDevice.Fast(host);
                    host.Opening += loop => loop.Tried = _ => Interlocked.Increment(ref _passes);
                },
            };
        }

        public void Dispose()
        {
            NoteStore.Close();
            _sync.End();
            Until(() => _sync.HasEnded, "the end");
            _other?.Dispose();
            _second?.Dispose();
            EngineHost.SyncMeans = null;
            NoteStore.DbDirOverride = null;
            Directory.Delete(_folder, recursive: true);
        }

        /// <summary>Does what comes for the window's thread until something is so.</summary>
        private void Until(Func<bool> so, string what)
        {
            var since = Stopwatch.StartNew();
            while (!so())
            {
                if (since.Elapsed > TimeSpan.FromSeconds(15)) throw new TimeoutException($"Waited 15 seconds for {what}. {_sync.Says?.Headline.Key} {_second?.Desk.Page} {_second?.Desk.Message?.Key} {_second?.Host.Say().Headline.Key} {_sync.Problem}");
                if (_todo.TryTake(out var work, 10)) work();
            }
        }
        private void Work(TimeSpan time) { var since = Stopwatch.StartNew(); Until(() => since.Elapsed > time, "nothing"); }

        private static byte[] Rich(string text) => NotePackage.Write(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run(text))));
        private static void Type(long id, string title, string text) => NoteStore.SaveEditorState(id, title, Rich(text), text, [], []);
        private static long Make(string title, string text) { long id = NoteStore.Create(title); Type(id, title, text); return id; }
        private static string Text(long id) => NoteStore.LoadPlain(id).Trim();

        /// <summary>The notepad is in sync with another device, and everything in it is on the server.</summary>
        private OtherDevice Begin()
        {
            _other = new OtherDevice();
            _sync.Start();
            int notes = NoteStore.List<NoteRecord>().Count;
            Until(() => _other.Notes.Count == notes && Status?.State == SyncState.UpToDate, "the first pass");
            _arrived.Clear();
            return _other;
        }
        private SyncStatus? Status => _sync.Loop?.Status;

        [Fact]
        public void ANotepadWithoutSyncStaysAsItIs()
        {
            Make("Rack", "cables");
            NoteStore.Close();
            byte[] before = File.ReadAllBytes(NoteStore.DbPath);
            NoteStore.Open();
            _sync.Start();   // as in every app where nobody can turn it on yet
            Assert.Null(_sync.Host);
            Assert.Null(_sync.Says);

            bool asked = false;
            EngineHost.SyncMeans = new SyncMeans(new PretendDevices.Secrets(), _ => { asked = true; return []; }, _ => { asked = true; throw new NotSupportedException(); });
            _sync.Start();
            Until(() => _sync.HasEnded && _sync.Host is { IsOff: true }, "the look at it");
            Assert.True(_sync.Host?.IsOpen);
            Assert.Null(_sync.Loop);
            Assert.Null(_sync.Says);
            Assert.False(asked);
            Assert.False(NoteStore.HasSyncIds);
            Assert.Equal(0, _began);
            NoteStore.Close();
            Assert.Equal(before, File.ReadAllBytes(NoteStore.DbPath));
        }

        [Fact]
        public void ANotepadNobodyCanWriteIntoIsLeftAlone()
        {
            EngineHost.SyncMeans = new SyncMeans(new PretendDevices.Secrets(), _ => [], _ => throw new NotSupportedException());
            typeof(NoteStore).GetProperty(nameof(NoteStore.IsReadOnly))!.SetValue(null, true);   // only a network drive does that
            _sync.Start();
            Assert.Null(_sync.Host);
            NoteStore.Open();
            _sync.Start();
            Assert.True(_sync.Host?.IsOpen);
        }

        [Fact]
        public void TheAppHearsOfManyChangesOnceAndOnItsOwnThread()
        {
            Begin();
            Work(TimeSpan.FromMilliseconds(200));
            int here = Environment.CurrentManagedThreadId, inTheHost = 0, said = 0, elsewhere = 0;
            _sync.Host!.Changed += () => Interlocked.Increment(ref inTheHost);
            _sync.Changed += () => { said++; if (Environment.CurrentManagedThreadId != here) elsewhere++; };
            NoteStore.Close();
            for (int i = 0; i < 20; i++) _sync.End();
            Assert.Equal(0, said);   // never at once
            Until(() => said > 0 && _sync.HasEnded, "a word of it");
            Work(TimeSpan.FromMilliseconds(100));
            Assert.InRange(inTheHost, 20, int.MaxValue);
            Assert.InRange(said, 1, 3);
            Assert.Equal(0, elsewhere);
        }

        // ---- Turning it on, and a second device ----

        /// <summary>Somebody has the sync window open here.</summary>
        private SyncDesk Sit()
        {
            var desk = new SyncDesk(_sync.Host ?? throw new InvalidOperationException("There is no sync here."), "Kitchen-PC", "https://killernotes.net/join", () => Task.FromResult(_noBackup));
            _sync.Changed += desk.Look;
            return desk;
        }
        private string? _noBackup;

        /// <summary>A notepad that has never synced, and somebody with another device.</summary>
        private (SyncDesk Desk, SecondDevice Second) NewHere()
        {
            _second = new SecondDevice();
            EngineHost.SyncMeans = _second.Here;
            _sync.Start();
            Until(() => _sync.Host is { IsOff: true } && _second.Host.IsOff, "both to see that nothing syncs");
            return (Sit(), _second);
        }

        /// <summary>One shows a code, the other one comes in with it, and the first one says yes.</summary>
        private void Pair(SyncDesk by, SyncDesk joins)
        {
            Until(() => by is { Page: SyncPage.Invite, Invitation: not null, IsBusy: false }, "the code");
            joins.Open(SyncPage.Enter);
            joins.Enter(by.LinkOf(by.Invitation!.Code));
            Until(() => joins is { Page: SyncPage.Card, IsBusy: false }, "who it is");
            joins.Join();
            Until(() => { by.Tick(); return by is { Page: SyncPage.Guest, IsBusy: false }; }, "the question");
            by.LetIn();
            Until(() => { by.Tick(); joins.Tick(); return by.Page == SyncPage.Code && joins.Page is SyncPage.Status or SyncPage.Decide; }, "the yes");
        }

        [Fact]
        public void SomebodyTurnsItOnAndLetsAnotherDeviceIn()
        {
            long id = Make("Rack", "cables");
            using var window = new Window(_todo);
            var (desk, second) = NewHere();
            Assert.Null(NoteStore.StampNow(id));
            desk.TurnOn();
            Until(() => desk.Page == SyncPage.Invite, "the invitation");
            Assert.Equal(1, _began);   // the open note needs its stamp from here on
            Assert.NotNull(NoteStore.StampNow(id));
            Until(() => _sync.Says != null, "something to say");

            Pair(desk, second.Desk);
            Assert.Equal("Kitchen-PC", desk.Status?.Devices.First(d => d.IsMe).Name);
            Until(() => second.Notes.SequenceEqual(["Rack: cables"]), "the note there");
            Type(id, "Rack", "new cables");
            Until(() => second.Notes.SequenceEqual(["Rack: new cables"]), "the new text there");
            var songs = second.Add("Songs", "one");
            Until(() => NoteStore.List<NoteRecord>().Any(n => n.Title == "Songs"), "the other's note here");
            Assert.Equal(1, _began);

            desk.Saved();
            Until(() => desk is { Page: SyncPage.Status, IsBusy: false }, "the saved code");
            desk.TurnOff();
            Until(() => desk is { Page: SyncPage.Off, IsBusy: false } && _sync.HasEnded, "the end");
            Assert.Null(_sync.Says);
            second.Write(songs, "Songs", "two");
            Type(id, "Rack", "only here");
            Work(TimeSpan.FromMilliseconds(800));
            Assert.Equal(["Rack: new cables", "Songs: two"], second.Notes);
            Assert.Equal(["one", "only here"], NoteStore.List<NoteRecord>().Select(n => Text(n.Id)).OrderBy(t => t, StringComparer.Ordinal));
        }

        /// <summary>"Join Kitchen-PC?" names the notepad and how many notes somebody would count in it, also right after sync was
        /// turned on, when the loop has hardly looked at any.</summary>
        [Fact]
        public void TheOtherDeviceIsToldHowManyNotesItWouldGet()
        {
            for (int i = 0; i < 60; i++) Make("Note " + i, "text");
            NoteStore.Trash(Make("Old", "gone"));
            Make("", "without a title");
            NoteStore.Create("");   // as a new notepad opens with one, and that one stays here
            using var window = new Window(_todo);
            var (desk, second) = NewHere();
            desk.TurnOn();
            Until(() => desk is { Page: SyncPage.Invite, Invitation: not null, IsBusy: false }, "the code");
            second.Desk.Open(SyncPage.Enter);
            second.Desk.Enter(desk.LinkOf(desk.Invitation!.Code));
            Until(() => second.Desk is { Page: SyncPage.Card, IsBusy: false }, "who it is");
            Assert.Equal((Path.GetFileNameWithoutExtension(NoteStore.ActiveDbFile), 61), (second.Desk.Card!.Name, second.Desk.Card.Items));
        }

        [Fact]
        public void ANotepadWithItsOwnNotesComesInAfterAQuestion()
        {
            long id = Make("Rack", "cables");
            using var window = new Window(_todo);
            var (desk, second) = NewHere();
            second.Add("Songs", "one");
            second.Desk.TurnOn();
            Pair(second.Desk, desk);
            Until(() => desk.Page == SyncPage.Decide, "the question");
            Assert.Equal(1, _began);
            Assert.True(desk.Status?.Question is { Asks: SyncAsks.Joining, OnlyHere: 1, OnlyThere: 1, Same: 0, Different: 0 });
            Assert.Equal(["Rack"], NoteStore.List<NoteRecord>().Select(n => n.Title));   // nothing is mixed yet

            _noBackup = "The disk is full.";
            desk.Decide(SyncChoice.Join);
            Until(() => desk is { Message: not null, IsBusy: false }, "the answer");
            Assert.Equal(("Str_Sync_NoBackup", SyncPage.Decide), (desk.Message?.Key, desk.Page));
            _noBackup = null;
            desk.Decide(SyncChoice.Join);
            Until(() => second.Notes.SequenceEqual(["Rack: cables", "Songs: one"]) && NoteStore.List<NoteRecord>().Count == 2, "both on both");
            Assert.Equal("cables", Text(id));
        }

        [Fact]
        public void NothingIsMadeInANotepadWhenItsBackupFails()
        {
            Make("Rack", "cables");
            using var window = new Window(_todo);
            var (desk, _) = NewHere();
            _noBackup = "The disk is full.";
            desk.TurnOn();
            Until(() => desk is { Message: not null, IsBusy: false }, "the answer");
            Assert.Equal("Str_Sync_NoBackup", desk.Message?.Key);
            Assert.False(NoteStore.HasSyncIds);
            Assert.Equal(0, _began);
        }

        [Fact]
        public void WhatArrivesWhileItIsLockedIsCountedUntilItIsOpenAgain()
        {
            long id = Make("Rack", "cables");
            Make("Songs", "one");
            NoteStore.SetPassword("secret");
            using var window = new Window(_todo);
            var (desk, second) = NewHere();
            desk.TurnOn();
            Pair(desk, second.Desk);
            Until(() => second.Notes.Count == 2 && Status?.State == SyncState.UpToDate, "both notes there");
            var rack = OtherDevice.NameOf(id);
            int said = 0;
            _sync.Changed += () => said++;

            NoteStore.Lock();
            Assert.False(NoteStore.IsOpen);
            Assert.Null(_sync.Says);
            Until(() => _sync.Arrived == 0, "the counting");
            said = 0;
            second.Write(rack, "Rack", "while it was locked");
            Until(() => _sync.Arrived == 1 && said > 0, "one that arrived");
            _sync.Start();   // the locked screen is shown
            Work(TimeSpan.FromMilliseconds(200));
            Assert.Equal(1, _sync.Arrived);

            NoteStore.Open("secret");
            _sync.Start();
            Assert.Null(_sync.Arrived);
            Until(() => Text(id) == "while it was locked", "what arrived");
        }

        [Fact]
        public void AnotherWindowGoesOnWhereALockedOneWasCounting()
        {
            Make("Rack", "cables");
            using var window = new Window(_todo);
            var (desk, second) = NewHere();
            desk.TurnOn();
            Pair(desk, second.Desk);
            Until(() => second.Notes.Count == 1 && Status?.State == SyncState.UpToDate, "the note there");
            NoteStore.Lock();
            Until(() => _sync.Arrived != null, "the counting");
            _sync.End();   // a phone takes the window away

            var next = new NoteSync((work, _) => { var done = new TaskCompletionSource<bool>(); _todo.Add(() => done.SetResult(work())); return done.Task; }) { Made = SecondDevice.Fast };
            NoteStore.Open();
            next.Start();
            Until(() => next.Loop?.Status?.State == SyncState.UpToDate, "the next one");
            NoteStore.Close();
            Until(() => next.HasEnded, "its end");
        }

        [Fact]
        public void WhateverIsSavedHereGoesOutByItself()
        {
            long id = Make("Rack", "cables");
            var other = Begin();
            Assert.Equal(["Rack: cables"], other.Notes);

            Type(id, "Rack", "new cables");
            Until(() => other.Notes.SequenceEqual(["Rack: new cables"]), "the new text");
            Make("Songs", "one");
            Until(() => other.Notes.SequenceEqual(["Rack: new cables", "Songs: one"]), "the new note");
            NoteStore.Trash(id);
            Until(() => other.Notes.SequenceEqual(["Songs: one"]), "the trash");
            Assert.Empty(_arrived.SelectMany(r => r.Notes));
        }

        [Fact]
        public void NothingNewStartsNoPassAndAPlaceInANoteIsNothingNew()
        {
            long id = Make("Rack", "cables");
            Begin();
            Work(TimeSpan.FromMilliseconds(600));
            int passes = _passes;
            for (int i = 1; i <= 10; i++) { NoteStore.SetNotePosition(id, i, i); Work(TimeSpan.FromMilliseconds(50)); }
            Work(TimeSpan.FromMilliseconds(500));   // ten seconds for the loop
            Assert.Equal(passes, _passes);
        }

        [Fact]
        public void TheAppHearsWhatArrivedAsSoonAsItIsWritten()
        {
            long id = Make("Rack", "cables");
            var other = Begin();
            string? shown = null;
            _show = r => { if (r.Notes.Contains(id)) shown = Text(id); };
            other.Write(OtherDevice.NameOf(id), "Rack 2", "from the phone");
            _sync.Hurry();
            Until(() => shown != null, "the phone's text");
            Assert.Equal("from the phone", shown);
            Assert.Equal("Rack 2", NoteStore.GetNote<NoteRecord>(id)?.Title);
            Assert.Equal([id], _arrived.SelectMany(r => r.Notes));
        }

        [Fact]
        public void AnUnsavedNoteWaitsAndTheSaveBringsBothTexts()
        {
            long id = Make("Rack", "cables");
            var other = Begin();
            _busy = [id];
            other.Write(OtherDevice.NameOf(id), "Rack", "from the phone");
            _sync.Hurry();
            Until(() => Status?.ToShow == 1, "the text that waits");
            Assert.Equal("cables", Text(id));

            Type(id, "Rack", "typed here");
            _busy = [];
            Until(() => other.Notes.Count == 2, "both texts");
            Assert.Equal(["Rack: from the phone", "Rack: typed here"], other.Notes);
            Assert.Equal(["from the phone", "typed here"], NoteStore.List<NoteRecord>().Select(n => Text(n.Id)).OrderBy(t => t, StringComparer.Ordinal));
        }

        [Fact]
        public void ANoteThatIsFreeAgainShowsWhatWaitedAndNobodyHasToSaySo()
        {
            long id = Make("Rack", "cables");
            var other = Begin();
            Work(TimeSpan.FromMilliseconds(600));
            int passes = _passes;
            Work(TimeSpan.FromMilliseconds(1500));
            Assert.Equal(passes, _passes);   // nothing was left alone

            _busy = [id];
            other.Write(OtherDevice.NameOf(id), "Rack", "from the phone");
            _sync.Hurry();
            Until(() => Status?.ToShow == 1, "the text that waits");
            _busy = [];   // nothing was changed here
            Until(() => Text(id) == "from the phone", "the phone's text");
        }

        [Fact]
        public void ItEndsWithTheNotepadAndGoesOnWhenItIsOpenAgain()
        {
            long id = Make("Rack", "cables");
            var other = Begin();
            var name = OtherDevice.NameOf(id);
            Work(TimeSpan.FromMilliseconds(300));   // it has nothing to do now, and sleeps
            Assert.False(_sync.HasEnded);
            NoteStore.Close();   // as when it's locked
            Until(() => _sync.HasEnded, "the end");
            Assert.Null(_sync.Loop);
            other.Write(name, "Rack", "while it was locked");
            _sync.Hurry();
            _sync.Start();   // nothing is open
            Assert.True(_sync.HasEnded);

            NoteStore.Open();
            _sync.Start();
            Until(() => Text(id) == "while it was locked", "what arrived meanwhile");
        }

        [Fact]
        public void ANewPasswordEndsItAndItGoesOnWithTheFileThatHasIt()
        {
            long id = Make("Rack", "cables");
            var other = Begin();
            NoteStore.SetPassword("secret");
            _sync.Start();
            Type(id, "Rack", "behind a password");
            Until(() => other.Notes.SequenceEqual(["Rack: behind a password"]), "the new text");
            Assert.Equal(2, other.Loops);
            other.Write(OtherDevice.NameOf(id), "Rack", "and back");
            _sync.Hurry();
            Until(() => Text(id) == "and back", "the phone's text");
        }

        [Fact]
        public void TwoStartsInARowRunOneAfterTheOther()
        {
            long id = Make("Rack", "cables");
            var other = Begin();
            for (int i = 0; i < 5; i++) _sync.Start();
            Type(id, "Rack", "once");
            Until(() => other.Notes.SequenceEqual(["Rack: once"]) && Status?.State == SyncState.UpToDate, "the new text");
            Assert.InRange(other.Loops, 2, 6);   // one that was stopped before its turn never opens
        }

        [Fact]
        public void AnAppThatCannotShowSomethingStillHasItAndGoesOn()
        {
            long id = Make("Rack", "cables");
            var other = Begin();
            _show = r => { if (r.Notes.Count > 0) throw new InvalidOperationException("The window can't show that."); };
            other.Write(OtherDevice.NameOf(id), "Rack", "from the phone");
            _sync.Hurry();
            Until(() => Text(id) == "from the phone", "the phone's text");
            Assert.Equal("The window can't show that.", _sync.Problem?.Message);
            Assert.Null(_sync.Loop?.Broke);
            _show = _ => { };
            Type(id, "Rack", "and on");
            Until(() => other.Notes.SequenceEqual(["Rack: and on"]), "the next text");
        }

        [Fact]
        public void WhenItCannotOpenItTriesAgain()
        {
            Make("Rack", "cables");
            _other = new OtherDevice();
            _other.BeforeItOpens = () => { if (_other.Loops < 3) throw new IOException("Not yet."); };
            _sync.Start();
            Until(() => _sync.Problem != null, "the trouble");
            Assert.Equal("Str_Sync_Broke", _sync.Says?.Headline.Key);
            Until(() => _other.Notes.Count == 1, "the first pass");
            Assert.Equal(3, _other.Loops);
            Assert.Null(_sync.Problem);
        }
    }
}
