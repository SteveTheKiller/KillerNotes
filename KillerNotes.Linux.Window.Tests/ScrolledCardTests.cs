using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using KillerNotes.Controls;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The Fonts and Shortcuts cards scroll in the kit's viewer, which fills the card, so what goes on fades out right at the card's edge.</summary>
    public sealed class ScrolledCardTests
    {
        private static void Call(RealWindow real, string method, params object?[] with) =>
            typeof(MainWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, with);

        private static Rect In(RealWindow real, Control c) => new Rect(c.Bounds.Size).TransformToAABB(c.TransformToVisual(real.Window)!.Value);

        [Theory]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.Light)]
        [InlineData(Theme.SE98)]
        public Task TheCardFadesRightAtItsEdge(Theme theme) => RealWindow.Run(async real =>
        {
            var (was, height, least) = (ThemeManager.Current, real.Window.Height, real.Window.MinHeight);
            async Task Wait(int time) { await Task.Delay(time); for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(20); } }
            try
            {
                ThemeManager.Apply(theme);
                (real.Window.MinHeight, real.Window.Height) = (0, 300);   // the Fonts card is short
                await Wait(100);
                foreach (var (name, open, shut) in new[] { ("ShortcutsOverlay", "ToggleShortcutsOverlay", "HideShortcutsOverlay"), ("FontsOverlay", "OpenFontsDialog", "HideFontsOverlay") })
                {
                    Call(real, open);
                    if (name == "ShortcutsOverlay") Call(real, "ApplyShortcutView", false, false);
                    await Wait(500);
                    var overlay = real.Named<Grid>(name);
                    real.Shoot($"card-{name}-{theme}");
                    var viewer = overlay.GetVisualDescendants().OfType<ScrollViewer>().First(v => v.IsEffectivelyVisible && v.Extent.Height > v.Viewport.Height + 40);
                    viewer.Offset = new Vector(0, 30);
                    await Wait(50);
                    real.Shoot($"card-{name}-{theme}");
                    var inside = (Control)viewer.GetVisualParent()!;   // the grid inside the card's one pixel edge
                    Assert.Equal(FadeEdges.All, ScrollFade.GetEdges(viewer));
                    // 98SE has a title band over it.
                    Rect at = In(real, viewer), around = In(real, inside);
                    Assert.Equal((around.Left, around.Right, around.Bottom), (at.Left, at.Right, at.Bottom));
                    Assert.Equal(around.Top + (theme == Theme.SE98 && name == "FontsOverlay" ? 22 : 0), at.Top, 0.5);
                    // The bar starts under the close button.
                    var bar = viewer.GetVisualDescendants().OfType<ScrollBar>().Single(p => ReferenceEquals(p.TemplatedParent, viewer) && p.Name == "PART_VerticalScrollBar");
                    Assert.Equal(32, In(real, bar).Top - In(real, viewer).Top, 0.5);
                    Call(real, shut);
                    await Wait(400);
                }
            }
            finally
            {
                // A card left open takes the next test's first click and its shortcuts.
                if (real.Named<Grid>("ShortcutsOverlay").IsVisible) Call(real, "HideShortcutsOverlay");
                if (real.Named<Grid>("FontsOverlay").IsVisible) Call(real, "HideFontsOverlay");
                await Wait(400);
                ThemeManager.Apply(was);
                (real.Window.Height, real.Window.MinHeight) = (height, least);
                await Wait(100);
            }
        });
    }
}
