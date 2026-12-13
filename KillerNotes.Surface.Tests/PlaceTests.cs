using Avalonia.Headless;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>Where the caret stands, and which place in the note a point on the screen is.</summary>
    public class PlaceTests
    {
        private const string Everything =
            "<P>Plain, <B>bold</B> and <A>a link</A></P><P></P><P>one<BR/>two<BR/></P>" +
            "<L><I><P>first</P></I><I><P>second</P><L><I><P>deeper</P></I></L></I></L>" +
            "<T><R><C><P>a1</P></C><C><P>b1</P><P>b1 again</P></C></R><R><C><P>a2</P></C><C><P></P></C></R></T><P>end</P>";

        [Fact]
        public Task EveryPlaceInANoteIsFoundAgainByClickingOnIt() => Stage.Run(Everything, stage =>
        {
            int places = 0;
            for (int block = 0; block < stage.Editor.Blocks.Count; block++)
                for (int offset = 0; offset <= stage.Editor.Blocks[block].Length; offset++, places++)
                {
                    stage.Click(stage.At(block, offset));
                    Assert.Equal(new NotePosition(block, offset), stage.Editor.Caret);
                }
            Assert.Equal(76, places);
        });

        [Fact]
        public Task ALongLineWrapsAndItsPlacesAreStillFound() => Stage.Run(
            "<P>" + string.Join(" ", Enumerable.Repeat("seven words are enough to wrap this", 6)) + "</P>", stage =>
        {
            var tops = new HashSet<double>();
            for (int offset = 0; offset < stage.Editor.Blocks[0].Length; offset++)
            {
                tops.Add(stage.Surface.CaretRect(new(0, offset)).Y);
                stage.Click(stage.At(0, offset));
                // The end of one row and the start of the next are the same place in the text.
                Assert.InRange(stage.Editor.Caret.Offset, offset - 1, offset);
            }
            Assert.True(tops.Count >= 3, tops.Count + " rows");
        }, width: 300);

        [Fact]
        public Task AClickBelowTheNoteGoesToItsEnd() => Stage.Run("<P>one</P><P>two</P>", stage =>
        {
            stage.Click(new(250, 380));
            Assert.Equal(new NotePosition(1, 3), stage.Editor.Caret);
        });

        [Fact]
        public Task AnEmojiOfSeveralPartsIsOnePlace() => Stage.Run("<P>a👩‍👩‍👧b</P>", stage =>
        {
            int end = stage.Editor.Blocks[0].Length - 1;
            stage.Click(stage.At(0, end));
            Assert.Equal(end, stage.Editor.Caret.Offset);
            var left = stage.Surface.CaretRect(new(0, 1));
            var right = stage.Surface.CaretRect(new(0, end));
            stage.Click(stage.InWindow(new(left.X + (right.X - left.X) * 0.4, left.Center.Y)));
            Assert.Contains(stage.Editor.Caret.Offset, new[] { 1, end });
        });

        [Fact]
        public Task AFingerPlacesTheCaretAndScrollsButDoesNotSelect() => Stage.Run(
            string.Concat(Enumerable.Range(0, 80).Select(i => $"<P>line {i}</P>")), stage =>
        {
            var at = stage.At(3, 4);
            var finger = stage.Window.TouchBegin(at);
            stage.Window.TouchEnd(finger, at);
            Assert.Equal(new NotePosition(3, 4), stage.Editor.Caret);

            finger = stage.Window.TouchBegin(new(100, 300));
            for (int y = 290; y >= 100; y -= 10) stage.Window.TouchMove(finger, new(100, y));
            stage.Window.TouchEnd(finger, new(100, 100));
            stage.Draw();
            Assert.True(stage.Surface.Offset.Y > 100, "scrolled to " + stage.Surface.Offset.Y);
            Assert.Equal(new NotePosition(3, 4), stage.Editor.Caret);
            Assert.False(stage.Editor.HasSelection);
        });

        [Fact]
        public Task AFingerHeldOnAWordSelectsItAndGoesOnSelecting() => Stage.Run(
            string.Concat(Enumerable.Range(0, 80).Select(i => $"<P>several words on line {i}</P>")), async stage =>
        {
            int lifted = 0;
            stage.Surface.Held += () => lifted++;
            var finger = stage.Window.TouchBegin(stage.At(3, 10));
            await Task.Delay(700);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Equal((new NotePosition(3, 8), new NotePosition(3, 13)), (stage.Editor.Start, stage.Editor.End));
            Assert.True(stage.Surface.IsSelecting);

            stage.Window.TouchMove(finger, stage.At(5, 4));
            Assert.Equal(new NotePosition(5, 4), stage.Editor.Caret);
            Assert.Equal(0, stage.Surface.Offset.Y);
            stage.Window.TouchEnd(finger, stage.At(5, 4));
            Assert.Equal(1, lifted);
            Assert.False(stage.Surface.IsSelecting);
            Assert.True(stage.Editor.HasSelection);
        });

        [Fact]
        public Task AFingerTicksACheckboxWithoutMovingTheCaret() => Stage.Run("<P>first</P><P>☐ milk</P>", stage =>
        {
            stage.Editor.MoveTo(new(0, 2));
            var box = stage.At(1, 0) + new Avalonia.Vector(4, 0);
            stage.Window.TouchEnd(stage.Window.TouchBegin(box), box);
            Assert.Equal("☑ milk", NoteInlines.Text(stage.Editor.Blocks[1].Node));
            Assert.Equal(new NotePosition(0, 2), stage.Editor.Caret);

            var word = stage.At(1, 4);
            stage.Window.TouchEnd(stage.Window.TouchBegin(word), word);
            Assert.Equal("☑ milk", NoteInlines.Text(stage.Editor.Blocks[1].Node));
            Assert.Equal(new NotePosition(1, 4), stage.Editor.Caret);
        });

        [Fact]
        public Task ScrollingThroughGuessedHeightsNeverJumps() => Stage.Run(
            string.Concat(Enumerable.Range(0, 400).Select(i => $"<P>{i} " + new string('w', i * 7 % 300) + "</P>")), stage =>
        {
            stage.Press(Avalonia.Input.Key.End, Avalonia.Input.RawInputModifiers.Control);
            stage.Draw();
            while (stage.Surface.Offset.Y > 0)
            {
                var top = stage.Surface.PositionAt(new(20, 40));
                double before = stage.Surface.CaretRect(top).Y, offset = stage.Surface.Offset.Y;
                stage.Surface.Offset = new(0, offset - Math.Min(50, offset));
                Assert.Equal(before + Math.Min(50, offset), stage.Surface.CaretRect(top).Y, 3);
            }
            Assert.Equal(0, stage.Surface.PositionAt(new(20, 12)).Block);
        });

        [Fact]
        public Task AnOpeningKeyboardDoesNotCoverTheCaret() => Stage.Run(
            string.Concat(Enumerable.Range(0, 60).Select(i => $"<P>line {i}</P>")), stage =>
        {
            int low = 0;
            while (stage.Surface.CaretRect(new(low + 1, 0)).Bottom < 380) low++;
            stage.Click(stage.At(low, 2));
            stage.Window.Height = 200;
            stage.Draw();
            Assert.InRange(stage.Surface.CaretRect(stage.Editor.Caret).Bottom, 1, 200);

            // A caret that was scrolled away stays where it is.
            stage.Surface.Offset = new(0, 800);
            stage.Draw();
            stage.Window.Height = 150;
            stage.Draw();
            Assert.Equal(800, stage.Surface.Offset.Y);
        });

        [Fact]
        public Task DraggingSelects() => Stage.Run("<P>one two</P><P>three</P>", stage =>
        {
            stage.Drag(stage.At(0, 4), stage.At(1, 2));
            Assert.Equal((new NotePosition(0, 4), new NotePosition(1, 2)), (stage.Editor.Anchor, stage.Editor.Caret));
        });
    }
}
