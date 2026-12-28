using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The keyboard view of the F1 card without a mouse.</summary>
    public sealed class KeyboardMapTests
    {
        [Fact]
        public Task TabStopsOnTheLitKeysAndTheLineSaysWhatEachDoes() => RealWindow.Run(async real =>
        {
            Call(real, "ToggleShortcutsOverlay");
            Call(real, "ApplyShortcutView", true, false);
            await Task.Delay(400);
            real.Settle();
            try
            {
                var board = real.Named<Panel>("ShortcutKeyboardHost");
                var line = board.Children.OfType<TextBlock>().Last();
                board.GetVisualDescendants().OfType<Button>().Last().Focus();
                real.Press(Avalonia.Input.Key.Tab);
                var key = Assert.IsAssignableFrom<Border>(real.Window.FocusManager!.GetFocusedElement());
                Assert.Equal("Esc", Cap(key));
                string text = line.Text!;
                Assert.Contains(" :: ", text);
                Assert.Equal("Esc   " +text[(text.IndexOf(" :: ") + 4)..], ControlAutomationPeer.CreatePeerForElement(key).GetName());

                // A key that does nothing is no stop and has no name.
                var keys = board.GetVisualDescendants().OfType<Border>().Where(b => b.GetType().Name == "KeyCap").ToList();
                Assert.All(keys, k => Assert.Equal(k.Focusable, ControlAutomationPeer.CreatePeerForElement(k).GetName() is { Length: > 0 }));
                Assert.Contains(keys, k => !k.Focusable);

                // Another layer has its own keys and names.
                Assert.False(Key("N").Focusable);
                Layer("Ctrl");
                Assert.StartsWith("Ctrl+N   ", ControlAutomationPeer.CreatePeerForElement(Key("N")).GetName());
                Assert.True(Key("N").Focus());
                real.Settle();
                Assert.Contains(" :: ", line.Text);

                // A look at a layer where the key does nothing leaves the keyboard on it, and it stops being a stop afterwards.
                Layer("Base");
                Assert.Equal(" ", line.Text);
                Assert.Same(Key("N"), real.Window.FocusManager!.GetFocusedElement());
                Key("F1").Focus();
                Assert.False(Key("N").Focusable);

                Border Key(string cap) => keys.First(k => Cap(k) == cap);
                void Layer(string name)
                {
                    var type = real.Window.GetType().GetNestedType("KbLayer", BindingFlags.NonPublic)!;
                    Call(real, "SetKbLayer", System.Enum.Parse(type, name));
                    real.Settle();
                }
            }
            finally { Call(real, "FadeOverlayOut", real.Named<Control>("ShortcutsOverlay")); await Task.Delay(400); }
        });

        private static string? Cap(Border key) => key.GetVisualDescendants().OfType<TextBlock>().First().Text;

        private static object? Call(RealWindow real, string name, params object?[] with) =>
            real.Window.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .First(m => m.Name == name && m.GetParameters().Length == with.Length).Invoke(real.Window, with);
    }
}
