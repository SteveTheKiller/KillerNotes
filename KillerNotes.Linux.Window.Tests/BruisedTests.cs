using System.Reflection;
using Avalonia.Media;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Blood, Greed and Cyanotic became Bruised in red, green and blue. Who had one of them keeps its color.</summary>
    public sealed class BruisedTests
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;

        private static Color Brush(string key) => ((ISolidColorBrush)Avalonia.Application.Current!.Resources.MergedDictionaries
            .Select(d => d.TryGetResource(key, null, out object? value) ? value : null).First(v => v != null)!).Color;

        /// <summary>Settings of their own for the time of a test, and the theme of the other tests back after it.</summary>
        private static Task With(Dictionary<string, string> saved, Action<RealWindow> body) => RealWindow.Run(real =>
        {
            var (get, set, theme) = (ThemeManager.GetSetting, ThemeManager.SetSetting, ThemeManager.Current);
            try
            {
                ThemeManager.GetSetting = key => saved.TryGetValue(key, out string? value) ? value : null;
                ThemeManager.SetSetting = (key, value) => saved[key] = value;
                body(real);
            }
            finally
            {
                (ThemeManager.GetSetting, ThemeManager.SetSetting) = (get, set);
                ThemeManager.Initialize();
                ThemeManager.Apply(theme);
                real.Settle();
            }
        });

        private static void Start()
        {
            AppTheme.MigrateSavedTheme();
            ThemeManager.Initialize();
        }

        // The last color is KillerNotes' own, from Themes/App.
        [Theory]
        [InlineData("Blood", Accent.Red, "#4c2328", "#2c1012", "#b26c6c")]
        [InlineData("Greed", Accent.Green, "#00462d", "#002e1c", "#499367")]
        [InlineData("Cyanotic", Accent.Blue, "#003a5a", "#00263a", "#518c99")]
        public Task AnOldNameKeepsItsColorUntilSomethingElseIsPicked(string old, Accent color, string pane, string surface, string track)
        {
            var saved = new Dictionary<string, string> { ["Theme"] = old, ["BruisedAccent"] = "Teal", ["DarkAccent"] = "Orange" };
            return With(saved, _ =>
            {
                for (int start = 1; start <= 2; start++)
                {
                    Start();
                    Assert.Equal((Theme.Bruised, color), (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Bruised)));
                    Assert.Equal((Color.Parse(pane), Color.Parse(surface), Color.Parse(track)), (Brush("PaneBrush"), Brush("SurfaceBrush"), Brush("SliderTrack")));
                    Assert.Equal((old, "Teal"), (saved["Theme"], saved["BruisedAccent"]));
                }
                ThemeManager.Apply(Theme.Dark);
                Assert.Equal(("Dark", color.ToString(), "Orange"), (saved["Theme"], saved["BruisedAccent"], saved["DarkAccent"]));
                ThemeManager.Apply(Theme.Bruised);
                Start();
                Assert.Equal((Theme.Bruised, color), (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Bruised)));
            });
        }

        [Fact]
        public Task AColorFromTheMenuTakesTheOldNamesPlaceAndAllEightPillsAreDifferent()
        {
            var saved = new Dictionary<string, string> { ["Theme"] = "Greed" };
            return With(saved, real =>
            {
                Start();
                real.Window.GetType().GetMethod("BuildThemeMenu", Inside)!.Invoke(real.Window, null);
                real.Settle();
                var pills = ((System.Collections.IEnumerable)real.Window.GetType().GetField("_accentStripDots", Inside)!.GetValue(real.Window)!).Cast<PressableBorder>().ToList();
                Assert.Equal(8, pills.Select(p => ((IGradientBrush)((CutFace)p.Child!).Background!).GradientStops[0].Color).Distinct().Count());
                pills.Single(p => Equals(p.Tag, Accent.Purple)).Invoked!();
                Start();
                Assert.Equal((Theme.Bruised, Accent.Purple), (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Bruised)));
                Assert.Equal(("Bruised", "Purple"), (saved["Theme"], saved["BruisedAccent"]));
            });
        }
    }
}
