using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A second click on the button of a menu closes the menu, and a third opens it.</summary>
    public sealed class MenuSecondClickTests
    {
        [Fact]
        public Task SearchFilters() => RealWindow.Run(real => Check(real, () => real.Named<Button>("SearchFilterBtn")));

        [Fact]
        public Task Lock() => RealWindow.Run(async real =>
        {
            NoteStore.SetPassword("made up");
            try { await Check(real, () => real.Named<Button>("LockButton")); }
            finally { NoteStore.SetPassword(null); }
        });

        [Fact]
        public Task TabsThatDoNotFit() => RealWindow.Run(async real =>
        {
            for (int i = 0; i < 12; i++) real.WriteNote("a note with a tab");
            await real.Until(() => real.Named<Button>("TabOverflowButton").IsEffectivelyVisible, "the button for more tabs");
            await Check(real, () => real.Named<Button>("TabOverflowButton"));
        });

        [Fact]
        public Task LinksThatDoNotFit() => RealWindow.Run(async real =>
        {
            // A note of the demo with more links than its row holds.
            real.Window.GetType().GetMethod("OpenNote", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(real.Window, [NoteStore.List<Models.Note>().First(n => n.Title == "Visual notebook - Killer Tools").Id]);
            Button? More() => real.Named<StackPanel>("BacklinkRow").Children.OfType<Button>().LastOrDefault(b => $"{b.Content}".Contains("more"));
            await real.Until(() => More() is { IsEffectivelyVisible: true }, "the button for more links");
            await Check(real, () => More()!);
        });

        [Fact]
        public Task AnotherDatabase() => RealWindow.Run(async real =>
        {
            var dialog = new PasswordDialog("Unlock", "", "Unlock", extraText: "New database", extra2Text: "Open database");
            dialog.UseUnlockLayout("made up.db");
            await InIt(real, dialog, "OtherDbButton");
        });

        [Fact]
        public Task ThePickersSortButton() => RealWindow.Run(async real => await InIt(real, new FileDialog(), "SortButton"));

        /// <summary>A mouse that was in two windows at once had a tooltip in each, and the two took turns without end.</summary>
        [Fact]
        public Task AClickInADialogTakesTheMouseOutOfTheWindowBehindIt() => RealWindow.Run(async real =>
        {
            var theme = real.Named<Button>("ThemeButton");
            real.Window.MouseMove(theme.TranslatePoint(new Point(8, 8), real.Window)!.Value);
            Assert.True(theme.IsPointerOver);
            var dialog = new FileDialog();
            dialog.Show();
            try
            {
                for (int i = 0; i < 10; i++) { real.Settle(); await Task.Delay(30); }
                real.Click(dialog.FindControl<Button>("SortButton")!);
                Assert.False(theme.IsPointerOver);
                Assert.False(ToolTip.GetIsOpen(theme));
            }
            finally
            {
                foreach (var menu in RealWindow.Shown<ContextMenu>().ToList()) menu.Close();
                dialog.Close();
                real.Window.Activate();
                real.Settle();
            }
        });

        private static async Task InIt(RealWindow real, Avalonia.Controls.Window dialog, string button)
        {
            dialog.Show();
            try
            {
                for (int i = 0; i < 10; i++) { real.Settle(); await Task.Delay(30); }
                await Check(real, () => dialog.FindControl<Button>(button)!);
            }
            finally
            {
                dialog.Close();
                await real.Until(() => !RealWindow.Windows.Contains(dialog), "the dialog to close");
                real.Window.Activate();
                real.Settle();
            }
        }

        private static async Task Check(RealWindow real, Func<Button> button)
        {
            try
            {
                foreach (bool open in new[] { true, false, true })
                {
                    real.Click(button());
                    await Task.Delay(400);
                    real.Settle();
                    Assert.Equal(open, RealWindow.Shown<ContextMenu>().Any(menu => menu.IsOpen));
                }
            }
            finally
            {
                foreach (var menu in RealWindow.Shown<ContextMenu>().ToList()) menu.Close();
                await Task.Delay(300);
                real.Settle();
            }
        }
    }
}
