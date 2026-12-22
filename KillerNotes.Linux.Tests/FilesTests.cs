using System.Text;
using Avalonia.Headless;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>Folders, files and links as Linux has them: names that differ only in case, backslashes in a link,
    /// and links that point somewhere else.</summary>
    [Collection("Headless")]
    public sealed class FilesTests : IDisposable
    {
        private static readonly byte[] Dot = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        private readonly string _home = Directory.CreateTempSubdirectory("kn-files-").FullName;
        private readonly string _vault;

        public FilesTests() => _vault = Directory.CreateDirectory(Path.Combine(_home, "vault")).FullName;

        public void Dispose()
        {
            NoteStore.DbDirOverride = null;
            Directory.Delete(_home, true);
        }

        private string Put(string name, string text) => Put(name, Encoding.UTF8.GetBytes(text));

        private string Put(string name, byte[] bytes)
        {
            string path = Path.Combine(_home, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
            return path;
        }

        private ImportPlan Plan() => FolderImporter.Plan(_vault, new ImportState([], [], []), CancellationToken.None);
        private static List<PreparedImport> Prepare(ImportPlan plan) => FolderImporter.Prepare(plan, null, CancellationToken.None);

        // Pictures are read by the drawing system, which has to be running.
        private static async Task<List<PreparedImport>> PrepareWithPictures(ImportPlan plan)
        {
            using var session = HeadlessUnitTestSession.StartNew(typeof(DrawingApp));
            return await session.Dispatch(() => Prepare(plan), CancellationToken.None);
        }

        // ---- Folder import ----

        [Fact]
        public async Task APictureLinkedWithABackslashComesIn()
        {
            Put("vault/img/a.png", Dot);
            Put("outside.png", Dot);
            Put("vault/note.md", "![dot](img\\a.png)\n![no](..\\outside.png)");
            var plan = Plan();
            Assert.Equal("outside", Assert.Single(plan.Skipped).Reason);
            Assert.Contains("Image", Encoding.Latin1.GetString((await PrepareWithPictures(plan)).Single().Content!));
        }

        [Fact]
        public void AFileWithARealBackslashInItsNameIsFoundFirst()
        {
            if (OperatingSystem.IsWindows()) return;   // no such name there
            Put("vault/a\\b.png", Dot);
            Put("vault/note.md", "![dot](a\\b.png)");
            Assert.Empty(Plan().Skipped);
        }

        [Fact]
        public async Task NothingOutsideTheFolderComesInThroughALink()
        {
            if (OperatingSystem.IsWindows()) return;   // making a link needs rights there
            File.CreateSymbolicLink(Path.Combine(_vault, "secret.md"), Put("secret.md", "# Secret"));
            File.CreateSymbolicLink(Path.Combine(_vault, "pic.png"), Put("pic.png", Dot));
            Put("elsewhere/inside.png", Dot);
            Directory.CreateSymbolicLink(Path.Combine(_vault, "linked"), Path.Combine(_home, "elsewhere"));
            File.CreateSymbolicLink(Path.Combine(_vault, "lost.md"), Path.Combine(_home, "gone.md"));
            Put("vault/real/real.md", "# Real");
            Put("vault/real/real.png", Dot);
            File.CreateSymbolicLink(Path.Combine(_vault, "alias.md"), Path.Combine(_vault, "real", "real.md"));
            File.CreateSymbolicLink(Path.Combine(_vault, "alias.png"), "real/real.png");
            Put("vault/note.md", "![a](pic.png) ![b](linked/inside.png) ![c](alias.png)");

            var plan = Plan();
            Assert.Equal(["alias.md", "note.md", "real/real.md"], plan.Notes.Select(n => n.File));
            Assert.Equal(["linked", "lost.md", "pic.png", "secret.md"], plan.Skipped.Where(s => s.Reason == "link").Select(s => s.File));
            Assert.Equal(["note.md: linked/inside.png", "note.md: pic.png"], plan.Skipped.Where(s => s.Reason == "outside").Select(s => s.File).Order());
            string text = (await PrepareWithPictures(plan)).Single(n => n.Title == "note").Plain;
            Assert.Contains("pic.png", text);
            Assert.Contains("linked/inside.png", text);
            Assert.DoesNotContain("alias.png", text);
        }

        [Fact]
        public void AFolderReachedThroughALinkIsImportedAsAnyOther()
        {
            if (OperatingSystem.IsWindows()) return;
            Put("vault/a.png", Dot);
            Put("vault/note.md", "![a](a.png)");
            string link = Path.Combine(_home, "shortcut");
            Directory.CreateSymbolicLink(link, _vault);
            var plan = FolderImporter.Plan(link, new ImportState([], [], []), CancellationToken.None);
            Assert.Single(plan.Notes);
            Assert.Empty(plan.Skipped);

            File.CreateSymbolicLink(Path.Combine(_home, "one.md"), Path.Combine(_vault, "note.md"));
            Assert.Single(FolderImporter.PlanFile(Path.Combine(_home, "one.md"), new ImportState([], [], [])).Notes);   // somebody picked it
        }

        [Fact]
        public void LinksGoToTheNoteWithExactlyThatName()
        {
            if (OperatingSystem.IsWindows()) return;   // one file there
            Put("vault/Plan.md", "---\ntitle: Plan A\n---\nx");
            Put("vault/plan.md", "---\ntitle: Plan B\n---\nx");
            Put("vault/Sub/Trip.md", "x");
            Put("vault/note.md", "[[Plan]] [[plan]] [x](Plan.md) [y](plan.md) [[PLAN]] [[sub/trip]] [[TRIP]]");
            string text = Prepare(Plan()).Single(n => n.Title == "note").Plain;
            Assert.StartsWith("[[Plan A|Plan]] [[Plan B|plan]] [[Plan A|x]] [[Plan B|y]] [[Plan ", text);
            Assert.EndsWith("|PLAN]] [[Trip|sub/trip]] [[Trip|TRIP]]", text);
        }

        // ---- Files the desktop hands over ----

        [Fact]
        public void EveryFileTheDesktopChoosesIsTaken()
        {
            string todo = Put("TODO", "milk"), text = Put("notes.text", "milk");
            Assert.Equal(todo, App.FileFrom([todo]));
            Assert.Equal(text, App.FileFrom(["--x11", text]));
            Assert.Null(App.FileFrom([Path.Combine(_home, "missing"), "--quick-note", _home]));

            var note = Assert.Single(FolderImporter.PlanFile(Put("TODO", "---\n[[x]](y.md)"), new ImportState([], [], [])).Notes);
            Assert.Equal((true, "---\n[[x]](y.md)", "TODO"), (note.PlainText, note.Body, note.Title));
        }

        // ---- Backups ----

        [Fact]
        public void NotepadsThatDifferOnlyInCaseKeepTheirOwnBackups()
        {
            if (OperatingSystem.IsWindows()) return;
            var settings = new Dictionary<string, string>();
            var (machine, before) = (EngineHost.MachineId, BackupService.Settings);
            EngineHost.MachineId = () => "test-machine";
            BackupService.Settings = new(name => settings.GetValueOrDefault(name), (name, value) => settings[name] = value, name => settings.Remove(name));
            try
            {
                NoteStore.DbDirOverride = Directory.CreateDirectory(Path.Combine(_home, "data")).FullName;
                Put("data/Notes.db", "one");
                Put("data/notes.db", "two");
                Assert.NotEqual(BackupService.GroupStem("Notes.db"), BackupService.GroupStem("notes.db"));

                string folder = Path.Combine(_home, "backups");
                var day = new DateTime(2026, 12, 1, 8, 0, 0);
                for (int i = 0; i < 5; i++) BackupService.BackupNow(folder, "Notes.db", day.AddDays(i), 10);
                Assert.Null(BackupService.LastBackup("notes.db"));
                BackupService.BackupNow(folder, "notes.db", day.AddDays(9), 10);
                Assert.Equal(day.AddDays(4), BackupService.LastBackup("Notes.db"));

                BackupService.Prune(folder, "notes.db", 1);
                Assert.Equal(5, BackupService.ListBackups(folder, "Notes.db").Count);
                Assert.Equal("two", File.ReadAllText(Assert.Single(BackupService.ListBackups(folder, "notes.db")).FullName));
            }
            finally { (EngineHost.MachineId, BackupService.Settings) = (machine, before); }
        }

        // ---- Rich Text ----

        private static string Rtf(string body) => NoteText.Of(NoteRtf.Read(Encoding.ASCII.GetBytes(@"{\rtf1\ansi before " + body + @" after\par}")));

        [Theory]
        [InlineData(@"{\pict\wmetafile8\picwgoal300\pichgoal300 0100090000}", "before [WMF] after")]
        [InlineData(@"{\pict\emfblip\picwgoal300\pichgoal300 0100000000}", "before [EMF] after")]
        [InlineData(@"{\pict\dibitmap0\picwgoal300\pichgoal300 2800000000}", "before [BMP] after")]
        [InlineData(@"{\pict\pngblip 00}", "before [PNG] after")]
        [InlineData(@"{\v {\pict\wmetafile8 0100090000}}", "before  after")]
        [InlineData(@"{\pict\wmetafile8 }", "before  after")]
        public void APictureThatCannotBeShownLeavesAMark(string picture, string text) => Assert.Equal(text, Rtf(picture).Trim());

        // Raised and lowered letters are two thirds of the size of the text around them, a heading's as well.
        [Theory]
        [InlineData(@"H{\sub 2}O", "8.6667")]
        [InlineData(@"\fs20 H{\sub 2}O", "8.6667")]
        [InlineData(@"\fs60 x{\super 2}", "26.6667")]
        public void RaisedAndLoweredTextFollowsTheSizeAroundIt(string body, string size)
        {
            var line = NoteRtf.Read(Encoding.ASCII.GetBytes(@"{\rtf1\ansi " + body + @"\par}")).Children[0];
            Assert.Equal(size, line.Children.Single(run => run.Text == "2")["FontSize"]);
        }

        private static NoteNode ThroughRtf(NoteNode note)
        {
            using var file = new MemoryStream();
            NoteRtf.Write(note, file);
            return NoteRtf.Read(file.ToArray());
        }

        // Exported and read back, raised and lowered letters keep the size they show at, whatever size the paragraph has.
        [Theory]
        [InlineData("Subscript", null, "8.6667")]      // in the note's 13
        [InlineData("Subscript", "26", "17.3333")]     // in a heading
        [InlineData("Superscript", null, "16")]        // in 24 of its own
        [InlineData("Subscript", null, "6.6667")]      // in 10 of its own
        public void RaisedAndLoweredTextKeepsItsSizeThroughRtf(string shift, string? line, string size)
        {
            var two = NoteNode.Run("2").With("BaselineAlignment", shift).With("FontSize", size);
            var note = NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run("H"), two, NoteNode.Run("O")).With("FontSize", line));
            var back = ThroughRtf(note).Children[0].Children.Single(run => run.Text == "2");
            Assert.Equal((shift, size), (back["BaselineAlignment"], back["FontSize"]));
        }

        // 2.0.0's subscript never changed the size, so its size is already the whole one.
        [Fact]
        public void An200SubscriptKeepsItsSizeThroughRtf()
        {
            var two = NoteNode.Run("2").With("Typography.Variants", "Subscript").With("FontSize", "24");
            var note = NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run("H"), two));
            Assert.Equal("16", ThroughRtf(note).Children[0].Children.Single(run => run.Text == "2")["FontSize"]);
        }

        // ---- Web page ----

        [Fact]
        public void AMergedCellIsMergedInTheWebPage()
        {
            static NoteNode Cell(string text) => NoteNode.Create(NodeKind.TableCell, NoteNode.Paragraph(NoteNode.Run(text)));
            var table = NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup,
                NoteNode.Create(NodeKind.TableRow, Cell("a").With("RowSpan", "2").With("ColumnSpan", "3"), Cell("b").With("ColumnSpan", "1"))));
            string html = NoteHtmlFile.Of(NoteNode.Create(NodeKind.Section, table), colors: false);
            Assert.Contains("<td rowspan=\"2\" colspan=\"3\">a</td><td>b</td>", html);
        }

        [Fact]
        public void ThePictureItselfNeedsNoMark()
        {
            string png = Convert.ToHexString(Dot);
            var note = NoteRtf.Read(Encoding.ASCII.GetBytes(@"{\rtf1 a{\*\shppict{\pict\pngblip " + png + @"}}{\nonshppict{\pict\wmetafile8 0100090000}}b\par}"));
            Assert.DoesNotContain("[", NoteText.Of(note));
            Assert.Contains("Image", Encoding.Latin1.GetString(NotePackage.Write(note)));
        }
    }
}
