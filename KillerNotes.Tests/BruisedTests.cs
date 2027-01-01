using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>Blood, Greed and Cyanotic became Bruised in red, green and blue. Who had one of them keeps its color.</summary>
    [Collection("Application resources")]
    public sealed class BruisedTests
    {
        private static string Brush(string key) => ((SolidColorBrush)Application.Current.Resources.MergedDictionaries[0][key]).Color.ToString().ToLowerInvariant();

        // The last color is KillerNotes' own, from Themes/App.
        [Theory]
        [InlineData("Blood", Accent.Red, "#ff4c2328", "#ff2c1012", "#ffb26c6c")]
        [InlineData("Greed", Accent.Green, "#ff00462d", "#ff002e1c", "#ff499367")]
        [InlineData("Cyanotic", Accent.Blue, "#ff003a5a", "#ff00263a", "#ff518c99")]
        public void AnOldNameKeepsItsColorUntilSomethingElseIsPicked(string old, Accent color, string pane, string surface, string track) => Sta.RunApplication(() =>
        {
            var (get, set, theme) = (ThemeManager.GetSetting, ThemeManager.SetSetting, ThemeManager.Current);
            var saved = new Dictionary<string, string> { ["Theme"] = old, ["BruisedAccent"] = "Teal", ["DarkAccent"] = "Orange" };
            void Start() { AppTheme.MigrateSavedTheme(); ThemeManager.Initialize(); }
            AppTheme.Configure();
            try
            {
                ThemeManager.GetSetting = key => saved.TryGetValue(key, out string value) ? value : null;
                ThemeManager.SetSetting = (key, value) => saved[key] = value;
                for (int start = 1; start <= 2; start++)
                {
                    Start();
                    Assert.Equal((Theme.Bruised, color), (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Bruised)));
                    Assert.Equal((pane, surface, track), (Brush("PaneBrush"), Brush("SurfaceBrush"), Brush("SliderTrack")));
                    Assert.Equal((old, "Teal"), (saved["Theme"], saved["BruisedAccent"]));
                }
                ThemeManager.Apply(Theme.Dark);
                Assert.Equal(("Dark", color.ToString(), "Orange"), (saved["Theme"], saved["BruisedAccent"], saved["DarkAccent"]));
                ThemeManager.Apply(Theme.Bruised);
                Start();
                Assert.Equal((Theme.Bruised, color), (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Bruised)));
            }
            finally
            {
                ThemeManager.Apply(theme);
                (ThemeManager.GetSetting, ThemeManager.SetSetting) = (get, set);
            }
        });

        [Fact]
        public void SepulchreStaysTealUntilAColorIsPicked() => Sta.RunApplication(() =>
        {
            var (get, set, theme) = (ThemeManager.GetSetting, ThemeManager.SetSetting, ThemeManager.Current);
            var saved = new Dictionary<string, string> { ["Theme"] = "Sepulchre", ["DarkAccent"] = "Orange", ["BruisedAccent"] = "Green" };
            AppTheme.Configure();
            try
            {
                ThemeManager.GetSetting = key => saved.TryGetValue(key, out string value) ? value : null;
                ThemeManager.SetSetting = (key, value) => saved[key] = value;
                ThemeManager.Initialize();
                Assert.Equal((Theme.Sepulchre, Accent.Teal), (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Sepulchre)));
                Assert.Equal(("#ff8ccac8", "#ff829a99", "#ff806f59"), (Brush("PrimaryBrush"), Brush("SecondaryGrayBrush"), Brush("SliderTrack")));
                Assert.False(saved.ContainsKey("SepulchreAccent"));
                ThemeManager.ApplyAccent(Theme.Sepulchre, Accent.Yellow);
                ThemeManager.Initialize();
                Assert.Equal(("#ffefd55f", "#ffa0966b", "#ff806f59"), (Brush("PrimaryBrush"), Brush("SecondaryGrayBrush"), Brush("SliderTrack")));
                Assert.Equal(("Yellow", "Orange"), (saved["SepulchreAccent"], saved["DarkAccent"]));
            }
            finally
            {
                ThemeManager.Apply(theme);
                (ThemeManager.GetSetting, ThemeManager.SetSetting) = (get, set);
            }
        });
    }
}
