using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The film grain is the paper of a card or a pane. Whatever can be clicked lies over it and has none.</summary>
    public sealed class GrainOrderTests
    {
        private const BindingFlags Own = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        [Theory]
        [InlineData("ThemeMenu", Key.K)]
        [InlineData("LangMenu", Key.J)]
        public Task ARailMenusRowsLieOverIt(string name, Key key) => In(Theme.Dark, async real =>
        {
            var menu = (ContextMenu)real.Window.GetType().GetField(name, Own)!.GetValue(real.Window)!;
            real.Press(key, RawInputModifiers.Alt | RawInputModifiers.Shift);
            await real.Until(() => menu.IsOpen && menu.Bounds.Height > 50, name);
            await Task.Delay(400);
            real.Settle();
            try { Check(menu); }
            finally { menu.Close(); await real.Until(() => !menu.IsOpen, name + " to close"); }
        });

        [Fact]
        public Task TheGroupManagersRowsLieOverIt() => In(Theme.Dark, real => real.InDialog<GroupManagerWindow>(
            () => real.Window.GetType().GetMethod("OpenGroupManager", Own)!.Invoke(real.Window, [null]), async box =>
            {
                await Task.Delay(500);
                RealWindow.Shoot("grain-group-manager", box);
                Check((Visual)box.FindName("PanesGrid")!);
            }));

        private static void Check(Visual root)
        {
            var drawn = Drawn(root).Where(v => v is Control { IsEffectivelyVisible: true }).ToList();
            var tile = Avalonia.Application.Current!.FindResource("GrainTileBrush");
            Assert.NotNull(tile);
            Rect At(Visual v) => new Rect(v.Bounds.Size).TransformToAABB(v.TransformToVisual(root)!.Value);
            var grain = drawn.Where(v => v is Border b && ReferenceEquals(b.Background, tile)).ToList();
            Assert.NotEmpty(grain);
            var rows = drawn.Where(v => v is Button or ListBoxItem or TreeViewItem or RadioButton or CheckBox or MenuItem or PressableBorder).ToList();
            Assert.True(rows.Count > 5, $"{rows.Count} things to click");
            var under = grain.SelectMany(g => rows.Where(r => drawn.IndexOf(r) < drawn.IndexOf(g) && !r.IsVisualAncestorOf(g) && At(r).Intersects(At(g)))).Distinct().ToList();
            Assert.True(under.Count == 0, $"The grain lies over {under.Count} of {rows.Count}, such as " + string.Join(", ", under.Take(3)));
        }

        // In the order they are drawn.
        private static IEnumerable<Visual> Drawn(Visual root) =>
            root.GetVisualChildren().OrderBy(v => v.ZIndex).SelectMany(Drawn).Prepend(root);

        private static Task In(Theme theme, Func<RealWindow, Task> test) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            ThemeManager.Apply(theme);
            try { await test(real); }
            finally { ThemeManager.Apply(before); real.Settle(); }
        });
    }
}
