using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>Recording, cutting and playing, from the note and back into it. What the microphone hears
    /// is made up here.</summary>
    public sealed class DictationTests : WithDatabase
    {
        private const double Width = 360, Height = 720;

        private static NoteNode Line(params NoteNode[] inlines) => NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(inlines));

        private void Remember(long id, string theme = "Black", string language = "EnUS") =>
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = theme, ["Locale"] = language, ["BlackAccent"] = "Green" };

        private static DictationPage Pad(Phone phone) => (DictationPage)phone.App.Front!;

        private static void OpenPad(Phone phone, string name = "Dictation")
        {
            phone.App.OpenPanel();
            phone.Settle();
            phone.Tap(name);
        }

        // Two loud parts with a quiet second between them.
        private static void Say(Phone phone)
        {
            phone.Host.Ears.Say(1000, 0.9);
            phone.Host.Ears.Say(1000, 0.05);
            phone.Host.Ears.Say(1000, 0.5);
        }

        private static void Record(Phone phone)
        {
            OpenPad(phone);
            phone.Tap("Record");
            Say(phone);
            phone.Tap("Stop");
        }

        private static void Touch(Phone phone, double part)
        {
            var wave = Pad(phone).Wave;
            phone.Tap(wave.TranslatePoint(new(wave.Bounds.Width * part, wave.Bounds.Height / 2), phone.Window)!.Value);
        }

        private static Attachment RecordingIn(long id) => NoteStore.GetAttachment(Assert.Single(Attachments.MarkersIn(NoteStore.LoadContent(id))))!;

        private static async Task TapChip(Phone phone, double part)
        {
            await Task.Delay(600);   // or it is the second half of a double tap
            var surface = phone.App.Note.Surface!;
            var editor = surface.Editor;
            for (int offset = 0; offset < editor.Blocks[0].Length; offset++)
                if (editor.PictureAt(new(0, offset)) != null)
                {
                    var (from, to) = (surface.CaretRect(new(0, offset)), surface.CaretRect(new(0, offset + 1)));
                    phone.Tap(surface.TranslatePoint(new(from.X + (to.X - from.X) * part, to.Center.Y), phone.Window)!.Value);
                    return;
                }
        }

        [Fact]
        public async Task WhatWasSaidIsInTheNoteAndPlaysThere()
        {
            long id = Add("Rack", Line(NoteNode.Run("cables ")));
            Remember(id);
            await Phone.Run(Folder, async phone =>
            {
                OpenPad(phone);
                phone.Picture("40-empty");
                phone.Tap("Record");
                Assert.True(phone.Shows("Recording..."));
                Say(phone);
                await phone.Until(() => phone.Shows("0:03"));
                phone.Picture("40-recording");
                phone.Tap("Stop");
                Assert.False(phone.Host.Ears.IsRecording);
                Assert.True(phone.Shows("0:00 / 0:03"));
                phone.Picture("40-recorded");
                Assert.DoesNotContain("Embed recording", phone.Texts());   // a tick, and the words for a screen reader

                phone.Tap("Embed recording");
                Assert.Null(phone.App.Front);
                Assert.True(phone.Shows("Recording embedded in the note."));
                Assert.True(phone.App.Note.SaveNow());
                var stored = RecordingIn(id);
                Assert.Equal((AttachmentKind.Recording, 3000), (stored.Kind, stored.DurationMs));
                Assert.Equal(96000 + WavEdit.HeaderBytes, AudioCodec.ToPcm(stored.Payload)!.Length);

                await TapChip(phone, 0.6);
                Assert.Null(phone.Host.Ears.Plays);
                Assert.Contains("Play", phone.Texts());
                Assert.Contains("0:03", phone.Texts());
                phone.Picture("40-note");
                await TapChip(phone, 0.05);
                var plays = phone.Host.Ears.Plays!;
                Assert.Equal(3000, WavEdit.DurationMs(plays.Wav));
                plays.PositionMs = 2000;
                await phone.Until(() => phone.Texts().Contains("Pause") && phone.Texts().Contains("0:02 / 0:03"));
                phone.Tap("Pause");
                Assert.True(plays.IsStopped);
                phone.Tap("Play");
                Assert.Equal(2000, phone.Host.Ears.Plays!.PositionMs);
                phone.Host.Ears.Plays.IsDone = true;
                await phone.Until(() => phone.Texts().Contains("Play") && phone.Texts().Contains("0:03"));

                phone.Tap("Share recording");
                Assert.EndsWith("Rack.wav", Assert.Single(phone.Host.Shared));
                Assert.Empty(phone.Host.Problems);
            }, Width, Height);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(7)]
        [InlineData(13)]
        public async Task TheMenuOfARecordingIsAListBesideItWhereverItIs(int linesAbove)
        {
            var lines = Enumerable.Repeat(0, linesAbove + 1).Select(_ => NoteNode.Paragraph(NoteNode.Run("cables ")));
            Remember(Add("Rack", NoteNode.Create(NodeKind.Section, [.. lines])));
            await Phone.Run(Folder, async phone =>
            {
                int line = linesAbove;
                phone.App.Note.Editor!.MoveTo(new(line, 7));
                Record(phone);
                phone.Tap("Embed recording");
                var surface = phone.App.Note.Surface!;
                await Task.Delay(600);
                var (from, to) = (surface.CaretRect(new(line, 7)), surface.CaretRect(new(line, 8)));
                phone.Tap(surface.TranslatePoint(new((from.X + to.X) / 2, to.Center.Y), phone.Window)!.Value);
                phone.Picture($"45-menu-{linesAbove}");

                var menu = phone.App.Note.GetVisualDescendants().OfType<SelectionBar>().Single();
                var at = menu.TranslatePoint(default, surface)!.Value;
                var shown = surface.PictureAt(new((from.X + to.X) / 2, to.Center.Y))!.Value.Rect;
                Assert.False(new Rect(at, menu.Bounds.Size).Intersects(shown), $"The menu at {at}, {menu.Bounds.Size}, is over the recording at {shown}.");
                Assert.InRange(at.Y, 0, surface.Bounds.Height - menu.Bounds.Height);
                var rows = new[] { "Play", "Edit recording", "Share recording", "Cut" }.Select(n => phone.Middle(phone.Find(n)).Y).ToArray();
                Assert.Equal(rows.Order().Distinct(), rows);
                Assert.Equal(phone.Middle(phone.Find("Cut")).Y, phone.Middle(phone.Find("Copy")).Y);
                Assert.Equal(phone.Middle(phone.Find("Cut")).Y, phone.Middle(phone.Find("Paste")).Y);
                Assert.DoesNotContain("Select all", phone.Texts());
            }, Width, Height);
        }

        [Fact]
        public async Task TheMenuOfARecordingMovesWithItWhenThePhoneIsTurned()
        {
            Remember(Add("Rack", NoteNode.Create(NodeKind.Section, [.. Enumerable.Repeat(0, 8).Select(_ => NoteNode.Paragraph(NoteNode.Run("cables ")))])));
            await Phone.Run(Folder, async phone =>
            {
                phone.App.Note.Editor!.MoveTo(new(7, 7));
                Record(phone);
                phone.Tap("Embed recording");
                var surface = phone.App.Note.Surface!;
                await Task.Delay(600);
                var (from, to) = (surface.CaretRect(new(7, 7)), surface.CaretRect(new(7, 8)));
                phone.Tap(surface.TranslatePoint(new((from.X + to.X) / 2, to.Center.Y), phone.Window)!.Value);
                SelectionBar? Menu() => phone.App.Note.GetVisualDescendants().OfType<SelectionBar>().SingleOrDefault();
                Assert.NotNull(Menu());

                (phone.Window.Width, phone.Window.Height) = (Height, Width);
                phone.Picture("46-menu-turned");
                var at = Menu()!.TranslatePoint(default, surface)!.Value;
                Assert.InRange(at.Y, 0, surface.Bounds.Height - Menu()!.Bounds.Height);

                // With an on-screen keyboard there is no room left for it.
                phone.Window.Height = 200;
                phone.Settle();
                Assert.Null(Menu());
            }, Width, Height);
        }

        [Fact]
        public async Task PausingLetsTheMicrophoneGoAndResumingGoesOnWithTheSameTake()
        {
            Remember(Add("Rack", Line(NoteNode.Run("cables"))));
            await Phone.Run(Folder, phone =>
            {
                OpenPad(phone);
                phone.Tap("Record");
                phone.Host.Ears.Say(1000, 0.5);
                phone.Tap("Pause");
                Assert.False(phone.Host.Ears.IsRecording);
                Assert.True(phone.Shows("Paused."));
                phone.Tap("Resume");
                phone.Host.Ears.Say(500, 0.5);
                phone.Tap("Stop");
                Assert.Equal(1500, WavEdit.DurationMs(Pad(phone).Recording!));
            }, Width, Height);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ARecordingThatIsStillRunningIsKept(bool leaves)
        {
            long id = Add("Rack", Line(NoteNode.Run("cables")));
            Remember(id);
            await Phone.Run(Folder, phone =>
            {
                OpenPad(phone);
                phone.Tap("Record");
                Say(phone);
                if (leaves) phone.App.Left(); else phone.App.Back();
                Assert.False(phone.Host.Ears.IsRecording);
                Assert.True(phone.App.Note.SaveNow());
                Assert.Equal(3000, RecordingIn(id).DurationMs);
                if (!leaves) return;
                // Nothing is put in a second time when the pad is closed afterwards.
                phone.App.Returned();
                phone.App.Back();
                Assert.Single(phone.App.Note.Editor!.Note.Descendants(), n => n.Kind == NodeKind.Image);
            }, Width, Height);
        }

        [Fact]
        public async Task LockingKeepsTheRecordingAndHidesIt()
        {
            long id = Add("Rack", Line(NoteNode.Run("cables")));
            Remember(id);
            NoteStore.SetPassword("Teststring1");
            NoteStore.Close();
            await Phone.Run(Folder, async phone =>
            {
                phone.Type("Password", "Teststring1");
                phone.Tap("Unlock");
                await phone.Until(() => phone.App.Note.Current != null);
                OpenPad(phone);
                phone.Tap("Record");
                Say(phone);
                phone.App.Lock();
                phone.Settle();
                Assert.IsType<UnlockPage>(phone.App.Front);
                Assert.False(phone.Host.Ears.IsRecording);
                phone.Type("Password", "Teststring1");
                phone.Tap("Unlock");
                await phone.Until(() => phone.App.Note.Current != null);
                Assert.Equal(3000, RecordingIn(id).DurationMs);
            }, Width, Height);
        }

        [Fact]
        public async Task PiecesAreCutCopiedAndPutBack()
        {
            Remember(Add("Rack", Line(NoteNode.Run("cables"))));
            await Phone.Run(Folder, phone =>
            {
                Record(phone);
                int Ms() => WavEdit.DurationMs(Pad(phone).Recording!);
                Assert.False(phone.Find("Delete segment").IsEffectivelyEnabled);
                Touch(phone, 1 / 3.0);
                phone.Tap("Slice here");
                Touch(phone, 2 / 3.0);
                phone.Tap("Slice here");
                Touch(phone, 0.5);
                phone.Picture("41-slices");
                phone.Tap("Delete segment");
                Assert.InRange(Ms(), 1950, 2050);
                Assert.Empty(Pad(phone).Wave.Cuts);
                phone.Picture("41-cut");

                Touch(phone, 0.5);
                phone.Tap("Slice here");
                Touch(phone, 0.2);
                phone.Tap("Copy segment");
                phone.Tap("Paste segment here");
                Assert.InRange(Ms(), 2950, 3050);

                phone.Tap("Undo edit");
                phone.Tap("Undo edit");
                Assert.Equal(3000, Ms());
                Assert.False(phone.Find("Undo edit").IsEffectivelyEnabled);
            }, Width, Height);
        }

        [Fact]
        public async Task ARecordingInTheNoteIsCutInItsPlaceAndTheHistoryKeepsTheOneBefore()
        {
            long id = Add("Rack", Line(NoteNode.Run("cables ")));
            Remember(id);
            await Phone.Run(Folder, async phone =>
            {
                Record(phone);
                phone.Tap("Embed recording");
                string before = RecordingNow(phone);
                await TapChip(phone, 0.6);
                phone.Tap("Edit recording");
                Assert.True(phone.Shows("Editing an embedded recording."));
                phone.Picture("42-editing");
                Touch(phone, 1 / 3.0);
                phone.Tap("Slice here");
                Touch(phone, 0.1);
                phone.Tap("Delete segment");
                phone.Tap("Save changes");
                Assert.True(phone.Shows("Recording updated."));
                Assert.NotEqual(before, RecordingNow(phone));
                Assert.True(phone.App.Note.SaveNow());
                Assert.InRange(RecordingIn(id).DurationMs, 1950, 2050);
                Assert.Contains(NoteStore.ListHistory(id), v => Attachments.MarkersIn(NoteStore.LoadVersion(v.Id)!.Value.Content).Contains(before));
                Assert.NotNull(NoteStore.GetAttachment(before));
                Assert.Empty(phone.Host.Problems);
            }, Width, Height);
        }

        private static string RecordingNow(Phone phone)
        {
            var picture = phone.App.Note.Editor!.Note.Descendants().Single(n => n.Kind == NodeKind.Image);
            Assert.True(Attachments.TryParseMarker(picture["ToolTip"], out _, out string hash));
            return hash;
        }

        [Fact]
        public async Task ARecordingMadeOnWindowsIsReadByThePhone()
        {
            byte[] flac = [.. "fLaC"u8, 0, 0, 0, 34, .. new byte[40]];
            var recording = new Attachment(AttachmentKind.Recording, flac, 2000);
            long id = Add("Rack", Line(NoteNode.Run("x")));
            var picture = NoteNode.Image(new NotePicture(OnePixel, "png")).With("Width", "200").With("Height", "30").With("ToolTip", Attachments.Marker(recording.Kind, recording.Hash));
            NoteStore.SaveEditorState(id, "Rack", NotePackage.Write(Line(picture)), "", [], [recording]);
            Remember(id);
            await Phone.Run(Folder, async phone =>
            {
                phone.Host.Ears.Decoded = WavEdit.FromPcm(TestSound.Tone(2000, 0.5));
                await TapChip(phone, 0.05);
                await phone.Until(() => phone.Host.Ears.Plays != null);
                Assert.Equal(2000, WavEdit.DurationMs(phone.Host.Ears.Plays!.Wav));

                phone.Tap("Edit recording");
                await phone.Until(() => phone.App.Front is DictationPage);
                Assert.True(phone.Host.Ears.Plays.IsStopped);
                phone.App.Back();
                // Looking at it is not a change.
                Assert.Equal(recording.Hash, RecordingNow(phone));
            }, Width, Height);
        }

        private static readonly byte[] OnePixel = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

        [Fact]
        public async Task ThePadSaysWhatIsMissing()
        {
            long id = Add("Rack", Line(NoteNode.Run("cables")));
            Remember(id);
            await Phone.Run(Folder, async phone =>
            {
                var note = phone.App.Note.Editor!.Note;
                OpenPad(phone);
                phone.Host.Ears.IsAllowed = false;
                phone.Tap("Record");
                Assert.True(phone.Shows("may not use the microphone"));
                (phone.Host.Ears.IsAllowed, phone.Host.Ears.IsThere) = (true, false);
                phone.Tap("Record");
                Assert.True(phone.Shows("Could not open the microphone."));
                phone.Host.Ears.IsThere = true;
                phone.Tap("Record");
                phone.Tap("Stop");
                Assert.True(phone.Shows("Nothing was captured."));

                // The system took the microphone away: what was heard until then stays.
                phone.Tap("Record");
                Say(phone);
                phone.Host.Ears.Vanish();
                await phone.Until(() => !Pad(phone).IsRecording);
                Assert.Equal(3000, WavEdit.DurationMs(Pad(phone).Recording!));

                phone.Tap("Delete");
                phone.Picture("43-delete");
                phone.Tap("Delete");
                phone.App.Back();
                Assert.Null(phone.App.Front);
                Assert.Same(note, phone.App.Note.Editor!.Note);
            }, Width, Height);
        }

        [Fact]
        public async Task AMarkdownNoteTakesNoRecording()
        {
            long id = NoteStore.Create("Plain", KillerNotes.Models.NoteRecord.FormatMarkdown);
            Remember(id);
            await Phone.Run(Folder, phone =>
            {
                OpenPad(phone);
                Assert.Null(phone.App.Front);
                Assert.True(phone.Shows("Markdown"));
            }, Width, Height);
        }

        // It asks, as for a note, and names the recording and not that one is being made.
        [Theory]
        [InlineData("EnUS", "Delete \"Recording 0:0")]
        [InlineData("TrTR", "\"Kayıt 0:0")]
        [InlineData("Ar", "تسجيل 0:0")]
        [InlineData("FaIR", "«ضبط 0:0")]
        [InlineData("IdID", "Rekaman 0:0")]
        [InlineData("UrPK", "ریکارڈنگ 0:0")]
        public async Task DeletingARecordingAsks(string language, string asks)
        {
            Remember(Add("Rack", Line(NoteNode.Run("cables "))), "Light", language);
            await Phone.Run(Folder, async phone =>
            {
                var w = phone.App.Kit.W;
                OpenPad(phone, w["Dict_Title"]);
                phone.Tap(w["Dict_Record"]);
                Say(phone);
                await Task.Delay(120);
                phone.Tap(w["Dict_Stop"]);
                phone.Tap(w["Btn_Delete"]);
                phone.Settle();
                phone.Picture($"76-{language}");
                Assert.True(phone.Shows(asks), string.Join(" | ", phone.Texts()));
                Assert.Contains(phone.Texts(), t => t.StartsWith(w["Dlg_DeleteNoteHead"].Split("{0}")[0] + w["Dict_Chip"], StringComparison.Ordinal));
            }, Width, Height);
        }

        [Theory]
        [InlineData("TrashPolka", "EnUS", 360, 720)]
        [InlineData("Light", "HeIL", 360, 720)]
        [InlineData("98SE", "De", 720, 360)]
        [InlineData("Bruised", "JaJP", 360, 720)]
        public async Task ItFitsEveryThemeAndLanguage(string theme, string language, double width, double height)
        {
            Remember(Add("Rack", Line(NoteNode.Run("cables "))), theme, language);
            await Phone.Run(Folder, async phone =>
            {
                var w = phone.App.Kit.W;
                OpenPad(phone, w["Dict_Title"]);
                phone.Tap(w["Dict_Record"]);
                Say(phone);
                await Task.Delay(120);
                phone.Picture($"44-{theme}-recording");
                phone.Tap(w["Dict_Stop"]);
                Touch(phone, 0.4);
                phone.Tap(w["Dict_Slice"]);
                Touch(phone, 0.6);
                phone.Picture($"44-{theme}-recorded");
                foreach (string name in (string[])["Dict_Embed", "Dict_Play", "Dict_DeleteSeg", "Btn_Delete"])
                {
                    var at = phone.Find(w[name]).Bounds.Size;
                    var middle = phone.Middle(phone.Find(w[name]));
                    Assert.InRange(middle.X - at.Width / 2, 0, width);
                    Assert.InRange(middle.X + at.Width / 2, 0, width);
                    Assert.InRange(middle.Y + at.Height / 2, 0, height);
                }
                phone.Tap(w["Dict_Embed"]);
                await TapChip(phone, 0.6);
                phone.Picture($"44-{theme}-note");
                Assert.Empty(phone.Host.Problems);
            }, width, height);
        }
    }
}
