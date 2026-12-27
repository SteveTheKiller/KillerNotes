using System.Threading.Tasks;
using Avalonia.Headless;
using Avalonia.Input;
using KillerNotes.Controls;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Ctrl+comma opens App Settings each time. The comma comes up while the dialog has the main window blocked, which never hears of it,
    /// and the next Ctrl+comma then counted as the same key still held.</summary>
    public sealed class SettingsShortcutTests
    {
        [Fact]
        public Task TheShortcutOpensAppSettingsAgainAfterItHasClosed() => RealWindow.Run(async real =>
        {
            void Shortcut() => real.Window.KeyPress(Key.OemComma, RawInputModifiers.Control, PhysicalKey.None, null);
            Task Escape(AppSettingsDialog dialog)
            {
                dialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
                return Task.CompletedTask;
            }
            await real.InDialog<AppSettingsDialog>(Shortcut, Escape);
            await real.InDialog<AppSettingsDialog>(Shortcut, Escape);
            real.Window.KeyRelease(Key.OemComma, RawInputModifiers.Control, PhysicalKey.None, null);
        });
    }
}
