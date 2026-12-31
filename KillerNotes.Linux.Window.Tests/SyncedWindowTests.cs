using System.Reflection;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using KillerFamily.Sync;
using KillerNotes.Controls;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Features.Security;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The window has a notepad open that syncs, and another device writes into it.</summary>
    public sealed class SyncedWindowTests
    {
        private const BindingFlags Own = BindingFlags.Instance | BindingFlags.NonPublic;
        private const int BySelf = 20;   // seconds. A pass comes 2 after a save, and 5 after the one before.

        /// <summary>The window's notepad in sync with another device, for as long as a test needs it.</summary>
        private sealed class Synced(RealWindow real) : IDisposable
        {
            internal OtherDevice Other { get; } = new();
            private ISecurityHost Host => real.Window;
            internal NoteSync Sync => (NoteSync)(typeof(MainWindow).GetField("_sync", Own)?.GetValue(real.Window) ?? throw new InvalidOperationException("The window has no sync."));

            /// <summary>The window starts it, as it does when it has opened a notepad.</summary>
            internal async Task Start()
            {
                Host.ShowLockState(NoteStore.HasPassword);
                await real.Until(() => Sync.Loop?.Status is { State: SyncState.UpToDate, ToSend: 0 }, "the first pass");
            }

            /// <summary>The next pass now, and not in a few seconds.</summary>
            internal async Task Until(Func<bool> so, string what)
            {
                Sync.Hurry();
                await real.Until(so, what, BySelf);
            }

            internal long Id(ItemName note)
            {
                foreach (var row in NoteStore.List<NoteRecord>()) if (OtherDevice.NameOf(row.Id).Equals(note)) return row.Id;
                return -1;
            }

            public void Dispose()
            {
                Other.Dispose();
                NoteStore.RemoveSyncIds();
                Host.ShowLockState(NoteStore.HasPassword);
                real.Press(Key.S, RawInputModifiers.Control);   // so that the next test can leave the note
            }
        }

        private static string Text(RealWindow real) => NoteText.Of(real.Editor.Engine.Note).Trim().Replace("\r\n", "\n");
        private static string Title(RealWindow real) => real.Named<TextBox>("TitleBox").Text ?? "";
        private static void Save(RealWindow real) => real.Press(Key.S, RawInputModifiers.Control);
        private static Note? Row(RealWindow real, long id) => real.Named<ListBox>("NotesList").Items.OfType<Note>().FirstOrDefault(n => n.Id == id);

        [Fact]
        public Task WhatIsTypedGoesOutAndWhatArrivesIsInTheOpenNoteWithTheCaretWhereItWas() => RealWindow.Run(async real =>
        {
            using var synced = new Synced(real);
            real.WriteNote("one two");
            Save(real);
            await synced.Start();
            var note = OtherDevice.NameOf(real.NoteId);
            Assert.Contains("Untitled: one two", synced.Other.Notes);

            real.Type(" three");
            await real.Until(() => synced.Other.Notes.Contains("Untitled: one two three"), "the typed text, saved and sent by itself", BySelf);

            foreach (var _ in "three") real.Press(Key.Left);
            synced.Other.Write(note, "From the phone", "one two three\nfour");
            await synced.Until(() => Text(real) == "one two three\nfour", "the phone's text");
            Assert.Equal("From the phone", Title(real));
            Assert.Equal("From the phone", Row(real, real.NoteId)?.Title);
            real.Type("and ");
            Assert.Equal("one two and three\nfour", Text(real));
            Save(real);
            Assert.Equal("Saved", real.Status);
            await synced.Until(() => synced.Other.Notes.Contains("From the phone: one two and three\nfour".Replace("\n", "\r\n")), "both");
        });

        [Fact]
        public Task UnsavedTypingStaysInTheEditorAndTheOtherTextIsANoteToo() => RealWindow.Run(async real =>
        {
            using var synced = new Synced(real);
            real.WriteNote("start");
            Save(real);
            await synced.Start();
            real.Type(" and typed here");
            synced.Other.Write(OtherDevice.NameOf(real.NoteId), "Untitled", "from the phone");
            await synced.Until(() => synced.Sync.Loop?.Status?.ToShow > 0, "the text that waits");
            Assert.Equal("start and typed here", Text(real));

            await real.Until(() => synced.Other.Notes.Contains("Untitled: start and typed here"), "the typed text", BySelf);
            await synced.Until(() => NoteStore.List<NoteRecord>().Any(n => NoteStore.LoadPlain(n.Id).Trim() == "from the phone"), "the phone's text");
            Assert.Equal("start and typed here", Text(real));
            Assert.Equal("start and typed here", NoteStore.LoadPlain(real.NoteId).Trim());
        });

        [Fact]
        public Task ANoteThatIsNotOpenChangesOnlyInTheList() => RealWindow.Run(async real =>
        {
            using var synced = new Synced(real);
            real.WriteNote("the other one");
            Save(real);
            long other = real.NoteId;
            real.WriteNote("open");
            Save(real);
            await synced.Start();
            real.Type(" now");
            Save(real);
            synced.Other.Write(OtherDevice.NameOf(other), "Renamed", "by the phone");
            var made = synced.Other.Add("Made there", "new");
            await synced.Until(() => Row(real, other)?.Title == "Renamed" && Row(real, synced.Id(made))?.Title == "Made there", "the two rows");
            Assert.Equal("open now", Text(real));
            real.Press(Key.Z, RawInputModifiers.Control);   // the open note wasn't loaded again, or there would be nothing to undo
            Assert.NotEqual("open now", Text(real));
        });

        [Fact]
        public Task ANoteOpenedBeforeTheListWasReadAgainIsTheNewOne() => RealWindow.Run(async real =>
        {
            using var synced = new Synced(real);
            real.WriteNote("old text");
            Save(real);
            long other = real.NoteId;
            real.WriteNote("open");
            Save(real);
            await synced.Start();
            synced.Other.Write(OtherDevice.NameOf(other), "New title", "new text");
            synced.Sync.Hurry();
            for (int i = 0; i < 2000 && NoteStore.GetNote<NoteRecord>(other)?.Title != "New title"; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); await Task.Delay(1); }
            var open = typeof(MainWindow).GetMethod("OpenNote", Own)!;
            open.Invoke(real.Window, [other]);   // a click on its row, which still has the old title
            Assert.Equal("New title", Title(real));
            Assert.Equal("new text", Text(real));
            real.Surface.Focus();
            real.Type("x");
            Save(real);
            Assert.Equal("Saved", real.Status);
        });

        [Fact]
        public Task ANewColorLeavesTheTextAndItsUndoAlone() => RealWindow.Run(async real =>
        {
            real.WriteNote("colored");
            Save(real);
            real.Type(" soon");
            Save(real);
            long id = real.NoteId;
            using var synced = new Synced(real);   // sync is turned on with the note open
            await synced.Start();
            synced.Other.Change(OtherDevice.NameOf(id), new PartChange("color", PartType.Last, PartValue.Of(Encoding.UTF8.GetBytes("#112233"))));
            await synced.Until(() => Row(real, id)?.TitleColor == "#112233", "the color");
            Assert.Equal(Avalonia.Media.Color.Parse("#112233"), (real.Named<Controls.NameOnStroke>("TitleStroke").Ink as Avalonia.Media.ISolidColorBrush)?.Color);
            real.Press(Key.Z, RawInputModifiers.Control);
            Assert.NotEqual("colored soon", Text(real));
        });

        [Fact]
        public Task ANoteDeletedElsewhereMakesRoomForAnotherAndOneInTheTrashIsOnlyShown() => RealWindow.Run(async real =>
        {
            using var synced = new Synced(real);
            real.WriteNote("stays");
            Save(real);
            real.WriteNote("goes");
            Save(real);
            await synced.Start();
            long gone = real.NoteId;
            var name = OtherDevice.NameOf(gone);

            synced.Other.Trash(name);
            await synced.Until(() => NoteStore.GetNote<NoteRecord>(gone)?.IsDeleted == true, "the trash");
            real.Settle();
            Assert.Equal(gone, real.NoteId);
            Assert.True(real.Editor.IsReadOnly);
            Assert.Equal("goes", Text(real));

            synced.Other.Delete(name);
            await synced.Until(() => real.NoteId != gone, "another note");
            Assert.True(real.NoteId > 0);
            Assert.False(real.Editor.IsReadOnly);
            Assert.Null(Row(real, gone));
        });

        [Fact]
        public Task ADrawingThatIsBeingChangedIsLeftAloneUntilThePadIsClosed() => RealWindow.Run(async real =>
        {
            using var synced = new Synced(real);
            using var drawn = Screens.SketchShapes.Flatten([new SketchObject { Kind = SketchKind.Rect, Color = "#FF50AEE8", Fill = "#FF50AEE8", Width = 2, Pts = [0, 0, 300, 200] }], new PixelSize(300, 200));
            real.WriteNote("a");
            real.Editor.Engine.InsertInline(NoteNode.Image(new NotePicture(Screens.SketchShapes.Png(drawn), "png")));
            Save(real);
            await synced.Start();
            await Task.Delay(600);   // or a click belongs to the ones before
            var (from, to) = (real.Surface.CaretRect(new(0, 1)), real.Surface.CaretRect(new(0, 2)));
            var middle = new Point((from.X + to.X) / 2, from.Center.Y);
            real.Click(real.Surface, middle);
            real.Click(real.Surface, middle);
            var pad = typeof(MainWindow).GetField("_sketchPad", Own)!.GetValue(real.Window) as Avalonia.Controls.Window ?? throw new InvalidOperationException("The pad isn't open.");
            try
            {
                synced.Other.Write(OtherDevice.NameOf(real.NoteId), "Untitled", "from the phone");
                await synced.Until(() => synced.Sync.Loop?.Status?.ToShow > 0, "the text that waits");
                Assert.NotEqual("from the phone", Text(real));
            }
            finally { pad.Close(); }
            await real.Until(() => Text(real) == "from the phone", "the phone's text, a moment after the pad was closed", BySelf);
        });

        /// <summary>The code that opened a dialog can still have a place in the text, such as the one a link goes to.</summary>
        [Fact]
        public Task ADialogInFrontOfTheNoteIsAnsweredFirst() => RealWindow.Run(async real =>
        {
            using var synced = new Synced(real);
            real.WriteNote("start");
            Save(real);
            await synced.Start();
            string? behind = null;
            Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
            {
                AppSettingsDialog? dialog = null;
                for (int i = 0; i < 100 && dialog == null; i++)
                {
                    await Task.Delay(30);
                    dialog = RealWindow.Windows.OfType<AppSettingsDialog>().FirstOrDefault(w => w.IsVisible);
                }
                if (dialog == null) return;
                synced.Other.Write(OtherDevice.NameOf(real.NoteId), "Untitled", "from the phone");
                synced.Sync.Hurry();
                for (int i = 0; i < 300 && !(synced.Sync.Loop?.Status?.ToShow > 0) && Text(real) == "start"; i++) await Task.Delay(20);
                behind = Text(real);
                dialog.Close();
            });
            real.Window.ShowAppSettings();
            await real.Until(() => behind != null, "App Settings");
            Assert.Equal("start", behind);
            await real.Until(() => Text(real) == "from the phone", "the phone's text, a moment after the dialog was closed", BySelf);
        });

        /// <summary>Replace All reads the notes, asks, and writes them. This one isn't even open.</summary>
        [Fact]
        public Task WhatArrivesDuringAQuestionIsNotWrittenOver() => RealWindow.Run(async real =>
        {
            using var synced = new Synced(real);
            real.WriteNote("old gear list");
            Save(real);
            long asked = real.NoteId;
            real.WriteNote("open");
            Save(real);
            await synced.Start();
            var search = real.Named<TextBox>("SearchBox");
            try
            {
                search.Text = "gear";
                real.Named<TextBox>("SidebarReplaceBox").Text = "cable";
                await real.Until(() => Row(real, asked) != null, "the search");
                string? behind = null;
                Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
                {
                    ConfirmDialog? dialog = null;
                    for (int i = 0; i < 100 && dialog == null; i++)
                    {
                        await Task.Delay(30);
                        dialog = RealWindow.Windows.OfType<ConfirmDialog>().FirstOrDefault(w => w.IsVisible);
                    }
                    if (dialog == null) return;
                    synced.Other.Write(OtherDevice.NameOf(asked), "Untitled", "from the phone");
                    synced.Sync.Hurry();
                    string Stored() => NoteStore.LoadPlain(asked).Trim();
                    for (int i = 0; i < 300 && !(synced.Sync.Loop?.Status?.ToShow > 0) && Stored() == "old gear list"; i++) await Task.Delay(20);
                    behind = Stored();
                    dialog.FindControl<Avalonia.Controls.Button>("OkButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                });
                typeof(MainWindow).GetMethod("SidebarReplaceAll_Click", Own)!.Invoke(real.Window, [real.Window, null]);
                await real.Until(() => behind != null, "the question");
                Assert.Equal("old gear list", behind);
                await synced.Until(() => new[] { "old cable list", "from the phone" }.All(text => NoteStore.List<NoteRecord>().Any(n => NoteStore.LoadPlain(n.Id).Trim() == text)), "both texts");
            }
            finally { search.Text = ""; real.Settle(); }
        });

        /// <summary>The same goes for a word that an input method still puts together.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task AHalfTypedWordIsLeftAlone(bool inTitle) => RealWindow.Run(async real =>
        {
            using var synced = new Synced(real);
            real.WriteNote("start");
            Save(real);
            await synced.Start();
            Control box = inTitle ? real.Named<TextBox>("TitleBox") : real.Surface;
            box.Focus();
            var asked = new Avalonia.Input.TextInput.TextInputMethodClientRequestedEventArgs { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent };
            box.RaiseEvent(asked);
            asked.Client!.SetPreeditText("ni");
            synced.Other.Write(OtherDevice.NameOf(real.NoteId), "Untitled", "from the phone");
            await synced.Until(() => synced.Sync.Loop?.Status?.ToShow > 0 || Text(real) != "start", "the text that waits");
            Assert.Equal("start", Text(real));
            asked.Client.SetPreeditText(null);   // given up, so nothing is saved
            await real.Until(() => Text(real) == "from the phone", "the phone's text, a moment later", BySelf);
        });

        [Fact]
        public Task TheGroupForDailyNotesIsTheOneTheOthersChose() => RealWindow.Run(async real =>
        {
            // Another test can have opened today's note, and then that one opens again, in the group it is in.
            if (NoteStore.ResolveTitle(DateTime.Now.ToString("yyyy-MM-dd")) is >= 0 and var today) NoteStore.DeleteForever(today);
            using var synced = new Synced(real);
            NoteStore.AddGroup("Journal", "");
            await synced.Start();
            synced.Other.Make(OtherDevice.Notepad, new PartChange("daily", PartType.Last, PartValue.Of(SyncId.Parse(NoteStore.GroupSyncId("Journal")!).ToBytes())));
            var chosen = typeof(MainWindow).GetMethod("IsDailyGroup", BindingFlags.Static | BindingFlags.NonPublic)!;
            await synced.Until(() => chosen.Invoke(null, ["Journal"]) is true, "the group");
            real.Press(Key.D, RawInputModifiers.Alt);
            Assert.Equal("Journal", NoteStore.GetNote<NoteRecord>(real.NoteId)?.Notebook);
        });

        /// <summary>Beside the lock, and only while the app has a way to sync. Without sync it's there too, because that's where
        /// somebody turns it on.</summary>
        [Fact]
        public Task TheSignInTheTitleBarSaysHowItStands() => RealWindow.Run(async real =>
        {
            var button = real.Named<Button>("SyncButton");
            TextBlock Sign() => Assert.IsAssignableFrom<TextBlock>(button.Content);
            // Its shortcut is the last line, as on every button that has one.
            string Says()
            {
                if (!button.IsVisible) return "";
                string tip = $"{ToolTip.GetTip(button)}";
                Assert.EndsWith("+Y", tip);
                return tip[..tip.LastIndexOf('\n')];
            }
            Assert.False(button.IsVisible);
            var (theme, language) = (ThemeManager.Current, LocaleManager.Current);
            void LoadNotepad() => ((ISecurityHost)real.Window).ShowLockState(false);
            void Speak(Locale one)
            {
                LocaleManager.Apply(one);
                typeof(MainWindow).GetMethod("LanguageChanged", Own)!.Invoke(real.Window, null);
            }
            using var second = new SecondDevice();
            EngineHost.SyncMeans = second.Here;
            try
            {
                LoadNotepad();
                var sync = (NoteSync)typeof(MainWindow).GetField("_sync", Own)!.GetValue(real.Window)!;
                await real.Until(() => sync.Host is { IsOff: true }, "a look at a notepad that doesn't sync");
                Assert.Equal(("Sync\nSync is off.", "\uE895", 0.55), (Says(), Sign().Text, Sign().Opacity));
                await Shoot("off");

                SecondDevice.Fast(sync.Host!);
                using var desk = new SyncDesk(sync.Host!, "Kitchen-PC", "https://killernotes.net/join", () => Task.FromResult<string?>(null));
                sync.Changed += desk.Look;
                var turningOn = desk.TurnOn();
                await real.Until(() => Says().StartsWith("Sync\nUp to date.\n", StringComparison.Ordinal), "the first pass", BySelf);
                await turningOn;
                Assert.Equal(("Sync\nUp to date.\nThe recovery code isn't saved yet.", "\uE7BA", 1.0), (Says(), Sign().Text, Sign().Opacity));
                await Shoot("asks");

                Assert.True(await sync.Loop!.SavedCode(default));
                await real.Until(() => Sign().Text == "\uE895" && Says() == "Sync\nUp to date.", "nothing to do");
                Assert.Equal("Sync. Up to date.", Avalonia.Automation.AutomationProperties.GetName(button));
                await Shoot("fine");
                try { Speak(Locale.De); Assert.EndsWith("\nAuf dem neuesten Stand.", Says()); }
                finally { Speak(language); }

                second.Pull(isOut: true);
                sync.Hurry();
                await real.Until(() => Says().StartsWith("Sync\nThe sync folder can't be reached.", StringComparison.Ordinal), "no way to the others", BySelf);
                Assert.Equal("\uE895", Sign().Text);
                await Shoot("waits");
                second.Pull(isOut: false);
                sync.Hurry();
                await real.Until(() => Says() == "Sync\nUp to date.", "the way again", BySelf);
            }
            finally
            {
                EngineHost.SyncMeans = null;
                NoteStore.RemoveSyncIds();
                LoadNotepad();
            }
            Assert.False(button.IsVisible);

            async Task Shoot(string name)
            {
                if (Environment.GetEnvironmentVariable("KN_WINDOW_SHOTS") is not { Length: > 0 }) return;
                try
                {
                    foreach (var look in new[] { Theme.Black, Theme.Light, Theme.SE98, Theme.TrashPolka })
                    {
                        ThemeManager.Apply(look);
                        await Task.Delay(700);
                        real.Shoot($"sign-{name}-{look}");
                    }
                }
                finally { ThemeManager.Apply(theme); }
            }
        });

        [Fact]
        public Task ALockedNotepadIsLeftAloneAndGoesOnAfterThePassword() => RealWindow.Run(async real =>
        {
            const string password = "synced window test";
            var security = (SecurityController)typeof(MainWindow).GetField("_security", Own)!.GetValue(real.Window)!;
            using var synced = new Synced(real);
            real.WriteNote("behind a password");
            Save(real);
            long id = real.NoteId;
            NoteStore.SetPassword(password);
            try
            {
                await synced.Start();
                var name = OtherDevice.NameOf(id);
                Assert.True(security.LockNow(automatic: false));
                await real.Until(() => synced.Sync.Arrived == 0, "the counting");
                var arrived = real.Named<TextBlock>("LockedArrivedText");
                Assert.False(arrived.IsVisible);
                var sign = real.Named<Button>("SyncButton");
                Assert.Equal((true, "Sync\nUnlock"), (sign.IsVisible, $"{ToolTip.GetTip(sign)}"));   // a click asks for the password
                synced.Other.Write(name, "Untitled", "while it was locked");
                await real.Until(() => arrived.IsVisible, "the number on the locked screen", 60);   // nobody hurries this one
                Assert.Equal("New changes: 1. Unlock to see them.", arrived.Text);
                Assert.Equal("Sync\n" + arrived.Text, ToolTip.GetTip(sign));
                real.Shoot("locked");
                Assert.True(security.Unlock(password));
                await synced.Until(() => Text(real) == "while it was locked", "what arrived meanwhile");
            }
            finally
            {
                security.Unlock(password);
                NoteStore.SetPassword(null);
                real.Settle();
            }
        });
    }
}
