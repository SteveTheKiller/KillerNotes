using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerFamily.Accessibility;
using KillerNotes.Controls.Sketch;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The note and the sketch have no frame around them, whatever key put the keyboard there. Only high contrast draws
    /// one, whole and clear of what lies around it.</summary>
    public sealed class NoteFocusRingTests
    {
        private static Rect In(RealWindow real, Visual c) => new(c.TranslatePoint(new Point(), real.Window)!.Value, c.Bounds.Size);

        // The note's ring: the widest one showing, the note being the widest thing that can have the keyboard.
        private static Control? Ring(Rect note) => RealWindow.Shown<Control>()
            .Where(c => c.GetType().FullName == "KillerFamily.Accessibility.FocusRing")
            .OrderByDescending(c => c.Bounds.Width).FirstOrDefault(c => c.Bounds.Width > note.Width / 2);

        // The desktop portal is the boundary, as in HighContrastTests.
        private static void Contrast(bool high) =>
            typeof(DesktopContrast).GetMethod("Set", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [high]);

        private static async Task TabIntoTheNote(RealWindow real)
        {
            real.Click(real.Named<TextBox>("TitleBox"));
            // With the bar floating over the title, Tab goes through its buttons before the note.
            for (int i = 0; i < 40 && !real.Surface.IsFocused; i++) { real.Press(Key.Tab); real.Settle(); }
            for (int i = 0; i < 3; i++) { real.Settle(); await Task.Delay(20); }
            Assert.True(real.Surface.IsFocused, "Tab from the title doesn't reach the note.");
        }

        [Theory]
        [InlineData(Theme.Dark, true)]
        [InlineData(Theme.SE98, true)]
        [InlineData(Theme.Dark, false)]
        [InlineData(Theme.SE98, false)]
        public Task TheNoteHasAFrameOnlyInHighContrast(Theme theme, bool docked) => RealWindow.Run(async real =>
        {
            var main = (MainWindow)real.Window;
            Theme previous = ThemeManager.Current;
            try
            {
                ThemeManager.Apply(theme);
                real.WriteNote("body text");
                if (MainWindow.FormatBarDocked != docked) main.ToggleFormatBarPlacement();
                for (int i = 0; i < 5; i++) { real.Settle(); await Task.Delay(40); }

                await TabIntoTheNote(real);
                var note = In(real, real.Editor);
                real.Shoot($"note-ring-{theme}-{(docked ? "docked" : "floating")}");
                Assert.True(Ring(note) == null, "Tab into the note puts a frame around it.");

                Contrast(true);
                for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(30); }
                await TabIntoTheNote(real);
                note = In(real, real.Editor);
                var ring = Ring(note);
                Assert.True(ring != null, "High contrast shows no ring around the note after Tab.");
                var r = In(real, ring!);
                var bar = In(real, real.Named<Control>("FormatBar"));
                if (docked) Assert.True(r.Top >= bar.Bottom + 1.5, $"The ring's top is at {r.Top:0.#}, on or under the bar that ends at {bar.Bottom:0.#}.");
                Assert.True(r.Left >= note.Left - 0.5 && r.Right <= note.Right + 0.5, $"The ring runs {r.Left:0.#}-{r.Right:0.#} past the note's {note.Left:0.#}-{note.Right:0.#}.");

                // Typing hides it, and a click into the note doesn't bring it.
                real.Type("x");
                real.Settle();
                Assert.True(Ring(note) == null, "The ring stays while you type in the note.");
                real.Click(real.Surface);
                real.Settle();
                Assert.True(Ring(note) == null, "A click into the note shows the keyboard's ring.");
            }
            finally
            {
                Contrast(false);
                if (MainWindow.FormatBarDocked) main.ToggleFormatBarPlacement();
                ThemeManager.Apply(previous);
                real.Settle();
            }
        });

        [Fact]
        public Task TheSketchHasAFrameOnlyInHighContrast() => RealWindow.Run(async real =>
        {
            typeof(MainWindow).GetMethod("ShowSketchPad", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, null);
            await Task.Delay(800);
            real.Settle();
            var pad = RealWindow.Windows.OfType<SketchPadWindow>().Single();
            var canvas = pad.GetVisualDescendants().OfType<Canvas>().Where(c => c.Focusable).OrderByDescending(c => c.Bounds.Width * c.Bounds.Height).First();
            var other = pad.GetVisualDescendants().OfType<Avalonia.Controls.Button>().First(b => b.Focusable && b.IsEffectivelyVisible);
            async Task<bool> Framed()
            {
                other.Focus(NavigationMethod.Tab);
                real.Settle();
                Assert.True(canvas.Focus(NavigationMethod.Tab));
                for (int i = 0; i < 3; i++) { real.Settle(); await Task.Delay(20); }
                var layer = AdornerLayer.GetAdornerLayer(canvas)!;
                return layer.Children.Any(c => AdornerLayer.GetAdornedElement(c) == canvas && c.IsEffectivelyVisible &&
                    (c is not Border || c is Border { BorderBrush: not null, BorderThickness: var line } && line != default));
            }
            try
            {
                Assert.False(await Framed(), "The keyboard puts a frame around the sketch.");
                Contrast(true);
                real.Settle();
                Assert.True(await Framed(), "High contrast shows no ring around the sketch.");
            }
            finally
            {
                Contrast(false);
                pad.Close();
                await real.Until(() => !RealWindow.Windows.Contains(pad), "the sketch pad to close");
            }
        });
    }
}
