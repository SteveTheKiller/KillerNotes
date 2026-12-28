using System.Text;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>The note database with no app around it: what a host on another system gets.</summary>
    [Collection(nameof(NoteStore))]   // one notepad is open at a time
    public sealed class NoteStoreTests : IDisposable
    {
        private readonly string _folder = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "kn-engine-" + Guid.NewGuid().ToString("N"))).FullName;

        public NoteStoreTests()
        {
            NoteStore.DbDirOverride = _folder;
            NoteStore.Open();
        }

        public void Dispose()
        {
            NoteStore.Close();
            NoteStore.DbDirOverride = null;
            Directory.Delete(_folder, recursive: true);
        }

        private static long Add(string title, byte[] content, string plain)
        {
            long id = NoteStore.Create(title);
            NoteStore.Save(id, title, content, plain);
            return id;
        }

        [Fact]
        public void ANoteComesBackAsItWasSavedAfterReopening()
        {
            byte[] body = Packages.With("<Section><Paragraph><Run>milk and eggs</Run></Paragraph></Section>");
            long id = Add("Shopping", body, "milk and eggs");

            NoteStore.Open();

            var note = Assert.Single(NoteStore.List<NoteRecord>());
            Assert.Equal((id, "Shopping", "milk and eggs"), (note.Id, note.Title, note.Snippet));
            Assert.Equal(body, NoteStore.LoadContent(id));
        }

        [Fact]
        public void SearchIgnoresCaseInEveryScript()
        {
            Add("ΟΔΥΣΣΕΥΣ", [], "Ithaca");
            Add("Émile", [], "ПРИВЕТ");
            Assert.Equal("ΟΔΥΣΣΕΥΣ", Assert.Single(NoteStore.List<NoteRecord>("οδυσσευς")).Title);
            Assert.Equal("Émile", Assert.Single(NoteStore.List<NoteRecord>("привет")).Title);
            Assert.Empty(NoteStore.List<NoteRecord>("penelope"));
        }

        [Fact]
        public void APasswordLocksTheFileAndOpensItAgain()
        {
            Add("Secret", [], "the plum tree");
            NoteStore.SetPassword("correct horse");
            NoteStore.Close();

            Assert.True(NoteStore.IsEncrypted());
            Assert.DoesNotContain("plum", Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(_folder, "notes.db"))));
            Assert.ThrowsAny<Exception>(() => NoteStore.Open("wrong"));
            Assert.False(NoteStore.IsOpen);

            NoteStore.Open("correct horse");
            Assert.Equal("Secret", Assert.Single(NoteStore.List<NoteRecord>()).Title);
        }

        [Fact]
        public void ASketchKeptByANoteSurvivesUntilTheNoteIsGone()
        {
            var sketch = new Attachment(AttachmentKind.Sketch, SketchData.Serialize([new SketchObject { Kind = SketchKind.Text, Text = "label" }]));
            byte[] body = Packages.With($"<Section><Paragraph><InlineUIContainer><Image ToolTip=\"kn-sk:{sketch.Hash}\"/></InlineUIContainer></Paragraph></Section>");
            Assert.Equal(sketch.Hash, Assert.Single(Attachments.MarkersIn(body)));

            long id = NoteStore.Create("Drawing");
            NoteStore.SaveEditorState(id, "Drawing", body, "", links: [], attachments: [sketch]);

            var stored = NoteStore.GetAttachment(sketch.Hash);
            Assert.Equal("label", Assert.Single(SketchData.Deserialize(stored!.Payload)).Text);
            NoteStore.DeleteForever(id);
            Assert.Null(NoteStore.GetAttachment(sketch.Hash));
        }

        [Theory]
        [InlineData("Xaml/Document.xaml", false)]
        [InlineData("Xaml/Document.dat", false)]
        [InlineData("Xaml/Document.xaml", true)]
        public void ASharedNoteArrivesWithoutItsOutsidePicture(string mainPart, bool withDamagedPart)
        {
            byte[] body = Packages.With("<Section><Paragraph><Run>lure</Run><InlineUIContainer><Image Source=\"\\\\host\\share\\x.png\"/></InlineUIContainer></Paragraph></Section>", mainPart);
            if (withDamagedPart) body = Packages.WithDamagedPart(body);
            string file = Path.Combine(_folder, "shared.knote");
            NoteStore.ExportNote(Add("Shared", body, "lure"), file, null);

            NoteStore.ImportNotes(file, null);

            var copies = NoteStore.List<NoteRecord>().Select(n => Packages.Text(NoteStore.LoadContent(n.Id)!, mainPart)).ToList();
            Assert.Equal(2, copies.Count);
            Assert.Equal(1, copies.Count(x => x.Contains("host")));   // the original, which this user wrote
            Assert.All(copies, x => Assert.Contains("lure", x));
        }

        [Theory]
        [InlineData(1000, 100000, false)]   // one part too large
        [InlineData(100000, 1000, false)]   // all of them together
        [InlineData(100000, 100000, true)]
        public void ASharedNoteThatUnpacksToFarTooMuchStaysOut(long part, long package, bool comesIn)
        {
            byte[] body = Packages.With("<Section><Paragraph><Run>hi</Run><InlineUIContainer><Image Source=\"\\\\host\\share\\x.png\"/></InlineUIContainer></Paragraph></Section>",
                ("Xaml/Image1.png", new byte[5000]));
            string file = Path.Combine(_folder, "shared.knote");
            NoteStore.ExportNote(Add("Shared", body, "hi"), file, null);
            var before = (PackageParts.LargestPart, PackageParts.LargestPackage);
            (PackageParts.LargestPart, PackageParts.LargestPackage) = (part, package);
            try
            {
                if (comesIn) NoteStore.ImportNotes(file, null);
                else Assert.Throws<PackageTooLargeException>(() => NoteStore.ImportNotes(file, null));
            }
            finally { (PackageParts.LargestPart, PackageParts.LargestPackage) = before; }
            Assert.Equal(comesIn ? 2 : 1, NoteStore.List<NoteRecord>().Count());
        }

        // The editor on Windows opens 500 levels, so a part that is only passed over would keep its outside picture.
        [Theory]
        [InlineData("Xaml/Document.xaml", "", 300, false)]
        [InlineData("Xaml/Document.dat", "", 300, false)]
        [InlineData("Xaml/Image1.png", "", 300, false)]   // the note under a picture's name
        [InlineData("Xaml/Document.xaml", "", 20000, false)]
        [InlineData("Xaml/Document.xaml", "<!DOCTYPE Section [<!ENTITY e \"x\">]>", 0, false)]
        [InlineData("Xaml/Document.xaml", "", 100, true)]
        public void ASharedNoteThatCannotBeLookedThroughStaysOut(string mainPart, string before, int levels, bool comesIn)
        {
            byte[] body = Packages.With(before + "<Section>" + string.Concat(Enumerable.Repeat("<Section>", levels)) +
                "<Paragraph><Run>hi</Run><InlineUIContainer><Image Source=\"\\\\host\\share\\x.png\"/></InlineUIContainer></Paragraph>" +
                string.Concat(Enumerable.Repeat("</Section>", levels)) + "</Section>", mainPart);
            string file = Path.Combine(_folder, "shared.knote");
            long own = Add("Shared", body, "hi");
            NoteStore.ExportNote(own, file, null);

            if (comesIn) NoteStore.ImportNotes(file, null);
            else Assert.Throws<PackageTooDeepException>(() => NoteStore.ImportNotes(file, null));

            var copies = NoteStore.List<NoteRecord>().Where(n => n.Id != own).ToList();
            Assert.Equal(comesIn ? 1 : 0, copies.Count);
            Assert.All(copies, n => Assert.DoesNotContain("host", Packages.Text(NoteStore.LoadContent(n.Id)!, mainPart)));
        }

        [Fact]
        public void FreeSpaceIsReadWhereTheNotepadIs()
        {
            string folder = NoteStore.SpaceFolder(Path.Combine(_folder, "notes.db"));
            Assert.Equal(Environment.OSVersion.Platform == PlatformID.Win32NT ? Path.GetPathRoot(_folder) : _folder, folder);
            Assert.True(new DriveInfo(folder).AvailableFreeSpace > 0);
        }
    }
}
