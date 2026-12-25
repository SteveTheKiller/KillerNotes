using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A view goes 40 pixels for each of the desktop's three lines a notch, as on Windows. Avalonia's own step is 50.</summary>
    public sealed class WheelTests
    {
        private static void Call(RealWindow real, string method, params object?[] with) =>
            typeof(MainWindow).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(real.Window, with);

        private static double Turn(RealWindow real, Control view, Func<double> place, double notches)
        {
            double was = place();
            real.Window.MouseWheel(view.TranslatePoint(new Rect(view.Bounds.Size).Center, real.Window)!.Value, new Vector(0, -notches));
            real.Settle();
            return place() - was;
        }

        [Fact]
        public Task ANotchGoesAsFarAsOnWindows() => RealWindow.Run(async real =>
        {
            Call(real, "ShowWhatsNew", ReleaseNotes.LoadEmbedded(real.Window.GetType().Assembly, "2.0.0"));
            try
            {
                var view = real.Named<ScrollViewer>("WhatsNewScroller");
                await real.Until(() => view.Extent.Height > view.Viewport.Height + 400, "the card to scroll");
                Assert.Equal(25, Turn(real, view, () => view.Offset.Y, 0.5), 1.0);   // a touchpad follows the finger
                // The pointer comes to stand between two lines too, where nothing is drawn.
                foreach (int notch in new[] { 1, 1, 1, -1, -1, -1 })
                    Assert.Equal(120 * notch, Turn(real, view, () => view.Offset.Y, notch), 1.0);
            }
            finally
            {
                Call(real, "CloseWhatsNew");
                await real.Until(() => !real.Named<Control>("WhatsNewOverlay").IsVisible, "the card to close");
            }
        });

        /// <summary>They count their own steps, and nothing may add to them.</summary>
        [Fact]
        public Task ANotchStaysWhatItIsInTheNotesListAndInANote() => RealWindow.Run(real =>
        {
            long[] made = [.. Enumerable.Range(0, 40).Select(i => NoteStore.Create("Note " + i))];
            try
            {
                Call(real, "RefreshList", false);
                real.Settle();
                var list = real.Named<ListBox>("NotesList").GetVisualDescendants().OfType<ScrollViewer>().First();
                Assert.Equal(120, Turn(real, list, () => list.Offset.Y, 1), 1.0);

                real.WriteNote(string.Concat(Enumerable.Repeat("a line that wraps in a window of any width ", 400)));
                real.Editor.Offset = default;
                real.Settle();
                Assert.Equal(240, Turn(real, real.Editor, () => real.Editor.Offset.Y, 1), 1.0);   // Editor.View.cs
            }
            finally
            {
                foreach (long id in made) NoteStore.DeleteForever(id);
                Call(real, "RefreshList", false);
            }
        });
    }
}
