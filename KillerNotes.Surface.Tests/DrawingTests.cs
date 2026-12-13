using Avalonia;
using Avalonia.Input;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>What a note looks like. Set KN_SURFACE_PNG_DIR to keep the pictures.</summary>
    public class DrawingTests
    {
        private static void Keep(Stage stage, string name)
        {
            if (Environment.GetEnvironmentVariable("KN_SURFACE_PNG_DIR") is { Length: > 0 } folder)
                stage.Draw()!.Save(Path.Combine(folder, name + ".png"));
        }

        /// <summary>How many pixels of a part of the surface are not the plain background.</summary>
        private static unsafe int Ink(Stage stage, Rect part)
        {
            using var frame = stage.Draw()!.Lock();
            int ink = 0;
            for (int y = (int)part.Y; y < (int)part.Bottom; y++)
            {
                var row = new ReadOnlySpan<uint>((void*)(frame.Address + y * frame.RowBytes), frame.Size.Width);
                for (int x = (int)part.X; x < (int)part.Right; x++) if ((row[x] & 0xFFFFFF) != 0xFFFFFF) ink++;
            }
            return ink;
        }

        [Fact]
        public Task EverythingANoteCanHoldIsDrawn() => Stage.Run(Samples.Everything(), stage =>
        {
            Keep(stage, "everything");
            for (int block = 0; block < stage.Editor.Blocks.Count; block++)
            {
                if (stage.Editor.Blocks[block].Length == 0) continue;
                var caret = stage.Surface.CaretRect(new(block, 0));
                bool leftward = stage.Editor.Blocks[block].Node["FlowDirection"] == "RightToLeft";
                Assert.True(Ink(stage, new Rect(caret.X - (leftward ? 62 : -2), caret.Y, 60, caret.Height)) > 5, "block " + block);
            }
            stage.Editor.Select(new(1, 6), new(12, 1));
            Keep(stage, "selected");
        }, width: 640, height: 760);

        [Fact]
        public Task TheCaretIsDrawnOnlyWhereThereIsFocus() => Stage.Run("<P></P>", stage =>
        {
            var caret = stage.Surface.CaretRect(default).Inflate(2);
            Assert.True(Ink(stage, caret) > 0);
            stage.Window.FocusManager!.Focus(null);
            Assert.Equal(0, Ink(stage, caret));
        });

        [Fact]
        public Task TypingPastTheBottomScrolls() => Stage.Run("<P>top</P>", stage =>
        {
            for (int i = 0; i < 60; i++) { stage.Press(Key.Enter); stage.Type("line " + i); }
            stage.Draw();
            var caret = stage.Surface.CaretRect(stage.Editor.Caret);
            Assert.InRange(caret.Bottom, 0, stage.Surface.Bounds.Height);
            Assert.True(stage.Surface.Offset.Y > 400);
            stage.Press(Key.Home, RawInputModifiers.Control);
            stage.Draw();
            Assert.Equal(0, stage.Surface.Offset.Y);
        });
    }
}
