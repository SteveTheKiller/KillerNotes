using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>What a screen reader finds, which Android asks for through the same peers.</summary>
    public sealed class SpokenTests : WithDatabase
    {
        private const double Width = 360, Height = 720;

        private void Start(string language = "EnUS")
        {
            long id = Add("Rack", Notes.From("<P>Patch port 12 is dead</P><P>Second line</P>"));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Locale"] = language };
        }

        private static List<AutomationPeer> All(Phone phone)
        {
            phone.Settle();
            var all = new List<AutomationPeer>();
            void Walk(AutomationPeer peer) { all.Add(peer); foreach (var child in peer.GetChildren()) Walk(child); }
            Walk(ControlAutomationPeer.CreatePeerForElement(phone.Window));
            return all;
        }

        private static List<string> Names(Phone phone) => [.. All(phone).Select(p => p.GetName() ?? "")];

        private static IValueProvider Note(Phone phone, string name) =>
            All(phone).Where(p => p.GetName() == name).Select(p => p.GetProvider<IValueProvider>()).Single(v => v?.Value?.Contains("line") == true)!;

        [Fact]
        public async Task TheTextOfTheNoteIsReadOut()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                Assert.Equal("Patch port 12 is dead\nSecond line", Note(phone, "Rack").Value);
                phone.App.Note.StartTyping(inBody: true);
                phone.Keys("New: ");
                Assert.Equal("New: Patch port 12 is dead\nSecond line", Note(phone, "Rack").Value);
                // It goes by the title it has now, and not by the one it was opened with.
                phone.App.Note.Title!.Text = "Rack two";
                Assert.Equal("New: Patch port 12 is dead\nSecond line", Note(phone, "Rack two").Value);
            }, Width, Height);
        }

        [Fact]
        public async Task SayingWhatTheNoteIsDoesNotReplaceIt()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                Note(phone, "Rack").SetValue("gone");
                Assert.Equal("Patch port 12 is dead\nSecond line", Note(phone, "Rack").Value);
            }, Width, Height);
        }

        [Theory]
        [InlineData("EnUS", "Image")]
        [InlineData("De", null)]
        public async Task APictureIsReadOutAsOne(string language, string? word)
        {
            Start(language);
            await Phone.Run(Folder, phone =>
            {
                string image = phone.App.Kit.W["SketchCard_Image"];
                Assert.Equal(word ?? image, image);
                var editor = phone.App.Note.Editor!;
                editor.MoveTo(new(1, 0));
                byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");
                editor.InsertInline(NoteNode.Image(new NotePicture(png, "png")).With("Width", "40").With("Height", "40"));
                Assert.Equal("Patch port 12 is dead\n[" + image + "]Second line", Note(phone, "Rack").Value);
            }, Width, Height);
        }

        [Fact]
        public async Task OnlyWhatIsInFrontIsReadOut()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                var app = phone.App;
                string open = app.Kit.W.Name("TT_ExpandSidebar"), search = "Search all notes";
                Assert.Contains(open, Names(phone));
                Assert.DoesNotContain(search, Names(phone));

                app.OpenPanel();
                Assert.Contains(search, Names(phone));
                // The note is behind it. Its row in the list is called Rack too, and has no second line.
                Assert.DoesNotContain(All(phone), p => p.GetProvider<IValueProvider>()?.Value?.Contains("Second line") == true);

                Dialogs.Theme(app);
                Assert.Contains("Film Grain", Names(phone));
                Assert.DoesNotContain(search, Names(phone));

                app.Show(new SettingsPage(app));
                Assert.DoesNotContain("Film Grain", Names(phone));
                Assert.True(app.Back());
                Assert.Contains("Film Grain", Names(phone));

                app.CloseAll();
                app.ClosePanel(atOnce: true);
                Assert.Contains("Second line", Note(phone, "Rack").Value);
                Assert.DoesNotContain(search, Names(phone));
                app.Toast("Saved");
                Assert.Contains("Saved", Names(phone));
            }, Width, Height);
        }

        // On a tablet the panel stands beside the note, and both are there.
        [Fact]
        public async Task ATabletReadsOutThePanelAndTheNote()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                Assert.Contains("Search all notes", Names(phone));
                Assert.Contains("Rack", Names(phone));
            }, 1280, 800);
        }
    }
}
