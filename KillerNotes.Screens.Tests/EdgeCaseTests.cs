using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>What happens on the phone when the moment is a bad one: the screen locks, the disk is full,
    /// the app is ended, or the text is not what the eye makes of it.</summary>
    public sealed class EdgeCaseTests : WithDatabase
    {
        private const string Password = "test-password-1";

        public override void Dispose()
        {
            base.Dispose();
            EngineHost.GetSetting = _ => null;
            EngineHost.SetSetting = (_, _) => { };
            EngineHost.RemoveSetting = _ => { };
        }

        private static long Note(string title = "Plan", string text = "first") => Add(title, Notes.From($"<P>{text}</P>"));

        private void Remember(long id) => new Settings(Path.Combine(Folder, "settings.json"))["LastNote"] = NoteStore.ActiveDbFile + "|" + id;

        private static void Raw(string sql)
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = NoteStore.DbPath, Pooling = false }.ConnectionString);
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        private static void FillTheDisk() => Raw("CREATE TRIGGER full BEFORE UPDATE ON notes BEGIN SELECT RAISE(ABORT, 'disk full'); END");

        private static string NameOf(long id)
        {
            var row = NoteStore.GetNote<NoteRecord>(id)!;
            return $"{row.Title}, Edited {SidePanel.Date(row)}";
        }

        // ---- Find ----

        [Theory]
        [InlineData("co\u00ADoperate now", "cooperate", 0, 10)]
        [InlineData("see cooperate", "co\u00ADoperate", 4, 13)]
        [InlineData("one two one", "ONE", 0, 3)]
        public void FindMarksWhatIsThereNotWhatWasTyped(string line, string text, int from, int to) =>
            Assert.Equal((new NotePosition(0, from), new NotePosition(0, to)), Matches(line, text)[0]);

        [Theory]
        [InlineData("\u200C")]
        [InlineData("\u200D")]
        [InlineData("\u00AD")]
        public void ASignNobodySeesIsNotFoundEverywhere(string text) => Assert.Empty(Matches("one two", text));

        private static List<(NotePosition Start, NotePosition End)> Matches(string line, string text) =>
            FindBar.Matches(new NoteEditor(Notes.From($"<P>{line}</P>")), text);

        [Fact]
        public async Task FindGoesOnInTheNoteAsItIsNow()
        {
            Remember(Note(text: "cat and cat"));
            await Phone.Run(Folder, phone =>
            {
                phone.App.Note.OpenFind();
                phone.Settle();
                phone.App.Note.Find!.Look("cat");
                var editor = phone.App.Note.Editor!;
                editor.MoveTo(default);
                editor.Insert("big ");
                phone.Tap("Next match");
                Assert.Equal("cat", "big cat and cat"[editor.Start.Offset..editor.End.Offset]);
            });
        }

        // ---- Unlocking and locking ----

        private void Protect(long id)
        {
            Remember(id);
            NoteStore.SetPassword(Password);
            NoteStore.Close();
        }

        [Fact]
        public async Task NothingElseCanBeChosenWhileThePasswordIsChecked()
        {
            Protect(Note());
            await Phone.Run(Folder, async phone =>
            {
                var unlocking = ((UnlockPage)phone.App.Front!).Unlock(Password);
                Assert.False(phone.Find("Use another database").IsEffectivelyEnabled);
                await phone.Until(() => unlocking.IsCompleted);
                Assert.NotNull(phone.App.Note.Current);
            });
        }

        [Theory]
        [InlineData(true)]    // the screen went dark
        [InlineData(false)]   // another app came up, and that locks at once
        public async Task ADatabaseThatWasStillBeingUnlockedDoesNotStayOpen(bool byScreen)
        {
            long id = Note();
            Protect(id);
            new Settings(Path.Combine(Folder, "settings.json")).Set(LockRules.AfterMinutes, 0);
            await Phone.Run(Folder, async phone =>
            {
                var unlocking = ((UnlockPage)phone.App.Front!).Unlock(Password);
                if (byScreen) phone.App.ScreenLocked(); else phone.App.Left();
                await phone.Until(() => unlocking.IsCompleted);
                Assert.False(NoteStore.IsOpen);
                Assert.Null(phone.App.Note.Current);

                phone.App.Returned();
                unlocking = Assert.IsType<UnlockPage>(phone.App.Front).Unlock(Password);
                await phone.Until(() => unlocking.IsCompleted);
                Assert.Equal(id, phone.App.Note.Current!.Id);
            });
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task NotesThatWereStillBeingEncryptedDoNotStayOpen(bool byScreen)
        {
            Remember(Note());
            new Settings(Path.Combine(Folder, "settings.json")).Set(LockRules.AfterMinutes, 0);
            await Phone.Run(Folder, async phone =>
            {
                using var go = new ManualResetEventSlim();
                var work = phone.App.Work(() => { go.Wait(); NoteStore.SetPassword(Password); }, () => { }, _ => { });
                if (byScreen) phone.App.ScreenLocked(); else phone.App.Left();
                go.Set();
                await phone.Until(() => work.IsCompleted);
                Assert.False(NoteStore.IsOpen);
                Assert.IsType<UnlockPage>(phone.App.Front);
            });
        }

        [Fact]
        public async Task WhatGoesWrongAfterTheRightPasswordIsSaid()
        {
            Raw("CREATE TRIGGER full BEFORE INSERT ON notes BEGIN SELECT RAISE(ABORT, 'disk full'); END");
            NoteStore.Open();   // sees the trigger
            NoteStore.SetPassword(Password);
            NoteStore.Close();
            new Settings(Path.Combine(Folder, "settings.json")).Set("Started", true);
            await Phone.Run(Folder, async phone =>
            {
                phone.Type("Password", Password);
                phone.Tap("Unlock");
                await phone.Until(() => phone.Shows("disk full"));
            });
        }

        // The system's picker is another app to Android, which puts this one in the background for it.
        [Theory]
        [InlineData(1, false, true)]
        [InlineData(6, false, false)]    // it was left lying there
        [InlineData(1, true, false)]     // the screen went dark meanwhile
        public async Task PickingAPictureIsNotLeavingTheApp(int minutes, bool dark, bool stays)
        {
            long id = Note();
            Protect(id);
            new Settings(Path.Combine(Folder, "settings.json")).Set(LockRules.AfterMinutes, 0);
            await Phone.Run(Folder, async phone =>
            {
                var unlocking = ((UnlockPage)phone.App.Front!).Unlock(Password);
                await phone.Until(() => unlocking.IsCompleted);
                var picked = new TaskCompletionSource<string>();
                var picking = phone.App.Pick(() => picked.Task);
                phone.App.Left();
                Assert.Equal(id, phone.App.Note.Current?.Id);
                if (dark) phone.App.ScreenLocked();
                (phone.Now, phone.Host.Running) = (phone.Now.AddMinutes(minutes), phone.Host.Running + TimeSpan.FromMinutes(minutes));
                phone.App.Returned();
                picked.SetResult("picture");
                await phone.Until(() => picking.IsCompleted);
                Assert.Equal(stays, NoteStore.IsOpen);

                if (!stays) return;
                phone.App.Left();   // this time somebody leaves
                Assert.False(NoteStore.IsOpen);
            });
        }

        [Fact]
        public async Task SettingThePhonesClockBackDoesNotKeepTheNotesOpen()
        {
            Protect(Note());
            await Phone.Run(Folder, async phone =>
            {
                var unlocking = ((UnlockPage)phone.App.Front!).Unlock(Password);
                await phone.Until(() => unlocking.IsCompleted);
                phone.App.Left();
                phone.Now += TimeSpan.FromMinutes(1);
                phone.Host.Running += TimeSpan.FromMinutes(30);
                phone.App.Returned();
                Assert.False(NoteStore.IsOpen);
            });
        }

        [Fact]
        public async Task BackDoesNotLeaveTheAppInTheMiddleOfItsWork()
        {
            Remember(Note());
            await Phone.Run(Folder, async phone =>
            {
                using var go = new ManualResetEventSlim();
                var work = phone.App.Work(go.Wait, () => { }, _ => { });
                Assert.True(phone.App.Back());
                go.Set();
                await phone.Until(() => work.IsCompleted);
                Assert.Null(phone.App.Front);
            });
        }

        [Fact]
        public async Task EndingTheAppInTheMiddleOfItsWorkLetsTheWorkFinish()
        {
            long id = Note();
            Remember(id);
            await Phone.Run(Folder, async phone =>
            {
                using var go = new ManualResetEventSlim();
                bool told = false;
                var work = phone.App.Work(() => { go.Wait(); NoteStore.SetPassword(Password); }, () => told = true, _ => { });
                phone.App.Left();
                phone.App.Ended();

                // Android opens the app again before the work is done.
                var again = new AppView(phone.Host, () => phone.Now);
                var window = new Window { Width = 412, Height = 892, Content = again };
                window.Show();
                phone.Settle();
                Assert.Null(again.Front);
                Assert.Null(again.Note.Current);

                go.Set();
                await phone.Until(() => work.IsCompleted);
                Assert.Empty(phone.Host.Problems);
                Assert.True(told);
                await phone.Until(() => again.Front is UnlockPage);
                Assert.False(NoteStore.IsOpen);
                NoteStore.Open(Password);
                Assert.Equal("Plan", NoteStore.GetNote<NoteRecord>(id)!.Title);
                NoteStore.Close();
                window.Close();
            });
        }

        [Fact]
        public async Task AWindowThatEndsWhileItWaitsForTheLastOneOpensNothing()
        {
            Remember(Note());
            await Phone.Run(Folder, async phone =>
            {
                using var go = new ManualResetEventSlim();
                var work = phone.App.Work(() => { go.Wait(); NoteStore.SetPassword(null); }, () => { }, _ => { });
                phone.App.Ended();
                var again = new AppView(phone.Host, () => phone.Now);
                var window = new Window { Width = 412, Height = 892, Content = again };
                window.Show();
                phone.Settle();
                again.Ended();
                Assert.True(NoteStore.IsOpen);   // the work still needs it
                go.Set();
                await phone.Until(() => work.IsCompleted);
                await Task.Delay(200);
                phone.Settle();
                Assert.Empty(phone.Host.Problems);
                Assert.False(NoteStore.IsOpen);
                window.Close();
            });
        }

        [Fact]
        public async Task EndingTheAppWhileItUnlocksLeavesTheNotesLocked()
        {
            Protect(Note());
            await Phone.Run(Folder, async phone =>
            {
                var unlocking = phone.App.Unlock(Password);
                phone.App.Left();
                phone.App.Ended();
                await phone.Until(() => unlocking.IsCompleted);
                Assert.False(NoteStore.IsOpen);
            });
        }

        // ---- What another app was given ----

        private static Attachment Recording => new(AttachmentKind.Recording, [.. Encoding.ASCII.GetBytes("RIFF----WAVE"), .. new byte[40]]);

        [Fact]
        public async Task WhatWasSharedDoesNotStayOnThePhone()
        {
            Remember(Note());
            string shared = Directory.CreateDirectory(Path.Combine(Folder, "cache", "shared")).FullName;
            File.WriteAllText(Path.Combine(shared, "from the last time.knote"), "x");
            await Phone.Run(Folder, phone =>
            {
                Assert.False(Directory.Exists(shared));

                Sheets.Share(phone.App, Recording);
                string file = Assert.Single(phone.Host.Shared);
                phone.App.Left();
                Assert.True(File.Exists(file));   // the other app is about to read it
                phone.Host.Running += TimeSpan.FromMinutes(1);
                phone.App.Returned();
                Assert.True(File.Exists(file));

                phone.App.Left();
                phone.Host.Running += TimeSpan.FromMinutes(30);
                phone.App.Returned();
                Assert.False(File.Exists(file));
            });
        }

        // ---- Backups ----

        private sealed class SlowFolder : IBackupFolder
        {
            internal List<string> Made { get; } = [];
            internal TaskCompletionSource Go { get; } = new();
            public async Task<IReadOnlyList<string>> Names() { await Go.Task; return [.. Made]; }
            public Task<Stream> Create(string name) { Made.Add(name); return Task.FromResult<Stream>(new MemoryStream()); }
            public Task<Stream> Open(string name) => throw new NotSupportedException();
            public Task Delete(string name) { Made.Remove(name); return Task.CompletedTask; }
        }

        [Fact]
        public async Task LeavingTheAppAgainDuringABackupDoesNotStartAnother()
        {
            Remember(Note());
            new Settings(Path.Combine(Folder, "settings.json"))[PhoneBackup.FolderSetting] = "picked";
            await Phone.Run(Folder, async phone =>
            {
                var folder = new SlowFolder();
                phone.Host.Backups = folder;
                for (int i = 0; i < 3; i++) { phone.App.Left(); phone.Settle(); phone.App.Returned(); }
                folder.Go.SetResult();
                string last = PhoneBackup.LastSetting(NoteStore.ActiveDbFile);
                await phone.Until(() => phone.App.Settings[last] != null);
                await Task.Delay(300);
                phone.Settle();
                Assert.Single(folder.Made);
            });
        }

        // ---- A disk that is full ----

        [Fact]
        public async Task ANoteThatCouldNotBeSavedIsNotWrittenLaterIntoAnotherDatabase()
        {
            Remember(Note());
            await Phone.Run(Folder, phone =>
            {
                var editor = phone.App.Note.Editor!;
                editor.Insert("new ");
                FillTheDisk();
                phone.App.Ended();
                Assert.False(phone.App.Note.IsDirty);
                Assert.Null(phone.App.Note.Current);
                Assert.False(NoteStore.IsOpen);
            });
        }

        [Fact]
        public async Task ATapThatCannotBeSavedSaysSo()
        {
            long id = Note();
            Remember(id);
            await Phone.Run(Folder, async phone =>
            {
                phone.App.OpenPanel();
                phone.Settle();
                await phone.Hold(NameOf(id));
                FillTheDisk();
                phone.Tap("Pin");
                Assert.True(phone.Shows("disk full"));

                await phone.Hold(NameOf(id));
                phone.Tap("Delete note");
                phone.App.Toast("something else");
                phone.Tap("Delete");
                phone.Settle();
                Assert.True(phone.Shows("disk full"));
                Assert.False(NoteStore.GetNote<NoteRecord>(id)!.IsDeleted);
            });
        }

        [Fact]
        public async Task ADatabaseThatCannotBeMadeLeavesTheOpenOneOpen()
        {
            long id = Note();
            Remember(id);
            Directory.CreateDirectory(Path.Combine(Folder, "work.db"));   // the name is taken by something that is no file
            await Phone.Run(Folder, async phone =>
            {
                string before = NoteStore.ActiveDbFile;
                DatabasesPage.Create(phone.App, "work");
                phone.Settle();
                phone.Tap("Create");
                await phone.Until(() => phone.Host.Problems.Count > 0 && !phone.Shows("Working"));
                phone.Settle();
                Assert.True(NoteStore.IsOpen);
                Assert.Equal(before, NoteStore.ActiveDbFile);
                Assert.Equal(id, phone.App.Note.Current?.Id);
            });
        }

        [Theory]
        [InlineData("a")]
        [InlineData("ä")]
        [InlineData("漢")]
        [InlineData("😀")]
        public void ALongNameStillFitsWithWhatTheDatabaseAddsToIt(string letter)
        {
            string file = Databases.Free(string.Concat(Enumerable.Repeat(letter, 400)));
            Assert.InRange(Encoding.UTF8.GetByteCount(file + "-journal"), 100, 255);
            Assert.DoesNotContain('\uFFFD', Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(file)));
        }

        // ---- What a screen reader says ----

        [Fact]
        public async Task AToolThatIsOnSaysSo()
        {
            Remember(Note());
            await Phone.Run(Folder, phone =>
            {
                var bar = phone.App.Note.Bar!;
                Assert.True(string.IsNullOrEmpty(AutomationProperties.GetItemStatus(bar["bold"])));
                var editor = phone.App.Note.Editor!;
                editor.SelectAll();
                editor.ToggleBold();
                Assert.Equal("active", AutomationProperties.GetItemStatus(bar["bold"]));
                editor.ToggleBold();
                Assert.True(string.IsNullOrEmpty(AutomationProperties.GetItemStatus(bar["bold"])));
            });
        }

        [Fact]
        public async Task TheSketchpadSaysWhichToolAndHowMuch()
        {
            Remember(Note());
            await Phone.Run(Folder, phone =>
            {
                phone.App.Note.OpenSketchPad();
                phone.Settle();
                var board = ((SketchPage)phone.App.Front!).Board;
                var buttons = Buttons(phone.App.Front!);
                string Status(string name) => AutomationProperties.GetItemStatus(buttons.First(b => AutomationProperties.GetName(b)!.StartsWith(name, StringComparison.Ordinal))) ?? "";
                board.Tool = SketchTool.Pen;
                Assert.Equal("active", Status("Pen"));
                board.Tool = SketchTool.Line;
                Assert.Equal(("", "active"), (Status("Pen"), Status("Line")));

                string Name(string start) => AutomationProperties.GetName(buttons.Single(b => AutomationProperties.GetName(b)!.StartsWith(start, StringComparison.Ordinal)))!;
                string width = Name("Brush size"), alpha = Name("Fill / bucket opacity");
                Assert.EndsWith("%", alpha);
                board.NextWidth();
                board.NextAlpha();
                Assert.NotEqual(width, Name("Brush size"));
                Assert.NotEqual(alpha, Name("Fill / bucket opacity"));
            });
        }

        private static List<Tap> Buttons(Control from) => [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(from).OfType<Tap>().Where(b => AutomationProperties.GetName(b) != null)];

        [Fact]
        public async Task TheListSaysWhichNoteIsOpenAndWhichIsPinned()
        {
            long open = Note("Open one"), pinned = Note("Pinned one"), plain = Note("Plain one");
            NoteStore.SetPinned(pinned, true);
            Remember(open);
            await Phone.Run(Folder, phone =>
            {
                phone.App.OpenPanel();
                phone.Settle();
                string Status(long id) => AutomationProperties.GetItemStatus(phone.Find(NameOf(id))) ?? "";
                Assert.Equal(("active", "Pinned", ""), (Status(open), Status(pinned), Status(plain)));
                NoteStore.SetPinned(open, true);
                phone.App.Side.Refresh();
                phone.Settle();
                Assert.Equal("active, Pinned", Status(open));
            });
        }

        // ---- The list ----

        [Fact]
        public async Task ATagWhoseNameBeginsAnotherIsATagOfItsOwn()
        {
            Remember(Note());
            NoteStore.AddTag("On-site", "#1EA54C");
            NoteStore.AddTag("On", "#50AEE8");
            await Phone.Run(Folder, phone =>
            {
                phone.App.OpenPanel();
                phone.App.Side.Find("tag:On-site");
                phone.Settle();
                phone.Tap("Filters and saved searches");
                phone.Tap("On");
                Assert.Equal("tag:On-site tag:On", phone.App.Side.Search);
                phone.Tap("Filters and saved searches");
                phone.Tap("On, active");
                Assert.Equal("tag:On-site", phone.App.Side.Search);
            });
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task RenamingANoteThatCannotBeReadSaysWhy(bool isOpen)
        {
            long broken = Note("Broken"), other = Note("Other");
            Raw($"UPDATE notes SET content = x'00010203' WHERE id = {broken}");
            Remember(isOpen ? broken : other);
            await Phone.Run(Folder, async phone =>
            {
                phone.App.OpenPanel();
                phone.Settle();
                await phone.Hold(NameOf(broken));
                phone.Tap("Rename");
                phone.Type("Rename", "Better");
                phone.App.Toast("something else");
                phone.Tap("Rename");
                phone.Settle();
                Assert.DoesNotContain(phone.Texts(), t => t.Contains("trash", StringComparison.OrdinalIgnoreCase) && t.Contains("Restore", StringComparison.Ordinal));
                Assert.True(phone.Texts().Last().StartsWith("This note could not be opened", StringComparison.Ordinal), phone.Texts().Last());
            });
        }
    }
}
