using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Text takes the theme's color, also in rows that are built in code and on a button under the mouse.</summary>
    public sealed class ReadableTests
    {
        private static Color Now(string brush) => ((ISolidColorBrush)Application.Current!.FindResource(brush)!).Color;
        private static Color Of(TextBlock text) => Assert.IsAssignableFrom<ISolidColorBrush>(text.Foreground).Color;

        private static async Task InThemes(RealWindow real, Func<Theme, Task> check)
        {
            var before = ThemeManager.Current;
            try
            {
                foreach (var theme in new[] { Theme.Black, Theme.Light, Theme.SE98, Theme.TrashPolka })
                {
                    ThemeManager.Apply(theme);
                    await Task.Delay(200);
                    real.Settle();
                    await check(theme);
                }
            }
            finally { ThemeManager.Apply(before); real.Settle(); }
        }

        [Theory]
        [InlineData("backups")]
        [InlineData("history")]
        public Task TheRowsOfAListCanBeReadInEveryTheme(string which) => RealWindow.Run(async real =>
        {
            foreach (string text in new[] { "one", " two" })
            {
                if (text == "one") real.WriteNote(text); else real.Type(text);
                real.Press(Key.S, RawInputModifiers.Control);
            }
            SyncBackup.Make(NoteStore.CaptureBackupSource()!.Value, NoteStore.ActiveDbFile, new DateTime(2026, 12, 1));
            try
            {
                await InThemes(real, async theme =>
                {
                    Avalonia.Controls.Window box = which == "backups" ? new BackupDialog(NoteStore.ActiveDbFile) : new HistoryDialog(real.NoteId);
                    box.Show();
                    try
                    {
                        ListBoxItem? row = null;
                        await real.Until(() => (row = box.GetVisualDescendants().OfType<ListBoxItem>().FirstOrDefault()) != null, "a row");
                        TextBlock Name() => row!.GetVisualDescendants().OfType<TextBlock>().First();
                        row!.IsSelected = false;
                        real.Settle();
                        Assert.Equal((theme, Now("TextBrush")), (theme, Of(Name())));
                        row.IsSelected = true;
                        real.Settle();
                        Assert.Equal((theme, Now("SelectionFg")), (theme, Of(Name())));
                    }
                    finally { box.Close(); real.Settle(); }
                });
            }
            finally { SyncBackup.Delete(NoteStore.ActiveDbFile); }
        });

        [Theory]
        [InlineData("LockButton")]
        [InlineData("MinimizeBtn")]
        [InlineData("MaximizeBtn")]
        public Task ATitleBarButtonCanBeReadUnderTheMouse(string name) => RealWindow.Run(async real =>
        {
            var button = real.Named<Button>(name);
            await InThemes(real, async theme =>
            {
                real.Window.MouseMove(new Point(5, real.Window.Bounds.Height - 5));
                real.Settle();
                Assert.Equal((theme, Now("CaptionGlyphBrush")), (theme, ((ISolidColorBrush)button.Foreground!).Color));
                real.Window.MouseMove(button.TranslatePoint(new Rect(button.Bounds.Size).Center, real.Window)!.Value);
                real.Settle();
                Assert.True(button.IsPointerOver);
                Assert.Equal((theme, Now("OutlineHoverTextBrush")), (theme, ((ISolidColorBrush)button.Foreground!).Color));
                RealWindow.Shoot($"hover-{name}-{theme}", real.Window);
                await Task.CompletedTask;
            });
            real.Window.MouseMove(new Point(5, real.Window.Bounds.Height - 5));
            real.Settle();
        });
    }
}
