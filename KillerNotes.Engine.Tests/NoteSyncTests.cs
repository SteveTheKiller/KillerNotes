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
        private int _passes;
        private OtherDevice? _other;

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
                Arrived = r => { _arrived.Add(r); _show(r); },
                // Its pauses take a twentieth of the time.
                Opened = loop =>
                {
                    loop.Clock = () => TimeSpan.FromTicks(Time.Elapsed.Ticks * 20);
                    loop.Pause = (time, stop) => Task.Delay(TimeSpan.FromTicks(time.Ticks / 20), stop);
                    loop.Tried = _ => Interlocked.Increment(ref _passes);
                },
                Again = TimeSpan.FromMilliseconds(50),
            };
        }
        private static readonly Stopwatch Time = Stopwatch.StartNew();

        public void Dispose()
        {
            _other?.Dispose();
            NoteStore.Close();
            Until(() => _sync.HasEnded, "the end");
            NoteStore.DbDirOverride = null;
            Directory.Delete(_folder, recursive: true);
        }

        /// <summary>Does what comes for the window's thread until something is so.</summary>
        private void Until(Func<bool> so, string what)
        {
            var since = Stopwatch.StartNew();
            while (!so())
            {
                if (since.Elapsed > TimeSpan.FromSeconds(15)) throw new TimeoutException("Waited 15 seconds for " + what + ". " + _sync.Problem);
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
            bool asked = false;
            EngineHost.SyncSecrets = new PretendDevices.Secrets();
            EngineHost.SyncWays = _ => { asked = true; return []; };
            try
            {
                _sync.Start();
                Work(TimeSpan.FromMilliseconds(200));
                Assert.Null(_sync.Loop);
                Assert.True(_sync.HasEnded);
                Assert.False(asked);
                Assert.False(NoteStore.HasSyncIds);
            }
            finally { (EngineHost.SyncSecrets, EngineHost.SyncWays) = (null, null); }
            NoteStore.Close();
            Assert.Equal(before, File.ReadAllBytes(NoteStore.DbPath));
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
        public void ANoteThatIsFreeAgainShowsWhatWaitedAndOtherwiseNobodyAsks()
        {
            long id = Make("Rack", "cables");
            var other = Begin();
            Work(TimeSpan.FromMilliseconds(600));
            int passes = _passes;
            _sync.Free();
            Work(TimeSpan.FromMilliseconds(500));
            Assert.Equal(passes, _passes);

            _busy = [id];
            other.Write(OtherDevice.NameOf(id), "Rack", "from the phone");
            _sync.Hurry();
            Until(() => Status?.ToShow == 1, "the text that waits");
            _busy = [];   // nothing was changed here
            _sync.Free();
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
            var (ways, times) = (EngineHost.SyncWays!, 0);
            EngineHost.SyncWays = door => ++times < 3 ? throw new IOException("Not yet.") : ways(door);
            _sync.Start();
            Until(() => _other.Notes.Count == 1, "the first pass");
            Assert.Equal(3, times);
        }
    }
}
