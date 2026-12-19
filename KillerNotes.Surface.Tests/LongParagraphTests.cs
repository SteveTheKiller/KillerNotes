using System.Diagnostics;
using System.Text;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>A very long paragraph is wrapped in parts, and after an edit only around the edit. The rows
    /// have to be the ones that wrapping all of it at once gives.</summary>
    public class LongParagraphTests
    {
        private static readonly NoteLook Look = new(new FontFamily("fonts:Inter#Inter"), 14, Brushes.Black, Brushes.Blue, Brushes.Gray, Brushes.Gray);

        private static string Words(int seed, int length)
        {
            string[] words = ["note", "killer", "the", "a", "guitar", "well-known", "3,14", "AVATAR", "and", "日本語の文", "(again)", "👩‍👩‍👧", "cable", "of", "in  ", "https://example.com/a/b?c=d"];
            var random = new Random(seed);
            var text = new StringBuilder();
            while (text.Length < length) text.Append(words[random.Next(words.Length)]).Append(random.Next(90) == 0 ? "\n" : random.Next(12) == 0 ? ". " : " ");
            return text.ToString();
        }

        private static NoteNode Mixed(int seed, int length) => NoteNode.Paragraph([.. Enumerable.Range(0, length / 700).SelectMany(i => new[]
        {
            NoteNode.Run(Words(seed + i, 500)),
            NoteNode.Run(Words(seed - i, 150)).With("FontWeight", "Bold"),
            NoteNode.Run(Words(seed * i, 40)).With("TextDecorations", "Underline").With("Background", "#FFFFE066"),
            NoteNode.Create(NodeKind.LineBreak),
            NoteNode.Run("big ").With("FontSize", "22"),
        })]);

        private static ParagraphLayout Layout(NoteNode paragraph, double width, ParagraphLayout? was = null) =>
            new(paragraph, Look.Plain, Look, width, was);

        private static void Same(ParagraphLayout expected, ParagraphLayout actual, string when)
        {
            Assert.Equal(expected.Length, actual.Length);
            Assert.True(Math.Abs(expected.Height - actual.Height) < 0.01, $"{when}: height {actual.Height}, not {expected.Height}");
            for (int offset = 0; offset <= expected.Length; offset++)
            {
                Assert.True(expected.RowAt(offset) == actual.RowAt(offset), $"{when}: row at {offset} is {actual.RowAt(offset)}, not {expected.RowAt(offset)}");
                Rect a = expected.Caret(offset), b = actual.Caret(offset);
                Assert.True(Math.Abs(a.X - b.X) < 0.01 && Math.Abs(a.Y - b.Y) < 0.01 && Math.Abs(a.Height - b.Height) < 0.01, $"{when}: {offset} is at {b}, not {a}");
            }
        }

        [Theory]
        [InlineData(1, 300), InlineData(2, 700), InlineData(3, 1500), InlineData(4, 40)]
        public Task ItIsWrappedAsAvaloniaWrapsAllOfIt(int seed, double width) => Stage.Run("<P></P>", _ =>
        {
            foreach (string text in new[] { Words(seed, 9000), new string('w', 9000), Words(seed, 5000) + new string(' ', 5000) + "end", Words(seed, 6000) + "\n" })
            {
                var whole = new TextLayout(text, new Typeface(Look.Family), Look.Size, Brushes.Black, textWrapping: TextWrapping.Wrap, maxWidth: width);
                var layout = Layout(NoteNode.Paragraph(NoteNode.Run(text)), width);
                Assert.Equal(Math.Ceiling(whole.Height), layout.Height);
                for (int offset = 0; offset < text.Length; offset++)
                {
                    Rect a = whole.HitTestTextPosition(offset), b = layout.Caret(offset);
                    Assert.True(Math.Abs(a.X - b.X) < 0.01 && Math.Abs(a.Y - b.Y) < 0.01, $"{offset} is at {b}, not {a}");
                }
                for (int start = 0; start < text.Length - 900; start += 611)
                    Assert.Equal(whole.HitTestTextRange(start, 900).Sum(r => r.Width), layout.Range(start, start + 900).Sum(r => r.Width), tolerance: 0.1);
            }
        });

        [Theory]
        [InlineData(1, 300), InlineData(2, 700), InlineData(3, 1500)]
        public Task AfterAnyEditItIsAsIfWrappedAnew(int seed, double width) => Stage.Run("<P></P>", _ =>
        {
            var random = new Random(seed);
            var editor = new NoteEditor(NoteNode.Create(NodeKind.Section, Mixed(seed, 9000)));
            var layout = Layout(editor.Blocks[0].Node, width);
            for (int i = 0; i < 60; i++)
            {
                int length = editor.Blocks[0].Length, at = i % 10 == 0 ? length : i % 10 == 1 ? 0 : random.Next(length);
                int to = Math.Min(length, at + random.Next(i % 4 == 0 ? 900 : 12));
                editor.Select(new(0, at), new(0, to));
                string what = (i % 6) switch { 0 => "x", 1 => new string(' ', i == 25 ? 3000 : 1), 2 => Words(i, 300), 3 => "bold", 4 => "break", _ => "delete" };
                if (what == "bold") editor.ToggleBold();
                else if (what == "break") editor.BreakLine();
                else if (what == "delete") editor.Backspace();
                else editor.Insert(what);
                layout = Layout(editor.Blocks[0].Node, width, layout);
                Same(Layout(editor.Blocks[0].Node, width), layout, $"edit {i}, {what} at {at} to {to}");
            }
        });

        /// <summary>Rows far below an edit may wait. What was asked for has to be right at once, and the
        /// rest once it is finished piece by piece.</summary>
        [Theory]
        [InlineData(1, 300), InlineData(2, 700), InlineData(3, 1500)]
        public Task WhatWasAskedForIsRightAtOnceAndTheRestLater(int seed, double width) => Stage.Run("<P></P>", _ =>
        {
            var random = new Random(seed);
            string japanese = string.Concat(Enumerable.Repeat("日本語の文", 900));
            var editor = new NoteEditor(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph([.. Mixed(seed, 5000).Children, NoteNode.Run(japanese)])));
            var layout = Layout(editor.Blocks[0].Node, width);
            bool waited = false;
            for (int i = 0; i < 80; i++)
            {
                int length = editor.Blocks[0].Length, at = i % 9 == 0 ? length : random.Next(length);
                int to = Math.Min(length, at + (i % 3 == 0 ? random.Next(60) : 0));
                editor.Select(new(0, at), new(0, to));
                if (i % 7 == 6) editor.BreakLine(); else editor.Insert(i % 2 == 0 ? "日" : "xy ");
                double enough = random.Next((int)layout.Height);
                layout = new(editor.Blocks[0].Node, Look.Plain, Look, width, layout, enough);
                waited |= double.IsFinite(layout.Ready);
                Assert.True(layout.Ready >= enough);
                if (i % 4 == 1) layout = new(layout, enough += 200);

                var whole = Layout(editor.Blocks[0].Node, width);
                for (int offset = 0; offset <= whole.Length && whole.Caret(offset).Bottom <= enough; offset++)
                    Assert.True(whole.RowAt(offset) == layout.RowAt(offset) && Math.Abs(whole.Caret(offset).Y - layout.Caret(offset).Y) < 0.01, $"edit {i}: row at {offset} is {layout.RowAt(offset)}, not {whole.RowAt(offset)}");
                // Every offset has a place meanwhile.
                for (int offset = 1; offset <= layout.Length; offset++) Assert.True(layout.Caret(offset).Y >= layout.Caret(offset - 1).Y);
                if (i % 10 != 9) continue;
                while (double.IsFinite(layout.Ready)) layout = new(layout, layout.Ready + 100);
                Same(whole, layout, $"finished after edit {i}");
            }
            Assert.True(waited);
        });

        [Fact]
        public Task TheScreenIsRightAfterEveryKeyAndTheRestSoon() => Stage.Run(
            NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run(string.Concat(Enumerable.Repeat("日本語の文", 2000)))), NoteNode.Paragraph(NoteNode.Run("after"))), stage =>
        {
            double width = stage.Surface.Bounds.Width - 24;
            void IsRight(string when)
            {
                var whole = Layout(stage.Editor.Blocks[0].Node, width);
                for (int y = 10; y < 390; y += 9)
                {
                    var at = stage.Surface.PositionAt(new(100, y));
                    if (at.Block != 0) continue;
                    double from = stage.Surface.CaretRect(at).Y, caret = stage.Surface.CaretRect(stage.Editor.Caret).Y;
                    Assert.True(Math.Abs(whole.Caret(at.Offset).Y - whole.Caret(stage.Editor.Caret.Offset).Y - (from - caret)) < 0.01, $"{when}: row at {y}");
                }
            }
            foreach (int place in new[] { 30, 5000, 9990, 40 })
            {
                stage.Editor.MoveTo(new(0, place));
                stage.Window.UpdateLayout();
                for (int i = 0; i < 5; i++)
                {
                    stage.Surface.Editor.Insert("日");
                    stage.Window.UpdateLayout();
                    Assert.InRange(stage.Surface.CaretRect(stage.Editor.Caret).Bottom, 1, 400);
                    IsRight($"key {i} at {place}");
                }
            }
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var all = Layout(stage.Editor.Blocks[0].Node, width);
            double top = stage.Surface.CaretRect(new(0, 0)).Y;
            foreach (int offset in new[] { 3000, 7777, all.Length }) Assert.Equal(all.Caret(offset).Y, stage.Surface.CaretRect(new(0, offset)).Y - top, 2);
            Assert.Equal(all.Height, stage.Surface.CaretRect(new(1, 0)).Y - top, 2);
        });

        [Fact]
        public Task ANoteTakenAwayBeforeItWasFinishedIsRightWhenItComesBack() => Stage.Run(
            NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run(string.Concat(Enumerable.Repeat("日本語の文", 2000)))), NoteNode.Paragraph(NoteNode.Run("after"))), stage =>
        {
            double After() => stage.Surface.CaretRect(new(1, 0)).Y - stage.Surface.CaretRect(new(0, 0)).Y;
            var scroller = (Avalonia.Controls.ScrollViewer)stage.Window.Content!;
            double width = stage.Surface.Bounds.Width - 24;
            stage.Editor.MoveTo(new(0, 30));
            stage.Window.UpdateLayout();
            stage.Editor.Insert(string.Concat(Enumerable.Repeat("日本", 20)) + "x");
            stage.Window.UpdateLayout();
            double waiting = After(), done = Layout(stage.Editor.Blocks[0].Node, width).Height;
            Assert.NotEqual(done, waiting);

            scroller.Content = null;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            scroller.Content = stage.Surface;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Equal(done, After(), 2);
        });

        [Fact]
        public Task RightToLeftAndJustifiedTextStaysRightAfterAnEdit() => Stage.Run("<P></P>", _ =>
        {
            foreach (var paragraph in new[]
            {
                NoteNode.Paragraph(NoteNode.Run(Words(5, 3000) + " שלום 123 עולם " + Words(6, 3000))),
                NoteNode.Paragraph(NoteNode.Run(Words(7, 6000))).With("TextAlignment", "Justify"),
                NoteNode.Paragraph(NoteNode.Run(Words(8, 6000))).With("TextAlignment", "Center"),
            })
            {
                var editor = new NoteEditor(NoteNode.Create(NodeKind.Section, paragraph));
                var layout = Layout(editor.Blocks[0].Node, 500);
                // The second one takes the Hebrew out again.
                foreach (var (from, to, text) in new[] { (1000, 1000, "x"), (2900, 3200, ""), (2950, 2950, "עולם 7 "), (20, 20, "y") })
                {
                    editor.Select(new(0, from), new(0, to));
                    if (text.Length > 0) editor.Insert(text); else editor.Backspace();
                    layout = Layout(editor.Blocks[0].Node, 500, layout);
                    Same(Layout(editor.Blocks[0].Node, 500), layout, "at " + from);
                }
            }
        });

        /// <summary>In Japanese every key moves the end of every row after it.</summary>
        [Theory]
        [InlineData("words", 50_000), InlineData("日本語の文", 50), InlineData("日本語の文", 50_000)]
        public Task TypingInItCostsFarLessThanWrappingAllOfIt(string text, int at) => Stage.Run(
            NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run(text == "words" ? Words(1, 100_000) : string.Concat(Enumerable.Repeat(text, 20_000))))), stage =>
        {
            static double Median(Action work) => Enumerable.Range(0, 21).Select(_ =>
            {
                long start = Stopwatch.GetTimestamp();
                work();
                return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }).Order().ElementAt(10);

            stage.Editor.MoveTo(new(0, at));
            stage.Window.UpdateLayout();
            // Not through the window, which would also wait for what is left to do once nothing else is.
            double typing = Median(() => { stage.Editor.Insert(text == "words" ? "x" : "日"); stage.Window.UpdateLayout(); });
            double all = Median(() => Layout(stage.Editor.Blocks[0].Node, 476));
            Assert.True(typing < all / 4, $"{typing:F1} ms to type a character, {all:F1} ms to wrap it all");
        });
    }
}
