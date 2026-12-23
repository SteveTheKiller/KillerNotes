using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The menu on the tray icon, and what the dock or taskbar icon's right-click list does in the running app.</summary>
    public sealed class DockListTests
    {
        [Fact]
        public Task TheTrayMenuHasPicturesAndFollowsTheLanguage() => RealWindow.Run(real =>
        {
            // The tests share the window, and another one can have taken its icon off the application.
            const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            object tray = typeof(Shell.MainWindow).GetField("_tray", own)!.GetValue(real.Window)!;
            ((KillerFamily.Shell.KeptTrayIcon)tray.GetType().GetField("_icon", own)!.GetValue(tray)!).Remove();
            App.SetSetting("KeepTrayIcon", "1");
            var before = LocaleManager.Current;
            try
            {
                real.Window.ShowFromTray();
                var rows = TrayIcon.GetIcons(Application.Current!)!.Single().Menu!.Items.OfType<NativeMenuItem>().ToList();
                Assert.Equal(["Open KillerNotes", "Quick note", "Exit"], rows.Select(r => r.Header));
                Assert.All(rows, row => Assert.NotNull(row.Icon));
                Speak(Locale.De);
                Assert.Equal("Beenden", rows[2].Header);
            }
            finally { Speak(before); App.SetSetting("KeepTrayIcon", null); }

            // What the language menu does with a pick.
            void Speak(Locale language)
            {
                LocaleManager.Apply(language);
                typeof(Shell.MainWindow).GetMethod("LanguageChanged", own)!.Invoke(real.Window, null);
                real.Settle();
            }
        });

        [Fact]
        public Task NewNoteOpensOneWithTheKeyboardInItsTitle() => RealWindow.Run(async real =>
        {
            real.WriteNote("already here");
            long open = real.NoteId;
            real.Window.RunDockAction(DockList.New);
            await real.Until(() => real.NoteId != open, "the new note");
            Assert.True(real.Named<TextBox>("TitleBox").IsKeyboardFocusWithin);
        });

        [Fact]
        public Task TodaysNoteOpens() => RealWindow.Run(async real =>
        {
            real.WriteNote("already here");
            real.Window.RunDockAction(DockList.Today);
            await real.Until(() => real.Named<TextBox>("TitleBox").Text == DateTime.Now.ToString("yyyy-MM-dd"), "today's note");
        });

        [Fact]
        public Task SearchPutsTheKeyboardInTheSearchBoxAndClosesACardInFrontOfIt() => RealWindow.Run(async real =>
        {
            real.WriteNote("already here");
            var card = real.Named<Control>("AboutOverlay");
            real.Press(Avalonia.Input.Key.F12);
            await real.Until(() => card.IsVisible, "the About card");
            real.Window.RunDockAction(DockList.Search);
            await real.Until(() => !card.IsVisible, "the card to close");
            Assert.True(real.Named<TextBox>("SearchBox").IsKeyboardFocusWithin);
        });

        /// <summary>The dialog gets its answer first, and nothing happens behind it.</summary>
        [Fact]
        public Task AnOpenDialogStaysAndNoNoteIsMade() => RealWindow.Run(async real =>
        {
            real.WriteNote("already here");
            long open = real.NoteId;
            bool? stayed = null;
            Dispatcher.UIThread.Post(async () =>
            {
                AppSettingsDialog? dialog = null;
                for (int i = 0; i < 40 && dialog == null; i++)
                {
                    await Task.Delay(30);
                    dialog = ((IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!).Windows.OfType<AppSettingsDialog>().FirstOrDefault(w => w.IsVisible);
                }
                if (dialog == null) return;
                real.Window.RunDockAction(DockList.New);
                stayed = dialog.IsVisible && real.NoteId == open;
                dialog.Close();
            });
            real.Window.ShowAppSettings();
            await real.Until(() => stayed != null, "App Settings");
            Assert.True(stayed);
            Assert.Equal(open, real.NoteId);
        });

        /// <summary>On Wayland a window that comes back gets the keyboard a moment later. A password prompt opened before that
        /// loses it to the window behind it, and typing goes nowhere. A desktop can also refuse the keyboard, and then the
        /// prompt still opens. One put away again while it waits asks for nothing.</summary>
        [Theory]
        [InlineData("the dock's list", "arrives")]
        [InlineData("the dock's list", "refused")]
        [InlineData("the dock's list", "put away")]
        [InlineData("the quick note's Unlock", "arrives")]
        [InlineData("the quick note's Unlock", "put away")]
        public Task ThePasswordPromptWaitsForTheWindowToHaveTheKeyboard(string from, string keyboard) => RealWindow.Run(async real =>
        {
            const string password = "dock list test";
            const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            real.WriteNote("behind a password");
            var security = (Features.Security.SecurityController)typeof(Shell.MainWindow).GetField("_security", own)!.GetValue(real.Window)!;
            var impl = typeof(TopLevel).GetProperty("PlatformImpl", own)!.GetValue(real.Window)!;
            var activated = impl.GetType().GetProperty("Activated")!;
            var tell = (Action)activated.GetValue(impl)!;
            var windows = ((IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!).Windows;
            var prompts = new HashSet<PasswordDialog>();   // one that is closing can still be seen
            int asked = 0;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) => { foreach (var prompt in windows.OfType<PasswordDialog>().Where(w => w.IsVisible).ToList()) if (prompts.Add(prompt)) { asked++; prompt.Close(); } };
            NoteStore.SetPassword(password);
            try
            {
                Assert.True(security.LockNow(automatic: false));
                if (from != "the dock's list") real.Window.ShowQuickNote();
                real.Settle();
                real.Window.Hide();
                activated.SetValue(impl, null);
                timer.Start();
                if (from == "the dock's list") real.Window.RunDockAction(DockList.New);
                else real.Click(windows.OfType<QuickNoteWindow>().Single().FindControl<Button>("UnlockBtn")!);
                real.Settle();
                Assert.True(real.Window.IsVisible);
                Assert.Equal(0, asked);
                if (keyboard == "arrives") tell();
                if (keyboard == "put away") real.Window.Hide();
                for (int i = 0; i < 75 && asked == 0; i++) { real.Settle(); await Task.Delay(20); }   // the wait is at most a second
                Assert.Equal(keyboard == "put away" ? 0 : 1, asked);
                Assert.True(security.IsLocked);
            }
            finally
            {
                timer.Stop();
                activated.SetValue(impl, tell);
                foreach (var quick in windows.OfType<QuickNoteWindow>().ToList()) quick.Close();
                security.Unlock(password);
                NoteStore.SetPassword(null);
                real.Window.ShowFromTray();
                real.Window.Activate();
                real.Settle();
            }
        });
    }
}
