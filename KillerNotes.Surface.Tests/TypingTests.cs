using Avalonia.Input;
using Avalonia.Input.TextInput;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>Keys, text and input methods, checked by what ends up in the note.</summary>
    public class TypingTests
    {
        private const RawInputModifiers Ctrl = RawInputModifiers.Control, Shift = RawInputModifiers.Shift;

        [Fact]
        public Task TextAndKeysEditTheNote() => Stage.Run("<P></P>", stage =>
        {
            stage.Type("Helo");
            stage.Press(Key.Left);
            stage.Type("l");
            stage.Press(Key.End);
            stage.Press(Key.Enter);
            stage.Type("wrld");
            for (int i = 0; i < 3; i++) stage.Press(Key.Left);
            stage.Type("o");
            stage.Press(Key.Home);
            stage.Press(Key.Enter, Shift);
            stage.Press(Key.Back);
            stage.Press(Key.Delete);
            Assert.Equal("<P>Hello</P><P>orld</P>", stage.Note);
            stage.Press(Key.Z, Ctrl);
            Assert.Equal("<P>Hello</P><P>world</P>", stage.Note);
            stage.Press(Key.Y, Ctrl);
            Assert.Equal("<P>Hello</P><P>orld</P>", stage.Note);
        });

        [Fact]
        public Task EnterAndBackspaceThatAlsoArriveAsTextCountOnce() => Stage.Run("<P>ab</P>", stage =>
        {
            stage.Press(Key.End);
            stage.Press(Key.Enter);
            stage.Type("\r");
            stage.Press(Key.Back);
            stage.Type("\b");
            Assert.Equal("<P>ab</P>", stage.Note);
        });

        [Fact]
        public Task SelectedTextIsTypedOver() => Stage.Run("<P>one two three</P>", stage =>
        {
            stage.Press(Key.End);
            stage.Press(Key.Left, Ctrl);
            stage.Press(Key.Left, Ctrl | Shift);
            stage.Type("2 ");
            Assert.Equal("<P>one 2 three</P>", stage.Note);
            stage.Press(Key.A, Ctrl);
            stage.Press(Key.B, Ctrl);
            Assert.Equal("<P><B>one 2 three</B></P>", stage.Note);
        });

        [Fact]
        public Task UpAndDownKeepTheirColumn() => Stage.Run("<P>a long first line</P><P>hi</P><P>a long third line</P>", stage =>
        {
            stage.Click(stage.At(0, 9));
            stage.Press(Key.Down);
            Assert.Equal(new NotePosition(1, 2), stage.Editor.Caret);
            stage.Press(Key.Down);
            Assert.InRange(stage.Editor.Caret.Offset, 8, 10);
            Assert.Equal(2, stage.Editor.Caret.Block);
            stage.Press(Key.Up);
            stage.Press(Key.Up, Shift);
            Assert.Equal((new NotePosition(1, 2), new NotePosition(0, 9)), (stage.Editor.Anchor, stage.Editor.Caret));
        });

        [Fact]
        public Task DoubleClickTakesAWordAndTripleClickTheLine() => Stage.Run("<P>one two three</P>", stage =>
        {
            var at = stage.At(0, 5);
            stage.Click(at);
            stage.ClickAgain(at);
            Assert.Equal((4, 7), (stage.Editor.Start.Offset, stage.Editor.End.Offset));
            stage.ClickAgain(at);
            Assert.Equal((0, 13), (stage.Editor.Start.Offset, stage.Editor.End.Offset));
        });

        // ---- Tables ----

        [Fact]
        public Task TabWalksThroughACellsAndAddsARowAtTheEnd() => Stage.Run("<T><R><C><P>a</P></C><C><P>b</P></C></R></T><P>end</P>", stage =>
        {
            stage.Click(stage.At(0, 1));
            stage.Press(Key.Tab);
            Assert.Equal(1, stage.Editor.Caret.Block);
            stage.Press(Key.Tab, Shift);
            Assert.Equal(0, stage.Editor.Caret.Block);
            stage.Press(Key.Tab);
            stage.Press(Key.Tab);
            stage.Type("c");
            Assert.Equal("<T><R><C><P>a</P></C><C><P>b</P></C></R><R><C><P>c</P></C><C><P></P></C></R></T><P>end</P>", stage.Note);
        });

        [Fact]
        public Task UpAndDownMoveBetweenTheRowsOfATable() => Stage.Run(
            "<P>above</P><T><R><C><P>a1</P></C><C><P>b1</P></C></R><R><C><P>a2</P></C><C><P>b2</P></C></R></T><P>below</P>", stage =>
        {
            stage.Click(stage.At(2, 1));
            stage.Press(Key.Down);
            Assert.Equal(new NotePosition(4, 1), stage.Editor.Caret);
            stage.Press(Key.Down);
            Assert.Equal(5, stage.Editor.Caret.Block);
            stage.Press(Key.Up);
            stage.Press(Key.Up);
            stage.Press(Key.Up);
            Assert.Equal(0, stage.Editor.Caret.Block);

            // The start of a cell without padding is right on the edge of the cell before it.
            stage.Editor.MoveTo(new(2, 0));
            stage.Press(Key.Down);
            Assert.Equal(new NotePosition(4, 0), stage.Editor.Caret);
        });

        [Fact]
        public Task TabIndentsAListItem() => Stage.Run("<L><I><P>a</P></I><I><P>b</P></I></L>", stage =>
        {
            stage.Click(stage.At(1, 0));
            stage.Press(Key.Tab);
            Assert.Equal("<L><I><P>a</P><L><I><P>b</P></I></L></I></L>", stage.Note);
            stage.Press(Key.Tab, Shift);
            Assert.Equal("<L><I><P>a</P></I><I><P>b</P></I></L>", stage.Note);
        });

        // ---- Input methods ----

        private static TextInputMethodClient Client(Stage stage)
        {
            var e = new TextInputMethodClientRequestedEventArgs { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent };
            stage.Surface.RaiseEvent(e);
            return e.Client!;
        }

        [Fact]
        public Task TextBeingComposedIsShownButNotInTheNote() => Stage.Run("<P>ab</P>", stage =>
        {
            stage.Click(stage.At(0, 1));
            var client = Client(stage);
            double before = stage.Surface.CaretRect(new(0, 2)).X;
            client.SetPreeditText("nihon", 5);
            stage.Draw();
            Assert.Equal("<P>ab</P>", stage.Note);
            Assert.False(stage.Editor.CanUndo);
            Assert.Equal("ab", client.SurroundingText);
            Assert.True(stage.Surface.CaretRect(new(0, 2)).X > before + 20);

            client.SetPreeditText(null);
            stage.Type("日本");
            Assert.Equal("<P>a日本b</P>", stage.Note);
            stage.Press(Key.Z, Ctrl);
            Assert.Equal("<P>ab</P>", stage.Note);
            Assert.False(stage.Editor.CanUndo);
        });

        [Fact]
        public Task ComposingThatIsGivenUpLeavesNothing() => Stage.Run("<P>ab</P>", stage =>
        {
            var client = Client(stage);
            double before = stage.Surface.CaretRect(new(0, 2)).X;
            client.SetPreeditText("xyz", 3);
            client.SetPreeditText("", 0);
            Assert.Equal(before, stage.Surface.CaretRect(new(0, 2)).X);
            Assert.Equal("<P>ab</P>", stage.Note);
        });

        [Fact]
        public Task AnInputMethodCanReplaceTheWordBeforeTheCaret() => Stage.Run("<P>first</P><P>say teh</P>", stage =>
        {
            stage.Press(Key.End, Ctrl);
            var client = Client(stage);
            Assert.Equal("say teh", client.SurroundingText);
            Assert.Equal(new TextSelection(7, 7), client.Selection);
            client.Selection = new TextSelection(4, 7);
            stage.Type("the");
            Assert.Equal("<P>first</P><P>say the</P>", stage.Note);
            stage.Press(Key.Z, Ctrl);
            Assert.Equal("<P>first</P><P>say teh</P>", stage.Note);
        });

        [Fact]
        public Task TheInputMethodHearsAboutEveryChange() => Stage.Run("<P></P>", stage =>
        {
            var client = Client(stage);
            var heard = new List<string>();
            client.SurroundingTextChanged += (_, _) => heard.Add("text " + client.SurroundingText);
            client.SelectionChanged += (_, _) => heard.Add("selection " + client.Selection.Start);
            client.CursorRectangleChanged += (_, _) => { if (heard.LastOrDefault() != "place") heard.Add("place"); };
            stage.Type("a");
            stage.Draw();
            Assert.Equal(["text a", "selection 1", "place"], heard);
            heard.Clear();
            stage.Press(Key.Left);
            stage.Draw();
            Assert.Equal(["selection 0", "place"], heard);
        });
    }
}
