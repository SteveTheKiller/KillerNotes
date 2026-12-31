using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>In a window too short for the whole theme or language menu, the wheel brings its last row into sight.</summary>
    public sealed class ShortWindowMenuTests
    {
        [Theory]
        [InlineData("LangMenu", Key.J, "EnUS")]
        [InlineData("LangMenu", Key.J, "Ar")]
        [InlineData("ThemeMenu", Key.K, "EnUS")]
        public Task TheWheelReachesTheLastRow(string name, Key key, string language) => RealWindow.Run(async real =>
        {
            var window = real.Window;
            var menu = (ContextMenu)window.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(window)!;
            double width = window.Width, height = window.Height;
            var before = LocaleManager.Current;
            try
            {
                LocaleManager.Apply(Enum.Parse<Locale>(language));
                window.Width = window.MinWidth; window.Height = window.MinHeight;
                real.Settle();
                real.Press(key, RawInputModifiers.Alt | RawInputModifiers.Shift);
                await real.Until(() => menu.IsOpen && menu.Bounds.Height > 50, name);
                await Task.Delay(400);
                real.Settle();
                var top = TopLevel.GetTopLevel(menu)!;
                var card = menu.GetVisualDescendants().OfType<Border>().First(b => b.Bounds.Width > 100);
                Rect On(Visual v) => new Rect(v.Bounds.Size).TransformToAABB(v.TransformToVisual(top)!.Value);
                var rows = menu.GetVisualDescendants().OfType<Control>().Where(c => c is RadioButton or Button or CheckBox && c.IsEffectivelyVisible).ToList();
                Assert.True(rows.Count > 10);
                double shows = Math.Min(On(card).Bottom, window.Bounds.Height);
                Assert.True(rows.Max(r => On(r).Bottom) > shows, $"the window is short enough for the test: rows from {rows.Min(r => On(r).Top)} to {rows.Max(r => On(r).Bottom)}, menu {On(card)} of at most {menu.MaxHeight}, window {window.Bounds.Size}");
                Assert.True(rows.Min(r => On(r).Top) >= On(card).Top, "it opens at its first row");

                // Over the first row, where a hand would be.
                var spot = On(rows[0]).Center;
                for (int i = 0; i < 12; i++) { top.MouseWheel(spot, new Vector(0, -1)); real.Settle(); }
                await Task.Delay(500);
                real.Settle();
                RealWindow.Shoot($"short-{name}-{language}", top);
                Assert.True(rows.Max(r => On(r).Bottom) <= shows, $"the last row ends at {rows.Max(r => On(r).Bottom)}, the menu at {shows}");

                // Opened again, it starts at its first row and not where it was left.
                menu.Close();
                await real.Until(() => !menu.IsOpen, name + " to close");
                real.Press(key, RawInputModifiers.Alt | RawInputModifiers.Shift);
                await real.Until(() => menu.IsOpen && menu.Bounds.Height > 50, name);
                await Task.Delay(400);
                real.Settle();
                var first = menu.GetVisualDescendants().OfType<RadioButton>().First();
                Assert.True(On(first).Top >= On(card).Top, $"the first row starts at {On(first).Top}, the menu at {On(card).Top}");
            }
            finally
            {
                menu.Close();
                LocaleManager.Apply(before);
                window.Width = width; window.Height = height;
                real.Settle();
            }
        });
    }
}
