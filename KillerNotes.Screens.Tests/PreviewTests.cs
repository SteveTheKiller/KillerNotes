using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Surface;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>Notes whose text reads as HTML or Markdown are offered as they look, whatever they are stored as.</summary>
    public sealed class PreviewTests : WithDatabase
    {
        private const string Html = "<P>&lt;h1&gt;Failover&lt;/h1&gt;</P><P>&lt;p&gt;Call &lt;b&gt;first&lt;/b&gt;, H&lt;sub&gt;2&lt;/sub&gt;O&lt;/p&gt;</P><P>&lt;ul&gt;&lt;li&gt;one&lt;/li&gt;&lt;/ul&gt;</P><P>&lt;script&gt;alert(1)&lt;/script&gt;</P>";
        private const string Markdown = "<P># Failover</P><P></P><P>Call **first**.</P>";

        private long Start(string note, string? mode = null, string theme = "Black", string language = "EnUS")
        {
            long id = Add("Runbook", Notes.From(note));
            Set(id, mode, theme, language);
            return id;
        }

        private void Set(long id, string? mode, string theme = "Black", string language = "EnUS")
        {
            var settings = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Locale"] = language, ["Theme"] = theme };
            if (mode != null) settings["PreviewMode"] = mode;
        }

        /// <summary>The text of every note on the screen, from the left.</summary>
        private static List<string> OnScreen(Phone phone)
        {
            phone.Settle();
            return [.. phone.App.GetVisualDescendants().OfType<NoteSurface>().Where(s => s.IsEffectivelyVisible).OrderBy(s => phone.Middle(s).X).Select(s => NoteText.Of(s.Editor.Note).Trim())];
        }

        private static void Pick(Phone phone, string name)
        {
            phone.App.OpenPanel();
            phone.Settle();
            phone.Tap(name);
        }

        private static bool Offers(Phone phone, string name)
        {
            phone.App.OpenPanel();
            phone.Settle();
            try { return phone.Find(name) != null; }
            catch (InvalidOperationException) { return false; }
            finally { if (!phone.App.IsWide) phone.App.ClosePanel(); phone.Settle(); }
        }

        [Fact]
        public async Task AnHtmlNoteIsShownAsItLooksAndStaysAsItIs()
        {
            long id = Start(Html);
            byte[] stored = NoteStore.LoadContent(id)!;
            await Phone.Run(Folder, phone =>
            {
                string source = Assert.Single(OnScreen(phone));
                Assert.Contains("<h1>Failover</h1>", source);
                Pick(phone, "Rendered");
                string drawn = Assert.Single(OnScreen(phone));
                Assert.Contains("Failover", drawn);
                Assert.Contains("Call first, H2O", drawn);
                Assert.DoesNotContain("<", drawn);
                Assert.DoesNotContain("alert", drawn);   // a script is neither run nor shown
                Assert.True(phone.App.Note.SaveNow());
                Pick(phone, "Source");
                Assert.Equal(source, Assert.Single(OnScreen(phone)));
                Assert.Empty(phone.Host.Problems);
            }, 360, 720);
            Assert.Equal(stored, NoteStore.LoadContent(id));
            Assert.False(NoteStore.GetNote<NoteRecord>(id)!.IsMarkdown);
        }

        [Theory]
        [InlineData("Light", "EnUS")]
        [InlineData("98SE", "EnUS")]
        [InlineData("Blood", "HeIL")]
        public async Task HtmlIsDrawnInTheThemeAlsoAfterItChanges(string theme, string language)
        {
            Start(Html + "<P>&lt;pre&gt;ping -c 3&lt;/pre&gt;&lt;table&gt;&lt;tr&gt;&lt;th&gt;Port&lt;/th&gt;&lt;td&gt;12&lt;/td&gt;&lt;/tr&gt;&lt;/table&gt;</P>", "Rendered", "Black", language);
            await Phone.Run(Folder, phone =>
            {
                string Code() => phone.App.Note.Shown!.Editor.Note.Descendants().First(n => n.Kind == NodeKind.Paragraph && n["Background"] != null)["Background"]!;
                string black = Code();
                phone.App.Settings["Theme"] = theme;
                phone.App.Restyle();
                phone.Settle();
                Assert.True(phone.App.Note.IsRendered);
                Assert.NotEqual(black, Code());
                phone.Picture($"62-html-{theme}-{language}");
                Assert.Empty(phone.Host.Problems);
            }, 360, 720);
        }

        [Fact]
        public async Task TheSettingsPageSwitchesTheDetection()
        {
            Start(Html, "Rendered");
            await Phone.Run(Folder, phone =>
            {
                var page = new SettingsPage(phone.App);
                phone.App.Show(page);
                phone.Settle();
                string name = phone.App.Kit.W["Ctx_PreviewGlobal"];
                var toggle = phone.App.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(t => Avalonia.Automation.AutomationProperties.GetName(t) == name);
                phone.Tap(phone.Reach(toggle));
                Assert.Equal("off", phone.App.Settings["DetectMarkdown"]);
                Assert.False(phone.App.Note.IsRendered);
                phone.Picture("63-detection-setting");
                phone.Tap(phone.Reach(toggle));
                Assert.Equal(("on", NotePane.Reads.Html), (phone.App.Settings["DetectMarkdown"], phone.App.Note.Kind));
            }, 360, 720);
        }

        [Fact]
        public async Task ARichNoteWithMarkdownInItIsOfferedToo()
        {
            Start(Markdown);
            await Phone.Run(Folder, phone =>
            {
                Pick(phone, "Rendered");
                string drawn = Assert.Single(OnScreen(phone));
                Assert.Contains("Call first.", drawn);
                Assert.DoesNotContain("#", drawn);
                Assert.Equal("Failover", Assert.Single(Sheets.Headings(phone.App.Note.Editor!, isMarkdown: false, readsMarkdown: true)).Text);
            }, 360, 720);
        }

        /// <summary>It keeps its headings, and a conversion to Markdown keeps its text as it is.</summary>
        [Fact]
        public async Task LoweredTextInMarkdownIsDrawnAndDoesNotMakeItHtml()
        {
            Start("<P># Water</P><P></P><P>H&lt;sub&gt;2&lt;/sub&gt;O is **wet**, m&lt;SUP&gt;2&lt;/SUP&gt; and &lt;subject&gt;.</P>", "Rendered");
            await Phone.Run(Folder, phone =>
            {
                Assert.Equal(NotePane.Reads.Markdown, phone.App.Note.Kind);
                Assert.Contains("H2O is wet, m2 and <subject>.", Assert.Single(OnScreen(phone)));
                Assert.Contains(phone.App.Note.Shown!.Editor.Note.Descendants(), n => n.Text == "2" && n["BaselineAlignment"] == "Subscript");
            }, 360, 720);
        }

        [Fact]
        public async Task AMarkdownNoteShowsTheHtmlInIt()
        {
            string source = "Press <kbd>Esc</kbd> and <b>wait</b>, then ping <server>.";
            long id = NoteStore.Create("Keys", NoteRecord.FormatMarkdown);
            NoteStore.SaveMarkdown(id, "Keys", MarkdownNote.Encode(source), source);
            Set(id, "Rendered");
            await Phone.Run(Folder, phone => Assert.Equal("Press Esc and wait, then ping <server>.", Assert.Single(OnScreen(phone))), 360, 720);
        }

        [Fact]
        public async Task OrdinaryNotesAndASwitchedOffDetectionOfferNothing()
        {
            long html = Start(Html, "Rendered"), plain = Add("Rack", Notes.From("<P>cables, x &lt; y</P>"));
            await Phone.Run(Folder, phone =>
            {
                Assert.DoesNotContain("<h1>", Assert.Single(OnScreen(phone)));
                phone.App.ShowNote(plain);
                Assert.False(Offers(phone, "Rendered") || Offers(phone, "Source"));
                phone.App.Settings["DetectMarkdown"] = "off";
                phone.App.ShowNote(html);
                Assert.Contains("<h1>", Assert.Single(OnScreen(phone)));
                Assert.False(Offers(phone, "Rendered"));
            }, 360, 720);
        }

        [Fact]
        public async Task WhatIsTypedDecidesWhetherItIsOffered()
        {
            Start("<P>notes</P>");
            await Phone.Run(Folder, async phone =>
            {
                Assert.False(Offers(phone, "Rendered"));
                var editor = phone.App.Note.Editor!;
                editor.MoveTo(editor.EndOfNote);
                editor.Insert(" <b>now</b>");
                await Task.Delay(500);
                Assert.True(Offers(phone, "Rendered"));
                editor.Undo();
                await Task.Delay(500);
                Assert.False(Offers(phone, "Rendered"));
            }, 360, 720);
        }
    }
}
