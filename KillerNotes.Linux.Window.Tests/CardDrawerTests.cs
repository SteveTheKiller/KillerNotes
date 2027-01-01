using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerFamily.Controls;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Editing a card's tiles opens the Hidden drawer beside it, as on Windows (Controls/CardBuilder.cs).</summary>
    public sealed class CardDrawerTests
    {
        [Fact]
        public Task EditingTheNoteCardOpensTheDrawerBesideIt() => RealWindow.Run(async real =>
        {
            // Menus stay inside the window here, so it needs room for the drawer beside the card.
            double width = real.Window.Width;
            real.Window.Width = 1800;
            real.WriteNote("hello");
            real.Click(real.Editor, MouseButton.Right);
            await real.Until(() => RealWindow.Shown<Control>().Any(c => c.GetValue(CardBuilder.EditDriverProperty) is not null), "the note card with editable tiles");
            real.Settle();
            var grid = RealWindow.Shown<Control>().First(c => c.GetValue(CardBuilder.EditDriverProperty) is not null);
            var card = TopLevel.GetTopLevel(grid)!;
            try
            {
                ((CardBuilder.EditDriver)grid.GetValue(CardBuilder.EditDriverProperty)!).Editing(true);
                for (int i = 0; i < 10; i++) { real.Settle(); await Task.Delay(40); }
                var popups = RealWindow.Shown<Control>().Select(TopLevel.GetTopLevel).Distinct().Where(t => t is not null && t != real.Window).ToList();
                for (int i = 0; i < popups.Count; i++) RealWindow.Shoot($"card-drawer-{i}", popups[i]!);
                var drawer = RealWindow.Shown<TextBlock>().First(t => t.Text == "Drag a tile here to hide it");
                var wrap = RealWindow.Shown<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Wrap");
                var driver = (CardBuilder.EditDriver)grid.GetValue(CardBuilder.EditDriverProperty)!;
                Assert.Contains("wrap", driver.Order());
                var from = wrap.PointToScreen(new Avalonia.Point(wrap.Bounds.Width / 2, wrap.Bounds.Height / 2));
                var to = drawer.PointToScreen(new Avalonia.Point(drawer.Bounds.Width / 2, drawer.Bounds.Height / 2));
                Assert.True(driver.Press(new(from.X, from.Y)), "Wrap picks up");
                for (int i = 1; i <= 8; i++) driver.Drag(new(from.X + (to.X - from.X) * i / 8.0, from.Y + (to.Y - from.Y) * i / 8.0));
                driver.Release(new(to.X, to.Y));
                for (int i = 0; i < 6; i++) { real.Settle(); await Task.Delay(40); }
                real.Shoot("card-drawer-window");
                Assert.DoesNotContain("wrap", driver.Order());
                // Reset puts the card back as it came, for the tests after this one.
                real.Click(RealWindow.Shown<Control>().First(c => c is TextBlock { Text: "Reset" } || c is Button b && Avalonia.Automation.AutomationProperties.GetName(b) == "Reset"));
                for (int i = 0; i < 4; i++) { real.Settle(); await Task.Delay(40); }
                Assert.Contains("wrap", driver.Order());
            }
            finally
            {
                ((CardBuilder.EditDriver)grid.GetValue(CardBuilder.EditDriverProperty)!).Editing(false);
                foreach (var menu in RealWindow.Shown<Control>().Select(c => c.ContextMenu).OfType<ContextMenu>().Where(m => m.IsOpen).ToList()) menu.Close();
                real.Press(Key.Escape);
                real.Window.Width = width;
                real.Settle();
            }
        });
    }
}
