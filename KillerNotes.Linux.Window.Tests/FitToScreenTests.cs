using System.Linq;
using System.Threading.Tasks;
using KillerNotes.Controls;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A window saved on a bigger screen than the one it opens on comes back no bigger than the screens, as on
    /// Windows (WindowPlacement.Restore). Where it goes is the compositor's call; how big it is stays the app's.</summary>
    public sealed class FitToScreenTests
    {
        [Fact]
        public Task ASizeSavedOnABiggerScreenFitsThisOne() => RealWindow.Run(real =>
        {
            var screens = real.Window.Screens.All;
            Assert.NotEmpty(screens);
            double widest = screens.Max(s => s.Bounds.Right / s.Scaling) - screens.Min(s => s.Bounds.X / s.Scaling);
            double tallest = screens.Max(s => s.Bounds.Bottom / s.Scaling) - screens.Min(s => s.Bounds.Y / s.Scaling);
            var window = new KillerFamily.Compat.Window { MinWidth = 300, MinHeight = 200 };
            try
            {
                WindowPlacement.Restore(window, key => "0,0,9000,7000,0");
                Assert.True(window.Width <= widest && window.Height <= tallest, $"{window.Width} x {window.Height} on {widest} x {tallest}");
            }
            finally { window.Close(); }
        });
    }
}
