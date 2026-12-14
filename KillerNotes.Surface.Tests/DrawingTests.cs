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
                stage.Draw()!.Save(Path.Combine(folder, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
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

        /// <summary>The first row of pixels with ink in the first letter of a block, from the top of its row.</summary>
        private static int TopOfFirstLetter(Stage stage, int block)
        {
            var (from, to) = (stage.Surface.CaretRect(new(block, 0)), stage.Surface.CaretRect(new(block, 1)));
            int y = 0;
            while (y < from.Height + 10 && Ink(stage, new Rect(from.X, from.Y + y, to.X - from.X, 1)) == 0) y++;
            return y;
        }

        [Theory]
        [InlineData("<P>n</P><P>nÉg</P>")]
        [InlineData("<P>n</P><P>n<A>Ég</A></P>")]
        public Task WhatElseIsInARowDoesNotMoveALetterUpOrDown(string note) => Stage.Run(note, stage =>
        {
            stage.Window.FocusManager!.Focus(null);   // no caret in the pictures
            Assert.Equal(TopOfFirstLetter(stage, 1), TopOfFirstLetter(stage, 0));
        });

        // Letters that come from another font than the note's have to be as bold as the rest.
        [Theory]
        [InlineData("nnn")]
        [InlineData("קודם")]
        [InlineData("первый")]
        [InlineData("最初に")]
        public Task ABoldWordInAPlainLineIsBold(string word) => Stage.Run($"<P>{word} {word} {word}</P><P>{word} <B>{word}</B> {word}</P>", stage =>
        {
            stage.Window.FocusManager!.Focus(null);
            Keep(stage, "bold-" + (int)word[0]);
            int Word(int block, int which)
            {
                int start = which * (word.Length + 1);
                var (a, b) = (stage.Surface.CaretRect(new(block, start)), stage.Surface.CaretRect(new(block, start + word.Length)));
                return Ink(stage, new Rect(Math.Min(a.X, b.X), a.Y, Math.Abs(a.X - b.X), a.Height));
            }
            var (plain, bold) = (Word(0, 1), Word(1, 1));
            Assert.True(bold > plain * 1.15, $"{bold} pixels when bold and {plain} when not.");
            // Where a letter begins between two pixels changes the count a little, so this asks which it is nearer to.
            foreach (int which in new[] { 0, 2 })
                Assert.True(Math.Abs(Word(1, which) - plain) < Math.Abs(Word(1, which) - bold), $"Word {which} has {Word(1, which)} pixels, with {plain} for plain and {bold} for bold.");
        });

        // Quotes and blocks of code are sections with an edge, a ground and room inside.
        [Theory]
        [InlineData("abc", true)]
        [InlineData("אבג", false)]
        public Task AQuoteHasItsLineOnTheSideWhereTheTextStarts(string text, bool onTheLeft)
        {
            var quote = NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run(text)))
                .With("BorderThickness", "3,0,0,0").With("Padding", "10,0,0,0").With("BorderBrush", "#FF2040C0").With("Margin", "0,0,0,8");
            return Stage.Run(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run(text)), quote, NoteNode.Paragraph(NoteNode.Run(text))), stage =>
            {
                stage.Window.FocusManager!.Focus(null);
                Keep(stage, onTheLeft ? "quote" : "quote-rtl");
                var (plain, quoted, after) = (stage.Surface.CaretRect(new(0, 0)), stage.Surface.CaretRect(new(1, 0)), stage.Surface.CaretRect(new(2, 0)));
                Assert.Equal(onTheLeft ? 13 : -13, quoted.X - plain.X, 1.0);
                Assert.Equal(quoted.Y - plain.Y + 8, after.Y - quoted.Y, 1.0);
                double edge = onTheLeft ? plain.X : stage.Surface.Bounds.Width - stage.Surface.Page.Right - 3;
                Assert.Equal(3 * (int)quoted.Height, Ink(stage, new Rect(Math.Round(edge), quoted.Y, 3, (int)quoted.Height)));
                Assert.Equal(0, Ink(stage, new Rect(Math.Round(edge), plain.Y, 3, 2)));
            });
        }

        [Fact]
        public Task TheGroundOfABlockOfCodeIsOneBoxAroundAllOfItsLines()
        {
            var code = NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run("a"), NoteNode.Create(NodeKind.LineBreak), NoteNode.Run("bb")).With("FontFamily", "Consolas"))
                .With("Background", "#FF8080A0").With("Padding", "8,6,8,6");
            return Stage.Run(NoteNode.Create(NodeKind.Section, code, NoteNode.Paragraph(NoteNode.Run("after"))), stage =>
            {
                stage.Window.FocusManager!.Focus(null);
                Keep(stage, "code");
                var (first, after) = (stage.Surface.CaretRect(new(0, 0)), stage.Surface.CaretRect(new(1, 0)));
                var box = new Rect(first.X - 8, first.Y - 6, stage.Surface.Bounds.Width - stage.Surface.Page.Left - stage.Surface.Page.Right, after.Y - first.Y + 6);
                Assert.Equal((int)box.Width * (int)box.Height, Ink(stage, new Rect(box.X, box.Y, (int)box.Width, (int)box.Height)));
            });
        }

        [Fact]
        public Task ABulletIsBesideTheMiddleOfItsLetters() => Stage.Run("<L><I><P>nÉg</P></I></L>", stage =>
        {
            stage.Window.FocusManager!.Focus(null);
            var letter = stage.Surface.CaretRect(new(0, 0));
            int bullet = 0;
            while (bullet < letter.Height + 10 && Ink(stage, new Rect(letter.X - 16, letter.Y + bullet, 12, 1)) == 0) bullet++;
            Assert.InRange(bullet, TopOfFirstLetter(stage, 0) - 2, TopOfFirstLetter(stage, 0) + 4);
        });

        [Theory]
        [InlineData(1200, 600, 2.0)]
        [InlineData(100, 50, 2.0)]
        public Task APictureNeverGoesPastTheEdgeOfThePage(double width, double height, double shape) => Stage.Run("<P></P>", stage =>
        {
            var picture = NoteNode.Image(new NotePicture([1, 2, 3], "png")).With("Width", width.ToString()).With("Height", height.ToString());
            stage.Editor.InsertInline(picture);
            stage.Draw();
            var (before, after) = (stage.Surface.CaretRect(new(0, 0)), stage.Surface.CaretRect(new(0, 1)));
            double drawn = after.X - before.X;
            Assert.InRange(after.X, before.X + 1, stage.Surface.Bounds.Width);
            Assert.True(drawn > 300 || drawn == width);
            Assert.InRange(drawn / before.Height, shape * 0.8, shape * 1.05);
            // The note keeps the size it was given. A wider window shows it.
            Assert.Contains(stage.Editor.Note.Descendants(), n => n.Kind == NodeKind.Image && n["Width"] == width.ToString());
        });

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
