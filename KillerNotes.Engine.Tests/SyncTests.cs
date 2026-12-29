using KillerFamily.Sync;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>Notepads of two and more devices that end up the same through the sync core.</summary>
    [Collection(nameof(NoteStore))]   // one notepad is open at a time
    public sealed partial class SyncTests : IDisposable
    {
        private readonly PretendDevices _devices = new();
        public void Dispose() => _devices.Dispose();

        private static byte[] Rich(string note) => NotePackage.Write(Notes.From(note));
        private static void Type(long id, string title, string note) =>
            NoteStore.SaveEditorState(id, title, Rich(note), NoteText.Of(Notes.From(note)), WikiLinks.Parse(NoteText.Of(Notes.From(note))), []);
        private static long Make(string title, string note = "<P>text</P>") { long id = NoteStore.Create(title); Type(id, title, note); return id; }
        private static long Find(string title) => NoteStore.List<NoteRecord>().Single(n => n.Title == title).Id;
        private static string Text(long id) => NoteStore.LoadPlain(id).TrimEnd();
        private static List<string> Titles() => [.. NoteStore.List<NoteRecord>().Select(n => n.Title).OrderBy(t => t, StringComparer.Ordinal)];

        private void Same(params string[] devices)
        {
            _devices.Settle(devices);
            Assert.Equal([], devices.SelectMany(_devices.Differences));
            string first = _devices.Show(devices[0]);
            foreach (string device in devices.Skip(1)) Assert.Equal(first, _devices.Show(device));
            NothingWaits(devices);
        }

        private void NothingWaits(params string[] devices) => Assert.DoesNotContain(devices.SelectMany(_devices.States), s => s.StartsWith("waiting ", StringComparison.Ordinal));

        // ---- Text and title ----

        [Fact]
        public void ANoteArrivesWithItsTextTitleAndLinks()
        {
            _devices.On("pc");
            Make("Songs", "<P>one <B>two</B> [[Chords]]</P><L><I><P>three</P></I></L>");
            NoteStore.SaveMarkdown(NoteStore.Create("List", NoteRecord.FormatMarkdown), "List", MarkdownNote.Encode("# a\n- b"), "# a\n- b");
            NoteStore.Create("Empty");
            _devices.Talk("pc");

            _devices.On("phone");
            var result = _devices.Talk("phone");
            Assert.Equal(["Empty", "List", "Songs"], Titles());
            Assert.Equal(3, result.Notes.Count);
            Assert.Equal("one two [[Chords]]\r\n•\tthree", Text(Find("Songs")));
            Assert.Equal("Chords", Assert.Single(NoteStore.OutgoingLinks(Find("Songs"))).Title);
            Assert.Equal("# a\n- b", MarkdownNote.Decode(NoteStore.LoadContent(Find("List"))));
            Assert.Null(NoteStore.LoadContent(Find("Empty")));
            Assert.Equal("Songs", Assert.Single(NoteStore.List<NoteRecord>("three")).Title);   // a search finds it
            Same("pc", "phone");
        }

        /// <summary>A new notepad opens with an empty note. The other devices don't want one more of those for each device that joins.</summary>
        [Theory]
        [InlineData("")]                               // on the phone
        [InlineData(PretendDevices.Untitled)]          // on a computer, which stores the word of its language
        public void AnEmptyNoteWithoutATitleStaysHereUntilSomethingIsInIt(string title)
        {
            _devices.On("pc");
            Make("a");
            Same("pc", "phone");
            _devices.On("phone");
            long empty = NoteStore.Create(title), deleted = NoteStore.Create(title), red = NoteStore.Create(title);
            NoteStore.Trash(deleted);
            NoteStore.SetTitleColor(red, "#FF0000");   // somebody did something with this one
            NoteStore.Create("2026-12-24");            // and this one is for a day
            _devices.Talk("phone");
            _devices.On("pc");
            _devices.Talk("pc");
            Assert.Equal(new[] { title, "2026-12-24", "a" }.OrderBy(t => t, StringComparer.Ordinal), Titles());
            Assert.Empty(NoteStore.ListTrash<NoteRecord>());

            _devices.On("phone");
            Assert.False(_devices.Notepad.HasChanges);
            Type(empty, title, "<P>now</P>");
            _devices.Talk("phone");
            NoteStore.DeleteForever(deleted);
            Same("pc", "phone");
            _devices.On("pc");
            Assert.Equal(["", "", "now", "text"], NoteStore.List<NoteRecord>().Select(n => Text(n.Id)).OrderBy(t => t, StringComparer.Ordinal));
        }

        [Fact]
        public void AChangeGoesBothWaysAndNothingIsDoubled()
        {
            _devices.On("pc");
            Make("a", "<P>1</P>");
            Same("pc", "phone");
            _devices.On("phone");
            Type(Find("a"), "b", "<P>2</P>");
            Same("pc", "phone");
            _devices.On("pc");
            Assert.Equal("2", Text(Find("b")));
            Assert.Equal(["b"], Titles());
            Assert.Empty(_devices.Talk("pc").Notes);
            Assert.Empty(_devices.Outbox());
        }

        [Fact]
        public void TwoCopiesOfOneNotepadJoinWithoutDoubles()
        {
            _devices.On("pc", sync: false);
            Make("a");
            NoteStore.AddGroup("Work");
            NoteStore.SetNoteGroup(Find("a"), "Work");
            _devices.CopyTo("phone");
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Equal(["a"], Titles());
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(31, false)]   // so many that everything this device says would count as newer
        [InlineData(0, true)]
        [InlineData(31, true)]
        public void ADeviceThatJoinsTakesNewerNamesAndColors(int notes, bool copy)
        {
            _devices.On("pc", sync: false);
            NoteStore.AddGroup("Work");
            NoteStore.AddGroup("Work" + Sep + "Now", "Work");
            Make("a");
            NoteStore.SetNoteGroup(Find("a"), "Work" + Sep + "Now");
            NoteStore.SetNoteTags(Find("a"), "Red");
            if (copy) _devices.CopyTo("phone");
            _devices.On("pc");
            _devices.Settle("pc");
            NoteStore.RenameTag("Red", "Urgent");
            NoteStore.RenameGroup("Work", "Jobs");
            NoteStore.SetGroupColor("Jobs", "#123456");
            NoteStore.SetTitleColor(Find("a"), "#654321");   // the copy has neither the color nor the pin, and doesn't say so
            NoteStore.SetPinned(Find("a"), true);
            _devices.Settle("pc");

            _devices.On("phone", sync: false);
            if (!copy) NoteStore.AddGroup("Work");
            // The first notes of two notepads, made in the same second, would count as one.
            for (int second = DateTime.Now.Second; !copy && DateTime.Now.Second == second;) Thread.Sleep(20);
            for (int i = 0; i < notes + 1; i++) Make("p" + i);
            NoteStore.SetNoteGroup(Find("p0"), "Work");
            NoteStore.SetNoteTags(Find("p0"), "Red");
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                Assert.Equal(["Jobs", "Jobs/Now"], Groups());
                Assert.Equal("#123456", NoteStore.ListGroupTree().Single(g => g.Path == "Jobs").Color);
                Assert.Contains("Urgent", TagNames());
                Assert.DoesNotContain("Red", TagNames());
                Assert.Equal(("Jobs" + Sep + "Now", "Urgent", "#654321", true), (Row("a").Notebook, Row("a").Tags, Row("a").TitleColor, Row("a").Pinned));
                Assert.Equal(("Jobs", "Urgent"), (Row("p0").Notebook, Row("p0").Tags));
                Assert.Equal(notes + 2, NoteStore.List<NoteRecord>().Count);   // and nothing is doubled
            }
        }

        [Fact]
        public void ANotepadThatWasCopiedWhileItWasSyncingJoinsWithWhatItHas()
        {
            _devices.On("pc", sync: false);
            NoteStore.AddGroup("Work");
            foreach (string title in new[] { "a", "b", "gone here", "gone there" }) NoteStore.SetNoteGroup(Make(title), "Work");
            Put(NoteStore.Create("p"), "p", NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Create(NodeKind.InlineUIContainer, NoteNode.Image(new NotePicture(Photo, "jpeg"))))));
            _devices.Settle("pc");
            _devices.CopyTo("phone");
            _devices.On("pc");
            Type(Find("a"), "a", "<P>newer on the pc</P>");
            NoteStore.RenameGroup("Work", "Jobs");
            NoteStore.Delete(Find("gone there"));
            _devices.Settle("pc");

            _devices.On("phone", sync: false);   // it has the pc's file, but not its keys
            Type(Find("b"), "b", "<P>changed in the copy</P>");
            NoteStore.Delete(Find("gone here"));
            Make("c");
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                Assert.Equal(["a", "b", "c", "p"], Titles());
                Assert.Equal(("newer on the pc", "changed in the copy"), (Text(Find("a")), Text(Find("b"))));
                Assert.Equal(["Jobs"], Groups());
            }
        }

        /// <summary>Nobody was told of the empty one, so in the copy it has no state either.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ANoteThatWasStillEmptyInACopyGetsItsText(bool inTheTrash)
        {
            _devices.On("pc");
            Make("a");
            long empty = NoteStore.Create(PretendDevices.Untitled);
            _devices.Settle("pc");
            _devices.CopyTo("phone");
            _devices.On("pc");
            Type(empty, "Now it has a name", "<P>and a text</P>");
            _devices.Settle("pc");

            _devices.On("phone", sync: false);
            if (inTheTrash) NoteStore.Trash(NoteStore.List<NoteRecord>().Single(n => n.Title == PretendDevices.Untitled).Id);
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Equal(["Now it has a name", "a"], Titles());
            Assert.Equal("and a text", Text(Find("Now it has a name")));
        }

        [Fact]
        public void AnEmptyNoteThatIsBeingTypedInWaitsAndKeepsBothTexts()
        {
            _devices.On("pc");
            Make("a");
            long empty = NoteStore.Create(PretendDevices.Untitled);
            _devices.Settle("pc");
            _devices.CopyTo("phone");
            _devices.On("pc");
            Type(empty, "n", "<P>from the pc</P>");
            _devices.Settle("pc");

            _devices.On("phone", sync: false);
            long open = Find(PretendDevices.Untitled);
            _devices.Talk("phone", busy: open);
            Assert.Equal("", Text(open));
            Type(open, "n", "<P>typed meanwhile</P>");
            Same("pc", "phone");
            Assert.Equal(["from the pc", "text", "typed meanwhile"], NoteStore.List<NoteRecord>().Select(n => Text(n.Id)).OrderBy(t => t, StringComparer.Ordinal));
        }

        [Theory]
        [InlineData("in another color")]
        [InlineData("deleted")]
        [InlineData("changed")]
        public void AChangeMadeAfterABackupWasPutBackLosesNoNewerText(string how)
        {
            _devices.On("pc");
            Make("a", "<P>from the backup</P>");
            Same("pc", "phone");
            _devices.On("pc");
            _devices.Backup();
            _devices.On("pc");
            Type(Find("a"), "a", "<P>newer</P>");
            Same("pc", "phone");
            _devices.PutBack("pc");
            _devices.On("pc");
            Assert.Equal("from the backup", Text(Find("a")));
            if (how == "in another color") NoteStore.SetTitleColor(Find("a"), "#654321");
            else if (how == "deleted") NoteStore.Delete(Find("a"));
            else Type(Find("a"), "a", "<P>typed since</P>");
            Asked("pc", SyncAsks.Backup, SyncChoice.WhatsInSync);
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                Assert.Contains("newer", NoteStore.List<NoteRecord>().Select(n => Text(n.Id)));
                if (how == "in another color") Assert.Equal("#654321", Row("a").TitleColor);
                if (how == "changed") Assert.Contains("typed since", NoteStore.List<NoteRecord>().Select(n => Text(n.Id)));
                else Assert.Equal(["a"], Titles());
            }
        }

        [Fact]
        public void TextsChangedOnBothSidesBothStay()
        {
            _devices.On("pc");
            NoteStore.SetPinned(Make("a", "<P>start</P>"), true);
            Same("pc", "phone");
            _devices.On("pc");
            Type(Find("a"), "a", "<P>from the pc</P>");
            _devices.On("phone");
            Type(Find("a"), "a", "<P>from the phone</P>");
            Same("pc", "phone");
            Assert.Equal(["from the pc", "from the phone"], NoteStore.List<NoteRecord>().Select(n => Text(n.Id)).OrderBy(t => t, StringComparer.Ordinal));
            Assert.All(NoteStore.List<NoteRecord>(), n => Assert.True(n.Pinned));   // a copy has everything the note has
            _devices.On("pc");
            Assert.Equal(2, NoteStore.List<NoteRecord>().Count);
        }

        [Fact]
        public void TheSameTextTypedTwiceIsNoConflict()
        {
            _devices.On("pc");
            Make("a", "<P>start</P>");
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                Type(Find("a"), "a", "<P>end</P>");
            }
            Same("pc", "phone");
            Assert.Equal(["a"], Titles());
        }

        [Fact]
        public void TheTextBeforeAChangeFromAnotherDeviceIsInTheHistory()
        {
            _devices.On("pc");
            Make("a", "<P>start</P>");
            Same("pc", "phone");
            _devices.On("phone");
            Type(Find("a"), "a", "<P>end</P>");
            Same("pc", "phone");
            _devices.On("pc");
            var kept = NoteStore.LoadVersion(Assert.Single(NoteStore.ListHistory(Find("a"))).Id) ?? throw new InvalidOperationException("No version.");
            Assert.Equal("start", kept.Plain.TrimEnd());
        }

        [Fact]
        public void ALongTextTravelsAsAFile()
        {
            string text = string.Join(" ", Enumerable.Range(0, 60_000).Select(i => i.ToString()));
            _devices.On("pc");
            Make("long", "<P>" + text + "</P>");
            _devices.Talk("pc", files: false);
            _devices.Talk("phone", files: false);
            Assert.Empty(Titles());   // it waits for its text
            Assert.Single(NoteStore.SyncMissing());
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Equal(text, Text(Find("long")));
        }

        /// <summary>All their texts are in one item until somebody has shown it, and that one has a most.</summary>
        [Theory]
        [InlineData(120)]
        [InlineData(240)]
        public void TheTextsOfSixDevicesThatChangedALongNoteAtOnceFitInOneItem(int kilobytes)
        {
            var name = SyncId.Parse(new('7', 32));
            var all = Enumerable.Range(1, 6).Select(device =>
            {
                var value = SyncedText.Of("long", NoteRecord.FormatRich, "", Rich("<P>" + device + new string('x', kilobytes * 1024) + "</P>")).Value;
                return SyncItem.New("note", name).Write(SyncId.Parse(new((char)('0' + device), 32)), 1, [new("text", PartType.Keep, value)]);
            }).Aggregate(SyncItem.Merge);
            Assert.Equal(6, SyncItem.Read(all.ToBytes()).Values("text").Count());
        }

        /// <summary>The loop asks for one picture after the other, on the window's thread.</summary>
        [Fact]
        public void ANoteWithManyPicturesIsNotReadAgainForEachOfThem()
        {
            const int size = 500_000, count = 12;
            var noise = new Random(7);
            byte[][] pictures = [.. Enumerable.Range(0, count).Select(_ => { byte[] bytes = new byte[size]; noise.NextBytes(bytes); Png(1).CopyTo(bytes, 0); return bytes; })];
            _devices.On("pc");
            foreach (int half in new[] { 0, 1 })   // two notes, and the order goes back and forth between them
                Put(NoteStore.Create("p" + half), "p" + half, NoteNode.Create(NodeKind.Section, [.. pictures.Where((_, i) => i % 2 == half).Select(p => NoteNode.Paragraph(NoteNode.Create(NodeKind.InlineUIContainer, NoteNode.Image(new NotePicture(p, "png")))))]));
            _devices.Talk("pc", files: false);

            string[] hashes = [.. pictures.Select(Attachments.HashOf).OrderBy(h => h, StringComparer.Ordinal)];
            long before = GC.GetAllocatedBytesForCurrentThread();
            foreach (string hash in hashes) Assert.Equal(hash, Attachments.HashOf(NoteStore.SyncFileOf(hash) ?? []));
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.True(used < 12L * size * count, $"{used / (double)(size * count):0.0} times the note's size.");
            Same("pc", "phone");
        }

        [Fact]
        public void ANoteInUseWaitsForItsChange()
        {
            _devices.On("pc");
            Make("a", "<P>start</P>");
            Same("pc", "phone");
            _devices.On("phone");
            Type(Find("a"), "a", "<P>from the phone</P>");
            _devices.Talk("phone");

            _devices.On("pc");
            long open = Find("a");
            Assert.Empty(_devices.Talk("pc", busy: open).Notes);
            Assert.Equal("start", Text(open));
            Type(open, "a", "<P>typed meanwhile</P>");   // without having seen the phone's
            Same("pc", "phone");
            Assert.Equal(["from the phone", "typed meanwhile"], NoteStore.List<NoteRecord>().Select(n => Text(n.Id)).OrderBy(t => t, StringComparer.Ordinal));
        }

        [Fact]
        public void ATextThisVersionCannotReadWaitsInsteadOfReplacingTheNote()
        {
            _devices.On("pc");
            Make("a", "<P>start</P>");
            Same("pc", "phone");
            var item = _devices.Server.Values.Single(i => i.Kind == "note");
            _devices.Put("newer", item.Write(PretendDevices.IdOf("newer"), item.HighestCount + 1, [new("text", PartType.Keep, PartValue.Of([9, 9, 9]))]));
            Assert.Empty(_devices.Talk("pc").Notes);
            Assert.Equal("start", Text(Find("a")));
        }

        /// <summary>A device that belongs sends a tag or a group under something that is no ID. That is passed over, and everything else goes on.</summary>
        [Theory]
        [InlineData("a tag that is no ID")]
        [InlineData("a tag with a short ID")]
        [InlineData("a tag in capitals")]
        [InlineData("a tag without a place")]
        [InlineData("a tag in the last place there is")]
        [InlineData("a short group")]
        [InlineData("a long group")]
        [InlineData("a group in a short one")]
        [InlineData("a group joined into a short one")]
        [InlineData("a short group for templates")]
        public void ATagOrGroupThatCantBeReadIsPassedOver(string what)
        {
            _devices.Roles["pc"] = new GroupRoles("Work", "Work");
            _devices.On("pc");
            NoteStore.AddGroup("Work");
            Make("a", "<P>start</P>");
            NoteStore.SetNoteGroup(Find("a"), "Work");
            NoteStore.SetNoteTags(Find("a"), "Red");
            Same("pc", "phone");
            SyncItem Of(string kind, string name) => _devices.Server.Values.Single(i => i.Kind == kind && (name.Length == 0 || i.Shown("name")?.Here is { } called && System.Text.Encoding.UTF8.GetString(called) == name));
            string id = Of("tag", "Red").Id.ToString();
            var (kind, part, value) = what switch
            {
                "a tag that is no ID" => ("note", "tag:zz", new byte[] { 0 }),
                "a tag with a short ID" => ("note", "tag:" + id.Substring(2), [0]),
                "a tag in capitals" => ("note", "tag:" + new string('A', 32), [0]),
                "a tag without a place" => ("note", "tag:" + id, []),
                "a tag in the last place there is" => ("note", "tag:" + id, [255, 255, 255, 255, 255, 255, 255, 255, 127]),
                "a short group" => ("note", "group", [1, 2, 3]),
                "a long group" => ("note", "group", new byte[17]),
                "a group in a short one" => ("group", "parent", [1, 2, 3]),
                "a group joined into a short one" => ("group", "into", [1, 2, 3]),
                _ => ("notepad", "templates", new byte[] { 1, 2, 3 }),
            };
            var item = Of(kind, kind == "group" ? "Work" : "");
            _devices.Put("newer", item.Write(PretendDevices.IdOf("newer"), item.HighestCount + 1, [new(part,PartType.Last, PartValue.Of(value))]));

            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                _devices.Talk(device);
                var note = NoteStore.List<NoteRecord>().Single(n => n.Title == "a");
                Assert.Equal("start", Text(note.Id));
                Assert.Equal("Red", note.Tags);
                Assert.Equal(part == "group" ? "" : "Work", note.Notebook);
            }
            Type(Find("a"), "a", "<P>goes on</P>");
            NoteStore.SetNoteTags(Find("a"), "Red, Blue");
            NoteStore.SetNoteGroup(Find("a"), "Play");
            Same("phone", "pc");
            _devices.On("pc");
            Assert.Equal("goes on", Text(Find("a")));
            Assert.Equal("Red, Blue", NoteStore.List<NoteRecord>().Single(n => n.Title == "a").Tags);
            Assert.Equal("Play", NoteStore.List<NoteRecord>().Single(n => n.Title == "a").Notebook);
        }

        /// <summary>Taking it would leave no count for anybody's next change, so nobody could sync that notepad again.</summary>
        [Theory]
        [InlineData(1L << 53)]
        [InlineData((1L << 53) - 1)]
        public void ACountThatCantBeRealIsRefusedAndSyncGoesOn(long count)
        {
            _devices.On("pc");
            Make("a", "<P>start</P>");
            Same("pc", "phone");
            var item = _devices.Server.Values.Single(i => i.Kind == "note");
            _devices.Put("newer", item.Write(PretendDevices.IdOf("newer"), count, [new("notebook", PartType.Last, PartValue.Of([1]))]));
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.Talk(device);
                Assert.Equal(["newer"], _devices.Loop.Status!.Wrong);
                Assert.Equal(SyncStop.None, _devices.Loop.Status.Stopped);
            }
            Make("b", "<P>afterwards</P>");
            _devices.Talk("phone");
            _devices.Talk("pc");
            Assert.Equal("afterwards", Text(Find("b")));
            Assert.Equal("start", Text(Find("a")));
        }

        /// <summary>What a notepad looks like that took such a count with 2.0.2. The notes stay, and sync says that it can't go on.</summary>
        [Theory]
        [InlineData(1L << 53)]
        [InlineData((1L << 53) - 1)]
        public void ANotepadThatTookSuchACountKeepsItsNotes(long count)
        {
            _devices.On("pc");
            Make("a", "<P>start</P>");
            Same("pc", "phone");
            _devices.On("pc");
            _devices.Notepad.Together(() => ((ISyncStore)_devices.Notepad).Count = count);
            Type(Find("a"), "a", "<P>goes on</P>");
            Make("b", "<P>new</P>");
            Assert.True(PretendDevices.Now(_devices.Loop.Pass(CancellationToken.None)));
            Assert.Equal(SyncStop.UsedUp, _devices.Loop.Status!.Stopped);
            _devices.Restart();
            Assert.True(PretendDevices.Now(_devices.Loop.Pass(CancellationToken.None)));
            Assert.Equal(SyncStop.UsedUp, _devices.Loop.Status!.Stopped);
            Assert.Equal("goes on", Text(Find("a")));
            Assert.Equal("new", Text(Find("b")));
        }

        [Fact]
        public void AKindThisVersionDoesNotKnowIsPassedOnAndLeftAlone()
        {
            _devices.On("pc");
            Make("a");
            var mood = SyncItem.New("mood", SyncId.Parse(new('7', 32))).Write(PretendDevices.IdOf("newer"), 1, [new("name", PartType.Last, PartValue.Of([1]))]);
            _devices.Put("newer", mood);
            Same("pc", "phone");
            _devices.LoseServer();
            _devices.On("pc");
            _devices.Talk("pc");
            Assert.Equal(mood.ToBytes(), _devices.Server[mood.Name].ToBytes());
        }

        // ---- What a pass may and may not do ----

        [Fact]
        public void ASaveIsNoNewsForTheDeviceThatMadeIt()
        {
            _devices.On("pc");
            long id = Make("a", "<P>start</P>");
            Same("pc", "phone");
            _devices.On("pc");
            NoteStore.HistoryInterval = TimeSpan.FromDays(1);
            try
            {
                Type(id, "a", "<P>more</P>");
                int versions = NoteStore.ListHistory(id).Count;
                Assert.Empty(_devices.Talk("pc").Notes);
                Assert.Equal(versions, NoteStore.ListHistory(id).Count);
            }
            finally { NoteStore.HistoryInterval = TimeSpan.FromMinutes(10); }
        }

        [Fact]
        public void ANoteSavedWhileALongTextIsOnItsWayLosesNeitherText()
        {
            _devices.On("pc");
            Make("a", "<P>start</P>");
            Same("pc", "phone");
            string text = string.Join(" ", Enumerable.Range(0, 60_000).Select(i => i.ToString()));
            _devices.On("pc");
            Type(Find("a"), "a", "<P>" + text + "</P>");
            _devices.Talk("pc");
            _devices.Talk("phone", files: false);
            Type(Find("a"), "a", "<P>typed meanwhile</P>");
            Same("pc", "phone");
            Assert.Equal([text, "typed meanwhile"], NoteStore.List<NoteRecord>().Select(n => Text(n.Id)).OrderBy(t => t, StringComparer.Ordinal));
        }

        [Fact]
        public void NothingIsShownOrWrittenOverAChangeThatNobodyHasHeardOf()
        {
            _devices.On("pc");
            Make("a", "<P>start</P>");
            Same("pc", "phone");
            _devices.On("pc");
            Type(Find("a"), "a", "<P>from the pc</P>");
            _devices.Talk("pc");
            _devices.On("phone");
            var theirs = _devices.Server.Values.Single(i => i.Kind == "note");
            Type(Find("a"), "a", "<P>from the phone</P>");
            Assert.True(_devices.Notepad.Together(() => Assert.False(_devices.Notepad.Ready(theirs))));
            Assert.Throws<InvalidOperationException>(() => _devices.Notepad.Together(() => _devices.Notepad.Write([theirs])));   // the book doesn't have it
            Assert.Throws<InvalidOperationException>(() => _devices.Notepad.Together(() =>
            {
                Assert.Equal(SyncRefusal.None, _devices.Hear(theirs));
                _devices.Notepad.Write(_devices.Book.Show(_ => true));
            }));
            Assert.Equal("from the phone", Text(Find("a")));
            Same("pc", "phone");
            Assert.Equal(["from the pc", "from the phone"], NoteStore.List<NoteRecord>().Select(n => Text(n.Id)).OrderBy(t => t, StringComparer.Ordinal));
        }

        [Fact]
        public void APassThatEndsInTheMiddleChangesNothing()
        {
            Start();
            _devices.On("phone");
            Type(Find("a"), "a", "<P>from the phone</P>");
            NoteStore.RenameGroup("Work", "Job");
            // The app ends, or a step that was reported never came to the book. Either way the next pass has to find it again.
            Assert.Throws<TimeoutException>(() => _devices.Notepad.Together(() =>
            {
                foreach (var step in _devices.Notepad.Changes()) _devices.Notepad.Write(_devices.Book.Change(step));
                throw new TimeoutException();
            }));
            Assert.Throws<InvalidOperationException>(() => _devices.Notepad.Together(() => Assert.NotEmpty(_devices.Notepad.Changes())));
            Assert.Empty(_devices.Outbox());
            Same("pc", "phone");
            _devices.On("pc");
            Assert.Equal(("from the phone", "Job" + Sep + "Now"), (Text(Find("a")), Row("a").Notebook));

            // And what the book shows has to come into the notepad, or the next pass would take the old text for a change.
            var theirs = _devices.Server.Values.Single(i => i.Kind == "note");
            var newer = theirs.Write(PretendDevices.IdOf("newer"), theirs.HighestCount + 1, [new("pin", PartType.Last, PartValue.Of([1]))]);
            _devices.Put("newer", newer);
            Assert.Throws<InvalidOperationException>(() => _devices.Notepad.Together(() =>
            {
                Assert.Equal(SyncRefusal.None, _devices.Hear(newer));
                Assert.Empty(_devices.Notepad.Changes());
                Assert.Single(_devices.Book.Show(_devices.Notepad.Ready));
            }));
            Same("pc", "phone");
            Assert.True(Row("a").Pinned);
        }

        [Fact]
        public void APassIsRefusedOnceTheNotepadIsClosed()
        {
            _devices.On("pc");
            var (pad, loop) = (_devices.Notepad, _devices.Loop);
            Assert.True(pad.Together(() => { }));
            Assert.True(PretendDevices.Now(loop.Pass(CancellationToken.None)));
            NoteStore.Close();
            Assert.False(pad.Together(() => throw new InvalidOperationException("It ran.")));
            Assert.False(PretendDevices.Now(loop.Pass(CancellationToken.None)));
            NoteStore.Open();
            Assert.False(pad.Together(() => throw new InvalidOperationException("It ran.")));   // the same file, and another connection
            Assert.False(PretendDevices.Now(loop.Pass(CancellationToken.None)));
        }

        [Theory]
        [InlineData("deleted", true)]
        [InlineData("deleted", false)]
        [InlineData("in the trash", true)]
        [InlineData("in the trash", false)]
        public void SomebodyIsAskedBeforeManyNotesDisappear(string how, bool yes)
        {
            _devices.On("pc");
            for (int i = 0; i < 30; i++) Make("n" + i, "<P>text " + i + "</P>");
            Same("pc", "phone");
            _devices.On("phone");
            foreach (var note in NoteStore.List<NoteRecord>().Take(25))
                if (how == "deleted") NoteStore.Delete(note.Id); else NoteStore.Trash(note.Id);
            NoteStore.DeleteTag("Yellow");
            _devices.Talk("phone");
            _devices.Talk("pc");
            Assert.Equal(30, Titles().Count);
            Assert.DoesNotContain("Yellow", TagNames());   // nobody is asked about a tag
            var asked = _devices.Loop.Status?.Vanished ?? throw new InvalidOperationException("Nobody asks.");
            Assert.Equal((25, 30, "phone"), (asked.Items, asked.Of, Assert.Single(asked.By)));

            Assert.True(PretendDevices.Now(_devices.Loop.Answer(asked, yes, CancellationToken.None)));
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                Assert.Equal(yes ? 5 : 30, Titles().Count);
                Assert.Equal(yes && how != "deleted" ? 25 : 0, NoteStore.ListTrash<NoteRecord>().Count);
                Assert.All(NoteStore.List<NoteRecord>(), n => Assert.Equal("text " + n.Title.Substring(1), Text(n.Id)));
            }
        }

        /// <summary>More notes than the loop shows in one transaction, all in a group and with a tag.</summary>
        private static void MakeMany(int notes)
        {
            NoteStore.AddGroup("Work");
            for (int i = 0; i < notes; i++)
            {
                long id = Make("n" + i, "<P>text " + i + "</P>");
                NoteStore.SetNoteGroup(id, "Work");
                NoteStore.SetNoteTags(id, "Mine");
            }
        }

        private static T Ask<T>(string sql)
        {
            using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={NoteStore.DbPath};Pooling=False");
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = sql;
            return (T)cmd.ExecuteScalar()!;
        }

        [Fact]
        public void ManyNotesArriveWithTheirGroupsAndTagsAndEachIsWrittenOnce()
        {
            _devices.On("pc");
            MakeMany(250);
            _devices.Talk("pc");
            _devices.On("phone");
            Make("mine");
            _devices.Transactions.Clear();
            _devices.Talk("phone");
            Assert.True(_devices.Transactions.Count(t => t.Notes.Count > 0) > 1);
            Assert.Equal([], _devices.Transactions.SelectMany(t => t.Notes).GroupBy(n => n).Where(n => n.Count() > 1).Select(n => n.Key));
            Assert.All(NoteStore.List<NoteRecord>().Where(n => n.Title != "mine"), n => Assert.Equal(("Work", "Mine"), (n.Notebook, n.Tags)));
            Assert.Equal(251, Ask<long>("SELECT count(DISTINCT sort_order) FROM notes"));   // each has a place of its own in the list
        }

        [Fact]
        public void TheFirstPassOverManyNotesStopsInBetweenAndLosesNothingThatChangesMeanwhile()
        {
            _devices.Roles["phone"] = new(null, null);
            _devices.On("phone", sync: false);
            NoteStore.AddGroup("Work");   // before sync, so it's the same group on both
            _devices.Settle("phone");
            NoteStore.SetGroupColor("Work", "#123456");
            NoteStore.RenameTag("Red", "Urgent");
            _devices.Settle("phone");

            _devices.On("pc", sync: false);
            NoteStore.AddGroup("Plans");
            MakeMany(260);
            for (int i = 0; i < 10; i++) NoteStore.SetNoteTags(Find("n" + i), "Red");
            NoteStore.SetNoteGroup(Find("n9"), "work");
            _devices.Roles["pc"] = new("Plans", null);
            List<string> told = [], left = [];
            _devices.Between = () =>
            {
                if (told.Count > 0) return;
                var notes = NoteStore.List<NoteRecord>().ToLookup(n => _devices.Notepad.Get(new("note", SyncId.Parse(NoteStore.NoteSyncId(n.Id) ?? ""))) != null, n => n.Title);
                if (!notes[true].Any()) return;
                told.AddRange(notes[true]);
                left.AddRange(notes[false]);
                Assert.NotEmpty(left);
                foreach (var some in new[] { told, left })
                {
                    Type(Find(some[0]), some[0], "<P>typed meanwhile</P>");
                    NoteStore.SetNoteGroup(Find(some[1]), "Plans");
                    NoteStore.SetNoteGroup(Find(some[2]), "");   // neither the group nor the tag has been reported yet
                    NoteStore.SetNoteTags(Find(some[3]), "");
                    NoteStore.Trash(Find(some[4]));
                    NoteStore.Delete(Find(some[5]));
                }
                Make("new");
                NoteStore.RenameGroup("Plans", "Plots");
                _devices.Roles["pc"] = new("Plots", null);
            };
            _devices.On("pc");
            _devices.Transactions.Clear();
            _devices.Talk("pc");
            Assert.NotEmpty(told);
            Assert.All(_devices.Transactions, t => Assert.True(t.Roles is null or { Templates: "Plots" }));   // or the app would forget its choice
            _devices.Between = null;
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                Assert.Equal(["Plots", "Work"], Groups());
                Assert.Equal("#123456", NoteStore.ListGroupTree().Single(g => g.Path == "Work").Color);
                Assert.DoesNotContain("Red", TagNames());
                Assert.Equal("Plots", _devices.Roles[device].Templates);
                Assert.Equal((257, 2), (NoteStore.List<NoteRecord>().Count, NoteStore.ListTrash<NoteRecord>().Count));
                foreach (var some in new[] { told, left })
                {
                    Assert.Equal("typed meanwhile", Text(Find(some[0])));
                    Assert.Equal(("Plots", "", ""), (Row(some[1]).Notebook, Row(some[2]).Notebook, Row(some[3]).Tags));
                }
                Assert.Equal(257 - 2 - 2 - 1, NoteStore.List<NoteRecord>().Count(n => n.Notebook == "Work"));   // without those in Plots, those taken out, and the new one
            }
        }

        [Theory]
        [InlineData("phone")]    // the same others again
        [InlineData("laptop")]   // others, over an empty server
        public void ANotepadThatForgetsWhatItSyncedWithKeepsItsNotesAndTellsAllOfThemAgain(string other)
        {
            Start();
            _devices.Roles["pc"] = new("Work", null);
            _devices.Roles[other] = new(null, null);
            _devices.On("pc");
            Put(NoteStore.Create("p"), "p", NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Create(NodeKind.InlineUIContainer, NoteNode.Image(new NotePicture(Photo, "jpeg"))))));
            Same("pc", "phone");
            string before = _devices.Show("pc");
            _devices.TurnOff();
            Assert.Empty(_devices.Notepad.All());
            Assert.Empty(_devices.Notepad.Notes(""));
            Assert.Equal(0, _devices.Notepad.Count);
            Assert.Equal(before, _devices.Show("pc"));

            if (other == "laptop") _devices.LoseServer();
            _devices.Restart();
            Same("pc", other);
            Assert.Equal(before, _devices.Show("pc"));
            Assert.Equal(("Work", "Work"), (_devices.Roles["pc"].Templates, _devices.Roles[other].Templates));
        }

        [Fact]
        public void TheStatusKnowsWhatWasNotSentYet()
        {
            Start();
            _devices.On("pc");
            _devices.Talk("pc");
            Make("b");
            NoteStore.SetTagColor("Yellow", "#123456");
            Assert.Equal(2, _devices.Notepad.NotReported());
            Assert.True(PretendDevices.Now(_devices.Loop.Refresh(CancellationToken.None)));
            Assert.Equal((SyncState.Working, 2), (_devices.Loop.Status?.State, _devices.Loop.Status?.ToSend));
            _devices.Talk("pc");
            Assert.Equal((SyncState.UpToDate, 0), (_devices.Loop.Status?.State, _devices.Loop.Status?.ToSend));
        }

        [Fact]
        public void AServerThatLostEverythingGetsItAllAgain()
        {
            var sketch = Sketch("on the beach");
            _devices.On("pc");
            Put(NoteStore.Create("a"), "a", With("text", Picture(Photo, "jpeg"), Picture(Png(1), named: sketch)), sketch);
            Make("long", "<P>" + string.Join(" ", Enumerable.Range(0, 60_000).Select(i => i.ToString())) + "</P>");
            Same("pc", "phone");
            _devices.LoseServer();
            Same("pc", "laptop");
            _devices.On("laptop");
            Assert.Equal([Photo, Png(1)], Pictures(Find("a")).Select(File));
        }

        // ---- Groups, tags, pin and color ----

        private const string Sep = NoteStore.GroupSep;
        private static NoteStore.NoteRow Row(string title) => NoteStore.CaptureRow(Find(title)) ?? throw new InvalidOperationException("No such note.");
        private static List<string> Groups() => [.. NoteStore.ListGroupTree().Select(g => g.Path.Replace(Sep, "/")).OrderBy(g => g, StringComparer.Ordinal)];
        private static List<string> TagNames() => [.. NoteStore.ListTags().Select(t => t.Name).OrderBy(t => t, StringComparer.Ordinal)];

        /// <summary>Two devices with the same notepad: the note "a" in Work/Now, with two tags.</summary>
        private void Start()
        {
            _devices.On("pc");
            long id = Make("a");
            NoteStore.AddGroup("Work");
            NoteStore.AddGroup("Work" + Sep + "Now", "Work");
            NoteStore.SetNoteGroup(id, "Work" + Sep + "Now");
            NoteStore.SetNoteTags(id, "Red, Blue");
            Same("pc", "phone");
        }

        [Fact]
        public void GroupTagsPinAndColorArrive()
        {
            Start();
            _devices.On("phone");
            Assert.Equal(("Work" + Sep + "Now", "Red, Blue"), (Row("a").Notebook, Row("a").Tags));
            NoteStore.SetPinned(Find("a"), true);
            NoteStore.SetTitleColor(Find("a"), "#112233");
            NoteStore.SetNoteTags(Find("a"), "Blue, Green");
            NoteStore.SetNoteGroup(Find("a"), "Work");
            NoteStore.SetGroupColor("Work", "#445566");
            NoteStore.SetTagColor("Blue", "#778899");
            Same("pc", "phone");
            _devices.On("pc");
            Assert.Equal(("Work", "Blue, Green", true, "#112233"), (Row("a").Notebook, Row("a").Tags, Row("a").Pinned, Row("a").TitleColor));
            Assert.Contains(NoteStore.ListTags(), t => t is ("Blue", "#778899"));

            NoteStore.SetPinned(Find("a"), false);
            NoteStore.SetTitleColor(Find("a"), "");
            NoteStore.SetNoteTags(Find("a"), "");
            NoteStore.SetNoteGroup(Find("a"), "");
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Equal(("", "", false, ""), (Row("a").Notebook, Row("a").Tags, Row("a").Pinned, Row("a").TitleColor));
        }

        [Fact]
        public void ChangesOfDifferentThingsBothCount()
        {
            Start();
            _devices.On("pc");
            NoteStore.SetPinned(Find("a"), true);
            NoteStore.SetNoteTags(Find("a"), "Red, Blue, Green");
            _devices.On("phone");
            Type(Find("a"), "a", "<P>new</P>");
            NoteStore.SetNoteTags(Find("a"), "Blue");
            Same("pc", "phone");
            Assert.Equal(("new", true, "Blue, Green"), (Text(Find("a")), Row("a").Pinned, Row("a").Tags));
            Assert.Equal(["a"], Titles());
        }

        [Fact]
        public void ARenamedGroupIsOneChange()
        {
            Start();
            _devices.On("pc");
            for (int i = 0; i < 5; i++) NoteStore.SetNoteGroup(Make("n" + i), "Work" + Sep + "Now");
            Same("pc", "phone");
            _devices.On("pc");
            NoteStore.RenameGroup("Work", "Job");
            _devices.Pass("pc");
            Assert.Equal("group", Assert.Single(_devices.Outbox()).Kind);
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Equal(["Job", "Job/Now"], Groups());
            Assert.All(NoteStore.List<NoteRecord>(), n => Assert.Equal("Job" + Sep + "Now", n.Notebook));
        }

        [Fact]
        public void ARenamedTagIsOneChange()
        {
            Start();
            _devices.On("pc");
            NoteStore.RenameTag("Red", "Urgent");
            _devices.Pass("pc");
            Assert.Equal("tag", Assert.Single(_devices.Outbox()).Kind);
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Equal("Urgent, Blue", Row("a").Tags);
            Assert.DoesNotContain("Red", TagNames());
        }

        [Fact]
        public void TwoNamesCanSwap()
        {
            Start();
            _devices.On("pc");
            NoteStore.AddGroup("Home");
            NoteStore.SetNoteGroup(Make("b"), "Home");
            Same("pc", "phone");
            _devices.On("pc");
            foreach (var (from, to) in new[] { ("Work", "x"), ("Home", "Work"), ("x", "Home") }) NoteStore.RenameGroup(from, to);
            foreach (var (from, to) in new[] { ("Red", "x"), ("Blue", "Red"), ("x", "Blue") }) NoteStore.RenameTag(from, to);
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Equal(("Home" + Sep + "Now", "Blue, Red", "Work"), (Row("a").Notebook, Row("a").Tags, Row("b").Notebook));
        }

        // Somebody gives one another name and its old name to a second one. The connection breaks off when only the second
        // one's new name has arrived, so for a while two have the same name, and nothing says that there is more to come.
        [Theory]
        [InlineData("group", false)]
        [InlineData("group", true)]   // and the same by moving them
        [InlineData("tag", false)]
        public void TwoNamesThatOnlyMeetOnTheWayStayTwo(string kind, bool moved)
        {
            bool group = kind == "group";
            string box = moved ? "Box" + Sep : "";
            string Id(string name) => (group ? NoteStore.GroupSyncId(name) : NoteStore.TagSyncId(name)) ?? "";
            string First(string name) => name;
            string Second(string name) => moved ? box + name : name + " 2";
            string FirstThen(string name) => moved ? "Old" + Sep + name : "Old " + name;
            void Change(string from, string to)
            {
                if (moved) Assert.True(NoteStore.MoveGroup(from, NoteStore.GroupParentOf(to), null));
                else if (group) NoteStore.RenameGroup(from, to);
                else NoteStore.RenameTag(from, to);
            }
            string Of(string note) => group ? Row(note).Notebook : Row(note).Tags;
            Start();
            if (moved) foreach (string name in new[] { "Box", "Old" }) NoteStore.AddGroup(name);
            foreach (string name in Many)
            {
                foreach (string one in new[] { First(name), Second(name) })
                {
                    if (group) NoteStore.AddGroup(one, NoteStore.GroupParentOf(one)); else NoteStore.AddTag(one, "#111111");
                    long id = Make("in " + one);
                    if (group) NoteStore.SetNoteGroup(id, one); else NoteStore.SetNoteTags(id, one);
                }
            }
            Same("pc", "phone");

            _devices.On("pc");
            var late = new HashSet<string>(Many.Select(n => Id(First(n))));
            foreach (string name in Many)
            {
                Change(First(name), FirstThen(name));
                Change(Second(name), name);
            }
            _devices.Pass("pc");
            var all = _devices.Outbox();
            Assert.Equal(2 * Many.Length, all.Count);
            _devices.Hear("phone", all.Where(i => !late.Contains(i.Id.ToString())));
            _devices.Pass("phone");   // the next try, before anything new is there
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                foreach (string name in Many) Assert.Equal((FirstThen(name), name), (Of("in " + First(name)), Of("in " + Second(name))));
            }
            Assert.DoesNotContain(_devices.Notepad.All(), e => e.State?.Shown("into")?.Here != null);
        }

        // The same break in the middle of taking a group out of another one and putting that one into it. Until the first half is
        // there, each of them is inside the other.
        [Fact]
        public void TwoGroupsThatAreInEachOtherOnlyOnTheWayEndUpAsSomebodyPutThem()
        {
            Start();
            _devices.On("pc");
            foreach (string name in Many)
            {
                NoteStore.AddGroup(name);
                NoteStore.AddGroup(name + Sep + name + " in", name);
            }
            Same("pc", "phone");

            _devices.On("pc");
            var late = new HashSet<string>(Many.Select(n => NoteStore.GroupSyncId(n + Sep + n + " in") ?? ""));
            foreach (string name in Many)
            {
                Assert.True(NoteStore.MoveGroup(name + Sep + name + " in", "", null));
                Assert.True(NoteStore.MoveGroup(name, name + " in", null));
            }
            _devices.Pass("pc");
            var all = _devices.Outbox();
            Assert.Equal(2 * Many.Length, all.Count);
            _devices.Hear("phone", all.Where(i => !late.Contains(i.Id.ToString())));
            _devices.Pass("phone");
            Same("pc", "phone");
            Assert.Equal([.. Many.SelectMany(n => new[] { n + " in", n + " in/" + n }), "Work", "Work/Now"], Groups());
        }

        [Fact]
        public void AMovedGroupTakesEverythingInItAlong()
        {
            Start();
            _devices.On("phone");
            NoteStore.AddGroup("Old");
            Assert.True(NoteStore.MoveGroup("Work", "Old", null));
            Same("pc", "phone");
            _devices.On("pc");
            Assert.Equal(["Old", "Old/Work", "Old/Work/Now"], Groups());
            Assert.Equal("Old" + Sep + "Work" + Sep + "Now", Row("a").Notebook);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]   // and the one on top gets another name at the same time
        public void TwoGroupsMovedIntoEachOtherAreBothStillThere(bool renamed)
        {
            Start();
            _devices.On("pc");
            NoteStore.AddGroup("Home");
            NoteStore.SetNoteGroup(Make("b"), "Home");
            Same("pc", "phone");
            _devices.On("pc");
            Assert.True(NoteStore.MoveGroup("Work", "Home", null));
            _devices.On("phone");
            Assert.True(NoteStore.MoveGroup("Home", "Work", null));
            Same("pc", "phone");
            Assert.Equal(3, Groups().Count);
            Assert.All(new[] { "a", "b" }, t => Assert.Contains(Row(t).Notebook.Replace(Sep, "/"), Groups()));
            // And it can still be put in order by hand.
            string top = NoteStore.ListGroupTree().Single(g => g.Parent.Length == 0).Path, other = top == "Work" ? "Home" : "Work";
            string name = renamed ? "Top" : top;
            NoteStore.RenameGroup(top, name);
            Assert.True(NoteStore.MoveGroup(name + Sep + other, "", null));
            Same("pc", "phone");
            Assert.Equal(new[] { other, name, (top == "Work" ? name : other) + "/Now" }.OrderBy(g => g, StringComparer.Ordinal), Groups());
        }

        [Fact]
        public void TheSameGroupAndTagMadeOnTwoDevicesBecomeOne()
        {
            Start();
            foreach (var (device, title) in new[] { ("pc", "from pc"), ("phone", "from phone") })
            {
                _devices.On(device);
                NoteStore.AddGroup("Music");
                NoteStore.AddGroup("Music" + Sep + "Songs", "Music");
                NoteStore.AddTag("Loud", device == "pc" ? "#111111" : "#222222");
                long id = Make(title);
                NoteStore.SetNoteGroup(id, "Music" + Sep + "Songs");
                NoteStore.SetNoteTags(id, "Loud");
            }
            Same("pc", "phone");
            Assert.Equal(["Music", "Music/Songs", "Work", "Work/Now"], Groups());
            Assert.Single(TagNames(), "Loud");
            foreach (string title in new[] { "from pc", "from phone" }) Assert.Equal(("Music" + Sep + "Songs", "Loud"), (Row(title).Notebook, Row(title).Tags));
        }

        // The IDs are random and the lower one stays, so with this many names both devices lose some.
        private static readonly string[] Many = ["Alpha", "Bravo", "Charlie", "Delta", "Echo", "Foxtrot", "Golf", "Hotel"];

        [Fact]
        public void WhatIsPutIntoAGroupOrTagThatWasJoinedMeanwhileIsNotLost()
        {
            Start();
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                foreach (string name in Many) { NoteStore.AddGroup(name); NoteStore.AddTag(name, "#111111"); }
            }
            _devices.Talk("pc");
            _devices.Talk("phone");   // joins them, and the pc has not heard of it
            _devices.On("pc");
            foreach (string name in Many)
            {
                long id = Make("in " + name);
                NoteStore.SetNoteGroup(id, name);
                NoteStore.SetNoteTags(id, name);
                NoteStore.AddGroup(name + Sep + "Sub", name);
            }
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                foreach (string name in Many) Assert.Equal((name, name), (Row("in " + name).Notebook, Row("in " + name).Tags));
                Assert.Equal(2 + 2 * Many.Length, Groups().Count);
            }

            // One name is one group from now on, whatever is done to it.
            foreach (string name in Many) { NoteStore.RenameGroup(name, "New " + name); NoteStore.RenameTag(name, "New " + name); }
            Same("pc", "phone");
            _devices.On("pc");
            foreach (string name in Many) Assert.Equal(("New " + name, "New " + name), (Row("in " + name).Notebook, Row("in " + name).Tags));
            foreach (string name in Many) { NoteStore.DeleteGroup("New " + name); NoteStore.DeleteTag("New " + name); }
            Same("pc", "phone");
            Assert.Equal(["Work", "Work/Now"], Groups());
            Assert.All(Many, name => Assert.DoesNotContain(TagNames(), t => t.Contains(name)));
            foreach (string name in Many) Assert.Equal(("", ""), (Row("in " + name).Notebook, Row("in " + name).Tags));
        }

        [Fact]
        public void TwoGroupsOfOneNameGoAlongWhenSomebodyMovesThem()
        {
            Start();
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                foreach (string name in Many)
                {
                    NoteStore.AddGroup(name);
                    NoteStore.SetNoteGroup(Make(name + " from " + device), name);
                }
            }
            Same("pc", "phone");
            NoteStore.AddGroup("Box");
            foreach (string name in Many) Assert.True(NoteStore.MoveGroup(name, "Box", null));
            Same("pc", "phone");
            Assert.Equal(["Box", .. Many.Select(name => "Box/" + name), "Work", "Work/Now"], Groups());
            foreach (string name in Many)
                foreach (string device in new[] { "pc", "phone" }) Assert.Equal("Box" + Sep + name, Row(name + " from " + device).Notebook);
        }

        // Of two with the same name, the one with the lower ID is shown. It can be the one that nobody gave a color.
        [Theory]
        [InlineData("group")]
        [InlineData("tag")]   // one that a note names, and nothing else knows it there
        public void OneWithoutAColorGetsTheOneThatTheOthersGaveIt(string kind)
        {
            bool group = kind == "group";
            void Everywhere(string color, string start = "")
            {
                Same("pc", "phone", "laptop");
                foreach (string device in new[] { "pc", "phone", "laptop" })
                {
                    _devices.On(device);
                    var colors = group ? NoteStore.ListGroupTree().ToDictionary(g => g.Path, g => g.Color) : NoteStore.ListTags().ToDictionary(t => t.Name, t => t.Color);
                    Assert.Equal(Many.Select(_ => color), Many.Select(name => colors[start + name]));
                    foreach (string name in Many) Assert.Equal(start + name, group ? Row("laptop " + name).Notebook : Row("laptop " + name).Tags);
                }
            }
            void Paint(string name, string color) { if (group) NoteStore.SetGroupColor(name, color); else NoteStore.SetTagColor(name, color); }
            Start();
            _devices.On("pc");
            foreach (string name in Many)
            {
                if (group) NoteStore.AddGroup(name); else NoteStore.AddTag(name, "");
                Paint(name, "#112233");
            }
            Same("pc", "phone");

            _devices.On("laptop", sync: false);
            foreach (string name in Many)
            {
                if (group) NoteStore.AddGroup(name);
                long id = Make("laptop " + name);
                if (group) NoteStore.SetNoteGroup(id, name); else NoteStore.SetNoteTags(id, name);
            }
            Everywhere("#112233");
            foreach (string name in Many) Paint(name, "#445566");
            Everywhere("#445566");
            if (!group) return;

            foreach (string name in Many) Paint(name, "");
            Everywhere("");
            foreach (string name in Many) Paint(name, "#112233");
            Everywhere("#112233");
            foreach (string name in Many)   // both before anybody hears of one
            {
                Paint(name, "");
                NoteStore.RenameGroup(name, "New " + name);
            }
            Everywhere("", "New ");
        }

        // What arrives comes in portions. A group whose parent is in a later one is on top until then, or once its parent is gone.
        [Fact]
        public void SubgroupsOfOneNameThatArriveApartFromTheirGroupsAreNotTakenForEachOther()
        {
            _devices.Slow = true;
            Start();
            foreach (string name in Many)
            {
                NoteStore.AddGroup(name + Sep + "Sub", name);
                NoteStore.SetNoteGroup(Make("in " + name), name + Sep + "Sub");
            }
            NoteStore.AddGroup("Sub", "");
            NoteStore.SetNoteGroup(Make("on top"), "Sub");
            string[] all = [.. Many.SelectMany(name => new[] { name, name + "/Sub" }), "Sub", "Work", "Work/Now"];
            Same("pc", "phone");
            Assert.Equal(all, Groups());
            foreach (string name in Many) Assert.Equal(name + Sep + "Sub", Row("in " + name).Notebook);
            Assert.Equal("Sub", Row("on top").Notebook);

            _devices.On("pc");
            foreach (string name in Many) NoteStore.DeleteGroup(name);
            Same("pc", "phone");
            Assert.Equal(["Sub", "Work", "Work/Now"], Groups());
            foreach (string name in Many) Assert.Equal("", Row("in " + name).Notebook);
            Assert.Equal("Sub", Row("on top").Notebook);
        }

        // Somebody with many groups is still sending them.
        [Fact]
        public void SubgroupsOfOneNameWhoseGroupsAreStillOnTheirWayAreNotTakenForEachOther()
        {
            Start();
            _devices.On("pc");
            foreach (string name in Many)
            {
                NoteStore.AddGroup(name + Sep + "Sub", name);
                NoteStore.AddGroup(name + Sep + "Sub" + Sep + "Low", name + Sep + "Sub");
                NoteStore.SetNoteGroup(Make("in " + name), name + Sep + "Sub");
            }
            _devices.Pass("pc");
            var above = new HashSet<string>(Many.Select(name => NoteStore.GroupSyncId(name) ?? ""));
            var all = _devices.Outbox();
            Assert.Equal(Many.Length, all.Count(i => above.Contains(i.Id.ToString())));
            _devices.Hear("phone", all.Where(i => !above.Contains(i.Id.ToString())));
            _devices.Pass("phone");
            Same("pc", "phone");
            Assert.Equal([.. Many.SelectMany(name => new[] { name, name + "/Sub", name + "/Sub/Low" }), "Work", "Work/Now"], Groups());
            foreach (string name in Many) Assert.Equal(name + Sep + "Sub", Row("in " + name).Notebook);
        }

        [Fact]
        public void ADeviceThatDeletesItsOwnGroupDoesNotDeleteTheOtherOnesOfThatName()
        {
            Start();
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                foreach (string name in Many) NoteStore.AddGroup(name);
            }
            _devices.On("pc");
            foreach (string name in Many) NoteStore.SetNoteGroup(Make("in " + name), name);
            _devices.Talk("phone");
            _devices.Talk("pc");   // the pc joins them
            _devices.On("phone");
            foreach (string name in Many) NoteStore.DeleteGroup(name);   // the phone has only seen its own, empty ones
            Same("pc", "phone");
            foreach (string name in Many) Assert.Equal(name, Row("in " + name).Notebook);
        }

        [Fact]
        public void OneGroupForTemplatesAndDailyNotesCanBeJoined()
        {
            Start();
            for (int i = 0; i < Many.Length; i++)
            {
                foreach (string device in new[] { "pc", "phone" })
                {
                    _devices.On(device);
                    NoteStore.AddGroup(Many[i]);
                    _devices.Roles[device] = new(Many[i], Many[i]);
                }
                Same("pc", "phone");
                Assert.Equal(new(Many[i], Many[i]), _devices.Roles["pc"]);
            }
        }

        [Fact]
        public void AGroupOnlyANoteKnowsArrivesToo()
        {
            Start();
            _devices.On("pc");
            NoteStore.SetNoteGroup(Find("a"), "Trips" + Sep + "Paris");   // as an import leaves it
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Equal(["Trips", "Trips/Paris", "Work", "Work/Now"], Groups());
            Assert.Equal("Trips" + Sep + "Paris", Row("a").Notebook);
        }

        [Fact]
        public void ADeletedGroupLeavesItsNotesAndUndoBringsItBack()
        {
            Start();
            _devices.On("pc");
            var undo = NoteStore.DeleteGroupWithUndo("Work") ?? throw new InvalidOperationException("Nothing was deleted.");
            NoteStore.DeleteTag("Red");
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Empty(Groups());
            Assert.Equal(("", "Blue"), (Row("a").Notebook, Row("a").Tags));

            _devices.On("pc");
            undo();
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Equal(("Work" + Sep + "Now", 2), (Row("a").Notebook, Groups().Count));
        }

        [Fact]
        public void AGroupMadeInsideADeletedOneStays()
        {
            Start();
            _devices.On("pc");
            NoteStore.DeleteGroup("Work");
            _devices.On("phone");
            NoteStore.AddGroup("Work" + Sep + "New", "Work");
            NoteStore.SetNoteGroup(Make("b"), "Work" + Sep + "New");
            Same("pc", "phone");
            Assert.Equal(["New"], Groups());
            Assert.Equal("New", Row("b").Notebook);
        }

        [Fact]
        public void AnUndoneDeletionTakesInWhatOthersPutThereMeanwhile()
        {
            Start();
            _devices.On("pc");
            var undo = NoteStore.DeleteGroupWithUndo("Work") ?? throw new InvalidOperationException("Nothing was deleted.");
            _devices.On("phone");
            NoteStore.SetNoteGroup(Make("b"), "Work");
            NoteStore.AddGroup("Work" + Sep + "New", "Work");
            Same("pc", "phone");
            Assert.Equal("", Row("b").Notebook);
            _devices.On("pc");
            undo();
            Same("pc", "phone");
            Assert.Equal(["Work", "Work/New", "Work/Now"], Groups());
            Assert.Equal("Work", Row("b").Notebook);
        }

        [Theory]
        [InlineData("its group")]
        [InlineData("its tags")]
        [InlineData("the group around its group")]
        public void ANoteShowsItsGroupAndTagsAsTheyAreSpelledThere(string which)   // one at a time, because each of them has the lists written again
        {
            Start();
            _devices.On("pc");
            NoteStore.SetNoteGroup(Find("a"), "Work");
            NoteStore.SetNoteTags(Find("a"), "Blue, Red");
            Same("pc", "phone");
            _devices.On("pc");
            // As an import leaves it. To the notepad that's the same group and the same tags.
            if (which == "its group") NoteStore.SetNoteGroup(Find("a"), "work");
            else if (which == "its tags") NoteStore.SetNoteTags(Find("a"), "BLUE,red");
            else NoteStore.SetNoteGroup(Find("a"), "WORK" + Sep + "Later");
            Same("pc", "phone");
            string group = which == "the group around its group" ? "Work" + Sep + "Later" : "Work";
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                Assert.Equal((group, "Blue, Red"), (Row("a").Notebook, Row("a").Tags));
                Assert.Equal(group == "Work" ? ["Work", "Work/Now"] : ["Work", "Work/Later", "Work/Now"], Groups());
            }
        }

        [Fact]
        public void ATagOnlyANoteKnowsArrivesToo()
        {
            Start();
            _devices.On("pc");
            NoteStore.SetNoteTags(Find("a"), "Red, Guitar");
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Equal("Red, Guitar", Row("a").Tags);
            Assert.Contains("Guitar", TagNames());
        }

        [Theory]
        [InlineData("deleted", 0)]
        [InlineData("renamed", 0)]
        [InlineData("in another color", 0)]
        [InlineData("deleted", 30)]
        [InlineData("renamed", 30)]   // with that many of its own, everything this device says counts as newer
        [InlineData("in another color", 30)]
        public void ANotepadThatJoinsTakesItsUnusedDefaultTagsAsTheOthersHaveThem(string how, int notes)
        {
            _devices.On("pc");
            Make("a");
            _devices.Settle("pc");
            if (how == "deleted") NoteStore.DeleteTag("Yellow");
            else if (how == "renamed") NoteStore.RenameTag("Yellow", "Later");
            else NoteStore.SetTagColor("Yellow", "#123456");
            _devices.Settle("pc");
            var tags = NoteStore.ListTags().OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
            _devices.On("phone", sync: false);   // a new notepad has all six of its own
            Assert.Contains(NoteStore.ListTags(), t => t is ("Yellow", "#E8D44B"));
            for (int i = 0; i < notes; i++) Make("from the phone " + i);
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                Assert.Equal(tags,NoteStore.ListTags().OrderBy(t => t.Name, StringComparer.Ordinal).ToList());
            }
        }

        [Theory]
        [InlineData("used", "#E8D44B")]
        [InlineData("used in the trash", "#E8D44B")]
        [InlineData("in another color", "#123456")]
        public void ADefaultTagThatMeansSomethingInANotepadThatJoinsStays(string how, string color)
        {
            _devices.On("pc");
            Make("a");
            _devices.Settle("pc");
            NoteStore.DeleteTag("Yellow");
            _devices.Settle("pc");
            _devices.On("phone", sync: false);
            if (how == "in another color") NoteStore.SetTagColor("Yellow", color);
            else NoteStore.SetNoteTags(Make("b"), "yellow");
            if (how == "used in the trash") NoteStore.Trash(Find("b"));
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                Assert.Contains(NoteStore.ListTags(), t => t == ("Yellow", color));
            }
        }

        [Fact]
        public void ADefaultTagThatGetsItsOldColorBackArrives()
        {
            Start();
            foreach (string color in new[] { "#123456", "#E8D44B" })
            {
                _devices.On("pc");
                NoteStore.SetTagColor("Yellow", color);
                Same("pc", "phone");
                _devices.On("phone");
                Assert.Contains(NoteStore.ListTags(), t => t == ("Yellow", color));
            }
        }

        // ---- Trash ----

        [Fact]
        public void TheTrashIsTheSameEverywhereAndEmptyingItByHandDeletesForAll()
        {
            Start();
            _devices.On("pc");
            NoteStore.Trash(Find("a"));
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Empty(Titles());
            NoteStore.Restore(Assert.Single(NoteStore.ListTrash<NoteRecord>()).Id);
            Same("pc", "phone");
            _devices.On("pc");
            NoteStore.Trash(Find("a"));
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Equal(1, NoteStore.EmptyTrash());
            Same("pc", "phone");
            _devices.On("pc");
            Assert.Empty(NoteStore.ListTrash<NoteRecord>());
            Assert.All(_devices.Server.Values.Where(i => i.Kind == "note"), i => Assert.True(i.Deleted));
        }

        [Fact]
        public void WhatOneDevicesTrashLetsGoAfterItsDaysStaysOnTheOthers()
        {
            Start();
            _devices.On("pc");
            NoteStore.Trash(Find("a"));
            Same("pc", "phone");
            _devices.On("pc");
            using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={NoteStore.DbPath};Pooling=False"))
            {
                db.Open();
                using var cmd = db.CreateCommand();
                cmd.CommandText = "DELETE FROM notes";   // as a version without sync does it
                cmd.ExecuteNonQuery();
            }
            _devices.Settle("pc", "phone");
            _devices.On("phone");
            Assert.Single(NoteStore.ListTrash<NoteRecord>());
            _devices.On("pc");
            Assert.Empty(NoteStore.ListTrash<NoteRecord>());
            Assert.Equal(["note"], _devices.Notepad.Dropped().Select(d => d.Kind));

            // A change that leaves it in the trash doesn't bring it back.
            _devices.On("phone");
            NoteStore.SetPinned(Assert.Single(NoteStore.ListTrash<NoteRecord>()).Id, true);
            _devices.Settle("pc", "phone");
            _devices.On("pc");
            Assert.Empty(NoteStore.ListTrash<NoteRecord>());
            Assert.Single(_devices.Notepad.Dropped());

            // Taken out of the trash there, it is back here too.
            _devices.On("phone");
            NoteStore.Restore(Assert.Single(NoteStore.ListTrash<NoteRecord>()).Id);
            Same("pc", "phone");
            _devices.On("pc");
            Assert.Equal("text", Text(Find("a")));
            Assert.Empty(_devices.Notepad.Dropped());
        }

        [Fact]
        public void TheTrashsOwnDaysAreNotADeletion()
        {
            Start();
            _devices.On("pc");
            long id = Find("a");
            NoteStore.Trash(id);
            Same("pc", "phone");
            _devices.On("pc");
            var row = NoteStore.CaptureRow(id) ?? throw new InvalidOperationException("No such note.");
            NoteStore.Delete(id);
            row.Deleted = DateTime.Now.AddDays(-20).ToString("yyyy-MM-dd HH:mm:ss");
            NoteStore.RestoreRow(row);   // as if it had been there for 20 days
            Same("pc", "phone");
            _devices.On("pc");
            Assert.Equal(1, NoteStore.PurgeTrash(10));
            _devices.Settle("pc", "phone");
            Assert.DoesNotContain(_devices.Server.Values, i => i.Kind == "note" && i.Deleted);
            Assert.Empty(_devices.Outbox());
            _devices.On("phone");
            Assert.Single(NoteStore.ListTrash<NoteRecord>());
        }

        [Fact]
        public void ANoteDeletedForGoodThatSomebodyWroteInMeanwhileStays()
        {
            Start();
            _devices.On("pc");
            NoteStore.DeleteForever(Find("a"));
            _devices.On("phone");
            Type(Find("a"), "a", "<P>important</P>");
            Same("pc", "phone");
            _devices.On("pc");
            Assert.Equal("important", Text(Find("a")));
            Assert.Equal(("Work" + Sep + "Now", "Red, Blue"), (Row("a").Notebook, Row("a").Tags));
        }

        // ---- Templates and daily notes ----

        [Fact]
        public void TheGroupsForTemplatesAndDailyNotesAreShared()
        {
            Start();
            _devices.Roles["laptop"] = new(null, null);   // it starts with nothing chosen, and clears nobody's choice with that
            _devices.Roles["pc"] = new("Work", "Work" + Sep + "Now");
            Same("pc", "phone", "laptop");
            Assert.Equal(new("Work", "Work" + Sep + "Now"), _devices.Roles["laptop"]);
            Assert.False(_devices.Roles.ContainsKey("phone"));   // it has no such groups and says nothing about them

            _devices.On("laptop");
            NoteStore.RenameGroup("Work", "Job");
            _devices.Roles["laptop"] = new("Job", null);
            Same("pc", "phone", "laptop");
            Assert.Equal(new("Job", null), _devices.Roles["pc"]);

            _devices.On("phone");
            NoteStore.DeleteGroup("Job");
            Same("pc", "phone", "laptop");
            Assert.Equal(new(null, null), _devices.Roles["pc"]);
        }

        [Theory]
        [InlineData("group")]
        [InlineData("tag")]
        public void ANewOneWithTheNameOfOneThatWasJoinedTakesNoNotesAlong(string kind)
        {
            const string old = "Home";
            bool group = kind == "group";
            string Id(string name) => (group ? NoteStore.GroupSyncId(name) : NoteStore.TagSyncId(name)) ?? "";
            void Add(string name) { if (group) NoteStore.AddGroup(name); else NoteStore.AddTag(name, "#123456"); }
            void Into(string note, string name) { if (group) NoteStore.SetNoteGroup(Find(note), name); else NoteStore.SetNoteTags(Find(note), name); }
            string Of(string note) => group ? Row(note).Notebook : Row(note).Tags;

            _devices.On("pc", sync: false);
            Add(old);
            Make("n");
            Into("n", old);
            Same("pc", "phone");
            _devices.On("phone");
            string goes = Id(old);
            if (group) NoteStore.RenameGroup(old, "Work"); else NoteStore.RenameTag(old, "Work");
            _devices.Talk("phone");
            _devices.On("laptop", sync: false);
            Add("Work");
            _devices.Talk("laptop");
            _devices.Talk("pc");   // it hears of the new name and of the other one at once
            Assert.Equal("Work", Of("n"));
            Assert.True(string.CompareOrdinal(Id("Work"), goes) < 0);   // the lower ID stays, so the pc's own one is the one that went

            Add(old);
            Make("m");
            Into("m", old);
            Same("pc", "phone", "laptop");
            foreach (string device in new[] { "pc", "phone", "laptop" })
            {
                _devices.On(device);
                Assert.Equal(("Work", old), (Of("n"), Of("m")));
            }
        }

        [Fact]
        public void AChoiceTheAppHasNotTakenOverYetIsNotTakenBack()
        {
            Start();
            _devices.Roles["pc"] = new("Work", null);
            _devices.Settle("pc");
            _devices.On("laptop");
            GroupRoles? Pass(GroupRoles mine) { _devices.Roles["laptop"] = mine; return _devices.Fetch("laptop").Roles; }
            Assert.Equal("Work", Pass(new(null, null))?.Templates);
            Assert.Equal("Work", Pass(new(null, null))?.Templates);   // the app stopped before it had written its settings
            Assert.DoesNotContain(_devices.Outbox(), i => i.Kind == "notepad");
            NoteStore.SyncRolesApplied(new("Work", null));
            Assert.Null(Pass(new(null, null))?.Templates);   // now somebody took it away
        }

        [Fact]
        public void SpellCheckAndSyntaxColorsAreTheNotesOwn()
        {
            _devices.On("pc");
            long id = Make("a");
            Same("pc", "phone");
            _devices.On("pc");
            NoteStore.SetSpellCheck(id, true);
            NoteStore.SetSyntaxHighlight(id, true);
            Assert.Empty(_devices.Talk("pc").Notes);
            var changed = _devices.Talk("phone").Notes;
            Assert.Equal([Find("a")], changed);   // an open note has to show it
            Assert.Equal((true, true), (Row("a").SpellCheck, Row("a").SyntaxHighlight));

            // Each by itself: one device turns one off while another one types.
            NoteStore.SetSpellCheck(Find("a"), false);
            _devices.On("pc");
            Type(id, "a", "<P>more</P>");
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                Assert.Equal((false, true, "more"), (Row("a").SpellCheck, Row("a").SyntaxHighlight, Text(Find("a"))));
            }
        }

        // ---- Pictures, drawings and recordings ----

        private static readonly byte[] Photo = [0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 1, 1, 0xFF, 0xC0, 0, 17, 8, 1, 44, 1, 144, 3, 1, 1, 1, 1, 1, 1, 1, 1, 1, 7];
        private static byte[] Png(byte content) => [0x89, 0x50, 0x4E, 0x47, 13, 10, 26, 10, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 2, 0, 0, 0, 1, 0, 8, 6, 0, 0, 0, content];

        private static Attachment Sketch(string words) => new(AttachmentKind.Sketch, SketchData.Serialize([new SketchObject { Kind = SketchKind.Text, Text = words }]));
        /// <summary>Two seconds of silence.</summary>
        private static Attachment Recording()
        {
            const int rate = 8000, bytes = rate * 2;
            byte[] wav = [.. "RIFF"u8, .. BitConverter.GetBytes(36 + bytes), .. "WAVEfmt "u8, .. BitConverter.GetBytes(16), 1, 0, 1, 0, .. BitConverter.GetBytes(rate), .. BitConverter.GetBytes(rate), 1, 0, 8, 0,
                .. "data"u8, .. BitConverter.GetBytes(bytes), .. new byte[bytes]];
            return new(AttachmentKind.Recording, wav, 2000);
        }

        private static NoteNode Picture(byte[] file, string kind = "png", Attachment? named = null)
        {
            var image = NoteNode.Image(new NotePicture(file, kind)).With("MaxWidth", "560");
            return NoteNode.Create(NodeKind.InlineUIContainer, named == null ? image : image.With("ToolTip", Attachments.Marker(named.Kind, named.Hash)));
        }

        private static NoteNode With(string words, params NoteNode[] pictures) => NoteNode.Create(NodeKind.Section, NoteNode.Paragraph([NoteNode.Run(words), .. pictures]));

        private static void Put(long id, string title, NoteNode note, params Attachment[] held)
        {
            string text = NoteText.Of(note), labels = NoteText.OfSketches(note, hash => held.FirstOrDefault(a => a.Hash == hash));
            NoteStore.SaveEditorState(id, title, NotePackage.Write(note), labels.Length == 0 ? text : text + "\n" + labels, WikiLinks.Parse(text), held);
        }

        private static NoteNode Stored(long id) => NotePackage.Read(NoteStore.LoadContent(id) ?? throw new InvalidOperationException("The note is empty."));
        private static List<NoteNode> Pictures(long id) => [.. Stored(id).Descendants().Where(n => n.Kind == NodeKind.Image)];
        private static byte[] File(NoteNode picture) => (picture.Picture ?? throw new InvalidOperationException("No picture.")).Bytes;
        private static bool IsGray(NoteNode picture) => MissingPicture.Read(File(picture)) != null;

        [Fact]
        public void PicturesDrawingsAndRecordingsArrive()
        {
            var sketch = Sketch("on the beach");
            var recording = Recording();
            _devices.On("pc");
            Put(NoteStore.Create("a"), "a", With("text", Picture(Photo, "jpeg"), Picture(Png(1), named: sketch), Picture(Png(2), named: recording)), sketch, recording);
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Equal([Photo, Png(1), Png(2)], Pictures(Find("a")).Select(File));
            Assert.Equal(sketch.Payload, NoteStore.GetAttachment(sketch.Hash)?.Payload);
            Assert.Equal((AttachmentKind.Recording, 2000), (NoteStore.GetAttachment(recording.Hash)?.Kind, NoteStore.GetAttachment(recording.Hash)?.DurationMs));
            Assert.Equal("a", Assert.Single(NoteStore.List<NoteRecord>("beach")).Title);   // the words in a drawing are found
            Assert.Empty(NoteStore.SyncMissing());
        }

        // ---- Drawings and recordings from before 1.6.0 ----

        private static readonly byte[] Ink = [0x00, 0xC3, 0x01, 0x02];   // what drawings were before 1.4, which only Windows reads

        /// <summary>A note as 1.5 left it: nothing in it names the drawing or the recording.</summary>
        private static long MakeOld(string title, byte[] drawing, byte[]? content = null)
        {
            long id = NoteStore.Create(title);
            Put(id, title, With("text", Picture(Photo, "jpeg"), Picture(Png(1))));
            if (content != null) NoteStore.Save(id, title, content, "text");
            NoteStore.SaveSketches(id, new Dictionary<int, byte[]> { [1] = drawing });
            NoteStore.AddRecording(id, Recording().Payload, 2000);
            return id;
        }

        [Fact]
        public void OldDrawingsAndRecordingsComeAlongWhenSyncIsTurnedOn()
        {
            _devices.On("pc", sync: false);
            long id = MakeOld("a", Sketch("on the beach").Payload), ink = MakeOld("ink", Ink), trashed = MakeOld("t", Sketch("gone").Payload);
            NoteStore.Trash(trashed);
            NoteStore.Snapshot(id, force: true);
            string modified = Row("a").Modified;
            byte[] was = NoteStore.LoadContent(id) ?? [], sound = Assert.Single(NoteStore.LoadOldRecordings(id)).Payload;

            _devices.On("pc");
            var result = _devices.Talk("pc");
            Assert.Equal([], result.Behind);
            Assert.Equal([id, ink, trashed], result.Notes.OrderBy(n => n));   // the app has to load an open one again
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                var pictures = Pictures(Find("a"));
                Assert.Equal([Photo, Png(1)], pictures.Take(2).Select(File));
                Assert.Null(pictures[0]["ToolTip"]);
                Assert.Equal(Attachments.Marker(AttachmentKind.Sketch, Sketch("on the beach").Hash), pictures[1]["ToolTip"]);
                Assert.Equal(Attachments.Marker(AttachmentKind.Recording, Attachments.HashOf(sound)), pictures[2]["ToolTip"]);
                Assert.Equal(sound, NoteStore.GetAttachment(Attachments.HashOf(sound))?.Payload);
                Assert.Equal(2000, NoteStore.GetAttachment(Attachments.HashOf(sound))?.DurationMs);
                Assert.Equal("a", Assert.Single(NoteStore.List<NoteRecord>("beach")).Title);
                Assert.Equal(Ink, NoteStore.GetAttachment(Attachments.HashOf(Ink))?.Payload);
                Assert.Equal(modified, Row("a").Modified);
                Assert.Equal(3, Pictures(Assert.Single(NoteStore.ListTrash<NoteRecord>()).Id).Count);
            }
            _devices.On("pc");
            Assert.Equal(was, NoteStore.LoadVersion(Assert.Single(NoteStore.ListHistory(id)).Id)?.Content);
            Assert.Empty(NoteStore.LoadOldRecordings(id));

            // Only once: somebody takes the drawing out, and the next pass doesn't put it on another picture.
            Put(id, "a", With("text", Picture(Photo, "jpeg"), Picture(Png(2))));
            Same("pc", "phone");
            _devices.On("phone");
            Assert.All(Pictures(Find("a")), p => Assert.Null(p["ToolTip"]));
        }

        [Fact]
        public void AnOldNoteThatCannotBeReadStaysAndIsNamed()
        {
            byte[] damaged = [.. "PK"u8, 3, 4, 9, 9, 9];
            _devices.On("pc", sync: false);
            long id = MakeOld("broken", Sketch("words").Payload, damaged);
            long empty = NoteStore.Create("empty");
            NoteStore.AddRecording(empty, Recording().Payload, 2000);   // spoken into a note with nothing in it
            _devices.On("pc");
            for (int i = 0; i < 2; i++) Assert.Equal([id], _devices.Talk("pc").Behind);
            _devices.Talk("phone");
            Assert.Equal(["empty"], Titles());
            Assert.Single(Pictures(Find("empty")));

            _devices.On("pc");
            Assert.Equal(damaged, NoteStore.LoadContent(id));
            Assert.Single(NoteStore.LoadSketches(id));
            Assert.Single(NoteStore.LoadOldRecordings(id));

            // Once somebody has written it again, it goes like any other.
            Put(id, "broken", With("text", Picture(Png(1))));
            Assert.Equal([], _devices.Talk("pc").Behind);
            _devices.Talk("phone");
            Assert.Equal(["broken", "empty"], Titles());
        }

        [Fact]
        public void AnOldNoteInUseIsTakenOverAfterwards()
        {
            _devices.On("pc", sync: false);
            long id = MakeOld("a", Sketch("words").Payload);
            byte[]? was = NoteStore.LoadContent(id);
            _devices.On("pc");
            Assert.Equal([], _devices.Talk("pc", busy: id).Behind);
            Assert.Equal(was, NoteStore.LoadContent(id));
            Assert.DoesNotContain(_devices.Server.Keys, i => i.Kind == "note");
            Same("pc", "phone");
            Assert.Equal(3, Pictures(Find("a")).Count);
        }

        [Fact]
        public void ANoteInUseWithRowsLeftFromAnOldDrawingGoesAfterwards()
        {
            _devices.On("pc", sync: false);
            long id = MakeOld("a", Sketch("words").Payload);
            NoteStore.SaveEditorState(id, "a", Rich("<P>no pictures</P>"), NoteText.Of(Notes.From("<P>no pictures</P>")), [], [], dropLegacyRecordings: true);   // the drawing's row stays, for the history
            _devices.On("pc");
            _devices.Talk("pc", busy: id);
            Same("pc", "phone");
            Assert.Equal("no pictures", Text(Find("a")));
        }

        [Fact]
        public void TwoCopiesOfAnOldNotepadTakeItOverTheSameWay()
        {
            _devices.On("pc", sync: false);
            MakeOld("a", Sketch("words").Payload);
            _devices.CopyTo("phone");
            Same("pc", "phone");
            Assert.Equal(["a"], Titles());
        }

        [Fact]
        public void ANoteIsThereBeforeItsPictures()
        {
            var sketch = Sketch("later");
            _devices.On("pc");
            Put(NoteStore.Create("a"), "a", With("text", Picture(Photo, "jpeg"), Picture(Png(1), named: sketch)), sketch);
            _devices.Talk("pc", files: false);
            _devices.Talk("phone", files: false);
            long id = Find("a");
            Assert.Equal("text", Text(id).Trim());
            Assert.All(Pictures(id), p => Assert.True(IsGray(p)));
            Assert.Equal(3, NoteStore.SyncMissing().Count);
            Assert.Null(NoteStore.SyncFileOf(Attachments.HashOf(Photo)));   // a gray one is never sent for the real one

            Type(NoteStore.Create("b"), "b", "<P>other</P>");   // a save sweeps what no note names
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Equal([Photo, Png(1)], Pictures(id).Select(File));
        }

        [Fact]
        public void EditingANoteWithAGrayPictureSendsTheRealOneBackToNobody()
        {
            _devices.On("pc");
            Put(NoteStore.Create("a"), "a", With("text", Picture(Photo, "jpeg")));
            _devices.Talk("pc", files: false);
            _devices.Talk("phone", files: false);
            long id = Find("a");
            var picture = Assert.Single(Pictures(id));
            Put(id, "a", With("edited on the phone", NoteNode.Create(NodeKind.InlineUIContainer, picture)));
            _devices.Talk("phone", files: false);
            _devices.Talk("pc", files: false);
            _devices.On("pc");
            Assert.Equal("edited on the phone", Text(Find("a")).Trim());
            Assert.Equal(Photo, File(Assert.Single(Pictures(Find("a")))));
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Equal(Photo, File(Assert.Single(Pictures(id))));
            Assert.Equal(["a"], Titles());
        }

        [Fact]
        public void BothTextsKeepTheirPicturesWhenTwoDevicesChangeANote()
        {
            _devices.On("pc");
            Put(NoteStore.Create("a"), "a", With("start", Picture(Photo, "jpeg")));
            Same("pc", "phone");
            _devices.On("pc");
            Put(Find("a"), "a", With("pc", Picture(Photo, "jpeg"), Picture(Png(1))));
            _devices.On("phone");
            Put(Find("a"), "a", With("phone", Picture(Png(2))));
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                var notes = NoteStore.List<NoteRecord>().ToDictionary(n => Text(n.Id).Trim(), n => Pictures(n.Id).Select(File).ToList());
                Assert.Equal([Photo, Png(1)], notes["pc"]);
                Assert.Equal([Png(2)], notes["phone"]);
            }
        }

        [Fact]
        public void AFileCanComeBeforeItsNoteAndWrongBytesAreNeverUsed()
        {
            _devices.On("pc");
            Put(NoteStore.Create("a"), "a", With("text", Picture(Photo, "jpeg")));
            _devices.Talk("pc", files: false);
            _devices.On("phone");
            _devices.TakeFiles(Photo, Png(9));
            _devices.Talk("phone", files: false);
            Assert.Equal(Photo, File(Assert.Single(Pictures(Find("a")))));
        }

        // ---- Files that somebody is still waiting for ----

        private static long Rows(string table)
        {
            using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={NoteStore.DbPath};Pooling=False");
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT count(*) FROM " + table;
            return cmd.ExecuteScalar() is long rows ? rows : -1;
        }

        /// <summary>As KillerNotes 2.0.1 writes to the notepad: with none of this version's functions, and without knowing of sync.</summary>
        private static void AsAnOlderVersion(string sql, byte[]? content = null)
        {
            using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={NoteStore.DbPath};Pooling=False");
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = sql;
            if (content != null) cmd.Parameters.AddWithValue("$c", content);
            cmd.ExecuteNonQuery();
        }

        [Theory]
        [InlineData("saved without them")]
        [InlineData("saved twice")]
        [InlineData("saved by an older version")]
        [InlineData("deleted by hand")]
        [InlineData("deleted by an older version")]
        public void WhatIsTakenOutOfANoteBeforeItWasSentStillReachesWhoeverNeedsIt(string how)
        {
            var sketch = Sketch("on the beach");
            NoteNode[] pictures = [Picture(Photo, "jpeg"), Picture(Png(1), named: sketch)];
            _devices.On("pc");
            long id = NoteStore.Create("a");
            Put(id, "a", With("text", pictures), sketch);
            _devices.Talk("pc", files: false);
            _devices.Talk("phone", files: false);
            Assert.All(Pictures(Find("a")), p => Assert.True(IsGray(p)));
            Put(Find("a"), "a", With("from the phone", [.. Pictures(Find("a")).Select(p => NoteNode.Create(NodeKind.InlineUIContainer, p))]));

            _devices.On("pc");
            Assert.All(_devices.Server.Values.SelectMany(i => i.Files), f => Assert.True(_devices.Book.Keeps(f)));
            switch (how)
            {
                case "saved without them": Type(id, "a", "<P>from the pc</P>"); break;
                case "saved twice": Put(id, "a", With("only one", pictures[0])); Type(id, "a", "<P>from the pc</P>"); break;
                case "saved by an older version": AsAnOlderVersion("UPDATE notes SET content = $c, plain = 'from the pc' || char(13, 10); DELETE FROM attachments", Rich("<P>from the pc</P>")); break;
                case "deleted by hand": NoteStore.DeleteForever(id); break;
                default:
                    AsAnOlderVersion("DELETE FROM notes; DELETE FROM attachments");
                    _devices.Settle("pc", "phone");
                    _devices.On("phone");
                    NoteStore.Restore(Assert.Single(NoteStore.ListTrash<NoteRecord>()).Id);   // the older version didn't say that somebody deleted it, so it's only in the trash
                    break;
            }
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                var theirs = NoteStore.List<NoteRecord>().Single(n => Text(n.Id).StartsWith("from the phone")).Id;
                Assert.Equal([Photo, Png(1)], Pictures(theirs).Select(File));
                Assert.Equal(sketch.Payload, NoteStore.GetAttachment(sketch.Hash)?.Payload);
                Assert.Equal((0, 0), (Rows("sync_files"), Rows("sync_old")));   // nothing is kept that has its place, or that nobody needs
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ASmallPictureThatWasPackedAnewIsStillSentAsTheTextNamesIt(bool gone)
        {
            var sketch = Sketch("on the beach");
            _devices.On("pc");
            long id = NoteStore.Create("a");
            Put(id, "a", With("text", Picture(Png(1), named: sketch)), sketch);
            if (gone) _devices.Talk("pc", files: false); else _devices.Pass("pc");   // the text has gone out, or it was only taken into the book
            Put(id, "a", With("text", Picture(Png(2), named: sketch)), sketch);      // Windows does this on its first save, and it is no change
            _devices.Settle("pc", "phone");
            _devices.On("phone");
            Assert.False(IsGray(Assert.Single(Pictures(Find("a")))));
            Assert.Empty(NoteStore.SyncMissing());
        }

        // ---- What somebody can do with a gray picture before the real one arrives ----

        /// <summary>The phone has the note "a" with a gray picture, and the pc has the real one.</summary>
        private (long Note, NoteNode Gray) WithGray()
        {
            _devices.On("pc");
            Put(NoteStore.Create("a"), "a", With("text", Picture(Photo, "jpeg")));
            _devices.Talk("pc", files: false);
            _devices.Talk("phone", files: false);
            var gray = Assert.Single(Pictures(Find("a")));
            Assert.True(IsGray(gray));
            return (Find("a"), gray);
        }

        [Fact]
        public void NobodyCanDrawOnWhatHasNotArrived()
        {
            var sketch = Sketch("words");
            _devices.On("pc");
            Put(NoteStore.Create("a"), "a", With("text", Picture(Photo, "jpeg"), Picture(Png(1), named: sketch)), sketch);
            _devices.Talk("pc");
            _devices.Talk("phone", files: false);
            Assert.All(Pictures(Find("a")), p => Assert.True(NoteStore.IsOnTheWay(p["ToolTip"], File(p))));

            // The small picture of the drawing is here, and what was drawn is not.
            _devices.TakeFiles(Png(1));
            var drawing = Pictures(Find("a"))[1];
            Assert.False(IsGray(drawing));
            Assert.True(NoteStore.IsOnTheWay(drawing["ToolTip"], File(drawing)));

            Same("pc", "phone");
            _devices.On("phone");
            Assert.All(Pictures(Find("a")), p => Assert.False(NoteStore.IsOnTheWay(p["ToolTip"], File(p))));
        }

        [Fact]
        public void AVersionThatDrawsOnAGrayPictureAnywayCostsNobodyTheRealOne()
        {
            var (id, _) = WithGray();
            var drawn = Sketch("over it");
            Put(id, "a", With("text", Picture(Png(3), named: drawn)), drawn);   // 2.0.1 opens this notepad too, and knows nothing of gray pictures
            Same("pc", "phone");
            _devices.On("pc");
            var kept = NoteStore.LoadVersion(Assert.Single(NoteStore.ListHistory(Find("a"))).Id) ?? throw new InvalidOperationException("No version.");
            Assert.Equal(Photo, Assert.Single(NoteParts.TakeOut(kept.Content ?? []).Files).Bytes);

            // Also when the last version in the history is only a moment old.
            Put(Find("a"), "a", With("more", Picture(Png(4))));
            Same("pc", "phone");
            _devices.On("phone");
            Put(id, "a", With("nothing"));
            Same("pc", "phone");
            _devices.On("pc");
            Assert.Contains(NoteStore.ListHistory(Find("a")), v => NoteParts.TakeOut(NoteStore.LoadVersion(v.Id)?.Content ?? []).Files.Any(f => f.Hash == Attachments.HashOf(Png(4))));
        }

        [Fact]
        public void APictureThatArrivesRightAfterASaveDoesNotHideTheSave()
        {
            var (id, gray) = WithGray();
            Put(id, "a", With("typed", NoteNode.Create(NodeKind.InlineUIContainer, gray)));
            _devices.Notepad.Together(() => _devices.Notepad.TakeFiles([PretendDevices.FileOf(Photo)]));   // before anybody looks at what was typed
            Assert.Equal(Photo, File(Assert.Single(Pictures(id))));
            Same("pc", "phone");
            _devices.On("pc");
            Assert.Equal("typed", Text(Find("a")).Trim());
        }

        [Fact]
        public void AResizedGrayPictureBecomesTheRealOneInItsNewSize()
        {
            var (id, gray) = WithGray();
            Put(id, "a", With("text", NoteNode.Create(NodeKind.InlineUIContainer, gray.With("Width", "123"))));
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                var picture = Assert.Single(Pictures(Find("a")));
                Assert.Equal((Attachments.HashOf(Photo), "123"), (Attachments.HashOf(File(picture)), picture["Width"]));
            }
        }

        [Fact]
        public void AGrayPictureCopiedIntoOtherNotesBecomesTheRealOneThereToo()
        {
            var (id, gray) = WithGray();
            var copy = NoteNode.Create(NodeKind.InlineUIContainer, gray);
            Put(NoteStore.Create("b"), "b", With("copy", copy, copy));
            Put(id, "a", With("cut out"));   // also when it is gone from where it was
            Same("pc", "phone");
            foreach (string device in new[] { "pc", "phone" })
            {
                _devices.On(device);
                Assert.Equal([Photo, Photo], Pictures(Find("b")).Select(File));
                Assert.Empty(Pictures(Find("a")));
            }
        }

        [Fact]
        public void AnExportedNoteWithAGrayPictureGetsTheRealOneWhereItIsImported()
        {
            var (id, _) = WithGray();
            string file = Path.Combine(Path.GetDirectoryName(NoteStore.DbPath) ?? "", "a.knote");
            NoteStore.ExportNote(id, file, null);
            NoteStore.ImportNotes(file, null);
            Assert.Equal(2, NoteStore.List<NoteRecord>().Count);
            Same("pc", "phone");
            _devices.On("phone");
            Assert.All(NoteStore.List<NoteRecord>(), n => Assert.Equal(Photo, File(Assert.Single(Pictures(n.Id)))));
        }

        [Fact]
        public void AnOlderVersionWithAGrayPictureGetsTheRealOneWhenItIsRestored()
        {
            var (id, gray) = WithGray();
            Assert.True(NoteStore.Snapshot(id, force: true));
            Put(id, "a", With("no picture"));
            Same("pc", "phone");
            _devices.On("phone");
            Put(id, "a", With("text", NoteNode.Create(NodeKind.InlineUIContainer, gray)));   // what the history had
            Same("pc", "phone");
            _devices.On("phone");
            Assert.Equal(Photo, File(Assert.Single(Pictures(id))));
        }
    }
}
