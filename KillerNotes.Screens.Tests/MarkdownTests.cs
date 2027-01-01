using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.VisualTree;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>What Markdown looks like once it is drawn. The source it came from is never touched.</summary>
    public sealed class MarkdownTests : WithDatabase
    {
        // ---- From Markdown to a note ----

        private static NoteNode First(string markdown) => MarkdownView.ToNote(markdown).Children[0];

        [Theory]
        [InlineData("plain words", "<P>plain words</P>")]
        [InlineData("one\n\ntwo", "<P>one</P><P>two</P>")]
        [InlineData("one\ntwo", "<P>one two</P>")]
        [InlineData("one  \ntwo", "<P>one<BR/>two</P>")]
        [InlineData("a **b** ~~c~~ d", "<P>a <B>b</B> <S>c</S> d</P>")]
        [InlineData("- one\n- two", "<L><I><P>one</P></I><I><P>two</P></I></L>")]
        [InlineData("1. one\n   - two", "<N><I><P>one</P><L><I><P>two</P></I></L></I></N>")]
        [InlineData("- [ ] one\n- [x] two", "<P>☐ one</P><P>☑ two</P>")]
        [InlineData("|a|b|\n|-|-|\n|c|d|", "<T><R><C><P>a</P></C><C><P>b</P></C></R><R><C><P>c</P></C><C><P>d</P></C></R></T>")]
        [InlineData("[site](https://example.com)", "<P><A>site</A></P>")]
        [InlineData("<https://example.com>", "<P><A>https://example.com</A></P>")]
        [InlineData("[run](javascript:alert(1))", "<P>run</P>")]
        [InlineData("[file](file:///c:/x.txt)", "<P>file</P>")]
        [InlineData("![cat](https://example.com/cat.png)", "<P>[cat] (https://example.com/cat.png)</P>")]
        [InlineData("ping <server> & <b>wait</b> &amp; H~2~O", "<P>ping <server> & <b>wait</b> & H~2~O</P>")]
        [InlineData("see [[Other note]]", "<P>see [[Other note]]</P>")]
        [InlineData("so $x$ and said[^1]\n\n[^1]: by him", "<P>so $x$ and said[1]</P><P>by him</P>")]
        [InlineData("", "<P></P>")]
        public void ItReadsAsItIsWritten(string markdown, string note) => Assert.Equal(note, Notes.Show(MarkdownView.ToNote(markdown)));

        [Fact]
        public void HeadingsAreBoldAndSmallerStepByStep()
        {
            var note = MarkdownView.ToNote("# A\n## B\n### C\n#### D\n##### E\n###### F");
            Assert.Equal(["24.05", "20.15", "17.16", "15.08", "13.78", "13"], note.Children.Select(h => h["FontSize"]));
            Assert.All(note.Children, h => Assert.Equal("Bold", h["FontWeight"]));
        }

        [Fact]
        public void BoldAndItalicGoIntoEachOther()
        {
            var line = First("**a *b***").Children;
            Assert.Equal([("a ", "Bold", null), ("b", "Bold", "Italic")], line.Select(r => (r.Text, r["FontWeight"], r["FontStyle"])));
        }

        [Fact]
        public void CodeKeepsItsLinesAndSpacesInOneBox()
        {
            var box = First("```sh\nif x; then\n    echo **hi**\nfi\n```");
            Assert.Equal(NodeKind.Section, box.Kind);
            Assert.NotNull(box["Background"]);
            Assert.Equal("Consolas", Assert.Single(box.Children)["FontFamily"]);
            Assert.Equal("<P>if x; then<BR/>    echo **hi**<BR/>fi</P>", Notes.Show(box));
            Assert.Equal("Consolas", First("a `b`").Children[1]["FontFamily"]);
        }

        [Fact]
        public void QuotesRulesAndNumbersKeepWhatMakesThem()
        {
            var quote = First("> said\n>\n> - so");
            Assert.Equal("3,0,0,0", quote["BorderThickness"]);
            Assert.Equal("<P>said</P><L><I><P>so</P></I></L>", Notes.Show(quote));
            Assert.True(NoteEditor.IsRule(First("---")));
            Assert.Equal("7", First("7. seven")["StartIndex"]);
        }

        // ---- In the app ----

        private const string Source = "# Failover\n\nCall **first**, then [the host](https://example.com).\n\n- [ ] Switch over\n- [x] Tell *everybody*\n\n> Never on a Friday.\n\n```sh\nip route add default via 10.0.0.1\nping -c 3 10.0.0.1\n```\n\n1. Check the link\n2. Check the **lights**\n   - green is good\n\n| Port | What |\n|---|---|\n| 12 | Printer |\n| 14 | Camera at the gate |\n\n---\n\nDone.";

        private long Start(string source = Source, string theme = "Black", string language = "EnUS", string? mode = null)
        {
            long id = NoteStore.Create("Runbook", NoteRecord.FormatMarkdown);
            NoteStore.SaveMarkdown(id, "Runbook", MarkdownNote.Encode(source), source);
            var settings = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Locale"] = language, ["Theme"] = theme };
            if (mode != null) settings["PreviewMode"] = mode;
            return id;
        }

        private static string Stored(long id) => MarkdownNote.Decode(NoteStore.LoadContent(id)).ReplaceLineEndings("\n").TrimEnd('\n');

        /// <summary>Every text a screen reader would read out, in the order it would come to them.</summary>
        private static List<string> Read(Phone phone)
        {
            phone.Settle();
            var all = new List<string>();
            void Walk(AutomationPeer peer)
            {
                if (peer.GetProvider<IValueProvider>()?.Value is { } value) all.Add(value);
                foreach (var child in peer.GetChildren()) Walk(child);
            }
            Walk(ControlAutomationPeer.CreatePeerForElement(phone.Window));
            return all;
        }

        [Fact]
        public async Task LookingAtANoteNeverChangesItsSource()
        {
            long id = Start();
            string changed = Source.Replace("Call", "Now: Call");
            await Phone.Run(Folder, async phone =>
            {
                var note = phone.App.Note;
                int line = Enumerable.Range(0, note.Editor!.Blocks.Count).First(b => NoteInlines.Text(note.Editor.Blocks[b].Node).StartsWith("Call", StringComparison.Ordinal));
                note.Editor.MoveTo(new(line, 0));
                note.Editor.Insert("Now: ");
                note.Show(rendered: true);
                Assert.True(note.IsRendered);
                await Task.Delay(2600);   // past the moment it saves by itself
                phone.Settle();
                Assert.False(note.IsDirty);
                Assert.Equal(changed, Stored(id));

                note.Title!.Text = "Runbook 2";
                phone.Settle();
                Assert.True(note.SaveNow());
                Assert.Equal((changed, "Runbook 2"), (Stored(id), NoteStore.GetNote<NoteRecord>(id)!.Title));
                note.Show(rendered: false);
                Assert.True(note.SaveNow());
                Assert.Equal(changed, Stored(id));

                note.Show(rendered: true);
                phone.App.Left();
                phone.App.Returned();
                Assert.Equal(changed, Stored(id));
                Assert.Empty(phone.Host.Problems);
            }, 360, 720);
        }

        [Fact]
        public async Task TheEyeOnTheNoteShowsItAndTheSourceComesBack()
        {
            Start();
            await Phone.Run(Folder, phone =>
            {
                Assert.Throws<InvalidOperationException>(() => phone.Find("Source"));
                phone.Tap("Rendered");
                Assert.True(phone.App.Note.IsRendered);
                Assert.Throws<InvalidOperationException>(() => phone.Find("Rendered"));
                // Only what is drawn is read out, under the same title.
                var read = Read(phone);
                Assert.Contains(read, v => v.StartsWith("Failover\nCall first, then the host.", StringComparison.Ordinal));
                Assert.DoesNotContain(read, v => v.Contains("**", StringComparison.Ordinal));
                Assert.Contains("Runbook", read);
                Assert.Equal("Rendered", phone.App.Settings["PreviewMode"]);

                phone.Tap("Source");
                Assert.False(phone.App.Note.IsRendered);
                Assert.Contains(Read(phone), v => v.StartsWith("# Failover", StringComparison.Ordinal));
                Assert.Equal("Source", phone.App.Settings["PreviewMode"]);

                // There is one place for it. The panel has none.
                phone.App.OpenPanel();
                phone.Settle();
                Assert.DoesNotContain(phone.App.Side.GetVisualDescendants().OfType<Avalonia.Controls.Control>(), c => c.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(c) is "Rendered" or "Source" or "Split");
            }, 360, 720);
        }

        /// <summary>Across from the panel's button, clear of the title, and gone with it when the note scrolls. In full
        /// screen it is in the line at the top, clear of a camera.</summary>
        [Theory]
        [InlineData("EnUS", "Black", false)]
        [InlineData("HeIL", "Light", false)]
        [InlineData("EnUS", "98SE", false)]
        [InlineData("EnUS", "TrashPolka", false)]
        [InlineData("EnUS", "Black", true)]
        [InlineData("HeIL", "Dark", true)]
        public async Task TheEyeStandsInTheNotesCorner(string language, string theme, bool full)
        {
            Start(Source + string.Concat(Enumerable.Repeat("\n\nwords", 60)), theme, language);
            await Phone.Run(Folder, async phone =>
            {
                if (theme == "TrashPolka") await phone.Until(() => phone.App.Background is Avalonia.Media.ImageBrush { Stretch: Avalonia.Media.Stretch.None });
                Avalonia.Rect Place(Avalonia.Visual one) => new Avalonia.Rect(one.Bounds.Size).TransformToAABB(one.TransformToVisual(phone.Window)!.Value);
                var hole = new Avalonia.Rect(160, 0, 40, 54);
                if (full)
                {
                    (phone.Host.Hole, phone.Host.Edges) = (hole, new(0, 54, 0, 0));
                    phone.App.Settings.Set("FullScreen", true);
                    phone.App.ApplyFullScreen();
                }
                var note = phone.App.Note;
                phone.Picture($"63-eye-{theme}-{language}-{(full ? "full" : "round")}");
                note.Show(rendered: true);
                phone.Picture($"64-braces-{theme}-{language}-{(full ? "full" : "round")}");
                note.Show(rendered: false);
                note.Title!.Text = "Northwind Dental, the quarterly review of the whole year";
                phone.Settle();
                foreach (string view in new[] { "Rendered", "Source" })
                {
                    phone.Picture($"62-eye-{theme}-{language}-{(full ? "full" : "round")}-{view}");
                    string name = phone.App.Kit.W["Preview_" + view];
                    var place = Place(phone.Find(name));
                    if (full)
                    {
                        Assert.True(place.Bottom <= 54, place.ToString());
                        Assert.False(place.Intersects(hole.Deflate(new Avalonia.Thickness(7, 0))), place.ToString());
                    }
                    else
                    {
                        Assert.True(language == "HeIL" ? place.X < 12 : place.Right > 348, place.ToString());
                        var text = note.Title!.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().Single();
                        foreach (var line in text.TextLayout.HitTestTextRange(0, text.Text!.Length))
                            Assert.False(line.TransformToAABB(text.TransformToVisual(phone.Window)!.Value).Intersects(place), $"{line} {place}");
                    }
                    note.Shown!.Offset = new(0, 300);
                    phone.Settle();
                    Assert.Equal(full, Place(phone.Find(name)).Bottom > 0);
                    note.Shown.Offset = default;
                    phone.Settle();
                    phone.Tap(name);
                }
                Assert.False(note.IsRendered);
                Assert.Empty(phone.Host.Problems);
            }, 360, 720);
        }

        [Fact]
        public async Task MarkdownOpensAsItWasLeftAndOtherNotesHaveNoEye()
        {
            Start(mode: "Rendered");
            long rich = Add("Rack", Notes.From("<P>cables</P>"));
            await Phone.Run(Folder, phone =>
            {
                Assert.True(phone.App.Note.IsRendered);
                phone.App.ShowNote(rich);
                Assert.False(phone.App.Note.IsRendered);
                phone.App.OpenPanel();
                phone.Settle();
                foreach (string name in new[] { "Rendered", "Source" })
                    Assert.Throws<InvalidOperationException>(() => phone.Find(name));
                // A new one is there to be written.
                phone.App.NewNote(NoteRecord.FormatMarkdown);
                Assert.False(phone.App.Note.IsRendered);
                Assert.Equal("Rendered", phone.App.Settings["PreviewMode"]);
            }, 360, 720);
        }

        [Fact]
        public async Task FindBringsTheSourceBackForNowAndTheOutlineDoesNot()
        {
            Start(string.Concat(Enumerable.Repeat("words\n\n", 60)) + "## Rollback\n\nUndo it.", mode: "Rendered");
            await Phone.Run(Folder, phone =>
            {
                var note = phone.App.Note;
                note.OpenFind();
                Assert.False(note.IsRendered);
                note.CloseExtras();
                note.Show(rendered: true);
                Sheets.Outline(phone.App);
                phone.Settle();
                phone.Tap("Rollback");
                Assert.True(note.IsRendered);
                var shown = note.Shown!;
                Assert.InRange(shown.CaretRect(shown.Editor.Caret).Y, 0, shown.Bounds.Height);
                Assert.Equal("Rollback", NoteInlines.Text(shown.Editor.Blocks[shown.Editor.Caret.Block].Node));
                Assert.Equal("Rendered", phone.App.Settings["PreviewMode"]);
            }, 360, 720);
        }

        [Fact]
        public async Task WhatTheCalculatorPutsInIsDrawnAtOnceAndNothingCanBeTyped()
        {
            long id = Start("total: ", mode: "Rendered");
            await Phone.Run(Folder, phone =>
            {
                var note = phone.App.Note;
                note.Shown!.Focus();
                phone.Keys("x");
                Assert.False(note.Bar!.IsVisible);
                Assert.False(note.IsDirty);
                note.Editor!.MoveTo(note.Editor.EndOfNote);
                note.Editor.Insert("**12**");
                Assert.True(note.IsRendered);
                Assert.Contains("total: 12", Read(phone));
                Assert.True(note.SaveNow());
                Assert.Equal("total: **12**", Stored(id));
            }, 360, 720);
        }

        [Theory]
        [InlineData("Black", "EnUS", 360, 720)]
        [InlineData("Light", "EnUS", 360, 720)]
        [InlineData("98SE", "EnUS", 360, 720)]
        [InlineData("TrashPolka", "EnUS", 360, 720)]
        [InlineData("Bruised", "EnUS", 720, 360)]
        [InlineData("Dark", "HeIL", 360, 720)]
        public async Task ItIsDrawnInEveryTheme(string theme, string language, int width, int height)
        {
            Start(language == "EnUS" ? Source : "# מעבר לגיבוי\n\nלהתקשר **קודם** אל [המארח](https://example.com).\n\n- [ ] להעביר\n- [x] לספר\n\n> לא ביום שישי.\n\n```sh\nping -c 3 10.0.0.1\n```\n\n1. לבדוק את הקו\n2. לבדוק את האורות\n\n| שקע | מה |\n|---|---|\n| 12 | מדפסת |", theme, language, "Rendered");
            await Phone.Run(Folder, async phone =>
            {
                Assert.True(phone.App.Note.IsRendered);
                if (theme == "TrashPolka") await phone.Until(() => phone.App.Background is Avalonia.Media.ImageBrush { Stretch: Avalonia.Media.Stretch.None });
                phone.Picture($"60-markdown-{theme}-{language}");
                phone.App.OpenPanel();
                phone.Picture($"61-markdown-panel-{theme}-{language}");
                Assert.Empty(phone.Host.Problems);
            }, width, height);
        }
    }
}
