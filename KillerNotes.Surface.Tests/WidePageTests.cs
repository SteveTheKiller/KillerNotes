using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>A page wider than the window, which is what word wrap off is: long lines stay whole and the
    /// view moves sideways to reach them.</summary>
    public class WidePageTests
    {
        private static readonly string Note = "<P>" + string.Join(" ", Enumerable.Repeat("words", 60)) + "</P><P>b</P>";
        private const int End = 60 * 6 - 1;

        private static void Widen(Stage stage)
        {
            ((ScrollViewer)stage.Window.Content!).HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
            stage.Surface.PageWidth = 4000;
            stage.Draw();
        }

        [Fact]
        public Task ALongLineStaysOnOneRowAndComesBackWhenThePageIsNarrowAgain() => Stage.Run(Note, stage =>
        {
            double Below() => stage.Surface.CaretRect(new(0, End)).Y - stage.Surface.CaretRect(new(0, 0)).Y;
            Assert.True(Below() > 20);
            Widen(stage);
            Assert.Equal(0, Below());
            Assert.Equal(4000, stage.Surface.Extent.Width);
            stage.Surface.PageWidth = double.NaN;
            stage.Draw();
            Assert.True(Below() > 20);
            Assert.Equal(stage.Surface.Viewport.Width, stage.Surface.Extent.Width);
        });

        [Fact]
        public Task TheViewFollowsTheCaretSidewaysAndBack() => Stage.Run(Note, stage =>
        {
            Widen(stage);
            stage.Press(Key.End);
            stage.Draw();
            Assert.True(stage.Surface.Offset.X > 500);
            Assert.InRange(stage.Surface.CaretRect(new(0, End)).X, 0, stage.Surface.Viewport.Width);
            stage.Press(Key.Home);
            stage.Draw();
            Assert.Equal(0, stage.Surface.Offset.X);
        });

        [Fact]
        public Task AClickLandsOnTheTextThatShowsThere() => Stage.Run(Note, stage =>
        {
            Widen(stage);
            stage.Surface.Offset = new Vector(800, 0);
            stage.Draw();
            Assert.Equal(800, stage.Surface.Offset.X);
            var at = stage.Surface.PositionAt(new Point(200, stage.Surface.CaretRect(new(0, 0)).Center.Y));
            Assert.InRange(stage.Surface.CaretRect(at).X, 190, 210);
            Assert.True(at.Offset > 50);
        });

        [Fact]
        public Task ANarrowPageIsNeverLeftScrolledSideways() => Stage.Run(Note, stage =>
        {
            Widen(stage);
            stage.Surface.Offset = new Vector(800, 0);
            stage.Draw();
            stage.Window.FocusManager!.Focus(null);
            stage.Surface.PageWidth = double.NaN;
            stage.Draw();
            Assert.Equal(0, stage.Surface.Offset.X);
        });

        [Fact]
        public unsafe Task TheTextNeverRunsUnderTheLineNumbers() => Stage.Run("<P>" + new string('l', 400) + "</P>", stage =>
        {
            stage.Window.FocusManager!.Focus(null);
            stage.Surface.LineNumbers = Brushes.Transparent;
            Widen(stage);
            stage.Surface.Offset = new Vector(600, 0);
            using var frame = stage.Draw()!.Lock();
            for (int y = 0; y < 40; y++)
            {
                var row = new ReadOnlySpan<uint>((void*)(frame.Address + y * frame.RowBytes), frame.Size.Width);
                for (int x = 0; x < (int)stage.Surface.Left; x++) Assert.True((row[x] & 0xFFFFFF) == 0xFFFFFF, $"Something is drawn at {x}, {y}.");
            }
        });
    }
}
