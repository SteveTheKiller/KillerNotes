using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>Malaise and Ectoplasm became Delirium in teal and purple. Who had one of them keeps its color.</summary>
    [Collection("Application resources")]
    public sealed class DeliriumTests
    {
        private static string Brush(string key) => ((SolidColorBrush)Application.Current.Resources.MergedDictionaries[0][key]).Color.ToString().ToLowerInvariant();

        // The two names once held each other's colors. A setting from before that was put right has no ThemeNameSwapFixed.
        [Theory]
        [InlineData("Malaise", true, Accent.Teal)]
        [InlineData("Ectoplasm", true, Accent.Purple)]
        [InlineData("Malaise", false, Accent.Purple)]
        [InlineData("Ectoplasm", false, Accent.Teal)]
        [InlineData("Retro06", false, Accent.Teal)]
        [InlineData("Retro", false, Accent.Purple)]
        public void AnOldNameKeepsItsColorUntilSomethingElseIsPicked(string old, bool swapFixed, Accent color) => Sta.RunApplication(() =>
        {
            var (get, set, theme) = (ThemeManager.GetSetting, ThemeManager.SetSetting, ThemeManager.Current);
            var saved = new Dictionary<string, string> { ["Theme"] = old, ["DeliriumAccent"] = "Blue", ["BruisedAccent"] = "Green" };
            if (swapFixed) saved["ThemeNameSwapFixed"] = "1";
            void Start() { AppTheme.MigrateSavedTheme(); ThemeManager.Initialize(); }
            AppTheme.Configure();
            try
            {
                ThemeManager.GetSetting = key => saved.TryGetValue(key, out string value) ? value : null;
                ThemeManager.SetSetting = (key, value) => saved[key] = value;
                for (int start = 1; start <= 2; start++)
                {
                    Start();
                    Assert.Equal((Theme.Delirium, color), (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Delirium)));
                    Assert.Equal(color == Accent.Teal ? ("#ffffb199", "#ff8a7f72") : ("#ffead900", "#ffb4b6b1"), (Brush("PrimaryBrush"), Brush("SliderTrack")));
                    Assert.Equal("Blue", saved["DeliriumAccent"]);
                }
                ThemeManager.Apply(Theme.Dark);
                Assert.Equal(("Dark", color.ToString(), "Green"), (saved["Theme"], saved["DeliriumAccent"], saved["BruisedAccent"]));
                ThemeManager.Apply(Theme.Delirium);
                Start();
                Assert.Equal((Theme.Delirium, color), (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Delirium)));
            }
            finally
            {
                ThemeManager.Apply(theme);
                (ThemeManager.GetSetting, ThemeManager.SetSetting) = (get, set);
            }
        });
    }
}
