using System.Text;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>Rules, links, damaged notes and long undo steps: places where an ordinary command used
    /// to leave a note in a state nobody asked for.</summary>
    public class NoteEdgeCaseTests
    {
        private const string Open = "<Section xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xml:space=\"preserve\">";

        private static NoteNode Text(string text) => NoteNode.Paragraph(NoteNode.Run(text));
        private static NoteNode Empty => NoteNode.Paragraph();
        private static NoteNode Rule => NoteRule.Default.Create();

        private static NoteEditor With(params NoteNode[] blocks) => new(NoteNode.Create(NodeKind.Section, blocks));

        private static string[] Lines(NoteEditor e) =>
            [.. e.Blocks.Select(b => NoteEditor.IsRule(b.Node) ? "---" : b.IsParagraph ? NoteInlines.Text(b.Node) : "[" + b.Node.Kind + "]")];

        private static void NoTinyText(NoteEditor e) =>
            Assert.DoesNotContain(e.Blocks, b => b.IsParagraph && b.Length > 0 && b.Node["FontSize"] == Rule["FontSize"]);

        // ---- Rules ----

        [Fact]
        public void TypingOverASelectionThatStartsOnARuleIsOrdinaryText()
        {
            var e = With(Rule, Text("hello"), Text("b"));
            e.SelectAll();
            e.Insert("new");
            Assert.Equal(["new"], Lines(e));
            NoTinyText(e);
        }

        [Fact]
        public void WhatIsLeftAfterDeletingFromARuleIsOrdinaryText()
        {
            var e = With(Rule, Text("hello"), Text("b"));
            e.Select(new(0, 0), new(1, 2));
            e.DeleteForward();
            Assert.Equal(["llo", "b"], Lines(e));
            NoTinyText(e);
        }

        [Fact]
        public void TypingOverEverythingBetweenTwoRulesIsOrdinaryText()
        {
            var e = With(Rule, Text("hello"), Rule);
            e.SelectAll();
            e.Insert("new");
            Assert.Contains("new", Lines(e));
            NoTinyText(e);
        }

        [Fact]
        public void TypingInANoteThatIsOnlyARuleStartsALineBelowIt()
        {
            var e = With(Rule);
            e.Insert("new");
            Assert.Equal(["---", "new"], Lines(e));
        }

        [Fact]
        public void DeleteOnAnEmptyLineAboveARuleLeavesAPlaceToType()
        {
            var e = With(Empty, Rule, Text("b"));
            e.MoveTo(new(0, 0));
            e.DeleteForward();
            e.Insert("abc");
            NoTinyText(e);
            Assert.Contains(Lines(e), line => line.StartsWith("abc", StringComparison.Ordinal));
        }

        [Fact]
        public void PastingARuleIntoALineKeepsTheRuleAndTheRestOfTheLine()
        {
            var e = With(Text("top"), Rule, Text("hello world"));
            e.Select(new(0, 0), new(1, 0));
            var copied = e.Copy();
            e.MoveTo(new(2, 6));
            e.Paste(copied);
            Assert.Equal(["top", "---", "hello top", "---", "world"], Lines(e));
            NoTinyText(e);
        }

        // ---- Links and formatting ----

        [Fact]
        public void TextTypedWithAFormatPickedInsideALinkStaysInTheLink()
        {
            var e = new NoteEditor(Notes.From("<P>a <A>link</A> b</P>"));
            e.MoveTo(new(0, 4));
            e.ToggleBold();
            e.Insert("x");
            Assert.Equal("<P>a <A>li<B>x</B>nk</A> b</P>", Notes.Show(e.Note));
        }

        [Fact]
        public void RemovingALinkLeavesTheOtherCopyOfItAlone()
        {
            var e = new NoteEditor(Notes.From("<P><A>link</A></P><P>one two</P>"));
            e.Select(new(0, 0), new(0, 4));
            var copied = e.Copy();
            e.MoveTo(new(1, 7));
            e.Paste(copied);
            e.MoveTo(new(1, 0));
            e.Paste(copied);
            e.MoveTo(new(1, 2));
            Assert.True(e.SetLink(null));
            Assert.Equal("<P><A>link</A></P><P>linkone two<A>link</A></P>", Notes.Show(e.Note));
        }

        [Fact]
        public void TheLinkAtTheCaretIsSelectedWhenItWasPastedTwice()
        {
            var e = new NoteEditor(Notes.From("<P><A>link</A></P><P>one two</P>"));
            e.Select(new(0, 0), new(0, 4));
            var link = e.Copy();
            e.MoveTo(new(1, 0));
            e.Paste(link);
            e.MoveTo(new(1, 11));
            e.Paste(link);
            e.MoveTo(new(1, 13));
            Assert.True(e.SelectLinkAtCaret());
            Assert.Equal((11, 15), (e.Start.Offset, e.End.Offset));
            e.MoveTo(new(1, 2));
            Assert.True(e.SelectLinkAtCaret());
            Assert.Equal((0, 4), (e.Start.Offset, e.End.Offset));
            e.MoveTo(new(1, 7));
            Assert.False(e.SelectLinkAtCaret());
        }

        // ---- Undo ----

        [Fact]
        public void UndoingAHeadingOverSeveralLinesSelectsThemAgain()
        {
            var e = With(Text("one"), Text("two"), Text("three"));
            e.Select(new(0, 1), new(2, 3));
            e.SetHeading(1);
            e.Undo();
            Assert.Equal((new NotePosition(0, 1), new NotePosition(2, 3)), (e.Anchor, e.Caret));
        }

        [Fact]
        public void ReplacingManyPlacesIsOneChange()
        {
            var e = With(Text(string.Concat(Enumerable.Repeat("a b ", 100))));
            int changes = 0;
            e.Changed += () => changes++;
            Assert.Equal(100, e.Replace([.. Enumerable.Range(0, 100).Select(i => (i * 4, 1, "long"))]));
            Assert.Equal(1, changes);
            e.Undo();
            Assert.StartsWith("a b a b", Lines(e)[0]);
        }

        // ---- Damaged notes ----

        [Theory]
        [InlineData("<Figure>", "</Figure>", "", "")]
        [InlineData("<Border>", "</Border>", "<Paragraph><Paragraph.BorderBrush>", "</Paragraph.BorderBrush></Paragraph>")]
        public void UnknownElementsNestedTooDeeplyAreRefused(string open, string close, string before, string after)
        {
            string nested = string.Concat(Enumerable.Repeat(open, 300)) + string.Concat(Enumerable.Repeat(close, 300));
            Assert.Throws<InvalidDataException>(() => { NotePackage.Read(Packages.With(Open + before + nested + after + "</Section>")); });
        }

        [Theory]
        [InlineData("<List/><Paragraph>a</Paragraph>")]
        [InlineData("<Section/><Paragraph>a</Paragraph><Table/>")]
        [InlineData("<Table><TableRowGroup/></Table><Paragraph>a</Paragraph>")]
        [InlineData("<Paragraph>a</Paragraph><List><ListItem/></List>")]
        public void ElementsWithNoPlaceForTheCaretAreLeftOut(string blocks)
        {
            var note = NotePackage.Read(Packages.With(Open + blocks + "</Section>"));
            Assert.Equal(NodeKind.Paragraph, Assert.Single(note.Children).Kind);
        }

        [Fact]
        public void AnEmptyTableCellKeepsItsPlace()
        {
            var note = NotePackage.Read(Packages.With(Open +
                "<Table><TableRowGroup><TableRow><TableCell/><TableCell><Paragraph>b</Paragraph></TableCell></TableRow></TableRowGroup></Table></Section>"));
            Assert.Equal(2, NoteTree.BlocksOf(note).Count);
        }

        [Fact]
        public void PastingAnEmptyListDoesNothingToTheNote()
        {
            var e = With(Text("ab"));
            e.MoveTo(new(0, 1));
            e.Paste(NoteNode.Create(NodeKind.Section, [NoteNode.Create(NodeKind.List)]));
            Assert.Equal(["ab"], Lines(e));
        }

        [Fact]
        public void APictureNamedInAnAttributeIsKept()
        {
            byte[] picture = [1, 2, 3, 4];
            string xaml = Open + "<Paragraph><InlineUIContainer><Image Source=\"./Image1.png\" Width=\"20\" /></InlineUIContainer></Paragraph></Section>";
            var note = NotePackage.Read(Packages.With(xaml, ("Xaml/Image1.png", picture)));
            var again = NotePackage.Read(NotePackage.Write(note));
            Assert.Equal(picture, again.Descendants().Single(n => n.Kind == NodeKind.Image).Picture!.Bytes);
        }

        [Fact]
        public void AHugeColumnSpanIsNotBelieved()
        {
            var note = NotePackage.Read(Packages.With(Open + "<Table><TableRowGroup><TableRow><TableCell ColumnSpan=\"2000000000\"><Paragraph>a</Paragraph></TableCell>" +
                "<TableCell ColumnSpan=\"2000000000\"><Paragraph>b</Paragraph></TableCell></TableRow></TableRowGroup></Table></Section>"));
            Assert.InRange(NoteTableStyle.ColumnCount(note.Children[0]), 1, 1000);
        }

        // ---- The note as text ----

        [Fact]
        public void APictureStraightInALineCountsAsOneInAContainer()
        {
            var picture = NoteNode.Image(new NotePicture([1, 2, 3], "png"));
            string bare = NoteText.Of(NoteNode.Create(NodeKind.Section, [NoteNode.Paragraph(NoteNode.Run("a"), picture)]));
            string held = NoteText.Of(NoteNode.Create(NodeKind.Section, [NoteNode.Paragraph(NoteNode.Run("a"), NoteNode.Create(NodeKind.InlineUIContainer, [picture]))]));
            Assert.Equal(held, bare);
        }
    }
}
