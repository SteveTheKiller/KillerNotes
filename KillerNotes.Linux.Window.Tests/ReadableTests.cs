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

        [Fact]
        public Task TheGroupManagerCanBeReadInEveryTheme() => RealWindow.Run(async real => await InThemes(real, async theme =>
        {
            var open = typeof(KillerNotes.Shell.MainWindow).GetMethod("OpenGroupManager", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            await real.InDialog<GroupManagerWindow>(() => open.Invoke(real.Window, [null]), async box =>
            {
                await Task.Delay(400);
                T Named<T>(string name) where T : Control => box.GetVisualDescendants().OfType<T>().First(c => c.Name == name);
                var rows = box.GetVisualDescendants().OfType<TreeViewItem>().Take(2).ToList();   // All notes, which is chosen, and No group
                Assert.Equal([true, false], rows.Select(r => r.IsSelected));
                Assert.All(rows[0].GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible), t => Assert.Equal((theme, t.Text, Now("SelectionFg")), (theme, t.Text, Of(t))));
                TextBlock Name(TreeViewItem row) => row.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible && t.Text!.Length > 1);
                Assert.Equal((theme, Now("TextBrush")), (theme, Of(Name(rows[1]))));

                var note = box.GetVisualDescendants().OfType<ListBoxItem>().First();
                note.IsSelected = true;
                real.Settle();
                var title = note.GetVisualDescendants().OfType<TextBlock>().First();
                Assert.Equal((theme, title.Text, Now("SelectionFg")), (theme, title.Text, Of(title)));

                // A group's own color stays, as far as it can be read there.
                if (Application.Current!.FindResource("SelectionBg") is ISolidColorBrush under)
                    foreach (var row in box.GetVisualDescendants().OfType<TreeViewItem>().Skip(2).Take(6).ToList())
                    {
                        row.IsSelected = true;
                        real.Settle();
                        Assert.True(DatabaseRowPalette.Contrast(Of(Name(row)), under.Color) >= 4.5, $"{theme}: {Name(row).Text} is {Of(Name(row))}");
                    }

                var hint = Named<TextBlock>("SearchHint");
                var glass = ((Panel)hint.Parent!).Children.OfType<TextBlock>().First(t => t != hint);
                double end = glass.Bounds.Left + glass.FontSize;   // its box takes the whole row
                Assert.True(hint.Bounds.Left >= end + 3, $"{theme}: the magnifier ends at {end}, the hint starts at {hint.Bounds.Left}");
            });
        }));

        /// <summary>A field that is given no height stands as tall as a drop-down, and 98SE has its own height, as on Windows.</summary>
        [Fact]
        public Task ASearchBoxHasRoomForItsMagnifier() => RealWindow.Run(async real =>
        {
            void Call(string method, params object?[] with) =>
                typeof(KillerNotes.Shell.MainWindow).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(real.Window, with);
            Call("ToggleShortcutsOverlay");
            Call("ApplyShortcutView", false, false);
            try
            {
                await InThemes(real, async theme =>
                {
                    await Task.Delay(300);
                    real.Settle();
                    RealWindow.Shoot($"f1-{theme}", real.Window);
                    var box = real.Named<TextBox>("ShortcutSearchBox");
                    Assert.Equal((theme, theme == Theme.SE98 ? 22 : 26), (theme, box.Bounds.Height));
                    box.Focus();
                    real.Settle();
                    var edge = box.GetVisualDescendants().OfType<KillerNotes.Controls.CutFace>().First(b => b.Name == "bd");
                    Assert.Same(real.Window.FindResource("PrimaryBrush"), edge.BorderBrush);   // the keyboard is here
                });
            }
            finally { Call("HideShortcutsOverlay"); await Task.Delay(400); real.Settle(); }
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
                Assert.Equal((theme, Now("CaptionHoverTextBrush")), (theme, ((ISolidColorBrush)button.Foreground!).Color));
                RealWindow.Shoot($"hover-{name}-{theme}", real.Window);
                await Task.CompletedTask;
            });
            real.Window.MouseMove(new Point(5, real.Window.Bounds.Height - 5));
            real.Settle();
        });
    }
}
