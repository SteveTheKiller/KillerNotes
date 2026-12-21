using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    // A plain text box's right-click card is the family's: Cut, Copy and Paste over Undo, Redo and Select all.
    public sealed class TextBoxCardTests
    {
        [Theory]
        [InlineData(Services.Theme.Dark)]
        [InlineData(Services.Theme.SE98)]
        public Task ARightClickedTextBoxGetsTheSixTileCard(Services.Theme theme) => RealWindow.Run(async real =>
        {
            var previous = Services.ThemeManager.Current;
            Services.ThemeManager.Apply(theme);
            for (int i = 0; i < 8; i++) { real.Settle(); await Task.Delay(40); }   // the theme moves the box; click where it lands
            var box = real.Named<TextBox>("SearchBox");
            real.Click(box);
            real.Type("hello");
            box.SelectionStart = box.SelectionEnd = 0;
            // The first right-click opens it. The card used to be made during that click, too late to open, so only a second one did.
            real.Click(box, MouseButton.Right);
            await real.Until(() => box.ContextMenu is { IsOpen: true, Tag: "TextInputCard" }, "the text box card on the first right-click");
            real.Settle();
            try
            {
                var menu = box.ContextMenu!;
                RealWindow.Shoot($"textcard-linux-{theme}", TopLevel.GetTopLevel(menu)!);
                var tiles = menu.GetVisualDescendants().OfType<Button>().Where(b => AutomationProperties.GetName(b) is { Length: > 0 }).ToList();
                Assert.Equal(new[] { "Cut", "Copy", "Paste", "Undo", "Redo", "Select all" }, tiles.Select(b => AutomationProperties.GetName(b)));
                var top = tiles.Take(3).Select(b => b.TranslatePoint(default, menu)!.Value.Y).Distinct().ToList();
                var bottom = tiles.Skip(3).Select(b => b.TranslatePoint(default, menu)!.Value.Y).Distinct().ToList();
                Assert.Single(top);
                Assert.Single(bottom);
                Assert.True(bottom[0] > top[0], "Undo, Redo and Select all sit under Cut, Copy and Paste");
                Assert.False(tiles[0].IsEnabled, "Cut is dimmed with nothing selected");
                Assert.False(tiles[1].IsEnabled, "Copy is dimmed with nothing selected");
                real.Click(tiles[5]);
                await real.Until(() => box.SelectionEnd - box.SelectionStart == "hello".Length, "Select all to select the box's text");
            }
            finally
            {
                if (box.ContextMenu is { IsOpen: true } open) open.Close();
                box.Text = "";
                Services.ThemeManager.Apply(previous);
                real.Settle();
            }
        });
    }
}
