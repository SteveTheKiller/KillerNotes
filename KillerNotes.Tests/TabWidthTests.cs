using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using KillerNotes.Controls;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// Two sibling apps froze at one certain width, where the tabs fit the title bar only as long as they weren't in it. So the
    /// real window goes through every pixel around the width where they move, down and up again, and they move once each way.
    /// The Linux window has the same test (TitleTabTests). The screen's own scale is the one of the machine it runs on.
    /// </summary>
    [Collection("Application resources")]
    public sealed class TabWidthTests
    {
        [Theory]
        [InlineData(Theme.Dark, 1.00)]
        [InlineData(Theme.Dark, 1.25)]
        [InlineData(Theme.Dark, 1.50)]
        [InlineData(Theme.SE98, 1.00)]
        [InlineData(Theme.SE98, 1.25)]
        [InlineData(Theme.SE98, 1.50)]
        public void TheTabsMoveOnceAtEveryWidth(Theme theme, double scale) => CardColorBehaviorTests.WithShell((window, host) => Sweep(window, host, theme, scale));

        internal static void Sweep(MainWindow window, IGroupManagerHost host, Theme theme, double scale)
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            const int around = 30;
            void Call(string name, params object[] args) =>
                typeof(MainWindow).GetMethods(any).First(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(window, args);
            void Settle()
            {
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                window.UpdateLayout();
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            }
            Theme previous = ThemeManager.Current;
            var strip = (NoteTabStrip)window.FindName("NoteTabBar");
            object title = window.FindName("NotesTitleBar");
            object place = strip.Parent;
            int moves = 0;
            // Each move is followed by a layout, so none goes by unseen, not even several at one width.
            void Look(object? sender, EventArgs e)
            {
                if (ReferenceEquals(place, strip.Parent)) return;
                place = strip.Parent;
                if (++moves > 100) throw new InvalidOperationException($"The tabs keep moving at {window.Width}.");
            }
            bool Up() => ReferenceEquals(strip.Parent, title);
            void Resize(double wide) { window.Width = wide; Settle(); }
            try
            {
                window.Width = 2000; window.Height = 800;
                window.Show();
                Call("SetTabPlacement", false);
                Call("SetTabsInTitleBar", true);
                ThemeManager.Apply(theme);
                Call("ApplyAppScale", scale, false);
                var notes = Enumerable.Range(1, 12).Select(i => NoteStore.Create("Width note " + i)).ToList();
                Call("RefreshList", false);
                window.LayoutUpdated += Look;
                double edge = 0;
                foreach (int open in new[] { 12, 2, 1 })
                {
                    Resize(2000);
                    foreach (long id in notes.Take(open)) { host.OpenNote(id); Settle(); }
                    if (open == 1) Call("CloseTabsBut", notes[0]);
                    else foreach (long id in notes.Skip(open)) Call("CloseTab", id);
                    Call("AfterTabsChanged");
                    Settle();
                    if (open > 1)
                    {
                        Assert.True(Up(), $"{open} notes: the tabs aren't in the title bar of a window 2000 wide.");
                        for (edge = 2000; Up() && edge > window.MinWidth + 20; edge -= 20) Resize(edge - 20);
                        Assert.False(Up(), $"{open} notes: the tabs never left the title bar.");
                    }
                    Resize(edge + around);
                    double down = 0, up = 0;
                    moves = 0;
                    for (double wide = edge + around; wide >= edge - around; wide--)
                    {
                        int was = moves;
                        Resize(wide);
                        if (moves > was) down = wide;
                    }
                    // With one note open the strip is hidden, and its place may still change once with nothing to see.
                    Assert.True(open > 1 ? moves == 1 : moves <= 1, $"{open} notes: the tabs moved {moves} times on the way down, last at {down}.");
                    moves = 0;
                    for (double wide = edge - around; wide <= edge + around; wide++)
                    {
                        int was = moves;
                        Resize(wide);
                        if (moves > was) up = wide;
                    }
                    Assert.True(open > 1 ? moves == 1 : moves <= 1, $"{open} notes: the tabs moved {moves} times on the way up, last at {up}.");
                    Assert.Equal(open > 1, strip.IsVisible);
                    if (open == 1) continue;
                    Assert.True(Math.Abs(up - down) <= 2, $"{open} notes: the tabs leave at {down} and come back at {up}.");

                    // Maximized and back at the widths on both sides of it, and then nothing moves by itself any more.
                    foreach (double wide in new[] { down - 1, down, up, up + 1 })
                    {
                        Resize(wide);
                        bool there = Up();
                        foreach (var state in new[] { WindowState.Maximized, WindowState.Normal })
                        {
                            window.WindowState = state;
                            for (int i = 0; i < 3; i++) Settle();
                            moves = 0;
                            for (int i = 0; i < 5; i++) Settle();
                            Assert.True(moves == 0, $"{open} notes at {wide}, {state}: the tabs moved {moves} times by themselves.");
                        }
                        Resize(wide);
                        Assert.Equal(there, Up());
                    }
                }
            }
            finally
            {
                window.LayoutUpdated -= Look;
                window.WindowState = WindowState.Normal;
                Call("ApplyAppScale", 1.0, false);
                Call("SetTabsInTitleBar", false);
                ThemeManager.Apply(previous);
            }
        }
    }
}
