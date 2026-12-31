using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The note card changes a rich note to Markdown and back.</summary>
    public sealed class ConvertTests : WithDatabase
    {
        private const string ToMarkdown = "Convert to markdown", ToRich = "Convert to rich text";
        private const string Typed = "<P># Failover</P><P></P><P>- **Router**: call *first*</P><P>- **Switch**: port_12</P>";
        private const string WithAList = "<P># Failover</P><L><I><P>**Router**: call *first*</P></I><I><P>**Switch**: port_12</P></I></L><P>Then <B>wait</B>.</P>";

        private long Start(string note, string theme = "Black", string language = "EnUS")
        {
            long id = Add("Runbook", Notes.From(note));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Locale"] = language, ["Theme"] = theme };
            return id;
        }

        private static NoteRecord Row(long id) => NoteStore.GetNote<NoteRecord>(id)!;

        private static void Card(Phone phone, long id)
        {
            Sheets.Note(phone.App, Row(id));
            phone.Settle();
        }

        /// <summary>Three dashes right under a line make a heading of it, and the rule is gone.</summary>
        [Fact]
        public void ARuleStaysARuleAndTheLineAboveItStaysText()
        {
            var rule = NoteNode.Create(NodeKind.Paragraph).With("BorderThickness", "0,0,0,1").With("FontSize", "1");
            static NoteNode Line(string text) => NoteNode.Paragraph(NoteNode.Run(text));
            string markdown = NoteMarkdown.Converted(NoteNode.Create(NodeKind.Section, [Line("# Failover"), Line("Call **first**."), rule, Line("Then wait."), Line(""), rule, rule]), detects: true);
            Assert.Equal("# Failover\nCall **first**.\n\n---\nThen wait.\n\n---\n\n---", markdown);
        }

        [Theory]
        [InlineData(Typed, "# Failover\n\n- **Router**: call *first*\n- **Switch**: port_12")]
        [InlineData(WithAList, "# Failover\n- **Router**: call *first*\n- **Switch**: port_12\n\nThen **wait**.")]
        public async Task ANoteWithMarkdownInItKeepsItsText(string note, string want)
        {
            long id = Start(note);
            await Phone.Run(Folder, phone =>
            {
                Assert.Equal(NotePane.Reads.Markdown, phone.App.Note.Kind);   // it can be shown rendered, though it is a rich note
                Card(phone, id);
                phone.Tap(ToMarkdown);
                Assert.True(phone.Shows("History"));
                Assert.False(phone.Shows("Ctrl"));   // a phone has no such key
                Assert.False(Row(id).IsMarkdown);   // not before the answer
                phone.Tap("Convert");
                Assert.True(Row(id).IsMarkdown);
                Assert.Equal(want, NoteStore.LoadPlain(id));
                Assert.True(phone.App.Note.Current!.IsMarkdown);
                Assert.True(phone.Shows("Converted to markdown"));
                Assert.Empty(phone.Host.Problems);
            }, 360, 720);
        }

        [Fact]
        public async Task ItSaysWhatIsLostAndTheHistoryBringsItBack()
        {
            var note = Notes.From("<P>Port <U>12</U>: 5 * 3</P><T><R><C><P>a</P></C><C><P>b</P></C></R></T>");
            note = note.WithChildren([note.Children[0].With("Foreground", "#FFDD504B"), note.Children[1]]);
            long id = Add("Runbook", note);
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id };
            byte[] stored = NoteStore.LoadContent(id)!;
            await Phone.Run(Folder, phone =>
            {
                Card(phone, id);
                phone.Tap(ToMarkdown);
                Assert.True(phone.Shows("Tables become plain lines of text"));
                Assert.True(phone.Shows("Text and highlight colors are dropped"));
                phone.Picture("70-loses");
                phone.Tap("Cancel");
                Assert.Equal(stored, NoteStore.LoadContent(id));
                Card(phone, id);
                phone.Tap(ToMarkdown);
                phone.Tap("Convert");
                Assert.True(Row(id).IsMarkdown);
                Assert.True(NoteStore.RestoreVersion(id, NoteStore.ListHistory(id)[0].Id));
                Assert.False(Row(id).IsMarkdown);
                Assert.Equal(stored, NoteStore.LoadContent(id));
            }, 360, 720);
        }

        [Fact]
        public async Task AMarkdownNoteBecomesARichOneWithItsLook()
        {
            string source = "# Failover\n\nCall **first**.\n\n- one\n- two";
            long id = NoteStore.Create("Runbook", NoteRecord.FormatMarkdown);
            NoteStore.SaveMarkdown(id, "Runbook", MarkdownNote.Encode(source), source);
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id };
            await Phone.Run(Folder, phone =>
            {
                Card(phone, id);
                Assert.Throws<InvalidOperationException>(() => phone.Find(ToMarkdown));
                phone.Tap(ToRich);
                phone.Tap("Convert");
                Assert.False(Row(id).IsMarkdown);
                var note = NotePackage.Read(NoteStore.LoadContent(id)!);
                Assert.Contains(note.Descendants(), n => n.Kind == NodeKind.List);
                Assert.Contains(note.Descendants(), n => n.Text == "first" && n["FontWeight"] == "Bold");
                Assert.DoesNotContain("#", NoteStore.LoadPlain(id));
                Assert.Empty(phone.Host.Problems);
            }, 360, 720);
        }

        [Fact]
        public async Task ANoteThatCannotBeReadIsLeftAlone()
        {
            long id = Start(Typed);
            NoteStore.SetFormat(id, NoteRecord.FormatRich, [1, 2, 3], "x");
            await Phone.Run(Folder, phone =>
            {
                Card(phone, id);
                phone.Tap(ToMarkdown);
                Assert.Throws<InvalidOperationException>(() => phone.Find("Convert"));
                Assert.Equal(new byte[] { 1, 2, 3 }, NoteStore.LoadContent(id));
            }, 360, 720);
        }

        /// <summary>For looking at: both icons on themes that differ.</summary>
        [Theory]
        [InlineData("Black")]
        [InlineData("Light")]
        [InlineData("98SE")]
        [InlineData("TrashPolka")]
        public async Task TheCardInTheThemes(string theme)
        {
            long rich = Start(Typed, theme), markdown = NoteStore.Create("Runbook", NoteRecord.FormatMarkdown);
            foreach (double size in new[] { 1, 1.25, 1.5 })
                await Phone.Run(Folder, phone =>
                {
                    foreach (long id in new[] { rich, markdown })
                    {
                        Card(phone, id);
                        Assert.NotNull(phone.Find(id == rich ? ToMarkdown : ToRich));
                        phone.Window.SetRenderScaling(size);
                        phone.Picture($"73-{theme}-{size * 100}-{(id == rich ? "rich" : "markdown")}");
                        phone.App.Close(phone.App.GetVisualDescendants().OfType<Dialog>().Last());
                    }
                }, 360, 720);
        }

        /// <summary>The one tile for both opens the share menu's way out and every kind of file the desktop writes.</summary>
        [Theory]
        [InlineData("Text file (*.txt)", "txt", "Call first.")]
        [InlineData("Rich text (*.rtf)", "rtf", @"{\rtf1")]
        [InlineData("Web page (*.html)", "html", "<title>Runbook</title>")]
        [InlineData("Markdown (*.md)", "md", "Call **first**.")]
        public async Task ANoteGoesOutAsEachKindOfFile(string choice, string ending, string holds)
        {
            var note = Notes.From("<P>Call <B>first</B>.</P>");
            byte[] png = System.Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
            var picture = NoteNode.Paragraph(NoteNode.Create(NodeKind.InlineUIContainer, NoteNode.Image(new NotePicture(png, "png")).With("Width", "1").With("Height", "1")));
            long id = Add("Runbook", note.WithChildren([.. note.Children, picture]));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id };
            await Phone.Run(Folder, async phone =>
            {
                var file = new MemoryStream();
                string? name = null;
                phone.Host.Picks = suggested => { name = suggested; return file; };
                Card(phone, id);
                Assert.False(phone.Shows("Export"));   // one word, like every other tile
                phone.Tap("Share");
                phone.Picture("72-ways-out");
                phone.Tap(choice);
                await phone.Until(() => phone.Shows("Exported to Runbook." + ending));
                Assert.Equal("Runbook." + ending, name);
                Assert.Contains(holds, System.Text.Encoding.UTF8.GetString(file.ToArray()));
                // Beside a Markdown file there is no folder for its pictures.
                Assert.Equal(ending == "md", phone.Shows("images skipped"));
                Assert.Empty(phone.Host.Problems);
            }, 360, 720);
        }

        /// <summary>No word on a tile is wider than the tile, in any language.</summary>
        [Fact]
        public async Task EveryCaptionFitsItsTile()
        {
            long rich = Start(Typed), markdown = NoteStore.Create("Runbook", NoteRecord.FormatMarkdown);
            var wide = new List<string>();
            foreach (var (language, _) in Words.Languages)
            {
                _ = new Settings(Path.Combine(Folder, "settings.json")) { ["Locale"] = language };
                await Phone.Run(Folder, phone =>
                {
                    foreach (long id in new[] { rich, markdown })
                    {
                        Card(phone, id);
                        var card = phone.App.GetVisualDescendants().OfType<Dialog>().Last();
                        var tiles = card.GetVisualDescendants().OfType<Grid>().Last(g => g.Children.Count == 8);
                        foreach (var words in tiles.GetVisualDescendants().OfType<TextBlock>())
                            foreach (string word in words.Text!.Split([' ', '\n', '\u200B'], StringSplitOptions.RemoveEmptyEntries).Where(word => word.All(c => c < 0x3000)))
                            {
                                var alone = new TextBlock { Text = word, FontSize = words.FontSize, FontFamily = words.FontFamily, FontWeight = words.FontWeight };
                                alone.Measure(Avalonia.Size.Infinity);
                                double room = tiles.Bounds.Width / 4;
                                if (alone.DesiredSize.Width > room + 0.5) wide.Add($"{language}: {word} {alone.DesiredSize.Width:0} in {room:0}");
                            }
                        phone.Picture($"71-{language}-{(id == rich ? "rich" : "markdown")}");
                        phone.App.Close(card);
                        phone.Settle();
                    }
                }, 360, 720);
            }
            Assert.True(wide.Count == 0, string.Join("\n", wide));
        }
    }
}
