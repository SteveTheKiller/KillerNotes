using KillerFamily.Sync;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    // What somebody has to decide: after a backup was put back, when a device joins with notes of its own, and when many notes
    // would go at once. The loop asks, and here is what the notepad has to do with each answer.
    public sealed partial class SyncTests
    {
        /// <summary>The device asks and does nothing else, and then somebody answers.</summary>
        private SyncQuestion Asked(string device, SyncAsks asks, SyncChoice answer)
        {
            string before = _devices.Show(device);
            _devices.Talk(device);
            var question = _devices.Loop.Status?.Question ?? throw new InvalidOperationException("It asks nothing.");
            Assert.Equal(asks, question.Asks);
            Assert.Equal(before, _devices.Show(device));
            _devices.Go(answer);
            return question;
        }

        /// <summary>Everything a device shows except the trash, which each one empties by itself.</summary>
        private string[] Shown(string device)
        {
            string all = _devices.Show(device);
            var trash = new HashSet<string?>(NoteStore.ListTrash<NoteRecord>().Select(n => NoteStore.NoteSyncId(n.Id)));
            return [.. all.Split('\n').Where(l => !l.StartsWith("note | ", StringComparison.Ordinal) || !trash.Contains(l.Split(' ')[2]))];
        }

        /// <summary>A text that is too long for its item, and goes as a file.</summary>
        private static string Long(string word) => word + " " + new string('x', PartValue.MostBytes);

        // ---- A backup was put back ----

        [Theory]
        [InlineData(SyncChoice.WhatsInSync)]
        [InlineData(SyncChoice.ThisBackup)]
        public void AfterABackupWasPutBackEverythingIsAsSomebodyDecides(SyncChoice choice)
        {
            Start();
            _devices.On("pc");
            NoteStore.AddGroup("Old");
            NoteStore.AddTag("Soon", "#123456");
            foreach (string title in new[] { "color", "deleted", "trashed", "from the trash", "same" }) Make(title);
            Make("long", "<P>" + Long("then") + "</P>");
            Put(NoteStore.Create("photo"), "photo", With("text", Picture(Photo, "jpeg")));
            NoteStore.SetNoteGroup(Find("long"), "Old");
            NoteStore.SetNoteTags(Find("long"), "Soon");
            NoteStore.Trash(Find("from the trash"));
            Same("pc", "phone");
            string[] then = Shown("pc");
            _devices.Backup();

            _devices.On("phone");
            Type(Find("a"), "a", "<P>newer</P>");
            Type(Find("long"), "long", "<P>" + Long("now") + "</P>");
            NoteStore.SetTitleColor(Find("color"), "#654321");
            NoteStore.Delete(Find("deleted"));
            NoteStore.Restore(Assert.Single(NoteStore.ListTrash<NoteRecord>()).Id);
            NoteStore.RenameGroup("Work", "Jobs");
            NoteStore.DeleteGroup("Old");
            NoteStore.DeleteTag("Red");
            Same("pc", "phone");
            _devices.On("pc");
            NoteStore.Trash(Find("trashed"));
            Put(Find("photo"), "photo", With("text", Picture(Png(1))));
            NoteStore.AddGroup("Since");
            NoteStore.SetNoteGroup(Make("since"), "Since");
            NoteStore.RenameTag("Soon", "Later");
            Same("pc", "phone");
            string[] now = Shown("phone");

            _devices.PutBack("pc");
            var question = Asked("pc", SyncAsks.Backup, choice);
            Assert.Equal((1, 2, 2, 4), (question.Same, question.OnlyHere, question.OnlyThere, question.Different));
            Assert.Equal(then, Shown("pc"));
            Assert.Equal(now, Shown("phone"));

            _devices.Settle("pc", "phone");
            Assert.Equal([], new[] { "pc", "phone" }.SelectMany(_devices.Differences));
            foreach (string device in new[] { "pc", "phone" }) Assert.Equal(choice == SyncChoice.WhatsInSync ? now : then, Shown(device));
            // What was made since the backup is in the trash and not gone, because only somebody who empties the trash deletes for good.
            _devices.On("phone");
            Assert.Equal(choice == SyncChoice.WhatsInSync ? ["trashed"] : ["from the trash", "since"], NoteStore.ListTrash<NoteRecord>().Select(n => n.Title).OrderBy(t => t, StringComparer.Ordinal));
            if (choice == SyncChoice.WhatsInSync) return;
            NoteStore.Restore(NoteStore.ListTrash<NoteRecord>().Single(n => n.Title == "since").Id);
            Same("pc", "phone");
            Assert.Contains("since", Titles());
        }

        [Fact]
        public void ANoteThatWasStillEmptyInABackupGetsItsTextBack()
        {
            _devices.On("pc");
            Make("a");
            long empty = NoteStore.Create(PretendDevices.Untitled);
            _devices.Settle("pc", "phone");   // the phone never hears of it
            _devices.On("pc");
            _devices.Backup();
            _devices.On("pc");
            Type(empty, "n", "<P>since</P>");
            Same("pc", "phone");
            _devices.PutBack("pc");
            _devices.On("pc");
            _devices.Talk("pc");
            _devices.Go(SyncChoice.WhatsInSync);
            Same("pc", "phone");
            _devices.On("pc");
            Assert.Equal(["a", "n"], Titles());
            Assert.Equal("since", Text(Find("n")));
        }

        [Theory]
        [InlineData("in another color", false)]
        [InlineData("in another color", true)]
        [InlineData("changed", false)]
        [InlineData("changed", true)]
        [InlineData("deleted", false)]
        [InlineData("deleted", true)]
        public void WhoeverWorksOnInABackupKeepsThatBesideANewerLongText(string how, bool longBefore)
        {
            string old = longBefore ? Long("then") : "then", newer = Long("now");
            _devices.On("pc");
            Make("a", "<P>" + old + "</P>");
            Same("pc", "phone");
            _devices.On("pc");
            _devices.Backup();
            _devices.On("pc");
            Type(Find("a"), "a", "<P>" + newer + "</P>");
            Make("b");
            Same("pc", "phone");
            _devices.PutBack("pc");
            _devices.On("pc");
            _devices.Talk("pc", files: false);
            Work();
            _devices.Go(SyncChoice.WhatsInSync);

            // Without Wi-Fi the newer text isn't here, so the note stays as the backup has it.
            _devices.Talk("pc", files: false);
            Assert.Equal(how == "changed" ? [old, "text", "typed since"] : how == "deleted" ? [old, "text"] : [old, "text", old], Texts());
            _devices.Talk("phone", files: false);
            _devices.On("phone");
            Assert.Contains(newer, Texts());

            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                Assert.Equal(how == "changed" ? [newer, "text", "typed since"] : how == "deleted" ? [newer, "text"] : [newer, "text", old], Texts());
                if (how == "in another color") Assert.Equal(old, Text(NoteStore.List<NoteRecord>().Single(n => n.TitleColor == "#654321").Id));
            }

            void Work()
            {
                if (how == "in another color") NoteStore.SetTitleColor(Find("a"), "#654321");
                else if (how == "deleted") NoteStore.Delete(Find("a"));
                else Type(Find("a"), "a", "<P>typed since</P>");
            }
            // The first note, then the others as they were made.
            List<string> Texts() => [.. NoteStore.List<NoteRecord>().OrderBy(n => n.Title == "a" && n.TitleColor.Length == 0 && Text(n.Id) != "typed since" ? 0 : n.Title == "b" ? 1 : 2).Select(n => Text(n.Id))];
        }

        [Fact]
        public void ABackupFromBeforeALongNoteWasEverSentLosesNothingEither()
        {
            _devices.On("pc");
            Make("a", "<P>" + Long("first") + "</P>");
            _devices.Backup();   // no pass has named the note yet
            _devices.On("pc");
            Type(Find("a"), "a", "<P>" + Long("now") + "</P>");
            Same("pc", "phone");
            _devices.PutBack("pc");
            _devices.On("pc");
            _devices.Talk("pc", files: false);
            Type(Find("a"), "a", "<P>typed since</P>");
            _devices.Go(SyncChoice.WhatsInSync);
            _devices.Talk("pc", files: false);
            Assert.Equal(["typed since"], NoteStore.List<NoteRecord>().Select(n => Text(n.Id)));
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                Assert.Equal([Long("now"), "typed since"], NoteStore.List<NoteRecord>().Select(n => Text(n.Id)).OrderBy(t => t, StringComparer.Ordinal));
            }
        }

        // ---- A device joins ----

        /// <summary>The copy's rows have none of it, and that doesn't mean that somebody took it away.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnOlderCopyThatJoinsTakesNothingAwayThatWasAddedSince(bool hadSynced)
        {
            _devices.On("pc", sync: hadSynced);
            foreach (string title in new[] { "a", "b" }) Make(title);
            NoteStore.AddGroup("Work");
            if (hadSynced) _devices.Settle("pc");
            _devices.CopyTo("laptop");

            _devices.On("pc");
            NoteStore.SetNoteTags(Find("a"), "Red");
            NoteStore.SetTitleColor(Find("a"), "#654321");
            NoteStore.SetPinned(Find("a"), true);
            NoteStore.SetNoteGroup(Find("a"), "Work");
            NoteStore.SetGroupColor("Work", "#123456");
            _devices.Settle("pc");
            string before = _devices.Show("pc");

            _devices.On("laptop", sync: false);
            _devices.Asks = true;
            Asked("laptop", SyncAsks.Joining, SyncChoice.Join);
            Same("laptop", "pc");
            Assert.Equal(before, _devices.Show("pc"));
        }

        [Fact]
        public void ADeviceThatJoinsShowsAndSendsNothingBeforeSomebodySaysYes()
        {
            Start();
            _devices.On("laptop", sync: false);
            Make("mine");
            NoteStore.AddGroup("Work");
            NoteStore.SetNoteGroup(Find("mine"), "Work");
            string before = _devices.Show("pc");
            _devices.Asks = true;
            var question = Asked("laptop", SyncAsks.Joining, SyncChoice.Join);
            Assert.Equal((0, 1, 1, 0), (question.Same, question.OnlyHere, question.OnlyThere, question.Different));
            _devices.Talk("pc");
            Assert.Equal(before, _devices.Show("pc"));
            Same("laptop", "pc", "phone");
            Assert.Equal(["a", "mine"], Titles());
            Assert.Equal(["Work", "Work/Now"], Groups());
        }

        [Fact]
        public void ADeviceThatDoesNotWantToJoinKeepsItsOwnNotesAlone()
        {
            Start();
            _devices.On("laptop", sync: false);
            Make("mine");
            _devices.Asks = true;
            string mine = _devices.Show("laptop"), before = _devices.Show("pc");
            _devices.Talk("laptop");
            Assert.NotNull(_devices.Loop.Status?.Question);
            _devices.TurnOff();
            Assert.Equal(mine, _devices.Show("laptop"));
            Same("pc", "phone");
            Assert.Equal(before, _devices.Show("pc"));
        }

        // ---- Many notes would go at once ----

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ManyNotesThatWouldGoComeBackEverywhereAfterANo(bool forGood)
        {
            _devices.On("pc");
            for (int i = 0; i < 30; i++) Make("n" + i, i == 0 ? "<P>" + Long("n") + "</P>" : "<P>" + i + "</P>");
            Put(Find("n1"), "n1", With("photo", Picture(Photo, "jpeg")));
            NoteStore.SetTitleColor(Find("n2"), "#654321");
            Same("pc", "phone");
            string all = _devices.Show("phone");
            _devices.On("pc");
            foreach (var n in NoteStore.List<NoteRecord>().Where(n => n.Title != "n3").ToList())
                if (forGood) NoteStore.Delete(n.Id); else NoteStore.Trash(n.Id);
            _devices.Talk("pc");
            _devices.Talk("phone");
            Assert.Equal(all, _devices.Show("phone"));
            var asked = _devices.Loop.Status?.Vanished ?? throw new InvalidOperationException("It asks nothing.");
            Assert.Equal((29, 30), (asked.Items, asked.Of));
            Assert.True(PretendDevices.Now(_devices.Loop.Answer(asked, yes: false, CancellationToken.None)));
            Same("pc", "phone");
            Assert.Equal(all, _devices.Show("phone"));
        }

        // ---- What this device's trash let go of ----

        [Fact]
        public void ANoteThatIsGoneBeforeAnybodyHeardItWasInTheTrashIsInTheirs()
        {
            Start();
            _devices.On("pc");
            NoteStore.Trash(Find("a"));
            AsAnOlderVersion("DELETE FROM notes");   // its days were up before the next pass
            _devices.Settle("pc", "phone");
            _devices.On("phone");
            Assert.Empty(Titles());
            var there = Assert.Single(NoteStore.ListTrash<NoteRecord>());
            _devices.On("pc");
            Assert.Empty(NoteStore.ListTrash<NoteRecord>());
            Assert.Single(_devices.Notepad.Dropped());
            Assert.Equal([], new[] { "pc", "phone" }.SelectMany(_devices.Differences));

            _devices.On("phone");
            NoteStore.Restore(there.Id);
            Same("pc", "phone");
            Assert.Equal(["a"], Titles());
        }

        [Theory]
        [InlineData("pc", false)]
        [InlineData("pc", true)]
        [InlineData("phone", false)]
        [InlineData("phone", true)]
        public void ANoteThatOneDeletesWhileAnothersTrashLetsGoOfItIsWholeOrGone(string first, bool isLong)
        {
            Start();
            string text = isLong ? Long("long") : "short";
            _devices.On("pc");
            Type(Find("a"), "a", "<P>" + text + "</P>");
            Same("pc", "phone", "laptop");
            _devices.On("phone");
            NoteStore.Delete(Find("a"));
            _devices.On("pc");
            NoteStore.Trash(Find("a"));
            AsAnOlderVersion("DELETE FROM notes");
            string[] all = first == "pc" ? ["pc", "phone", "laptop"] : ["phone", "pc", "laptop"];
            _devices.Settle(all);
            Assert.Equal([], all.SelectMany(_devices.Differences));
            NothingWaits(all);
            var left = new List<int>();
            foreach (string device in all)
            {
                _devices.On(device);
                Assert.Empty(Titles());
                Assert.All(NoteStore.ListTrash<NoteRecord>(), n => Assert.Equal(text, Text(n.Id)));
                if (device != "pc") left.Add(NoteStore.ListTrash<NoteRecord>().Count);
            }
            Assert.Single(left.Distinct());
        }

        [Fact]
        public void ANoteThatIsOnlyInTheOthersTrashWaitsForNoFile()
        {
            Start();
            _devices.On("pc");
            NoteStore.Trash(Find("a"));
            _devices.Settle("pc", "phone");
            _devices.On("pc");
            AsAnOlderVersion("DELETE FROM notes");
            _devices.Settle("pc", "phone");
            _devices.On("phone");
            long id = Assert.Single(NoteStore.ListTrash<NoteRecord>()).Id;
            Put(id, "a", With(Long("newer"), Picture(Photo, "jpeg")));
            _devices.Talk("phone", files: false);
            _devices.Talk("pc");
            Assert.Equal((SyncState.UpToDate, 0), (_devices.Loop.Status?.State, _devices.Loop.Status?.ToShow));   // the server doesn't have the files
            _devices.Talk("phone");
            _devices.Talk("pc");
            Assert.Empty(_devices.Notepad.FilesToLoad());
            Assert.Empty(NoteStore.ListTrash<NoteRecord>());

            _devices.On("phone");
            NoteStore.Restore(id);
            Same("pc", "phone");   // now it's wanted here
            _devices.On("pc");
            Assert.StartsWith("newer", Text(Find("a")));
            Assert.Equal(Photo, File(Assert.Single(Pictures(Find("a")))));
        }

        [Fact]
        public void APictureInTheTrashIsStillPassedOnToADeviceThatHasNoOtherWay()
        {
            (_devices.Ways["pc"], _devices.Ways["laptop"], _devices.Ways["phone"]) = (SyncWay.Server, SyncWay.Server | SyncWay.Folder, SyncWay.Folder);
            _devices.On("pc");
            Put(NoteStore.Create("a"), "a", With("text", Picture(Photo, "jpeg")));
            NoteStore.Trash(Find("a"));
            _devices.Talk("pc");
            _devices.Talk("laptop", files: false);
            AsAnOlderVersion("DELETE FROM notes");   // the laptop's trash lets go of it before the picture has come
            _devices.Settle("laptop", "phone", "pc");
            _devices.On("phone");
            Assert.Equal(Photo, File(Assert.Single(Pictures(Assert.Single(NoteStore.ListTrash<NoteRecord>()).Id))));
        }

        [Fact]
        public void OfTwoLongTextsInTheTrashTheCopyStillGetsItsOwn()
        {
            Start();
            Same("pc", "phone", "laptop");
            _devices.On("pc");
            NoteStore.Trash(Find("a"));
            Same("pc", "phone", "laptop");
            _devices.On("pc");
            AsAnOlderVersion("DELETE FROM notes");
            _devices.Talk("pc");
            foreach (string device in new[] { "phone", "laptop" })
            {
                _devices.On(device);
                Type(Assert.Single(NoteStore.ListTrash<NoteRecord>()).Id, "a", "<P>" + Long(device) + "</P>");
            }
            _devices.Pass("phone");
            _devices.Pass("laptop");
            var both = new List<SealedItem>();
            foreach (string device in new[] { "phone", "laptop" }) { _devices.On(device); both.AddRange(_devices.Seal()); }
            _devices.Hear("pc", both);
            Assert.Equal(2, _devices.Notepad.FilesToLoad().Count);
            _devices.Settle("phone", "laptop", "pc");
            Assert.Equal(["laptop", "phone"], NoteTexts("phone"));
            Assert.Equal(["laptop", "phone"], NoteTexts("laptop"));
            Assert.Single(NoteTexts("pc"));   // the copy is new here, and in the trash as on the others

            List<string> NoteTexts(string device)
            {
                _devices.On(device);
                return [.. NoteStore.ListTrash<NoteRecord>().Select(n => Text(n.Id).Split(' ')[0]).OrderBy(t => t, StringComparer.Ordinal)];
            }
        }

        // ---- Files, and the notepad's own file ----

        [Fact]
        public void ThePicturesOfANoteInUseComeWhileItWaits()
        {
            Start();
            _devices.On("pc");
            Put(Find("a"), "a", With("newer", Picture(Photo, "jpeg")));
            _devices.Talk("pc");
            _devices.On("phone");
            _devices.Talk("phone", busy: Find("a"));
            Assert.Equal("text", Text(Find("a")));
            Assert.Empty(_devices.Notepad.FilesToLoad());
            _devices.Talk("phone", files: false);
            Assert.Equal(Photo, File(Assert.Single(Pictures(Find("a")))));
        }

        [Fact]
        public void APictureThatCouldNotBeSavedIsDownloadedOnlyOnce()
        {
            Start();
            _devices.On("pc");
            Put(Find("a"), "a", With("text", Picture(Photo, "jpeg")));
            _devices.Talk("pc");
            _devices.Talk("phone", files: false);
            Assert.Equal(0, _devices.Loaded);
            AsAnOlderVersion("CREATE TRIGGER no_room BEFORE INSERT ON sync_files BEGIN SELECT RAISE(ABORT, 'no room'); END");
            _devices.Loop.BigFiles = true;
            for (int pass = 0; pass < 3; pass++)
            {
                _devices.Loop.Heard();
                Assert.Contains("no room", Assert.ThrowsAny<Exception>(() => PretendDevices.Now(_devices.Loop.Pass(CancellationToken.None))).Message);
                Assert.True(IsGray(Assert.Single(Pictures(Find("a")))));
            }
            Assert.Equal(1, _devices.Loaded);

            AsAnOlderVersion("DROP TRIGGER no_room");
            _devices.Talk("phone");
            Assert.Equal(Photo, File(Assert.Single(Pictures(Find("a")))));
            Assert.Equal(1, _devices.Loaded);
            Same("pc", "phone");
        }

        [Fact]
        public void APassWithNothingNewLeavesTheFileAlone()
        {
            Start();
            _devices.On("pc");
            _devices.Talk("pc");
            using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={NoteStore.DbPath};Pooling=False");
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "PRAGMA data_version";   // another number when anybody else has written
            object? before = cmd.ExecuteScalar();
            _devices.Loop.Heard();
            Assert.True(PretendDevices.Now(_devices.Loop.Pass(CancellationToken.None)));
            Assert.Equal(before, cmd.ExecuteScalar());
            NoteStore.SetPinned(Find("a"), true);
            Assert.NotEqual(before, cmd.ExecuteScalar());
        }
    }
}
