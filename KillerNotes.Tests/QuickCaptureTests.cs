using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using KillerNotes.Services;
using Microsoft.Win32;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// Capture (1.6.0, KN-P04): the quick note's rules, appending without touching the open edit,
    /// the launch and pipe routes, Open with for Markdown and text files, and the global shortcut
    /// choices. Window and tray behavior is checked by hand.
    /// </summary>
    [Collection(NoteStoreCollection.Name)]
    public sealed class QuickCaptureTests
    {
        [Theory]
        [InlineData("Buy milk\nand eggs", "Buy milk")]
        [InlineData("\n\n  Spaced title  \nbody", "Spaced title")]
        [InlineData("   \n  ", "Untitled")]
        public void TheFirstLineIsTheTitle(string text, string title) =>
            Assert.Equal(title, QuickCapture.TitleOf(text, "Untitled"));

        [Fact]
        public void ALongFirstLineIsCutAtAWord()
        {
            string title = QuickCapture.TitleOf(string.Join(" ", Enumerable.Repeat("word", 60)), "Untitled");
            Assert.True(title.Length <= QuickCapture.MaxTitle);
            Assert.EndsWith("word", title);
        }

        [Fact]
        public void TheSizeLimitIsOneMegabyteOfText()
        {
            Assert.False(QuickCapture.TooLarge(new string('a', 1024 * 1024)));
            Assert.True(QuickCapture.TooLarge(new string('a', 1024 * 1024 + 1)));
            Assert.True(QuickCapture.TooLarge(new string('é', 600 * 1024)));   // two bytes each in UTF-8
        }

        [Fact]
        public void ANewQuickNoteLandsInItsGroupAsMarkdownWithEveryWordKept()
        {
            using var store = new TempStore();
            long id = QuickCapture.CreateNote("Inbox" + NoteStore.GroupSep + "Ideas", "Call Sam\nabout [[Plan]]", "Untitled");

            var note = NoteStore.List().Single(n => n.Id == id);
            Assert.Equal("Call Sam", note.Title);
            Assert.Equal("Inbox" + NoteStore.GroupSep + "Ideas", note.Notebook);
            Assert.True(note.IsMarkdown);
            Assert.Equal("Call Sam\nabout [[Plan]]", MarkdownBlob.Decode(NoteStore.LoadContent(id)));
            Assert.Contains(NoteStore.ListGroups(), g => g.Name == "Inbox");
            Assert.Contains(NoteStore.ListGroups(), g => g.Name == "Inbox" + NoteStore.GroupSep + "Ideas");
            Assert.Equal(new[] { "Plan" }, NoteStore.OutgoingLinks(id).Select(l => l.Title));
        }

        [Fact]
        public void AppendingAddsToAMarkdownNote()
        {
            using var store = new TempStore();
            long id = NoteStore.Create("2026-10-21", 1);
            NoteStore.SetFormat(id, 1, MarkdownBlob.Encode("Morning notes"), "Morning notes");

            Sta.Run(() => QuickCapture.Append(id, "Later thought"));

            Assert.Equal("Morning notes\n\nLater thought", MarkdownBlob.Decode(NoteStore.LoadContent(id)));
            Assert.Contains("Later thought", NoteStore.LoadPlain(id));
        }

        [Fact]
        public void AppendingAddsParagraphsToARichNoteAndKeepsItsRecording() => Sta.Run(() =>
        {
            using var store = new TempStore();
            long id = NoteStore.Create("Daily");
            var recording = new Attachment(AttachmentKind.Recording, new byte[] { 1, 2, 3 }, 1000);
            AttachmentStoreTests.SaveWith(id, recording);

            QuickCapture.Append(id, "first\nsecond");

            var doc = new FlowDocument();
            using (var ms = new MemoryStream(NoteStore.LoadContent(id)!))
                new TextRange(doc.ContentStart, doc.ContentEnd).Load(ms, DataFormats.XamlPackage);
            var paragraphs = doc.Blocks.OfType<Paragraph>().Select(p => new TextRange(p.ContentStart, p.ContentEnd).Text).ToList();
            Assert.Equal("first", paragraphs[paragraphs.Count - 2]);
            Assert.Equal("second", paragraphs[paragraphs.Count - 1]);
            Assert.NotNull(NoteStore.GetAttachment(recording.Hash));
            Assert.Contains("second", NoteStore.LoadPlain(id));
        });

        [Fact]
        public void AppendingToARichNoteDoesNotTurnASketchLabelIntoALink() => Sta.Run(() =>
        {
            using var store = new TempStore();
            long id = NoteStore.Create("Daily");
            // The stored search text ends with the labels drawn in the note's sketches.
            NoteStore.SaveEditorState(id, "Daily", Array.Empty<byte>(), "Body\n[[Only In A Sketch]]", Array.Empty<string>(), Array.Empty<Attachment>());

            QuickCapture.Append(id, "see [[Plan]]");

            Assert.Equal(new[] { "Plan" }, NoteStore.OutgoingLinks(id).Select(l => l.Title));
        });

        [Fact]
        public void ANewQuickNoteThatCannotBeSavedLeavesNoEmptyNoteBehind()
        {
            using var store = new TempStore();
            using (var other = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={store.DbPath}"))
            {
                other.Open();
                using var cmd = other.CreateCommand();
                cmd.CommandText = "CREATE TRIGGER refuse_edit BEFORE UPDATE ON notes BEGIN SELECT RAISE(ABORT, 'disk is full'); END";
                cmd.ExecuteNonQuery();
            }

            Assert.ThrowsAny<Exception>(() => QuickCapture.CreateNote("", "Call Sam", "Untitled"));

            Assert.Empty(NoteStore.List());
        }

        [Fact]
        public void AFileOpenedAgainFindsTheNoteItBecame()
        {
            using var store = new TempStore();
            string dir = Path.Combine(Path.GetTempPath(), "kn-open-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string file = Path.Combine(dir, "Opened.md");
                File.WriteAllText(file, "# Opened", new UTF8Encoding(false));
                var plan = FolderImporter.PlanFile(file, NoteStore.ImportState());
                Assert.Single(plan.Notes);
                long id = 0;
                Sta.Run(() => id = NoteStore.ImportBatch(FolderImporter.Prepare(plan, null, System.Threading.CancellationToken.None)).Single());

                Assert.Equal(id, NoteStore.ImportedNoteFor(plan.Notes[0].SourceKey, plan.Notes[0].Hash));
                var again = FolderImporter.PlanFile(file, NoteStore.ImportState());
                Assert.Empty(again.Notes);
                Assert.Equal(1, again.AlreadyImported);

                NoteStore.Trash(id);
                Assert.Null(NoteStore.ImportedNoteFor(plan.Notes[0].SourceKey, plan.Notes[0].Hash));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        [Fact]
        public void ATextFileComesInAsPlainText()
        {
            using var store = new TempStore();
            string file = Path.Combine(Path.GetTempPath(), "kn-text-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(file, "---\nnot: front matter\n---\nline", new UTF8Encoding(false));
            try
            {
                var plan = FolderImporter.PlanFile(file, NoteStore.ImportState());
                Assert.Equal("---\nnot: front matter\n---\nline", plan.Notes.Single().Body);
                Assert.Equal(Path.GetFileNameWithoutExtension(file), plan.Notes.Single().Title);
            }
            finally { File.Delete(file); }
        }

        [Fact]
        public void TheSameOpenTwiceWithinAMinuteIsOneRequest()
        {
            var recent = new RecentOpens();
            var now = new DateTime(2026, 10, 21, 9, 0, 0);
            Assert.True(recent.First("c:\\a.md", "h1", now));
            Assert.False(recent.First("C:\\A.md", "h1", now.AddSeconds(30)));
            Assert.True(recent.First("c:\\a.md", "h2", now.AddSeconds(31)));    // the file changed
            Assert.True(recent.First("c:\\a.md", "h1", now.AddSeconds(91)));    // a minute later
        }

        [Fact]
        public void RtfImportsKeepBoldTextAndUnicode() => Sta.Run(() =>
        {
            using var store = new TempStore();
            string file = Path.Combine(Path.GetTempPath(), "kn-rich-" + Guid.NewGuid().ToString("N") + ".rtf");
            File.WriteAllText(file, @"{\rtf1\ansi Hello \b bold\b0  caf\u233?}", Encoding.ASCII);
            try
            {
                long id = Shell.MainWindow.ImportRtf(file);
                var doc = NoteSearch.LoadDocument(NoteStore.LoadContent(id), 0);
                var text = new TextRange(doc.ContentStart, doc.ContentEnd);
                Assert.Equal("Hello bold caf\u00e9\r\n", text.Text);
                TextPointer? at = doc.ContentStart;
                bool found = false;
                while (at != null)
                {
                    if (at.GetTextInRun(LogicalDirection.Forward).StartsWith("bold", StringComparison.Ordinal))
                    {
                        Assert.Equal(FontWeights.Bold, new TextRange(at,
                            at.GetPositionAtOffset(4)!).GetPropertyValue(TextElement.FontWeightProperty));
                        found = true;
                        break;
                    }
                    at = at.GetNextContextPosition(LogicalDirection.Forward);
                }
                Assert.True(found);
            }
            finally { File.Delete(file); }
        });

        [Theory]
        [InlineData(null, false)]
        [InlineData("", false)]
        [InlineData("Win+Alt+N", true)]
        [InlineData("Win+Alt+J", true)]
        [InlineData("Win+Alt+Z", true)]
        [InlineData("Win+Alt+K", false)]    // Windows: mute in calls
        [InlineData("Ctrl+Alt+N", false)]   // AltGr+N on international layouts
        [InlineData("junk", false)]
        public void OnlyTheOfferedShortcutsAreAccepted(string? stored, bool valid) =>
            Assert.Equal(valid, QuickNoteHotkey.TryParse(stored, out _, out _));

        [Fact]
        public void TheShortcutIsWinAltNUntilChangedOrTurnedOff()
        {
            Assert.Equal("Win+Alt+N", QuickNoteHotkey.Effective(null));
            Assert.Equal("", QuickNoteHotkey.Effective(""));
            Assert.Equal("Win+Alt+Q", QuickNoteHotkey.Effective("Win+Alt+Q"));
        }

        [Theory]
        [InlineData("Win+Alt+O", true)]
        [InlineData("Win+Alt+L", true)]
        [InlineData("Win+Alt+N", false)]    // the quick note's
        [InlineData("Win+Alt+K", false)]
        [InlineData("junk", false)]
        public void TheShowShortcutOffersItsOwnKeys(string stored, bool valid) =>
            Assert.Equal(valid, ShowWindowHotkey.TryParse(stored, out _, out _));

        [Fact]
        public void TheShowShortcutIsWinAltOAndNeverAQuickNoteKey()
        {
            Assert.Equal("Win+Alt+O", ShowWindowHotkey.Effective(null));
            Assert.Equal("", ShowWindowHotkey.Effective(""));
            Assert.Empty(ShowWindowHotkey.Choices.Intersect(QuickNoteHotkey.Choices));
        }

        [Fact]
        public void QuickNoteLaunchesAreRecognizedAndForwarded()
        {
            Assert.True(QuickCapture.IsQuickNoteLaunch(new[] { "--quick-note" }));
            Assert.True(QuickCapture.IsQuickNoteLaunch(new[] { "/QUICK-NOTE" }));
            Assert.False(QuickCapture.IsQuickNoteLaunch(new[] { "notes.md" }));
            // Not a path any file could have: a Windows name cannot hold ':' after the drive.
            Assert.StartsWith("kn:", QuickCapture.PipeMessage);
        }

        [Fact]
        public void OpenWithAddsKillerNotesForMarkdownAndTextWithoutTakingThemOver()
        {
            // The icons come out of the app, which can be read only once WPF knows its addresses. When this test ran
            // before any that opens a window, it didn't.
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            if (Application.ResourceAssembly == null) Application.ResourceAssembly = typeof(App).Assembly;
            string branch = @"Software\KillerNotesTests\" + Guid.NewGuid().ToString("N");
            using var root = Registry.CurrentUser.CreateSubKey(branch);
            try
            {
                using (var md = root.CreateSubKey(@"Software\Classes\.md")) md.SetValue("", "SomeEditor.md");
                // 2.0.1 and older had one entry for all of them.
                foreach (string ext in new[] { ".md", ".markdown", ".html", ".htm" })
                    using (var open = root.CreateSubKey($@"Software\Classes\{ext}\OpenWithProgids"))
                    {
                        open.SetValue("KillerNotes.Text", Array.Empty<byte>(), RegistryValueKind.None);
                        open.SetValue("SomeEditor.md", Array.Empty<byte>(), RegistryValueKind.None);
                    }
                string icons = Path.Combine(Path.GetTempPath(), "kn-icons-" + Guid.NewGuid().ToString("N"));
                var app = typeof(KillerNotes.App);
                var register = app.GetMethod("RegisterFileAssociations", BindingFlags.NonPublic | BindingFlags.Static, null,
                    new[] { typeof(RegistryKey), typeof(string), typeof(string) }, null)!;
                var unregister = app.GetMethod("UnregisterFileAssociations", BindingFlags.NonPublic | BindingFlags.Static)!;

                register.Invoke(null, new object[] { root, @"C:\Apps\KillerNotes.exe", icons });

                foreach (var (progId, icon, exts) in new[]
                {
                    ("KillerNotes.Text", "kn-text.ico", new[] { ".txt", ".rtf", ".log" }),
                    ("KillerNotes.Markdown", "kn-markdown.ico", new[] { ".md", ".markdown" }),
                    ("KillerNotes.Html", "kn-html.ico", new[] { ".html", ".htm" }),
                })
                {
                    using (var picture = root.OpenSubKey($@"Software\Classes\{progId}\DefaultIcon"))
                        Assert.Equal(Path.Combine(icons, icon) + ",0", picture!.GetValue(""));
                    Assert.True(File.Exists(Path.Combine(icons, icon)));
                    using (var cmd = root.OpenSubKey($@"Software\Classes\{progId}\shell\open\command"))
                        Assert.Equal("\"C:\\Apps\\KillerNotes.exe\" \"%1\"", cmd!.GetValue(""));
                    using var offered = root.OpenSubKey(@"Software\KillerNotes\Capabilities\FileAssociations")!;
                    foreach (string ext in exts)
                    {
                        using var open = root.OpenSubKey($@"Software\Classes\{ext}\OpenWithProgids")!;
                        Assert.Equal(new[] { progId }, open.GetValueNames().Where(n => n.StartsWith("KillerNotes.")));   // not listed twice
                        Assert.Equal(progId, offered.GetValue(ext));
                    }
                }
                using (var md = root.OpenSubKey(@"Software\Classes\.md")) Assert.Equal("SomeEditor.md", md!.GetValue(""));

                unregister.Invoke(null, new object[] { root });

                foreach (string progId in new[] { "KillerNotes.Text", "KillerNotes.Markdown", "KillerNotes.Html" })
                    Assert.Null(root.OpenSubKey($@"Software\Classes\{progId}"));
                foreach (string ext in new[] { ".md", ".markdown", ".html", ".htm" })
                    using (var open = root.OpenSubKey($@"Software\Classes\{ext}\OpenWithProgids"))
                        Assert.Equal(new[] { "SomeEditor.md" }, open!.GetValueNames());
                Directory.Delete(icons, recursive: true);
                using (var md = root.OpenSubKey(@"Software\Classes\.md")) Assert.Equal("SomeEditor.md", md!.GetValue(""));
            }
            finally { Registry.CurrentUser.DeleteSubKeyTree(branch, false); }
        }
    }
}
