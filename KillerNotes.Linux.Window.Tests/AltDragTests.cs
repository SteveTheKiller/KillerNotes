using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using KillerNotes.Controls;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Alt+drag in the real window, with a real Alt and a real press. The window manager's part, the move and
    /// the size themselves, is what the test stands in for: a headless window has no window manager.</summary>
    public sealed class AltDragTests
    {
        [Fact]
        public Task ARightClickAfterASizeWhoseReleaseTheWindowManagerKeptStillReachesTheWindow() => RealWindow.Run(async real =>
        {
            var resize = AltDrag.Resize;
            AltDrag.Resize = (_, _, _) => { };
            int released = 0;
            void Count(object? _, PointerReleasedEventArgs e) { if (e.InitialPressMouseButton == MouseButton.Right) released++; }
            real.Window.AddHandler(InputElement.PointerReleasedEvent, Count, Avalonia.Interactivity.RoutingStrategies.Bubble);
            try
            {
                await Task.Yield();
                var window = real.Window;
                var at = new Point(window.Bounds.Width / 2, window.Bounds.Height / 2);
                // The window manager takes the pointer for the size, so the release of that press never comes here.
                window.MouseMove(at, RawInputModifiers.Alt);
                window.MouseDown(at, MouseButton.Right, RawInputModifiers.Alt);
                real.Settle();
                window.MouseDown(at, MouseButton.Right);
                window.MouseUp(at, MouseButton.Right);
                real.Settle();
                Assert.Equal(1, released);
            }
            finally { AltDrag.Resize = resize; real.Window.RemoveHandler(InputElement.PointerReleasedEvent, (EventHandler<PointerReleasedEventArgs>)Count); }
        });

        [Fact]
        public Task AltAndAPressAnywhereHandTheWindowToTheWindowManager() => RealWindow.Run(async real =>
        {
            var moves = new List<Avalonia.Controls.Window>();
            var sizes = new List<WindowEdge>();
            var (move, resize) = (AltDrag.Move, AltDrag.Resize);
            AltDrag.Move = (w, _) => moves.Add(w);
            AltDrag.Resize = (_, edge, _) => sizes.Add(edge);
            try
            {
                await Task.Yield();
                var window = real.Window;
                var size = window.Bounds.Size;
                void Press(Point at, MouseButton button, RawInputModifiers with)
                {
                    window.MouseMove(at, with);
                    window.MouseDown(at, button, with);
                    window.MouseUp(at, button, with);
                    real.Settle();
                }
                // In the middle of the note, nowhere near the title bar.
                Press(new Point(size.Width / 2, size.Height / 2), MouseButton.Left, RawInputModifiers.Alt);
                Assert.Equal([window], moves);
                // Without Alt, a press is a press.
                Press(new Point(size.Width / 2, size.Height / 2), MouseButton.Left, RawInputModifiers.None);
                Assert.Single(moves);

                // The right button sizes from the corner or side the press is nearest.
                Press(new Point(size.Width - 20, size.Height - 20), MouseButton.Right, RawInputModifiers.Alt);
                Press(new Point(20, size.Height / 2), MouseButton.Right, RawInputModifiers.Alt);
                Assert.Equal([WindowEdge.SouthEast, WindowEdge.West], sizes);

                // A window that turns it off stays put.
                AltDrag.SetIsEnabled(window, false);
                Press(new Point(size.Width / 2, size.Height / 2), MouseButton.Left, RawInputModifiers.Alt);
                Assert.Single(moves);
            }
            finally { AltDrag.Move = move; AltDrag.Resize = resize; AltDrag.SetIsEnabled(real.Window, true); }
        });
    }
}
