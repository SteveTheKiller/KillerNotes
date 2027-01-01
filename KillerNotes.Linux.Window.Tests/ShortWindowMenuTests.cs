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
    /// <summary>In a window too short for the whole theme menu, the wheel brings its last row into sight. The language menu fits.</summary>
    public sealed class ShortWindowMenuTests
    {
        /// <summary>The row in use is in sight as the menu opens, and so is every row the arrow keys reach.</summary>
        [Theory]
        [InlineData("LangMenu", Key.J, "ZhTW", "Dark")]
        [InlineData("LangMenu", Key.J, "KkKZ", "Dark")]
        [InlineData("LangMenu", Key.J, "HeIL", "Dark")]
        [InlineData("ThemeMenu", Key.K, "EnUS", "Mourning")]
        [InlineData("ThemeMenu", Key.K, "Ar", "Dark")]
        public Task TheRowInUseAndTheRowOfTheArrowKeysAreInSight(string name, Key key, string language, string theme) => RealWindow.Run(async real =>
        {
            var window = real.Window;
            var menu = (ContextMenu)window.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(window)!;
            double width = window.Width, height = window.Height;
            var before = LocaleManager.Current;
            var worn = ThemeManager.Current;
            try
            {
                LocaleManager.Apply(Enum.Parse<Locale>(language));
                ThemeManager.Apply(Enum.Parse<Theme>(theme));
                window.Width = window.MinWidth; window.Height = window.MinHeight;
                real.Settle();
                real.Press(key, RawInputModifiers.Alt | RawInputModifiers.Shift);
                await real.Until(() => menu.IsOpen && menu.Bounds.Height > 50, name);
                await Task.Delay(500);
                real.Settle();
                var top = TopLevel.GetTopLevel(menu)!;
                var card = menu.GetVisualDescendants().OfType<Border>().First(b => b.Bounds.Width > 100);
                Rect On(Visual v) => new Rect(v.Bounds.Size).TransformToAABB(v.TransformToVisual(top)!.Value);
                void InSight(Control row, string what) => Assert.True(On(row).Top >= On(card).Top - 1 && On(row).Bottom <= On(card).Bottom + 1,
                    $"{what} is at {On(row).Top} to {On(row).Bottom}, the menu at {On(card).Top} to {On(card).Bottom}");

                RealWindow.Shoot($"short-open-{name}-{language}", top);
                InSight(menu.GetVisualDescendants().OfType<RadioButton>().Single(r => r.IsChecked == true), "the row in use");
                var bar = menu.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>().FirstOrDefault(b => b.IsEffectivelyVisible && b.Bounds.Height > b.Bounds.Width);
                // The languages are in columns and fit into the smallest window, so there is nothing to scroll.
                if (name == "LangMenu") Assert.True(bar == null && On(card).Bottom <= window.Bounds.Height, $"the languages end at {On(card).Bottom}");
                else Assert.Equal(language is "Ar" or "HeIL", On(bar!).Center.X < On(card).Center.X);

                var seen = new HashSet<Control>();
                for (int i = 0; i < 60; i++)
                {
                    var arrow = i < 25 ? Key.Down : Key.Up;   // from the row in use to the last one, then to the first
                    top.KeyPress(arrow, RawInputModifiers.None, PhysicalKey.None, null);
                    top.KeyRelease(arrow, RawInputModifiers.None, PhysicalKey.None, null);
                    real.Settle();
                    await Task.Delay(30);
                    if (top.FocusManager!.GetFocusedElement() is not Control row || row is ContextMenu or MenuItem) continue;   // what holds the rows
                    seen.Add(row);
                    InSight(row, $"row {seen.Count} of the arrow keys");
                }
                // A column of languages has ten rows, the themes with what stands under them more.
                Assert.True(seen.Count >= (name == "LangMenu" ? 10 : 15),$"the arrow keys reached {seen.Count} rows");
            }
            finally
            {
                menu.Close();
                ThemeManager.Apply(worn);
                LocaleManager.Apply(before);
                window.Width = width; window.Height = height;
                real.Settle();
            }
        });

        [Theory]
        [InlineData("ThemeMenu", Key.K, "Ar")]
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
