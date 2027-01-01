using System.Reflection;
using Avalonia.Media;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Sepulchre has eight colors. Who used it before keeps its teal.</summary>
    public sealed class SepulchreTests
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;

        private static Color Brush(string key) => ((ISolidColorBrush)Avalonia.Application.Current!.Resources.MergedDictionaries
            .Select(d => d.TryGetResource(key, null, out object? value) ? value : null).First(v => v != null)!).Color;

        [Fact]
        public Task ItStaysTealUntilAColorIsPickedAndKeepsThat() => RealWindow.Run(real =>
        {
            var saved = new Dictionary<string, string> { ["Theme"] = "Sepulchre", ["DarkAccent"] = "Orange", ["BruisedAccent"] = "Green" };
            var (get, set, theme) = (ThemeManager.GetSetting, ThemeManager.SetSetting, ThemeManager.Current);
            void Start() { AppTheme.MigrateSavedTheme(); ThemeManager.Initialize(); }
            try
            {
                ThemeManager.GetSetting = key => saved.TryGetValue(key, out string? value) ? value : null;
                ThemeManager.SetSetting = (key, value) => saved[key] = value;
                Start();
                Assert.Equal((Theme.Sepulchre, Accent.Teal), (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Sepulchre)));
                Assert.Equal((Color.Parse("#8ccac8"), Color.Parse("#829a99"), Color.Parse("#806f59")), (Brush("PrimaryBrush"), Brush("SecondaryGrayBrush"), Brush("SliderTrack")));
                Assert.False(saved.ContainsKey("SepulchreAccent"));

                real.Window.GetType().GetMethod("BuildThemeMenu", Inside)!.Invoke(real.Window, null);
                real.Settle();
                var pills = ((System.Collections.IEnumerable)real.Window.GetType().GetField("_accentStripDots", Inside)!.GetValue(real.Window)!).Cast<PressableBorder>().ToList();
                Assert.Equal(8, pills.Select(p => ((IGradientBrush)((CutFace)p.Child!).Background!).GradientStops[0].Color).Distinct().Count());
                pills.Single(p => Equals(p.Tag, Accent.Yellow)).Invoked!();
                Start();
                Assert.Equal((Color.Parse("#efd55f"), Color.Parse("#a0966b"), Color.Parse("#806f59")), (Brush("PrimaryBrush"), Brush("SecondaryGrayBrush"), Brush("SliderTrack")));
                Assert.Equal(("Yellow", "Orange", "Green"), (saved["SepulchreAccent"], saved["DarkAccent"], saved["BruisedAccent"]));
            }
            finally
            {
                (ThemeManager.GetSetting, ThemeManager.SetSetting) = (get, set);
                ThemeManager.Initialize();
                ThemeManager.Apply(theme);
                real.Settle();
            }
        });
    }
}
