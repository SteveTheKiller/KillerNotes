using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The focus ring of a check box outlines the row that lights up under the mouse, as on Windows, and not its box.</summary>
    public sealed class CheckBoxRingTests
    {
        [Theory]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.SE98)]
        public Task ItOutlinesTheWholeRow(Theme theme) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            ThemeManager.Apply(theme);
            var dialog = new AppSettingsDialog();
            dialog.Show();
            try
            {
                for (int i = 0; i < 10; i++) { real.Settle(); await Task.Delay(30); }
                // The window opens on its first one, where no key was pressed yet.
                var box = dialog.GetVisualDescendants().OfType<CheckBox>().Where(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled).ElementAt(1);
                dialog.Activate();
                for (int i = 0; i < 30 && !box.IsFocused; i++)
                {
                    dialog.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
                    dialog.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
                    real.Settle();
                }
                Assert.True(box.IsFocused, "Tab doesn't reach the second check box.");
                for (int i = 0; i < 5; i++) { real.Settle(); await Task.Delay(30); }
                RealWindow.Shoot($"check-ring-{theme}", dialog);
                var ring = dialog.GetVisualDescendants().OfType<Control>().First(c => c.GetType().Name == "FocusRing" && c.IsEffectivelyVisible);
                Rect at = In(ring), row = In(box);
                Assert.True(Math.Abs(at.Left - (row.Left - 8)) < 1 && Math.Abs(at.Right - (row.Right - 2)) < 1
                    && Math.Abs(at.Top - row.Top) < 1 && Math.Abs(at.Bottom - row.Bottom) < 1, $"ring {at}, check box {row}");
            }
            finally
            {
                dialog.Close();
                await real.Until(() => !RealWindow.Windows.Contains(dialog), "the dialog to close");
                ThemeManager.Apply(before);
                real.Window.Activate();
                real.Settle();
            }

            Rect In(Visual c) => new(c.TranslatePoint(new Point(), dialog)!.Value, c.Bounds.Size);
        });
    }
}
