using System.Reflection;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Alt+Space opens the window card, and Windows' letters carry out its commands, as the shortcut list says
    /// (Shell/ShortcutsTable.cs: Alt+Space, R / M / S / N / X). The letter used to read as Alt+letter: the card is drawn
    /// in the window, its keys don't pass through the window, and the kit kept the Alt from Alt+Space.</summary>
    public sealed class SystemMenuKeyTests
    {
        [Theory]
        [InlineData(Key.X, WindowState.Maximized, WindowState.Normal)]
        [InlineData(Key.R, WindowState.Normal, WindowState.Maximized)]
        [InlineData(Key.N, WindowState.Minimized, WindowState.Normal)]
        public Task AltSpaceAndALetterDoesTheCommand(Key letter, WindowState after, WindowState from) => RealWindow.Run(async real =>
        {
            real.Window.WindowState = from;
            for (int i = 0; i < 6; i++) { real.Settle(); await Task.Delay(40); }
            try
            {
                real.Press(Key.Space, RawInputModifiers.Alt);
                await real.Until(() => Card(real) is { IsOpen: true }, "the window card on Alt+Space");
                real.Press(letter);
                await real.Until(() => real.Window.WindowState == after, $"{letter} to make the window {after}");
                Assert.False(Card(real)?.IsOpen == true, "the card closes once its command is done");
            }
            finally
            {
                if (Card(real) is { IsOpen: true } open) open.Close();
                real.Window.WindowState = WindowState.Normal;
                for (int i = 0; i < 6; i++) { real.Settle(); await Task.Delay(40); }
            }
        });

        private static ContextMenu? Card(RealWindow real) =>
            real.Window.GetType().GetField("_sysMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(real.Window) as ContextMenu;
    }
}
