using System.Threading.Tasks;
using KillerNotes.Controls;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A window saved on a bigger screen than the one it opens on comes back no bigger than that screen, as on
    /// Windows. The size is restored before the window shows, the way MainWindow's constructor does it, and the window
    /// fits itself once it knows its screen. Where it goes is the compositor's call; how big it is stays the app's.</summary>
    public sealed class FitToScreenTests
    {
        [Fact]
        public Task ASizeSavedOnABiggerScreenFitsThisOne() => RealWindow.Run(real =>
        {
            var window = new KillerFamily.Compat.Window { MinWidth = 300, MinHeight = 200 };
            try
            {
                WindowPlacement.Restore(window, key => "0,0,9000,7000,0");
                window.Show();
                real.Settle();
                var screen = window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary!;
                var room = screen.WorkingArea.ToRect(screen.Scaling);
                Assert.True(window.Width <= room.Width && window.Height <= room.Height, $"{window.Width} x {window.Height} on {room.Width} x {room.Height}");
            }
            finally { window.Close(); }
        });
    }
}
