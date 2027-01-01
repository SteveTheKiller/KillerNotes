using System.Text;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Media;
using Avalonia.VisualTree;
using KillerFamily.Sync;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The phone has a database open that syncs, and another device writes into it.</summary>
    public sealed class SyncedPhoneTests : WithDatabase
    {
        private const int BySelf = 20;   // seconds. A pass comes 2 after a save, and 5 after the one before.
        private OtherDevice? _other;

        public override void Dispose()
        {
            _other?.Dispose();
            base.Dispose();
            EngineHost.GetSetting = _ => null;
            EngineHost.SetSetting = (_, _) => { };
            EngineHost.RemoveSetting = _ => { };
        }

        private static long Add(string title, string text) => Add(title, NoteNode.Create(NodeKind.Section, [.. text.Split('\n').Select(line => NoteNode.Paragraph(NoteNode.Run(line)))]));
        private static string Stored(long id) => NoteStore.LoadPlain(id).Trim().Replace("\r\n", "\n");
        private static string Shown(Phone phone) => NoteText.Of(phone.App.Note.Editor!.Note).Trim().Replace("\r\n", "\n");
        private static IEnumerable<string> Everything() => NoteStore.List<NoteRecord>().Select(n => n.Title + ": " + Stored(n.Id)).OrderBy(t => t, StringComparer.Ordinal);

        /// <summary>The app is open on this note, and everything is in sync.</summary>
        private Task Synced(long id, Func<Phone, OtherDevice, Task> test, double height = 892)
        {
            new Settings(Path.Combine(Folder, "settings.json"))["LastNote"] = NoteStore.ActiveDbFile + "|" + id;
            var other = _other = new OtherDevice();
            return Phone.Run(Folder, async phone =>
            {
                await phone.Until(() => IsDone(phone));
                Assert.Equal(id, phone.App.Note.Current!.Id);
                await test(phone, other);
                Assert.Empty(phone.Host.Problems);
                Assert.Null(phone.App.Sync.Problem);
            }, height: height);
        }
        private static bool IsDone(Phone phone) => phone.App.Sync.Loop?.Status is { State: SyncState.UpToDate, ToSend: 0 };

        /// <summary>The next pass now, and not in a few seconds.</summary>
        private static Task Soon(Phone phone, Func<bool> so)
        {
            phone.App.Sync.Hurry();
            return phone.Until(so, BySelf);
        }

        [Fact]
        public Task WhatIsTypedGoesOutAndWhatArrivesLeavesTheCaretAndTheKeyboard() => Synced(Add("Rack", "one two"), async (phone, other) =>
        {
            var note = phone.App.Note;
            var name = OtherDevice.NameOf(note.Current!.Id);
            note.StartTyping(inBody: true);
            note.Editor!.MoveTo(new(0, 7));
            phone.Keys(" three");
            await phone.Until(() => other.Notes.Contains("Rack: one two three"), BySelf);

            note.Editor.Select(new(0, 4), new(0, 7));
            other.Write(name, "From the PC", "one two three\nfour");
            await Soon(phone, () => Shown(phone) == "one two three\nfour");
            Assert.Equal("From the PC", note.Title!.Text);
            Assert.True(note.Surface!.IsFocused);
            Assert.Equal((new NotePosition(0, 4), new NotePosition(0, 7)), (note.Editor.Start, note.Editor.End));
            phone.Keys("2");
            Assert.Equal("one 2 three\nfour", Shown(phone));
            Assert.True(note.SaveNow());
            Assert.Equal(["From the PC: one 2 three\nfour"], Everything());
            phone.App.OpenPanel();
            phone.Settle();
            Assert.True(phone.Shows("From the PC"));
        });

        [Fact]
        public Task SomebodyInTheTitleStaysThere() => Synced(Add("Rack", "one"), async (phone, other) =>
        {
            var note = phone.App.Note;
            note.StartTyping(inBody: false);
            note.Title!.CaretIndex = 2;
            other.Write(OtherDevice.NameOf(note.Current!.Id), "Racks", "two");
            await Soon(phone, () => Shown(phone) == "two");
            Assert.True(note.Title!.IsFocused);
            Assert.Equal(("Racks", 2), (note.Title.Text, note.Title.CaretIndex));
        });

        [Fact]
        public Task ALongNoteIsStillReadAtTheSamePlace() => Synced(Add("Long", string.Join("\n", Enumerable.Range(1, 200).Select(i => "line " + i))), async (phone, other) =>
        {
            var note = phone.App.Note;
            phone.Settle();
            note.Surface!.Offset = new(0, 2400);
            phone.Settle();
            var (was, line) = (note.Surface.Offset.Y, note.Surface.PositionAt(new(60, 300)));
            Assert.InRange(line.Block, 40, 160);
            other.Write(OtherDevice.NameOf(note.Current!.Id), "Long", string.Join("\n", Enumerable.Range(1, 200).Select(i => "line " + i)) + "\nnew");
            await Soon(phone, () => Shown(phone).EndsWith("new", StringComparison.Ordinal));
            Assert.Equal(was, note.Surface.Offset.Y, 1.0);
            Assert.Equal(line, note.Surface.PositionAt(new(60, 300)));
            Assert.False(note.Surface!.IsFocused);   // or the keyboard would come up while somebody reads
        });

        [Fact]
        public Task UnsavedTypingStaysOnTheScreenAndTheOtherTextIsANoteToo() => Synced(Add("Rack", "start"), async (phone, other) =>
        {
            var note = phone.App.Note;
            note.StartTyping(inBody: true);
            note.Editor!.MoveTo(new(0, 5));
            phone.Keys(" and typed");
            other.Write(OtherDevice.NameOf(note.Current!.Id), "Rack", "from the pc");
            await Soon(phone, () => phone.App.Sync.Loop?.Status?.ToShow > 0);
            Assert.Equal("start and typed", Shown(phone));
            await phone.Until(() => Everything().SequenceEqual(["Rack: from the pc", "Rack: start and typed"]), BySelf);
            Assert.Equal("start and typed", Shown(phone));
            Assert.Equal("start and typed", Stored(note.Current.Id));
        });

        [Fact]
        public Task ANoteWithSomethingInFrontOfItWaitsUntilThatIsClosed() => Synced(Add("Rack", "start"), async (phone, other) =>
        {
            phone.App.Note.OpenSketchPad();
            Assert.IsType<SketchPage>(phone.App.Front);
            other.Write(OtherDevice.NameOf(phone.App.Note.Current!.Id), "Rack", "from the pc");
            await Soon(phone, () => phone.App.Sync.Loop?.Status?.ToShow > 0);
            Assert.Equal("start", Shown(phone));
            Assert.True(phone.App.Back());
            await phone.Until(() => Shown(phone) == "from the pc", BySelf);
        });

        /// <summary>What an on-screen keyboard puts together before it's text in the box that has the caret.</summary>
        private static void Compose(Phone phone, string? text)
        {
            var asked = new TextInputMethodClientRequestedEventArgs { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent };
            (phone.Window.FocusManager!.GetFocusedElement() as InputElement)!.RaiseEvent(asked);
            asked.Client!.SetPreeditText(text);
            phone.Settle();
        }

        [Theory]
        [InlineData("the note")]
        [InlineData("the title")]
        [InlineData("the find bar")]
        public Task AHalfTypedWordIsLeftAlone(string where) => Synced(Add("Rack", "start"), async (phone, other) =>
        {
            var note = phone.App.Note;
            if (where == "the find bar") note.OpenFind();
            else note.StartTyping(inBody: where == "the note");
            phone.Settle();
            Compose(phone, "ni");
            other.Write(OtherDevice.NameOf(note.Current!.Id), "Rack", "from the pc");
            await Soon(phone, () => phone.App.Sync.Loop?.Status?.ToShow > 0 || Shown(phone) != "start");
            Assert.Equal("start", Shown(phone));
            Compose(phone, null);   // given up, so nothing is saved
            await phone.Until(() => Shown(phone) == "from the pc", BySelf);
        });

        [Fact]
        public Task AFingerThatSelectsHasTheTextUntilItIsLifted() => Synced(Add("Rack", "start"), async (phone, other) =>
        {
            var (note, surface) = (phone.App.Note, phone.App.Note.Surface!);
            var at = surface.TranslatePoint(surface.CaretRect(new(0, 2)).Center, phone.Window)!.Value;
            var finger = phone.Window.TouchBegin(at);
            await phone.Until(() => note.IsSelecting);
            other.Write(OtherDevice.NameOf(note.Current!.Id), "Rack", "from the pc");
            await Soon(phone, () => phone.App.Sync.Loop?.Status?.ToShow > 0 || Shown(phone) != "start");
            Assert.Equal("start", Shown(phone));
            phone.Window.TouchEnd(finger, at);
            await phone.Until(() => Shown(phone) == "from the pc", BySelf);
        });

        [Fact]
        public Task ANewColorLeavesTheTextAndItsUndoAlone() => Synced(Add("Rack", "one"), async (phone, other) =>
        {
            var note = phone.App.Note;
            note.StartTyping(inBody: true);
            phone.Keys("0 ");
            Assert.True(note.SaveNow());
            other.Change(OtherDevice.NameOf(note.Current!.Id), new PartChange("color", PartType.Last, PartValue.Of(Encoding.UTF8.GetBytes("#112233"))));
            // The stroke under the title has the color, or a shade of it that stands out from the page.
            Color? Stroke() => note.GetVisualDescendants().OfType<NameStroke>().Select(s => s.Ink).FirstOrDefault(ink => ink != null);
            var was = Stroke();
            await Soon(phone, () => Stroke() is { } now && now != was);
            Assert.True(note.Editor!.CanUndo);
        });

        [Fact]
        public Task ANoteInTheOthersTrashIsOnlyReadAndADeletedOneMakesRoomForTheList()
        {
            Add("Stays", "here");
            return Synced(Add("Goes", "away"), async (phone, other) =>
            {
                var note = phone.App.Note;
                long id = note.Current!.Id;
                var name = OtherDevice.NameOf(id);
                other.Trash(name);
                await Soon(phone, () => note.Current?.Why == OpenNote.State.InTrash);
                Assert.Equal("away", Shown(phone));

                other.Delete(name);
                await Soon(phone, () => note.Current == null);
                Assert.True(phone.App.IsPanelOpen);
                Assert.Equal("1 note", phone.App.Side.Count);
            });
        }

        [Fact]
        public Task SomebodyWhoLooksForAWordGoesOnLooking() => Synced(Add("Rack", "port one"), async (phone, other) =>
        {
            var note = phone.App.Note;
            note.OpenFind();
            note.Find!.Look("port");
            other.Write(OtherDevice.NameOf(note.Current!.Id), "Rack", "port one\nport two");
            await Soon(phone, () => Shown(phone) == "port one\nport two");
            Assert.Equal("1 of 2", note.Find?.Count);
        });

        [Fact]
        public Task ItGoesOnWithANewPasswordAndAfterTheLock() => Synced(Add("Rack", "one"), async (phone, other) =>
        {
            const string password = "synced phone test";
            var app = phone.App;
            var name = OtherDevice.NameOf(app.Note.Current!.Id);
            using var go = new ManualResetEventSlim();
            var work = app.Work(() => { go.Wait(); NoteStore.SetPassword(password); }, app.StartSync, _ => { });
            other.Write(name, "Rack", "while the password was made");
            app.Sync.Hurry();
            await Task.Delay(500);   // nobody else may touch the database now
            phone.Settle();
            Assert.Equal("one", Shown(phone));
            go.Set();
            await phone.Until(() => work.IsCompleted);
            await phone.Until(() => Shown(phone) == "while the password was made" && IsDone(phone), BySelf);   // nobody can count before that

            app.Lock();
            Assert.IsType<UnlockPage>(app.Front);
            await phone.Until(() => app.Sync.Arrived == 0, BySelf);
            other.Write(name, "Rack", "while it was locked");
            Assert.False(phone.Shows("New changes"));
            await phone.Until(() => phone.Shows("New changes: 1. Unlock to see them."), 60);   // nobody hurries this one
            Assert.Equal(1, app.Sync.Arrived);
            phone.Picture("sync-locked");
            Assert.Null(await app.Unlock(password));
            await phone.Until(() => Shown(phone) == "while it was locked", BySelf);
        });
    }
}
