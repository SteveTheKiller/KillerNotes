using System.Threading.Tasks;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A note wider than the window scrolls sideways by the wheel's tilt, and by Shift with the wheel for a
    /// mouse without one, as on Windows (TiltWheel.cs).</summary>
    public sealed class SidewaysWheelTests
    {
        private static void Wide(RealWindow real)
        {
            real.WriteNote(new string('w', 400));
            real.Editor.PageWidth = 3000;   // word wrap off
            real.Settle();
            real.Editor.Offset = default;
            real.Settle();
        }

        private static Point Middle(RealWindow real) => real.Editor.TranslatePoint(new Rect(real.Editor.Bounds.Size).Center, real.Window)!.Value;

        [Fact]
        public Task TiltingTheWheelRightScrollsRightAndLeftComesBack() => RealWindow.Run(real =>
        {
            Wide(real);
            real.Window.MouseWheel(Middle(real), new Vector(-1, 0));
            real.Settle();
            double right = real.Editor.Offset.X;
            Assert.True(right > 0, $"offset {real.Editor.Offset}");
            real.Window.MouseWheel(Middle(real), new Vector(1, 0));
            real.Settle();
            Assert.True(real.Editor.Offset.X < right, $"offset {real.Editor.Offset}");
        });

        [Fact]
        public Task ATiltOverTheFontSizeLeavesTheSizeAlone() => RealWindow.Run(real =>
        {
            real.WriteNote("sized");
            real.Press(Key.A, RawInputModifiers.Control);
            string Sizes() => string.Join(",", real.Editor.Engine.Note.Descendants().Select(n => n["FontSize"]));
            string before = Sizes();
            var button = real.Named<Avalonia.Controls.Control>("FontSizeBtn");
            var at = button.TranslatePoint(new Rect(button.Bounds.Size).Center, real.Window)!.Value;
            real.Window.MouseWheel(at, new Vector(-1, 0));
            real.Window.MouseWheel(at, new Vector(1, 0));
            real.Window.MouseWheel(at, new Vector(1, 0));
            real.Settle();
            Assert.Equal(before, Sizes());
            real.Window.MouseWheel(at, new Vector(0, 1));   // a turn of the wheel still steps it
            real.Settle();
            Assert.NotEqual(before, Sizes());
        });

        [Fact]
        public Task ShiftWithTheWheelScrollsSideways() => RealWindow.Run(real =>
        {
            Wide(real);
            double top = real.Editor.Offset.Y;
            real.Window.MouseWheel(Middle(real), new Vector(0, -1), RawInputModifiers.Shift);
            real.Settle();
            Assert.True(real.Editor.Offset.X > 0, $"offset {real.Editor.Offset}");
            Assert.Equal(top, real.Editor.Offset.Y);
        });
    }
}
