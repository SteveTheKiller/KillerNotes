using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using KillerFamily.Shell;
using KillerNotes.Controls;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>App Settings on a desktop with no tray, such as plain GNOME, says why the tray settings show nothing.</summary>
    public sealed class TrayNoteTests
    {
        [Theory]
        [InlineData(false, true)]
        [InlineData(true, false)]
        public Task TheTraySettingsSayWhenTheDesktopShowsNoIcons(bool desktopHasTray, bool noteShown) => RealWindow.Run(async real =>
        {
            var previous = CloseToTray.HasTray;
            CloseToTray.HasTray = () => Task.FromResult(desktopHasTray);
            bool? shown = null;
            try
            {
                // App Settings is modal, so the look happens inside it and closes it.
                Dispatcher.UIThread.Post(async () =>
                {
                    AppSettingsDialog? dialog = null;
                    for (int i = 0; i < 40 && dialog == null; i++)
                    {
                        await Task.Delay(30);
                        dialog = ((IClassicDesktopStyleApplicationLifetime)Avalonia.Application.Current!.ApplicationLifetime!)
                            .Windows.OfType<AppSettingsDialog>().FirstOrDefault(w => w.IsVisible);
                    }
                    if (dialog == null) return;
                    for (int i = 0; i < 6; i++) { real.Settle(); await Task.Delay(30); }
                    shown = dialog.FindControl<TextBlock>("NoTrayNote")!.IsVisible;
                    dialog.Close();
                });
                real.Window.ShowAppSettings();
                for (int i = 0; i < 20; i++) { real.Settle(); await Task.Delay(30); }
                Assert.Equal(noteShown, shown);
            }
            finally { CloseToTray.HasTray = previous; real.Window.Activate(); real.Settle(); }
        });
    }
}
