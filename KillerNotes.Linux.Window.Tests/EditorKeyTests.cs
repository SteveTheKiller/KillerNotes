using Avalonia;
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

        // Ctrl+= makes the selection subscript, stored as Windows stores it, BaselineAlignment and a smaller size, and
        // draws it smaller and lowered; superscript, and 2.0.0's Typography.Variants, smaller and raised. The line below
        // doesn't move. Again takes it off.
        [Fact]
        public Task CtrlAndEqualsMakesTheSelectionSubscript() => RealWindow.Run(async real =>
        {
            real.WriteNote("HHH");
            real.Press(Key.Enter);
            real.Editor.Engine.Insert("HHH");
            real.Press(Key.Up);
            real.Press(Key.End);
            async Task<(int Top, int Bottom, int Next)> Look()
            {
                for (int i = 0; i < 3; i++) { real.Settle(); await Task.Delay(20); }
                var middle = Ink(real, 1);   // the middle H, the one made smaller
                int below = Math.Max(middle.Bottom, Ink(real, 0).Bottom) + 2;   // under the plain first H and the shifted one
                return (middle.Top, middle.Bottom, Ink(real, 0, below).Top);
            }
            var plain = await Look();
            real.Press(Key.Left);
            real.Press(Key.Left, Shift);
            real.Press(Key.OemPlus, Control);
            Assert.Equal("Subscript", real.Editor.Engine.FormatAtStart("BaselineAlignment"));
            Assert.Equal("HHH\nHHH", Text(real).Replace("\r", ""));
            real.Press(Key.End);
            var low = await Look();
            real.Shoot("subscript");
            Assert.True(low.Bottom > plain.Bottom + 1, $"The subscript's ink ends at {low.Bottom}, a plain letter's at {plain.Bottom}.");
            Assert.True(low.Top > plain.Top + 2, $"The subscript's ink starts at {low.Top}, a plain letter's at {plain.Top}: it isn't smaller.");
            Assert.Equal(plain.Next, low.Next);

            real.Press(Key.Left);
            real.Press(Key.Left, Shift);
            real.Press(Key.OemPlus, Control);
            Assert.Null(real.Editor.Engine.FormatAtStart("BaselineAlignment"));
            Assert.Null(real.Editor.Engine.FormatAtStart("FontSize") is { } back && back != real.Editor.Engine.Note["FontSize"] ? back : null);
            foreach (var (name, shift) in new (string, Action)[] { ("superscript", () => real.Editor.Engine.ToggleSuperscript()),
                ("old-superscript", () => real.Editor.Engine.SetFormat("Typography.Variants", "Superscript")) })   // a 2.0.0 note
            {
                shift();
                real.Press(Key.End);
                var high = await Look();
                real.Shoot(name);
                Assert.True(high.Top < plain.Top - 1, $"{name}: the ink starts at {high.Top}, a plain letter's at {plain.Top}.");
                Assert.True(high.Bottom < plain.Bottom - 2, $"{name}: the ink ends at {high.Bottom}, a plain letter's at {plain.Bottom}.");
                // The line makes room for the raise, as WPF's does (4 px at 13 px there), so the letter stays whole on a
                // note's first line.
                Assert.InRange(high.Next - plain.Next, 1, 5);
                real.Press(Key.Left);
                real.Press(Key.Left, Shift);
                real.Press(Key.OemPlus, Control);   // on, as subscript
                real.Press(Key.OemPlus, Control);   // and off
                Assert.Null(real.Editor.Engine.FormatAtStart("Typography.Variants"));
            }
        });

        // The highest and lowest rows of ink in the given letter of a line of H's: the note's first line, or the first
        // line whose ink starts below a row.
        private static (int Top, int Bottom) Ink(RealWindow real, int letter, int? below = null)
        {
            var layout = real.Surface;
            var start = layout.TranslatePoint(new Avalonia.Point(), real.Window)!.Value;
            using var picture = real.Picture();
            using var pixels = picture.Lock();
            int left = (int)start.X, from = below ?? (int)start.Y, top = -1, bottom = -1;
            bool Blank(int y) => Enumerable.Range(left, 200).Count(x => Bright(pixels, x, y)) <= 1;   // the caret is one column
            // The line runs from its first row of ink to the next row with none at all.
            int first = from;
            while (first < from + 120 && Blank(first)) first++;
            int last = first;
            while (last < first + 60 && !Blank(last + 1)) last++;
            // The letters are found by their ink, left to right, so the test needs no font metrics.
            var columns = new List<int>();
            for (int x = left; x < left + 200; x++)
                for (int y = first; y <= last; y++)
                    if (Bright(pixels, x, y)) { columns.Add(x); break; }
            var letters = new List<List<int>>();
            foreach (int x in columns)
                if (letters.Count > 0 && letters[^1][^1] >= x - 1) letters[^1].Add(x); else letters.Add([x]);
            if (letters.Count <= letter) return (-1, -1);
            foreach (int x in letters[letter])
                for (int y = first; y <= last; y++)
                    if (Bright(pixels, x, y)) { if (top < 0 || y < top) top = y; if (y > bottom) bottom = y; }
            return (top, bottom);
        }

        private static unsafe bool Bright(Avalonia.Platform.ILockedFramebuffer pixels, int x, int y)
        {
            byte* p = (byte*)pixels.Address + y * pixels.RowBytes + x * 4;
            return (p[0] + p[1] + p[2]) / 3 > 150;
        }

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
