using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>
    /// A note stores the text color, font and size of the theme it was saved in. Those are not choices
    /// of the person who wrote it, so they give way to the ones in use now, and only on the screen.
    /// </summary>
    public class StoredLookTests
    {
        // As Windows saves a note in a dark theme: everything on the outermost element.
        private static NoteNode Saved(params NoteNode[] blocks) => NoteNode.Create(NodeKind.Section, blocks)
            .With("Foreground", "#FFF2F2F2").With("FontFamily", "Bahnschrift").With("FontSize", "14");

        private static NoteNode Line(string text, string? property = null, string? value = null, string? second = null, string? secondValue = null)
        {
            var run = NoteNode.Run(text);
            if (property != null) run = run.With(property, value);
            if (second != null) run = run.With(second, secondValue);
            return NoteNode.Paragraph(run);
        }

        /// <summary>The colors in the first line, apart from the white page, most frequent first.</summary>
        private static unsafe List<Color> Colors(Stage stage)
        {
            stage.Window.FocusManager!.Focus(null);   // no caret
            var line = stage.Surface.CaretRect(default);
            using var frame = stage.Draw()!.Lock();
            var seen = new Dictionary<uint, int>();
            for (int y = (int)line.Y; y < (int)line.Bottom; y++)
            {
                var row = new ReadOnlySpan<uint>((void*)(frame.Address + y * frame.RowBytes), frame.Size.Width);
                foreach (uint pixel in row[..200]) seen[pixel & 0xFFFFFF] = seen.GetValueOrDefault(pixel & 0xFFFFFF) + 1;
            }
            bool bgr = frame.Format == Avalonia.Platform.PixelFormat.Bgra8888;
            return [.. seen.Where(p => p.Key != 0xFFFFFF).OrderByDescending(p => p.Value).Select(p =>
                bgr ? Color.FromUInt32(0xFF000000 | p.Key) : Color.FromRgb((byte)p.Key, (byte)(p.Key >> 8), (byte)(p.Key >> 16)))];
        }

        // Thin letters are smoothed, with other colors at their edges and never quite black.
        private static bool IsDark(Color c) => c.R + c.G + c.B < 200;

        private static double Width(Stage stage, int block) => stage.Surface.CaretRect(new(block, stage.Editor.Blocks[block].Length)).X;

        [Fact]
        public Task TextOfADarkThemeIsReadableInALightOne() => Stage.Run(Saved(Line("HHHHHHHH")), stage =>
            Assert.Contains(Colors(stage), IsDark));

        [Fact]
        public Task AColorSomeonePickedStays() => Stage.Run(Saved(Line("HHHHHHHH", "Foreground", "#FFDD0000")), stage =>
            Assert.Contains(Colors(stage), c => c.R > 180 && c.G < 90 && c.B < 90));

        [Fact]
        public Task BlackOnAHighlightStaysBlackInADarkTheme() => Stage.Run(Saved(Line("HHHHHHHH", "Background", "#FFFFE066", "Foreground", "#FF000000")), stage =>
        {
            stage.Surface.Foreground = Brushes.White;
            Assert.Contains(Colors(stage), IsDark);
        });

        [Fact]
        public Task APlainBackgroundIsNotDrawn() => Stage.Run(Saved(Line("HHHHHHHH", "Background", "#FF1C1C1C")), stage =>
            // The first color is the text's own, so the ground behind it would outnumber it.
            Assert.DoesNotContain(new Color(255, 0x1C, 0x1C, 0x1C), Colors(stage)));

        [Fact]
        public Task SizesKeepTheirProportionToTheBodySizeInUse()
        {
            double atTwentyEight = 0;
            return Stage.Run(Saved(Line("body"), Line("heading", "FontSize", "28")), stage =>
            {
                double body = Width(stage, 0) - 12, heading = Width(stage, 1) - 12;
                stage.Surface.FontSize = 28;
                stage.Draw();
                Assert.InRange((Width(stage, 0) - 12) / body, 1.9, 2.1);
                atTwentyEight = (Width(stage, 1) - 12) / heading;
                Assert.InRange(atTwentyEight, 1.9, 2.1);
            });
        }

        [Fact]
        public Task LookingAtANoteChangesNothingInIt()
        {
            var note = Saved(Line("text", "Foreground", "#FFFFFFFF"));
            return Stage.Run(note, stage => Assert.Same(note, stage.Editor.Note));
        }

        [Fact]
        public Task ATitleAboveTheNoteScrollsAwayAndKeepsItsOwnTyping() => Stage.Run("<P>first</P>" + string.Concat(Enumerable.Repeat("<P>line</P>", 80)), stage =>
        {
            double plain = stage.Surface.CaretRect(default).Y;
            var title = new Avalonia.Controls.TextBox { Height = 50 };
            stage.Surface.Header = title;
            stage.Draw();
            Assert.Equal(plain + 50, stage.Surface.CaretRect(default).Y);

            title.Focus();
            stage.Type("Title");
            stage.Press(Key.Back);
            Assert.Equal("Titl", title.Text);
            Assert.StartsWith("<P>first</P>", stage.Note);
            Assert.False(stage.Editor.CanUndo);

            stage.Surface.Offset = new(0, 300);
            stage.Draw();
            Assert.Equal(stage.Surface.Page.Top - 300, title.TranslatePoint(default, stage.Surface)!.Value.Y);
        });

        [Fact]
        public Task ANoteToReadTakesNoTypingAndCanStillBeCopiedFrom() => Stage.Run("<P>kept</P>", stage =>
        {
            stage.Surface.IsReadOnly = true;
            stage.Type("x");
            stage.Press(Key.Enter);
            stage.Press(Key.Back);
            stage.Press(Key.B, RawInputModifiers.Control);
            stage.Press(Key.A, RawInputModifiers.Control);
            Assert.Equal("<P>kept</P>", stage.Note);
            Assert.True(stage.Editor.HasSelection);
            Assert.False(stage.Editor.CanUndo);
        });
    }
}
