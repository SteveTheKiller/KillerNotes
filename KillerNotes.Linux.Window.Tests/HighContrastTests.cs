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

        // The theme menu marks the saved theme in contrast, not the Black that stands in for it.
        [Fact]
        public Task TheThemeMenuMarksTheSavedThemeInContrast() => RealWindow.Run(async real =>
        {
            var previous = ThemeManager.Current;
            ThemeManager.Apply(Theme.Dark);
            try
            {
                Desktop(true);
                for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(30); }
                const System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                real.Window.GetType().GetMethod("BuildThemeMenu", inside)!.Invoke(real.Window, null);
                var radios = (System.Collections.Generic.Dictionary<Theme, Avalonia.Controls.RadioButton>)real.Window.GetType().GetField("_themeRadios", inside)!.GetValue(real.Window)!;
                Assert.True(radios[Theme.Dark].IsChecked);
                Assert.False(radios[Theme.Black].IsChecked);
            }
            finally
            {
                Desktop(false);
                ThemeManager.Apply(previous);
                real.Settle();
            }
        });

        // An accent picked in contrast is for the saved theme, which is the one the strip offers.
        [Fact]
        public Task AnAccentPickedInContrastGoesToTheSavedTheme() => RealWindow.Run(async real =>
        {
            var previous = ThemeManager.Current;
            ThemeManager.Apply(Theme.Dark);
            var (dark, black) = (ThemeManager.AccentChoiceFor(Theme.Dark), ThemeManager.AccentChoiceFor(Theme.Black));
            var other = dark == Accent.Teal ? Accent.Orange : Accent.Teal;
            try
            {
                Desktop(true);
                for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(30); }
                real.Window.GetType().GetMethod("PickAccent", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(real.Window, [new Avalonia.Controls.Border { Tag = other }]);
                Assert.Equal(other, ThemeManager.AccentChoiceFor(Theme.Dark));
                Assert.Equal(black, ThemeManager.AccentChoiceFor(Theme.Black));
            }
            finally
            {
                Desktop(false);
                ThemeManager.ApplyAccent(Theme.Dark, dark);
                ThemeManager.ApplyAccent(Theme.Black, black);
                ThemeManager.Apply(previous);
                real.Settle();
            }
        });

        // Black picked by hand while the desktop is in contrast is the user's choice, so it is saved.
        [Fact]
        public Task BlackPickedInContrastIsSaved() => RealWindow.Run(async real =>
        {
            var previous = ThemeManager.Current;
            ThemeManager.Apply(Theme.Dark);
            try
            {
                Desktop(true);
                for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(30); }
                var pick = real.Window.GetType().GetMethod("ThemeRadio_Checked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                pick.Invoke(real.Window, [new Avalonia.Controls.RadioButton { Tag = Theme.Black }, new Avalonia.Interactivity.RoutedEventArgs()]);
                real.Settle();
                Assert.Equal("Black", ThemeManager.GetSetting("Theme"));
                Desktop(false);   // contrast ends, and the saved theme is now Black
                for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(30); }
                Assert.Equal(Theme.Black, ThemeManager.Current);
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
