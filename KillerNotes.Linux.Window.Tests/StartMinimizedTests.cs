using System.Threading.Tasks;
using Avalonia.Controls;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Started from login, the window is put away before it is shown, and the first restore brings back the
    /// size it was saved at, as on Windows (StartupRegistration.StartMinimized).</summary>
    public sealed class StartMinimizedTests
    {
        [Fact]
        public Task ItIsMinimizedBeforeItShowsAndComesBackMaximized() => RealWindow.Run(_ =>
        {
            var window = new Avalonia.Controls.Window { WindowState = WindowState.Maximized };
            try
            {
                KillerFamily.Windowing.MinimizedStart.StartMinimized(window, App.OnWayland);
                Assert.Equal(WindowState.Minimized, window.WindowState);   // before Show: nothing to flash
                window.Show();
                window.WindowState = WindowState.Normal;   // the first restore
                Assert.Equal(WindowState.Maximized, window.WindowState);
                window.WindowState = WindowState.Normal;   // after that, Normal is Normal
                Assert.Equal(WindowState.Normal, window.WindowState);
            }
            finally { window.Close(); }
        });
    }
}
