using System.Reflection;
using Avalonia.Media;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Malaise and Ectoplasm became Delirium in teal and purple. Who had one of them keeps its color.</summary>
    public sealed class DeliriumTests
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

        // The two names once held each other's colors. A setting from before that was put right has no ThemeNameSwapFixed.
        [Theory]
        [InlineData("Malaise", true, Accent.Teal)]
        [InlineData("Ectoplasm", true, Accent.Purple)]
        [InlineData("Malaise", false, Accent.Purple)]
        [InlineData("Ectoplasm", false, Accent.Teal)]
        [InlineData("Retro06", false, Accent.Teal)]
        [InlineData("Retro", false, Accent.Purple)]
        [InlineData("Retro06", true, Accent.Teal)]
        [InlineData("Retro", true, Accent.Purple)]
        public Task AnOldNameKeepsItsColorUntilSomethingElseIsPicked(string old, bool swapFixed, Accent color)
        {
            var saved = new Dictionary<string, string> { ["Theme"] = old, ["DeliriumAccent"] = "Blue", ["BruisedAccent"] = "Green", ["DarkAccent"] = "Orange" };
            if (swapFixed) saved["ThemeNameSwapFixed"] = "1";
            string name = color == Accent.Teal ? "Malaise" : "Ectoplasm";
            return With(saved, _ =>
            {
                for (int start = 1; start <= 2; start++)
                {
                    Start();
                    Assert.Equal((Theme.Delirium, color), (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Delirium)));
                    Assert.Equal((name, "Blue"), (saved["Theme"], saved["DeliriumAccent"]));
                }
                // The last three are KillerNotes' own, from Themes/App.
                string[] keys = ["PrimaryBrush", "BgCanvas", "SettingsOpenRowBg", "SliderTrack"];
                string[] was = color == Accent.Teal ? ["#ffb199", "#343b3d", "#c2b280", "#8a7f72"] : ["#ead900", "#293c3f", "#a49a0e", "#b4b6b1"];
                Assert.Equal(was.Select(Color.Parse), keys.Select(Brush));
                ThemeManager.Apply(Theme.Dark);
                Assert.Equal(("Dark", color.ToString(), "Green", "Orange"), (saved["Theme"], saved["DeliriumAccent"], saved["BruisedAccent"], saved["DarkAccent"]));
                ThemeManager.Apply(Theme.Delirium);
                Start();
                Assert.Equal((Theme.Delirium, color), (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Delirium)));
            });
        }

        [Fact]
        public Task ItOpensInRedAndAColorFromTheMenuStays()
        {
            var saved = new Dictionary<string, string> { ["Theme"] = "Delirium", ["ThemeNameSwapFixed"] = "1" };
            return With(saved, real =>
            {
                Start();
                Assert.Equal((Theme.Delirium, Accent.Red), (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Delirium)));
                Assert.Equal((Color.Parse("#343344"), Color.Parse("#9c630e")), (Brush("BgCanvas"), Brush("SettingsOpenRowBg")));
                real.Window.GetType().GetMethod("BuildThemeMenu", Inside)!.Invoke(real.Window, null);
                real.Settle();
                var pills = ((System.Collections.IEnumerable)real.Window.GetType().GetField("_accentStripDots", Inside)!.GetValue(real.Window)!).Cast<PressableBorder>().ToList();

                // A pill shows both colors of the window, from top to bottom.
                var stops = ((IGradientBrush)((CutFace)pills.Single(p => Equals(p.Tag, Accent.Purple)).Child!).Background!).GradientStops;
                Assert.Equal((Color.Parse("#5e1764"), Color.Parse("#004a4c")), (stops[0].Color, stops[^1].Color));
                Assert.Equal(8, pills.Select(p => ((IGradientBrush)((CutFace)p.Child!).Background!).GradientStops[0].Color).Distinct().Count());

                pills.Single(p => Equals(p.Tag, Accent.Green)).Invoked!();
                Start();
                Assert.Equal((Theme.Delirium, Accent.Green), (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Delirium)));
                Assert.Equal(("Delirium", "Green"), (saved["Theme"], saved["DeliriumAccent"]));
            });
        }

        // KillerNotes' own colors were made for red, and every other color has its own.
        [Theory]
        [InlineData(Accent.Orange)]
        [InlineData(Accent.Yellow)]
        [InlineData(Accent.Green)]
        [InlineData(Accent.Blue)]
        [InlineData(Accent.Magenta)]
        public Task ANewColorHasNothingOfRed(Accent color)
        {
            var saved = new Dictionary<string, string> { ["Theme"] = "Delirium", ["DeliriumAccent"] = color.ToString(), ["ThemeNameSwapFixed"] = "1" };
            return With(saved, _ =>
            {
                Start();
                Assert.Equal((Brush("PaneBrush"), Brush("MenuHoverBrush"), Brush("DimTextBrush")), (Brush("BgCanvas"), Brush("SettingsOpenRowBg"), Brush("SliderTrack")));
            });
        }
    }
}
