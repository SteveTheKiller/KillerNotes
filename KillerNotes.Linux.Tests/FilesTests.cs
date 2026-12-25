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

        private static string WebPage(params NoteNode[] blocks) => NoteHtmlFile.Of(NoteNode.Create(NodeKind.Section, blocks), colors: true);
        private static NoteNode Words(params NoteNode[] inlines) => NoteNode.Paragraph(inlines);
        private static NoteNode Around(NodeKind kind, params NoteNode[] inside) => NoteNode.Create(kind, inside);

        /// <summary>On Windows, text from Word or a Rich Text file has its color on a span around it.</summary>
        [Fact]
        public void TextKeepsAColorThatStandsAroundItInTheWebPage()
        {
            static NoteNode Red(NoteNode node) => node.With("Foreground", "#FFDD504B");
            NoteNode x = NoteNode.Run("x"), link = Around(NodeKind.Hyperlink, x).With("NavigateUri", "https://example.com/");
            const string red = "<span style=\"color:#DD504B;\">x</span>";
            Assert.Equal($"<p>{red}</p>", WebPage(Words(Red(Around(NodeKind.Span, x)))));
            Assert.Equal($"<p>{red}</p><p>x</p>", WebPage(Red(Words(x)), Words(x)));
            Assert.Equal($"<ul><li>{red}</li><li>x</li></ul>", WebPage(Around(NodeKind.List, Red(Around(NodeKind.ListItem, Words(x))), Around(NodeKind.ListItem, Words(x)))));
            Assert.Equal($"<table><tr><td>{red}</td></tr></table>",
                WebPage(Around(NodeKind.Table, Around(NodeKind.TableRowGroup, Red(Around(NodeKind.TableRow, Around(NodeKind.TableCell, Words(x))))))));

            // Text in the theme's color or one of its own isn't red, and a link has the page's color for links.
            Assert.Equal("<p>x<span style=\"color:#1EA54C;\">x</span></p>",
                WebPage(Red(Words(x.With("Foreground", "#FFE0E0E0"), x.With("Foreground", "#FF1EA54C")))));
            Assert.Equal("<p><a href=\"https://example.com/\" target=\"_blank\" rel=\"noopener\">x</a></p>", WebPage(Red(Words(link.With("Foreground", "#FFB982E3")))));

            // The color of the whole note is the theme's, and the clipboard gets none.
            Assert.Equal("<p>x</p>", NoteHtmlFile.Of(Red(Around(NodeKind.Section, Words(x))), colors: true));
            Assert.Equal("<p style=\"margin:0\">x</p>", NoteHtmlFile.Of(Around(NodeKind.Section, Red(Words(x))), colors: false));
        }

        /// <summary>Dark letters stay dark on a light color, so without that color they'd be dark on a dark page.</summary>
        [Fact]
        public void AColorBehindTextIsInTheWebPageWhateverItIsSetOn()
        {
            static NoteNode Yellow(NoteNode node) => node.With("Background", "#FFFFE45C");
            static NoteNode Blue(NoteNode node) => node.With("Background", "#FF1F3A5F");
            static NoteNode Row(params NoteNode[] cells) => Around(NodeKind.TableRow, cells);
            static string Body(params NoteNode[] rows) => WebPage(Around(NodeKind.Table, Around(NodeKind.TableRowGroup, rows)));
            NoteNode x = NoteNode.Run("x"), cell = Around(NodeKind.TableCell, Words(x)), item = Around(NodeKind.ListItem, Words(x));
            const string dark = "<span style=\"color:#000000;\">x</span>", marked = "<span style=\"color:#000000;background:#FFE45C;\">x</span>";

            Assert.Equal($"<p>{marked}x</p>", WebPage(Words(Yellow(Around(NodeKind.Span, x)), x)));
            Assert.Equal($"<p style=\"background:#FFE45C\">{dark}</p>", WebPage(Yellow(Words(x))));
            Assert.Equal($"<ul style=\"background:#1F3A5F\"><li style=\"background:#FFE45C\">{dark}</li><li>x</li></ul>", WebPage(Blue(Around(NodeKind.List, Yellow(item), item))));
            Assert.Equal($"<div style=\"background:#FFE45C\"><p>{dark}</p></div>", WebPage(Yellow(Around(NodeKind.Section, Words(x)))));

            // A cell shows the nearest of the colors behind it.
            Assert.Equal($"<table><tr><td style=\"background:#FFE45C\">{dark}</td><td style=\"background:#1F3A5F\">x</td></tr><tr><td>x</td></tr></table>",
                Body(Blue(Row(Yellow(cell), cell)), Row(cell)));
            Assert.Equal("<table><tr><td style=\"background:#1F3A5F\">x</td></tr></table>", WebPage(Blue(Around(NodeKind.Table, Around(NodeKind.TableRowGroup, Row(cell))))));

            // A line alone in a cell has no tag of its own, unless it has a color.
            Assert.Equal($"<table><tr><td><p style=\"background:#FFE45C\">{dark}</p></td></tr></table>", Body(Row(Around(NodeKind.TableCell, Yellow(Words(x))))));

            // The grounds of a theme don't go along, and nothing does to the clipboard.
            Assert.Equal("<p>x</p>", WebPage(Words(x).With("Background", "#FF1C1C1C")));
            Assert.Equal("<ul><li>x</li></ul>", NoteHtmlFile.Of(Around(NodeKind.Section, Yellow(Around(NodeKind.List, Yellow(item)))), colors: false));
        }

        // ---- Markdown, which has no colors ----

        [Fact]
        public void TheWarningAboutColorsCountsTheOnesAroundTheText()
        {
            static bool Warns(params NoteNode[] blocks) => NoteMarkdown.Losses(Around(NodeKind.Section, blocks).With("Foreground", "#FF39FF14")).Contains("Str_MdLoss_Colors");
            static NoteNode Red(NoteNode node) => node.With("Foreground", "#FFDD504B");
            NoteNode x = NoteNode.Run("x"), cell = Around(NodeKind.TableCell, Words(x));
            Assert.True(Warns(Words(Red(x))));
            Assert.True(Warns(Words(Red(Around(NodeKind.Span, x)))));
            Assert.True(Warns(Red(Words(x))));
            Assert.True(Warns(Around(NodeKind.Table, Around(NodeKind.TableRowGroup, Around(NodeKind.TableRow, cell.With("Background", "#FFFFE45C"))))));

            // Neither a theme's color nor the one Windows stores with a link is one somebody chose.
            Assert.False(Warns(Words(x), Words(x.With("Foreground", "#FFE0E0E0")).With("Foreground", "#FF101010"),
                Words(Around(NodeKind.Hyperlink, x).With("NavigateUri", "https://example.com/").With("Foreground", "#FFB982E3"))));
        }
    }
}
