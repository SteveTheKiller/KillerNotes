using Avalonia.Headless;
using Avalonia.Input;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>A drag that goes on from a double click takes whole words, and from a triple click whole lines, as on Windows.</summary>
    public sealed class ClickDragTests
    {
        [Fact]
        public Task ADragAfterADoubleClickTakesWholeWords() => Stage.Run("<P>alpha beta gamma delta</P>", stage =>
        {
            var (beta, delta) = (stage.At(0, 8), stage.At(0, 19));
            stage.Click(beta);
            stage.Window.MouseDown(beta, MouseButton.Left);   // the second press of a double click, held
            stage.Window.MouseMove(delta, RawInputModifiers.LeftMouseButton);
            stage.Window.MouseUp(delta, MouseButton.Left);
            Assert.Equal((new NotePosition(0, 6), new NotePosition(0, 22)), (stage.Editor.Start, stage.Editor.End));
        });

        [Fact]
        public Task ADragBackAfterADoubleClickKeepsTheFirstWord() => Stage.Run("<P>alpha beta gamma delta</P>", stage =>
        {
            var (gamma, alpha) = (stage.At(0, 13), stage.At(0, 2));
            stage.Click(gamma);
            stage.Window.MouseDown(gamma, MouseButton.Left);
            stage.Window.MouseMove(alpha, RawInputModifiers.LeftMouseButton);
            stage.Window.MouseUp(alpha, MouseButton.Left);
            Assert.Equal((new NotePosition(0, 0), new NotePosition(0, 16)), (stage.Editor.Start, stage.Editor.End));
        });

        [Fact]
        public Task ADragAfterATripleClickTakesWholeLines() => Stage.Run("<P>one two</P><P>three four</P><P>five</P>", stage =>
        {
            var (two, four) = (stage.At(0, 5), stage.At(1, 7));
            stage.Click(two);
            stage.ClickAgain(two);
            stage.Window.MouseDown(two, MouseButton.Left);   // the third press, held
            stage.Window.MouseMove(four, RawInputModifiers.LeftMouseButton);
            stage.Window.MouseUp(four, MouseButton.Left);
            Assert.Equal((new NotePosition(0, 0), new NotePosition(1, 10)), (stage.Editor.Start, stage.Editor.End));
        });

        [Fact]
        public Task ADragBackAfterATripleClickKeepsTheFirstLine() => Stage.Run("<P>one two</P><P>three four</P><P>five</P>", stage =>
        {
            var (two, four) = (stage.At(0, 5), stage.At(1, 7));
            stage.Click(four);
            stage.ClickAgain(four);
            stage.Window.MouseDown(four, MouseButton.Left);
            stage.Window.MouseMove(two, RawInputModifiers.LeftMouseButton);
            stage.Window.MouseUp(two, MouseButton.Left);
            Assert.Equal((new NotePosition(0, 0), new NotePosition(1, 10)), (stage.Editor.Start, stage.Editor.End));
        });

        /// <summary>The space after a word goes with it, where WPF's word ends too.</summary>
        [Fact]
        public Task ADragThatEndsOnSpacesTakesThem() => Stage.Run("<P>alpha beta   gamma</P>", stage =>
        {
            var (alpha, gap) = (stage.At(0, 2), stage.At(0, 12));
            stage.Click(alpha);
            stage.Window.MouseDown(alpha, MouseButton.Left);
            stage.Window.MouseMove(gap, RawInputModifiers.LeftMouseButton);
            stage.Window.MouseUp(gap, MouseButton.Left);
            Assert.Equal((new NotePosition(0, 0), new NotePosition(0, 13)), (stage.Editor.Start, stage.Editor.End));
        });
    }
}
