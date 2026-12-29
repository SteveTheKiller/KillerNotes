using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerFamily.Shell;
using KillerFamily.Windowing;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The main window opens where it was closed, as on Windows, and within reach when that screen is gone.</summary>
    public sealed class WindowPlaceTests
    {
        [Fact]
        public Task TheWindowComesBackWhereItWasClosed() => RealWindow.Run(async real =>
        {
            var window = Open(real);
            window.Position = new(130, 70);
            real.Settle();
            await CloseForGood(real, window);
            Assert.Equal("130,70,1010,710,0", App.GetSetting("WindowPlacement"));
        });

        [Theory]
        [InlineData(5000, 5000)]   // the only screen left is far to the right of where it was closed
        [InlineData(-1500, 10)]    // half off the side, where it can still be dragged
        public Task AWindowClosedOnAnUnpluggedScreenOpensWithinReach(int screen, int x) => RealWindow.Run(async real =>
        {
            var monitors = WorkAreaFit.Monitors;
            WorkAreaFit.Monitors = _ => [new(new(screen, 0, 1920, 1080), new(screen, 0, 1920, 1040), 1)];
            MainWindow? window = null;
            try
            {
                window = Open(real);
                for (var wait = Stopwatch.StartNew(); wait.ElapsedMilliseconds < 1500; await Task.Delay(20)) real.Settle();
                Assert.Equal((x, 20, 1010, 710), (window.Position.X, window.Position.Y, window.Width, window.Height));
            }
            finally
            {
                WorkAreaFit.Monitors = monitors;
                if (window != null) await CloseForGood(real, window);
            }
        });

        /// <summary>An X11 desktop forgets a window's state as it hides, and under Wayland one shown again is a new window. A
        /// window in this test keeps its state, so the test takes it away as they do.</summary>
        [Theory]
        [InlineData(false, WindowState.Maximized)]
        [InlineData(false, WindowState.FullScreen)]
        [InlineData(false, WindowState.Normal)]
        [InlineData(true, WindowState.Maximized)]
        [InlineData(true, WindowState.FullScreen)]
        [InlineData(true, WindowState.Normal)]
        public Task AWindowComesBackFromTheTrayAsItWas(bool wayland, WindowState before) => RealWindow.Run(async real =>
        {
            App.SetSetting(CloseToTray.SettingName, "1");
            App.OnWayland = wayland;
            string place = "10,20,1010,710," + (before == WindowState.Maximized ? 1 : 0);
            MainWindow? window = null;
            try
            {
                window = Open(real);
                window.PropertyChanged += (_, e) => { if (!wayland && e.Property == Avalonia.Visual.IsVisibleProperty && !window.IsVisible) window.WindowState = WindowState.Normal; };
                window.Opened += (_, _) => { if (wayland) window.WindowState = WindowState.Normal; };
                window.WindowState = before;
                if (before != WindowState.Normal) (window.Width, window.Height) = (1600, 900);   // as the desktop does
                real.Settle();
                foreach (string time in new[] { "first", "second" })
                {
                    window.Close();
                    real.Settle();
                    Assert.False(window.IsVisible, time);
                    Assert.Equal(place, App.GetSetting("WindowPlacement"));   // logging out now leaves it at that
                    window.ShowFromTray();
                    real.Settle();
                    Assert.Equal((time, true, before), (time, window.IsVisible, window.WindowState));
                    // Under X11 a window that asks for its normal size just then is drawn smaller than the desktop makes it.
                    if (before != WindowState.Normal && !wayland) Assert.Equal(1600, window.Width);
                }
                window.WindowState = WindowState.Normal;
                real.Settle();
                Assert.Equal((10, 20, 1010, 710), (window.Left, window.Top, window.Width, window.Height));
            }
            finally
            {
                App.OnWayland = false;
                App.RemoveSetting(CloseToTray.SettingName);
                if (window != null) await CloseForGood(real, window);
            }
            Assert.Equal("10,20,1010,710,0", App.GetSetting("WindowPlacement"));
        });

        [Fact]
        public Task AMaximizedWindowThatEndsInTheTrayKeepsItsPlace() => RealWindow.Run(async real =>
        {
            App.SetSetting(CloseToTray.SettingName, "1");
            var window = Open(real, maximized: true);
            window.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Visual.IsVisibleProperty && !window.IsVisible) window.WindowState = WindowState.Normal; };
            (window.Width, window.Height) = (1600, 900);
            real.Settle();
            window.Close();
            real.Settle();
            Assert.False(window.IsVisible);
            App.RemoveSetting(CloseToTray.SettingName);   // the close is meant, as when logging out
            await CloseForGood(real, window);
            Assert.Equal("10,20,1010,710,1", App.GetSetting("WindowPlacement"));
        });

        /// <summary>Under Wayland a window can't be maximized before it is there, and comes up Normal. Asked to start minimized
        /// too, it still is.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task OnWaylandAWindowClosedMaximizedOpensMaximized(bool minimized) => RealWindow.Run(async real =>
        {
            App.SetSetting("WindowPlacement", "10,20,1010,710,1");
            App.OnWayland = true;
            var window = new MainWindow();
            try
            {
                if (minimized) KillerFamily.Windowing.MinimizedStart.StartMinimized(window, App.OnWayland);
                window.Opened += (_, _) => window.WindowState = WindowState.Normal;
                window.Show();
                real.Settle();
                if (minimized)
                {
                    Assert.Equal(WindowState.Minimized, window.WindowState);
                    window.ShowFromTray();
                    real.Settle();
                }
                Assert.Equal(WindowState.Maximized, window.WindowState);
                window.WindowState = WindowState.Normal;
                real.Settle();
                Assert.Equal((1010, 710), (window.Width, window.Height));
            }
            finally { App.OnWayland = false; await CloseForGood(real, window); }
        });

        /// <summary>Its button restores it then, so it shows that mark and says so before anything changes the window.</summary>
        [Theory]
        [InlineData(false, true)]
        [InlineData(true, true)]
        [InlineData(false, false)]
        public Task TheMaximizeButtonIsRightAsTheWindowOpens(bool wayland, bool maximized) => RealWindow.Run(async real =>
        {
            App.OnWayland = wayland;
            MainWindow? window = null;
            try
            {
                window = Open(real, maximized);
                Assert.Equal(maximized ? WindowState.Maximized : WindowState.Normal, window.WindowState);
                var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "MaximizeBtn");
                Assert.Contains(maximized ? "\uE923" : "\uE922", button.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
                Assert.Equal((maximized ? "Restore" : "Maximize", maximized ? "Restore" : "Maximize"), (Tip(real, button), Avalonia.Automation.AutomationProperties.GetName(button)));

                window.WindowState = maximized ? WindowState.Normal : WindowState.Maximized;
                real.Settle();
                Assert.Equal((maximized ? "Maximize" : "Restore", maximized ? "Maximize" : "Restore"), (Tip(real, button), Avalonia.Automation.AutomationProperties.GetName(button)));
            }
            finally
            {
                App.OnWayland = false;
                if (window != null) await CloseForGood(real, window);
            }
        });

        /// <summary>The tip's first line. Its words load as it shows, and the shortcut stands below them.</summary>
        private static string? Tip(RealWindow real, Button button)
        {
            ToolTip.SetIsOpen(button, true);
            real.Settle();
            var lines = Assert.IsAssignableFrom<Panel>(ToolTip.GetTip(button));
            string? words = ((TextBlock)lines.Children[0]).Text;
            ToolTip.SetIsOpen(button, false);
            real.Settle();
            return words;
        }

        private static MainWindow Open(RealWindow real, bool maximized = false)
        {
            App.SetSetting("WindowPlacement", "10,20,1010,710," + (maximized ? 1 : 0));
            var window = new MainWindow();
            window.Show();
            real.Settle();
            return window;
        }

        private static async Task CloseForGood(RealWindow real, MainWindow window)
        {
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            window.Close();
            await real.Until(() => closed, "the window to close");
            Assert.False(NoteStore.IsOpen);   // the close saved the open note and then closed the notepad
            NoteStore.Open();   // closing it closed the notepad, which the other tests' window still uses
        }
    }
}
