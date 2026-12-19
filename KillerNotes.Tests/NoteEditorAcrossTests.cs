using System.Linq;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>What a format bar shows for a selection: a value all of it has, or that it is mixed.</summary>
    public class NoteEditorAcrossTests
    {
        private static NoteNode Run(string text, string? property = null, string? value = null) =>
            property == null ? NoteNode.Run(text) : NoteNode.Run(text).With(property, value);

        private static NoteEditor Open(params NoteNode[] blocks) => new(NoteNode.Create(NodeKind.Section, blocks));

        [Fact]
        public void AFormatThatAllOfTheSelectionHasIsGiven()
        {
            var editor = Open(NoteNode.Paragraph(Run("one", "FontWeight", "Bold")), NoteNode.Paragraph(), NoteNode.Paragraph(Run("two", "FontWeight", "Bold")));
            editor.SelectAll();
            Assert.True(editor.FormatAcross("FontWeight", out string? weight));
            Assert.Equal("Bold", weight);
        }

        [Fact]
        public void ASelectionWithTwoFormatsIsMixed()
        {
            var editor = Open(NoteNode.Paragraph(Run("bold", "FontWeight", "Bold"), Run("plain")));
            editor.SelectAll();
            Assert.False(editor.FormatAcross("FontWeight", out _));
            editor.Select(new(0, 0), new(0, 4));
            Assert.True(editor.FormatAcross("FontWeight", out string? weight));
            Assert.Equal("Bold", weight);
            editor.Select(new(0, 4), new(0, 9));
            Assert.True(editor.FormatAcross("FontWeight", out weight));
            Assert.Null(weight);
        }

        [Fact]
        public void WhatASpanOrALineSetsCountsForTheTextInIt()
        {
            var editor = Open(NoteNode.Paragraph(NoteNode.Create(NodeKind.Bold, Run("a")), Run("b", "FontWeight", "Bold")),
                NoteNode.Paragraph(Run("c")).With("FontWeight", "Bold"));
            editor.SelectAll();
            Assert.True(editor.FormatAcross("FontWeight", out string? weight));
            Assert.Equal("Bold", weight);
        }

        [Fact]
        public void PlainTextThatSaysSoIsNotMixedWithTextThatSaysNothing()
        {
            var editor = Open(NoteNode.Paragraph(Run("a"), Run("b", "FontWeight", "Normal")));
            editor.SelectAll();
            Assert.True(editor.FormatAcross("FontWeight", out _));
        }

        [Fact]
        public void OnlyTheDecorationsOfAllTheTextAreGiven()
        {
            var editor = Open(NoteNode.Paragraph(Run("a", "TextDecorations", "Underline, Strikethrough"), Run("b", "TextDecorations", "Underline")));
            editor.SelectAll();
            Assert.Equal(["Underline"], editor.DecorationsAcross());
        }

        [Fact]
        public void LargerStartsFromTheSizeThatEachPartHas()
        {
            var editor = Open(NoteNode.Paragraph(Run("a"), Run("b", "FontSize", "20"), NoteNode.Create(NodeKind.Span, Run("c")).With("FontSize", "30")), NoteNode.Paragraph(Run("d")).With("FontSize", "1"));
            editor.SelectAll();

            editor.StepFontSize(0.75);

            Assert.Equal(["13.75", "20.75", "30.75", "1.75"], editor.Note.Descendants().Where(n => n.Kind == NodeKind.Run).Select(n => n["FontSize"]));
            editor.StepFontSize(-5);
            Assert.Equal("0.75", editor.Note.Descendants().Last(n => n.Kind == NodeKind.Run)["FontSize"]);
            editor.Undo();
            editor.Undo();
            Assert.Equal([null, "20", null, null], editor.Note.Descendants().Where(n => n.Kind == NodeKind.Run).Select(n => n["FontSize"]));
        }

        [Fact]
        public void LargerWithNothingSelectedIsForWhatIsTypedNext()
        {
            var editor = Open(NoteNode.Paragraph(Run("plain")));
            editor.MoveTo(new(0, 5));

            editor.StepFontSize(0.75);
            editor.Insert("x");

            Assert.Equal([null, "13.75"], editor.Note.Descendants().Where(n => n.Kind == NodeKind.Run).Select(n => n["FontSize"]));
        }

        [Fact]
        public void WithNothingSelectedItIsWhatWouldBeTyped()
        {
            var editor = Open(NoteNode.Paragraph(Run("plain")));
            editor.MoveTo(new(0, 5));
            editor.ToggleBold();
            editor.ToggleDecoration("Underline");
            Assert.True(editor.FormatAcross("FontWeight", out string? weight));
            Assert.Equal("Bold", weight);
            Assert.Equal(["Underline"], editor.DecorationsAcross());
        }
    }
}
