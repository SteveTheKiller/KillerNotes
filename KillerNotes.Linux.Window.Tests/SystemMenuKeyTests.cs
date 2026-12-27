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

        /// <summary>After Size and Move the arrow keys do it, as on Windows. Enter keeps it, and Esc puts the window back.</summary>
        [Fact]
        public Task TheArrowKeysSizeAndMoveTheWindow() => RealWindow.Run(async real =>
        {
            async Task Choose(Key letter)
            {
                real.Press(Key.Space, RawInputModifiers.Alt);
                await real.Until(() => Card(real) is { IsOpen: true }, "the window card");
                real.Press(letter);
                await real.Until(() => Card(real)?.IsOpen != true, "the card to close");
            }
            var (size, place) = (real.Window.ClientSize, real.Window.Position);
            try
            {
                await Choose(Key.S);
                real.Press(Key.Right);
                real.Press(Key.Down);
                real.Press(Key.Down);
                real.Settle();
                Assert.Equal(new Avalonia.Size(size.Width + 10, size.Height + 20), real.Window.ClientSize);
                real.Press(Key.Escape);
                real.Settle();
                Assert.Equal(size, real.Window.ClientSize);

                await Choose(Key.M);
                real.Press(Key.Left);
                real.Press(Key.Enter);
                real.Press(Key.Left);   // the note has the keys again
                real.Settle();
                Assert.Equal(place.WithX(place.X - 10), real.Window.Position);
            }
            finally
            {
                real.Press(Key.Escape);
                (real.Window.Width, real.Window.Height, real.Window.Position) = (size.Width, size.Height, place);
                real.Settle();
            }
        });

        private static ContextMenu? Card(RealWindow real) =>
            real.Window.GetType().GetField("_sysMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(real.Window) as ContextMenu;
    }
}
