using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.VisualTree;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>What a screen reader says for the buttons of the main window.</summary>
    public sealed class ButtonNameTests
    {
        [Fact]
        public Task NoButtonReadsAsItsShortcutAlone() => RealWindow.Run(async real =>
        {
            await Task.Delay(500);
            real.Settle();
            Assert.Equal("", OnlyShortcuts(real));
            Assert.Equal("Filters and saved searches", Name(real, "SearchFilterBtn"));
            Assert.Equal("Replace across all notes", Name(real, "SidebarReplaceBtn"));
            try
            {
                LocaleManager.Apply(Locale.De);
                await Task.Delay(500);
                real.Settle();
                Assert.Equal("", OnlyShortcuts(real));
                foreach (var (button, text) in new[] { ("SearchFilterBtn", "Str_TT_SearchFilters"), ("SidebarReplaceBtn", "Str_TT_SidebarReplace") })
                    Assert.Equal(real.Window.FindResource(text), Name(real, button));
            }
            finally { LocaleManager.Apply(Locale.EnUS); }
        });

        private static string Name(RealWindow real, string button) =>
            ControlAutomationPeer.CreatePeerForElement((Avalonia.Controls.Control)real.Window.FindName(button)!).GetName();

        private static string OnlyShortcuts(RealWindow real) => string.Join("\n", real.Window.GetVisualDescendants().OfType<Avalonia.Controls.Button>()
            .Select(button => (button.Name, Says: ControlAutomationPeer.CreatePeerForElement(button).GetName() ?? ""))
            .Where(button => Regex.IsMatch(button.Says, @"^((Ctrl|Alt|Shift|Strg|Umschalt)\+|F\d+$)"))
            .Select(button => $"{button.Name} says {button.Says}"));
    }
}
