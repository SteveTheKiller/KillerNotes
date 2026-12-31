using System.Reflection;
using Avalonia.Media;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The colors beside the themes are cut pieces with raised edges, each with a cut of its own, and the picked one has the ring.</summary>
    public sealed class AccentStripTests
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;

        [Fact]
        public Task EachColorStandsAndOnlyThePickedOneHasTheRing() => RealWindow.Run(real =>
        {
            var before = ThemeManager.Current;
            var accent = ThemeManager.AccentChoiceFor(Theme.Dark);
            try
            {
                ThemeManager.Apply(Theme.Dark);
                real.Window.GetType().GetMethod("BuildThemeMenu", Inside)!.Invoke(real.Window, null);
                real.Settle();
                var dots = ((System.Collections.IEnumerable)real.Window.GetType().GetField("_accentStripDots", Inside)!.GetValue(real.Window)!).Cast<PressableBorder>().ToList();
                Assert.Equal(8, dots.Count);
                var faces = dots.Select(d => Assert.IsType<CutFace>(d.Child)).ToList();
                Assert.All(faces, f => Assert.True(f.Stands && f.Background != null));

                foreach (var dot in new[] { dots[1], dots[5] })
                {
                    dot.Invoked!();
                    real.Settle();
                    Assert.Equal(dot.Tag, ThemeManager.AccentChoiceFor(Theme.Dark));
                    Assert.Same(dot, Assert.Single(dots, d => ((CutFace)d.Child!).BorderBrush is ISolidColorBrush { Color.A: > 0 }));
                }
            }
            finally { ThemeManager.ApplyAccent(Theme.Dark, accent); ThemeManager.Apply(before); real.Settle(); }
        });
    }
}
