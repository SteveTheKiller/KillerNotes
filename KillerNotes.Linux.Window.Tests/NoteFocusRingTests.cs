using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The dotted ring around the note while it has the keyboard, as on Windows.</summary>
    public sealed class NoteFocusRingTests
    {
        private static Rect In(RealWindow real, Visual c) => new(c.TranslatePoint(new Point(), real.Window)!.Value, c.Bounds.Size);

        // The note's ring: the widest one showing, the note being the widest thing that can have the keyboard.
        private static Control? Ring(RealWindow real, Rect note) => RealWindow.Shown<Control>()
            .Where(c => c.GetType().FullName == "KillerFamily.Accessibility.FocusRing")
            .OrderByDescending(c => c.Bounds.Width).FirstOrDefault(c => c.Bounds.Width > note.Width / 2);

        // Tab into the note and its ring shows whole, below a docked bar and clear of 98SE's frame, the same as on Windows.
        // A click into the note shows only the caret.
        [Theory]
        [InlineData(Theme.Dark, true)]
        [InlineData(Theme.SE98, true)]
        [InlineData(Theme.Dark, false)]
        [InlineData(Theme.SE98, false)]
        public Task TheRingAroundTheNoteShowsWholeForTheKeyboard(Theme theme, bool docked) => RealWindow.Run(async real =>
        {
            var main = (MainWindow)real.Window;
            Theme previous = ThemeManager.Current;
            try
            {
                ThemeManager.Apply(theme);
                real.WriteNote("body text");
                if (MainWindow.FormatBarDocked != docked) main.ToggleFormatBarPlacement();
                for (int i = 0; i < 5; i++) { real.Settle(); await Task.Delay(40); }

                real.Click(real.Named<TextBox>("TitleBox"));
                // With the bar floating over the title, Tab goes through its buttons before the note.
                for (int i = 0; i < 40 && !real.Surface.IsFocused; i++) { real.Press(Key.Tab); real.Settle(); }
                for (int i = 0; i < 3; i++) { real.Settle(); await Task.Delay(20); }
                Assert.True(real.Surface.IsFocused, "Tab from the title doesn't reach the note.");
                var note = In(real, real.Editor);
                var ring = Ring(real, note);
                real.Shoot($"note-ring-{theme}-{(docked ? "docked" : "floating")}");
                Assert.True(ring != null, "No ring shows around the note after Tab.");
                var r = In(real, ring!);
                var bar = In(real, real.Named<Control>("FormatBar"));
                if (docked) Assert.True(r.Top >= bar.Bottom + 1.5, $"The ring's top is at {r.Top:0.#}, on or under the bar that ends at {bar.Bottom:0.#}.");
                Assert.True(r.Left >= note.Left - 0.5 && r.Right <= note.Right + 0.5, $"The ring runs {r.Left:0.#}-{r.Right:0.#} past the note's {note.Left:0.#}-{note.Right:0.#}.");

                // Typing hides it too; the caret shows where you are. Tab back into the note brings it back.
                real.Type("x");
                real.Settle();
                Assert.True(Ring(real, note) == null, "The ring stays while you type in the note.");
                real.Press(Key.Back);
                real.Click(real.Named<TextBox>("TitleBox"));
                for (int i = 0; i < 40 && !real.Surface.IsFocused; i++) { real.Press(Key.Tab); real.Settle(); }
                real.Settle();
                Assert.True(Ring(real, note) != null, "Tab back into the note doesn't bring the ring back.");

                real.Click(real.Surface);
                real.Settle();
                Assert.True(Ring(real, note) == null, "A click into the note shows the keyboard's ring.");
            }
            finally
            {
                if (MainWindow.FormatBarDocked) main.ToggleFormatBarPlacement();
                ThemeManager.Apply(previous);
            }
        });
    }
}
