using System.Threading.Tasks;
using KillerFamily.Accessibility;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    // Linux desktops have no contrast palette as Windows does, so while the desktop asks for high contrast the app shows
    // Black with no grain, saves neither, and goes back to the saved theme the moment it stops asking.
    public sealed class HighContrastTests
    {
        // The desktop portal is the boundary; this is what DesktopContrast does when the portal says contrast changed.
        private static void Desktop(bool high) =>
            typeof(DesktopContrast).GetMethod("Set", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.Invoke(null, [high]);

        private static object? Grain => Avalonia.Application.Current!.Resources["FilmGrainVisibility"];

        [Fact]
        public Task DesktopHighContrastShowsBlackWithoutGrainAndRestoresTheSavedTheme() => RealWindow.Run(async real =>
        {
            var previous = ThemeManager.Current;
            ThemeManager.Apply(Theme.Dark);
            var saved = ThemeManager.GetSetting("Theme");
            var grain = Grain;
            try
            {
                Desktop(true);
                for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(30); }
                Assert.True(System.Windows.SystemParameters.HighContrast);
                Assert.Equal(Theme.Black, ThemeManager.Current);
                Assert.Equal(System.Windows.Visibility.Collapsed, Grain);
                Assert.Equal(saved, ThemeManager.GetSetting("Theme"));   // the stand-in is never saved

                Desktop(false);
                for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(30); }
                Assert.False(System.Windows.SystemParameters.HighContrast);
                Assert.Equal(Theme.Dark, ThemeManager.Current);
                Assert.Equal(grain, Grain);
                Assert.Equal(saved, ThemeManager.GetSetting("Theme"));
            }
            finally
            {
                Desktop(false);
                ThemeManager.Apply(previous);
                real.Settle();
            }
        });
    }
}
