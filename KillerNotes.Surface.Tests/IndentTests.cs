using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>A paragraph's first-line indent (TextIndent, as Windows and RTF store it) moves its first line in, and
    /// only that one.</summary>
    public class IndentTests
    {
        private static NoteNode Note(string indent, int words = 60) => NoteNode.Create(NodeKind.Section,
            NoteNode.Paragraph(NoteNode.Run(string.Join(" ", Enumerable.Repeat("words that wrap", words)))).With("TextIndent", indent));

        // A long paragraph is wrapped a part at a time (ParagraphLayout.Long), and the indent stays with its first line.
        // Beside a picture the rows are wrapped one by one (ParagraphLayout.WrapBeside).
        private static NoteNode BesideAPicture(string indent = "60")
        {
            using var bitmap = new SkiaSharp.SKBitmap(300, 150);
            bitmap.Erase(SkiaSharp.SKColors.Orange);
            using var file = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            var picture = NoteFloat.Placed(NoteFloat.Around(NoteNode.Image(new NotePicture(file.ToArray(), "png")).With("Width", "120")), true, 0, 120);
            return NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run("short"), picture),
                NoteNode.Paragraph(NoteNode.Run(string.Join(" ", Enumerable.Repeat("words that wrap", 60)))).With("TextIndent", indent));
        }

        [Fact]
        public Task BesideAPictureTheFirstLineStartsFurtherIn() => Stage.Run(BesideAPicture(), stage =>
        {
            var first = stage.At(1, 0);
            int next = Enumerable.Range(1, 900).First(i => stage.At(1, i).Y > first.Y + 1);
            Assert.Equal(60, first.X - stage.At(1, next).X, 1);
            // To look at, when KN_INDENT_PNG_DIR names a folder.
            if (Environment.GetEnvironmentVariable("KN_INDENT_PNG_DIR") is { Length: > 0 } folder)
            {
                using var file = File.Create(Path.Combine(folder, "indent-beside.png"));
                stage.Draw()!.Save(file, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            }
        });

        // The indent is held to half of the line it is on, and beside a picture that line is the room the picture
        // leaves, not the whole paragraph's width.
        [Fact]
        public Task BesideAPictureABigIndentIsHeldToHalfTheRoom() => Stage.Run(BesideAPicture("240"), stage =>
        {
            var first = stage.At(1, 0);
            int next = Enumerable.Range(1, 900).First(i => stage.At(1, i).Y > first.Y + 1);
            double indent = first.X - stage.At(1, next).X;
            if (Environment.GetEnvironmentVariable("KN_INDENT_PNG_DIR") is { Length: > 0 } folder)
            {
                using var file = File.Create(Path.Combine(folder, "indent-beside-big.png"));
                stage.Draw()!.Save(file, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            }
            Assert.InRange(indent, 100, 200);   // the room beside the 120 px picture is under 400, so half is under 200
        });

        [Theory]
        [InlineData(60)]
        [InlineData(400)]
        public Task TheFirstLineStartsFurtherIn(int words) => Stage.Run(Note("60", words), stage =>
        {
            var first = stage.At(0, 0);
            int next = Enumerable.Range(1, 900).First(i => stage.At(0, i).Y > first.Y + 1);
            var second = stage.At(0, next);
            Assert.Equal(60, first.X - second.X, 1);
            // Every later row starts at the margin, also the first row of each part a long paragraph is wrapped in.
            int length = KillerNotes.Documents.NoteInlines.Length(stage.Editor.Blocks[0].Node);
            double y = second.Y;
            for (int i = next + 1; i <= length; i++)
            {
                var at = stage.At(0, i);
                if (at.Y <= y + 1) continue;
                y = at.Y;
                Assert.True(System.Math.Abs(at.X - second.X) <= 1, $"the row at offset {i} starts at {at.X}, not {second.X}");
            }
        });
    }
}
