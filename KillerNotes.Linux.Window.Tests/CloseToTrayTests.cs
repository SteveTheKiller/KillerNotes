using Avalonia.Controls;
using KillerFamily.Shell;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>With "Close to tray" on, the title bar's X puts the window away and the app keeps running.</summary>
    public sealed class CloseToTrayTests
    {
        [Fact]
        public Task TheTitleBarsCloseButtonPutsTheWindowAway() => RealWindow.Run(async real =>
        {
            bool closed = false;
            var asked = new List<string>();
            void Closed(object? sender, EventArgs e) => closed = true;
            void Closing(object? sender, WindowClosingEventArgs e) => asked.Add($"{e.CloseReason}, called off: {e.Cancel}");
            real.Window.Closed += Closed;
            real.Window.Closing += Closing;
            App.SetSetting(CloseToTray.SettingName, "1");
            try
            {
                real.Click(real.Named<Button>("CloseBtn"));
                for (int i = 0; i < 40; i++) { real.Settle(); await Task.Delay(20); }   // longer than the close fade
                Assert.False(closed, string.Join("; ", asked));
                Assert.False(real.Window.IsVisible, string.Join("; ", asked));
            }
            finally
            {
                App.RemoveSetting(CloseToTray.SettingName);
                real.Window.Closed -= Closed;
                real.Window.Closing -= Closing;
                real.Window.ShowFromTray();
                real.Settle();
            }
        });

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task ExitEndsItAllTheSame(bool fromTheTray) => RealWindow.Run(async real =>
        {
            var window = new Shell.MainWindow();
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            window.Show();
            real.Settle();
            App.SetSetting(CloseToTray.SettingName, "1");
            try
            {
                if (fromTheTray) { window.Close(); real.Settle(); Assert.False(window.IsVisible); }
                window.ExitForGood();
                for (int i = 0; i < 60 && !closed; i++) { real.Settle(); await Task.Delay(20); }   // longer than the close fade
                Assert.True(closed);
            }
            finally
            {
                App.RemoveSetting(CloseToTray.SettingName);
                if (!closed) { window.Close(); await real.Until(() => closed, "the window to close"); }
                NoteStore.Open();   // closing it closed the notepad, which the other tests' window still uses
            }
        });
    }
}
