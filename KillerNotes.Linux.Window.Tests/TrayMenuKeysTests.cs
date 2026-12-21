using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The tray menu's rows carry their shortcuts, as the Windows tray card's tiles show them: the desktop draws
    /// the menu, and one that shows shortcuts (KDE) shows these.</summary>
    public sealed class TrayMenuKeysTests
    {
        [Fact]
        public Task EachRowWithAShortcutCarriesIt() => RealWindow.Run(_ =>
        {
            var tray = new KillerFamily.Shell.KeptTrayIcon("KillerNotes", new Uri("avares://KillerNotes/Resources/kn-icon.png"), () => { }, () => { },
                [(() => "Quick note", () => { })], openKeys: () => Services.ShowWindowHotkey.Effective(null),
                rowKeys: [() => Services.QuickNoteHotkey.Effective(null)]);
            try
            {
                Assert.True(tray.Show("Open KillerNotes", "Exit"));
                var rows = TrayIcon.GetIcons(Application.Current!)!.Single().Menu!.Items.OfType<NativeMenuItem>().ToList();
                Assert.Equal(["Open KillerNotes", "Quick note", "Exit"], rows.Select(r => r.Header));
                // The app's own defaults, which name the Super key on Linux.
                Assert.Equal(new KeyGesture(Key.O, KeyModifiers.Alt | KeyModifiers.Meta), rows[0].Gesture);
                Assert.Equal(new KeyGesture(Key.N, KeyModifiers.Alt | KeyModifiers.Meta), rows[1].Gesture);
                Assert.Null(rows[2].Gesture);
            }
            finally { tray.Remove(); }
        });
    }
}
