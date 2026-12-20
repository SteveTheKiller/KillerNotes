using Avalonia.Input;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The note's keys that a Windows text box has of its own, pressed in the real window.</summary>
    public sealed class EditorKeyTests
    {
        private const RawInputModifiers Control = RawInputModifiers.Control, Shift = RawInputModifiers.Shift;

        private static string Text(RealWindow real) => NoteText.Of(real.Editor.Engine.Note).Replace("\r\n", "\n").TrimEnd('\n');

        private static void TwoLines(RealWindow real)
        {
            real.WriteNote("alpha one");
            real.Press(Key.Enter);
            real.Type("beta two");
        }

        [Fact]
        public Task CtrlAndALetterLinesUpTheSelectedLines() => RealWindow.Run(real =>
        {
            TwoLines(real);
            string Sides() => string.Join(' ', real.Editor.Engine.Blocks.Select(b => b.Node["TextAlignment"] ?? "Left"));
            real.Press(Key.E, Control);
            Assert.Equal("Left Center", Sides());
            real.Press(Key.A, Control);
            real.Press(Key.R, Control);
            Assert.Equal("Right Right", Sides());
            real.Press(Key.J, Control);
            Assert.Equal("Justify Justify", Sides());
            real.Press(Key.L, Control);
            Assert.Equal("Left Left", Sides());
            Assert.Equal("alpha one\nbeta two", Text(real));
        });

        [Fact]
        public Task CtrlAndABracketStepsTheTextSizeByAPoint() => RealWindow.Run(real =>
        {
            TwoLines(real);
            real.Press(Key.A, Control);
            real.Press(Key.OemCloseBrackets, Control);
            real.Press(Key.OemCloseBrackets, Control);
            Assert.Equal("14.5", real.Editor.Engine.FormatAtStart("FontSize"));   // two points of 0.75 over 13
            real.Press(Key.OemOpenBrackets, Control);
            Assert.Equal("13.75", real.Editor.Engine.FormatAtStart("FontSize"));
        });

        // Ctrl+= makes the selection subscript, as WPF's editor does on Windows, in the same Typography.Variants the
        // Windows app saves. Again takes it off. The note's fonts have no subscript letters, so on Windows the text
        // looks the same, and here it does too.
        [Fact]
        public Task CtrlAndEqualsMakesTheSelectionSubscript() => RealWindow.Run(async real =>
        {
            real.WriteNote("H2O");
            real.Press(Key.Left);
            real.Press(Key.Left, Shift);
            real.Press(Key.OemPlus, Control);
            await Task.Yield();
            Assert.Equal("Subscript", real.Editor.Engine.FormatAtStart("Typography.Variants"));
            Assert.Equal("H2O", Text(real));
            real.Press(Key.OemPlus, Control);
            Assert.Null(real.Editor.Engine.FormatAtStart("Typography.Variants"));
        });

        [Fact]
        public Task TheInsertAndDeleteKeysUseTheClipboard() => RealWindow.Run(async real =>
        {
            real.WriteNote("alpha");
            real.Press(Key.A, Control);
            real.Press(Key.Insert, Control);
            await Task.Delay(50);
            real.Press(Key.End, Control);
            real.Press(Key.Insert, Shift);
            await real.Until(() => Text(real) == "alphaalpha", "the paste");
            real.Press(Key.A, Control);
            real.Press(Key.Delete, Shift);
            await real.Until(() => Text(real).Length == 0, "the cut");
            real.Press(Key.Insert, Shift);
            await real.Until(() => Text(real) == "alphaalpha", "the second paste");
        });

        [Fact]
        public Task CtrlUpAndDownStepByParagraph() => RealWindow.Run(real =>
        {
            TwoLines(real);
            NotePosition At() => real.Editor.Engine.Caret;
            real.Press(Key.Up, Control);
            Assert.Equal(new(1, 0), At());
            real.Press(Key.Up, Control);
            Assert.Equal(new(0, 0), At());
            real.Press(Key.Up, Control);
            Assert.Equal(new(0, 0), At());
            real.Press(Key.Down, Control);
            Assert.Equal(new(1, 0), At());
            real.Press(Key.Down, Control);
            Assert.Equal(new(1, 8), At());   // past the last one is the note's end
            real.Press(Key.Up, Control | Shift);
            Assert.Equal((new NotePosition(1, 8), new NotePosition(1, 0)), (real.Editor.Engine.Anchor, At()));
        });

        [Fact]
        public Task CtrlSpaceTakesTheFormatsOffTheSelectedText() => RealWindow.Run(real =>
        {
            real.WriteNote("alpha");
            real.Press(Key.A, Control);
            real.Press(Key.B, Control);
            real.Press(Key.U, Control);
            real.Press(Key.OemCloseBrackets, Control);
            Assert.Equal("Bold", real.Editor.Engine.FormatAtStart("FontWeight"));
            real.Press(Key.Space, Control);
            Assert.Null(real.Editor.Engine.FormatAtStart("FontWeight"));
            Assert.Empty(real.Editor.Engine.DecorationsAtStart());
            Assert.NotEqual("13.75", real.Editor.Engine.FormatAtStart("FontSize"));
            Assert.Equal("alpha", Text(real));
        });

        [Fact]
        public Task InsertTypesOverTheTextUntilItIsPressedAgain() => RealWindow.Run(real =>
        {
            TwoLines(real);
            real.Press(Key.Home, Control);
            real.Press(Key.Insert);
            real.Type("AL");
            Assert.Equal("ALpha one\nbeta two", Text(real));
            // At the end of a line there is nothing to type over, and the next line stays.
            real.Press(Key.End);
            real.Type("s");
            Assert.Equal("ALpha ones\nbeta two", Text(real));
            real.Press(Key.Insert);
            real.Press(Key.Home);
            real.Type("x");
            Assert.Equal("xALpha ones\nbeta two", Text(real));
        });

        [Fact]
        public Task CtrlSSavesFromTheSidebarToo() => RealWindow.Run(real =>
        {
            real.WriteNote("kept");
            real.Press(Key.F3);
            real.Press(Key.S, Control);
            Assert.Equal("Saved", real.Status);
            real.Click(real.Surface);
        });

        [Fact]
        public Task AMarkdownNoteHasNeither() => RealWindow.Run(real =>
        {
            real.Press(Key.N, RawInputModifiers.Alt);
            real.Surface.Focus();
            real.Type("alpha");
            real.Press(Key.E, Control);
            real.Press(Key.OemCloseBrackets, Control);
            Assert.Null(real.Editor.Engine.Blocks[0].Node["TextAlignment"]);
            Assert.NotEqual("13.75", real.Editor.Engine.FormatAtStart("FontSize"));
            Assert.Equal("alpha", Text(real));
        });
    }
}
