using System.Reflection;
using Avalonia.Controls;
using Avalonia.Input;
using KillerFamily.Shell;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The keys that are the same in every Killer app: the theme and language menus, quitting, the sync window and the second key for redo.</summary>
    public sealed class SharedShortcutTests
    {
        private const RawInputModifiers AltShift = RawInputModifiers.Alt | RawInputModifiers.Shift, CtrlShift = RawInputModifiers.Control | RawInputModifiers.Shift;
        private const BindingFlags Own = BindingFlags.Instance | BindingFlags.NonPublic;

        [Fact]
        public Task TheThemeAndLanguageMenusHaveTheirNewKeysAndNotTheOldOnes() => RealWindow.Run(async real =>
        {
            foreach (var (menu, now, old, held) in new[] { ("ThemeMenu", Key.K, Key.A, CtrlShift), ("LangMenu", Key.J, Key.J, RawInputModifiers.Alt) })
            {
                var card = (ContextMenu)real.Window.GetType().GetField(menu, Own | BindingFlags.Public)!.GetValue(real.Window)!;
                bool IsOpen() => card.IsOpen;
                real.Press(old, held);
                await Task.Delay(100);
                Assert.False(IsOpen(), menu + " still opens with its old key");
                real.Press(now, AltShift);
                await real.Until(IsOpen, menu);
                card.Close();
                await real.Until(() => !IsOpen(), menu + " to close");
            }
        });

        [Theory]
        [InlineData(false)]
        [InlineData(true)]   // the shortcut list is open
        public Task QuitGoesTheWayOfTheIconsExitAndCanBeRefused(bool list) => RealWindow.Run(async real =>
        {
            var tray = (CloseToTray)typeof(MainWindow).GetField("_tray", Own)!.GetValue(real.Window)!;
            var asks = typeof(CloseToTray).GetField("_canExit", Own)!;
            var before = asks.GetValue(tray);
            int asked = 0;
            asks.SetValue(tray, new Func<bool>(() => { asked++; return false; }));
            try
            {
                if (list) { real.Press(Key.F1); await Task.Delay(300); }
                real.Press(Key.Q, RawInputModifiers.Control);
                await real.Until(() => asked > 0, "the question before quitting");
                Assert.Equal(1, asked);
                Assert.True(real.Window.IsVisible);
                real.Press(Key.Q, CtrlShift);
                Assert.Equal(1, asked);
            }
            finally
            {
                asks.SetValue(tray, before);
                if (list) { real.Press(Key.Escape); await Task.Delay(400); }
            }
        });

        [Fact]
        public Task RedoHasASecondKey() => RealWindow.Run(real =>
        {
            real.WriteNote("cables");
            real.Press(Key.Z, RawInputModifiers.Control);
            Assert.DoesNotContain("cables", real.Note);
            real.Press(Key.Z, CtrlShift);
            Assert.Contains("cables", real.Note);
        });

        /// <summary>The list and the map have them, with a name in every language, and the buttons say their keys.</summary>
        [Fact]
        public Task TheListTheMapAndTheButtonsNameThem() => RealWindow.Run(real =>
        {
            var table = ((Array)typeof(MainWindow).GetField("KsTable", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!).Cast<object>()
                .Select(row => (Keys: (string)row.GetType().GetProperty("Keys")!.GetValue(row)!, Label: (string)row.GetType().GetProperty("Label")!.GetValue(row)!)).ToList();
            foreach (var (keys, label) in new[] { ("Alt+Shift+K", "Str_KS_Theme"), ("Alt+Shift+J", "Str_TT_Language"), ("Ctrl+Q", "Str_Tray_Exit"), ("Alt+Shift+Y", "Str_Sync_Title"),
                         ("Ctrl+Z / Y / Ctrl+Shift+Z", "Str_KS_Undo"), ("Ctrl+Shift+U", "Str_Lock_Now"), ("Shift+F12", "Str_KS_ReleaseNotes") })
                Assert.Contains((keys, label), table);
            Assert.DoesNotContain(table, row => row.Keys == "Alt+J" || row.Keys == "Ctrl+Shift+A" && row.Label == "Str_KS_Theme");
            foreach (var (button, keys) in new[] { ("ThemeButton", "Alt+Shift+K"), ("LangButton", "Alt+Shift+J"), ("SyncButton", "Alt+Shift+Y") })
                Assert.Equal(keys, Avalonia.Automation.AutomationProperties.GetAcceleratorKey((Control)real.Window.FindName(button)!));
        });
    }
}
