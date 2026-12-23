using System.Diagnostics;
using System.Threading.Tasks;
using KillerFamily.Windowing;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The main window opens where it was closed, as on Windows, and within reach when that screen is gone.</summary>
    public sealed class WindowPlaceTests
    {
        [Fact]
        public Task TheWindowComesBackWhereItWasClosed() => RealWindow.Run(async real =>
        {
            var window = Open(real);
            window.Position = new(130, 70);
            real.Settle();
            await CloseForGood(real, window);
            Assert.Equal("130,70,1010,710,0", App.GetSetting("WindowPlacement"));
        });

        [Theory]
        [InlineData(5000, 5000)]   // the only screen left is far to the right of where it was closed
        [InlineData(-1500, 10)]    // half off the side, where it can still be dragged
        public Task AWindowClosedOnAnUnpluggedScreenOpensWithinReach(int screen, int x) => RealWindow.Run(async real =>
        {
            var monitors = WorkAreaFit.Monitors;
            WorkAreaFit.Monitors = _ => [new(new(screen, 0, 1920, 1080), new(screen, 0, 1920, 1040), 1)];
            MainWindow? window = null;
            try
            {
                window = Open(real);
                for (var wait = Stopwatch.StartNew(); wait.ElapsedMilliseconds < 1500; await Task.Delay(20)) real.Settle();
                Assert.Equal((x, 20, 1010, 710), (window.Position.X, window.Position.Y, window.Width, window.Height));
            }
            finally
            {
                WorkAreaFit.Monitors = monitors;
                if (window != null) await CloseForGood(real, window);
            }
        });

        private static MainWindow Open(RealWindow real)
        {
            App.SetSetting("WindowPlacement", "10,20,1010,710,0");
            var window = new MainWindow();
            window.Show();
            real.Settle();
            return window;
        }

        private static async Task CloseForGood(RealWindow real, MainWindow window)
        {
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            window.Close();
            await real.Until(() => closed, "the window to close");
            Assert.False(NoteStore.IsOpen);   // the close saved the open note and then closed the notepad
            NoteStore.Open();   // closing it closed the notepad, which the other tests' window still uses
        }
    }
}
