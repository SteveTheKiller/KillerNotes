using System;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using KillerFamily.Compat;
using KillerNotes.Controls;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;
using Grid = Avalonia.Controls.Grid;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The main window fades and then closes. It never stays open unseen.</summary>
    public sealed class WindowCloseTests
    {
        /// <summary>A second main window, closed by the test. Closing it closes the notepad, which the other tests still use.</summary>
        private static Task OnAWindow(Func<RealWindow, MainWindow, Func<bool>, Task> test) => RealWindow.Run(async real =>
        {
            var window = new MainWindow();
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            window.Show();
            for (int i = 0; i < 20; i++) { real.Settle(); await Task.Delay(20); }   // it fades in first
            try { await test(real, window, () => closed); }
            finally
            {
                (Anim.Speed, Anim.Enabled) = (1, true);
                if (!closed) { window.Close(); await real.Until(() => closed, "the window to close"); }
                NoteStore.Open();
                real.Window.Activate();
                real.Settle();
            }
        });

        private static Grid Root(MainWindow window) => window.FindControl<Grid>("RootGrid")!;

        [Fact]
        public Task ItFadesAndThenCloses() => OnAWindow(async (real, window, closed) =>
        {
            Anim.Speed = .3;
            window.Close();
            await real.Until(() => window.Opacity * Root(window).Opacity < .9, "the fade");
            Assert.False(closed());
            await real.Until(closed, "the window to close");
        });

        [Fact]
        public Task ItClosesWhenItsFadeIsLost() => OnAWindow(async (real, window, closed) =>
        {
            window.Close();
            Root(window).BeginAnimation(Visual.OpacityProperty, null);
            window.BeginAnimation(Visual.OpacityProperty, null);
            await real.Until(closed, "the window to close");
        });

        [Fact]
        public Task WithoutAnimationsItClosesAtOnce() => OnAWindow((_, window, closed) =>
        {
            Anim.Enabled = false;
            window.Close();
            Assert.True(closed());
            return Task.CompletedTask;
        });

        /// <summary>The save after the fade can fail where the one before it didn't.</summary>
        [Fact]
        public Task ItComesBackWhenItCantSaveAnymore() => OnAWindow(async (real, window, closed) =>
        {
            var broken = typeof(MainWindow).GetField("_loadFailed", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var dirty = typeof(MainWindow).GetField("_dirty", BindingFlags.Instance | BindingFlags.NonPublic)!;
            window.Close();
            (bool, bool) was = ((bool)broken.GetValue(window)!, (bool)dirty.GetValue(window)!);
            broken.SetValue(window, true);
            dirty.SetValue(window, true);
            try
            {
                for (int i = 0; i < 40; i++) { real.Settle(); await Task.Delay(20); }   // longer than the fade
                Assert.False(closed());
                Assert.True(window.Opacity == 1 && Root(window).Opacity == 1, $"The window is open and can't be seen: {window.Opacity}, {Root(window).Opacity}");
            }
            finally { broken.SetValue(window, was.Item1); dirty.SetValue(window, was.Item2); }

            // The next close fades again.
            Anim.Speed = .3;
            window.Close();
            Assert.False(closed());
            await real.Until(closed, "the window to close");
        });
    }
}
