using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using KillerNotes.Controls;
using KillerNotes.Controls.Sketch;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A closed tab fades out and then the others slide over, and a new one fades in (KillerUI Controls/TabGlide.cs).</summary>
    public sealed class TabMotionTests
    {
        private static void Call(RealWindow real, string method, params object?[] with) =>
            typeof(MainWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, with);

        private static NoteTabStrip Strip(RealWindow real) => real.Find<NoteTabStrip>().Single();
        private static NoteTabSet Set(RealWindow real) => Strip(real).Set!;
        private static Control Cell(RealWindow real, NoteTab tab) => (Control)Strip(real).TabItems.ContainerFromItem(tab)!;
        private static double X(RealWindow real, NoteTab tab) => Cell(real, tab).TranslatePoint(new Point(), Strip(real).TabItems)!.Value.X;

        /// <summary>Until every tab is fully there and has stopped moving, however long that takes.</summary>
        private static async Task Rest(RealWindow real)
        {
            double[]? last = null;
            int still = 0;
            await real.Until(() =>
            {
                var cells = Set(real).Tabs.Select(tab => Strip(real).TabItems.ContainerFromItem(tab)).ToList();
                bool there = cells.All(cell => cell is { Opacity: 1 });
                double[] now = there ? [.. Set(real).Tabs.Select(tab => InWindow(real, tab))] : [];
                still = there && last?.SequenceEqual(now) == true ? still + 1 : 0;
                last = now;
                return still >= 8;
            }, "the tabs to rest", 30);
        }

        /// <summary>A closed tab can't be clicked until its fade is over, and then it is gone or back.</summary>
        private static Task FadeEnds(RealWindow real, Control cell) => real.Until(() => cell.IsHitTestVisible, "the fade to end", 30);

        /// <summary>The window stays for the next test, so the look at each layout has to end.</summary>
        private static async Task AtEachLayout(RealWindow real, Action look, Func<Task> during)
        {
            var strip = Strip(real).TabItems;
            void Look(object? sender, EventArgs e) => look();
            strip.LayoutUpdated += Look;
            try { await during(); }
            finally { strip.LayoutUpdated -= Look; }
        }

        /// <summary>Tabs in the row above the page or in the title bar, and motions so slow that a busy computer can't miss one between two looks.</summary>
        private static Task With(int tabs, Func<RealWindow, Task> test, Theme? theme = null) => RealWindow.Run(async real =>
        {
            var was = ThemeManager.Current;
            double wide = real.Window.Width;
            async Task Shut(int left)
            {
                while (Set(real).Tabs.Count > left)
                {
                    int count = Set(real).Tabs.Count;
                    real.Press(Key.W, RawInputModifiers.Control);
                    await real.Until(() => Set(real).Tabs.Count < count, "a tab to close");
                }
            }
            try
            {
                await Shut(1);
                real.Window.Width = 1700;
                if (theme is { } wanted) ThemeManager.Apply(wanted);
                while (Set(real).Tabs.Count < tabs) real.WriteNote("a note in a tab");
                await Rest(real);
                Anim.Speed = .05;
                await test(real);
            }
            finally
            {
                Anim.Speed = 1;
                AnimationSwitch.On = true;
                await Rest(real);
                await Shut(1);
                Call(real, "SetTabsInTitleBar", true);
                ThemeManager.Apply(was);
                real.Window.Width = wide;
                await Rest(real);
            }
        });

        private static double InWindow(RealWindow real, NoteTab tab) => Cell(real, tab).TranslatePoint(new Point(), real.Window)!.Value.X;

        /// <summary>In the row above the page the tabs start at the left, so the ones after the closed tab come over. In the
        /// title bar they end at the right, so the ones before it do, and the others mustn't stir.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task AClosedTabFadesAndThenTheOthersSlideOver(bool titleBar) => With(4, async real =>
        {
            Call(real, "SetTabsInTitleBar", titleBar);
            await Rest(real);
            var tabs = Set(real).Tabs.ToArray();
            var cell = Cell(real, tabs[1]);
            NoteTab[] move = titleBar ? [tabs[0]] : [tabs[2], tabs[3]], stay = titleBar ? [tabs[2], tabs[3]] : [tabs[0]];
            var before = tabs.ToDictionary(tab => tab, tab => InWindow(real, tab));
            double by = titleBar ? cell.Bounds.Width : -cell.Bounds.Width;
            Call(real, "CloseTab", tabs[1].NoteId);
            await real.Until(() => cell.Opacity is > 0 and < 1, "the tab to fade", 30);
            Assert.Equal(4, Set(real).Tabs.Count);
            Assert.All(tabs, tab => Assert.Equal(before[tab], InWindow(real, tab), 1));
            await real.Until(() => Set(real).Tabs.Count == 3, "the tab to go", 30);
            var seen = new List<double>();
            for (int i = 0; i < 1000 && (seen.Count == 0 || Math.Abs(seen[^1]) < Math.Abs(by) - .5); i++)
            {
                real.Settle();
                seen.Add(InWindow(real, move[0]) - before[move[0]]);
                Assert.All(move, tab => Assert.InRange((InWindow(real, tab) - before[tab]) / by, -.01, 1.01));
                Assert.All(stay, tab => Assert.Equal(before[tab], InWindow(real, tab), 1));
                await Task.Delay(15);
            }
            Assert.True(seen.Count(x => Math.Abs(x) > 1 && Math.Abs(x) < Math.Abs(by) - 1) > 1, "it slid: " + string.Join(" ", seen));
            await Rest(real);
            Assert.All(move, tab => Assert.Equal(before[tab] + by, InWindow(real, tab), 1));
            Assert.All(Set(real).Tabs, tab => Assert.Equal(1, Cell(real, tab).Opacity));
        });

        [Fact]
        public Task ANewTabInTheTitleBarPushesTheOthersOver() => With(3, async real =>
        {
            var tabs = Set(real).Tabs.ToArray();
            var before = tabs.ToDictionary(tab => tab, tab => InWindow(real, tab));
            double wide = Cell(real, tabs[0]).Bounds.Width;
            var seen = new List<double>();
            await AtEachLayout(real, () => { if (Set(real).Tabs.Count == 4) seen.Add((InWindow(real, tabs[0]) - before[tabs[0]]) / wide); }, async () =>
            {
                real.WriteNote("one more");
                await Rest(real);
            });
            Assert.All(tabs, tab => Assert.Equal(before[tab] - wide, InWindow(real, tab), 1));
            Assert.All(seen, x => Assert.InRange(x, -1.01, .01));
            Assert.True(seen.Count(x => x is > -.95 and < -.05) > 1, "it slid: " + string.Join(" ", seen));
        });

        [Fact]
        public Task ANewTabFadesIn() => With(3, async real =>
        {
            double least = 1;
            await AtEachLayout(real, () => { if (Set(real).Tabs.Count == 4 && Strip(real).TabItems.ContainerFromItem(Set(real).Tabs[3]) is { } cell) least = Math.Min(least, cell.Opacity); }, async () =>
            {
                real.WriteNote("one more");
                await Rest(real);
            });
            Assert.InRange(least, 0, .9);
            Assert.Equal(1, Cell(real, Set(real).Tabs.Last()).Opacity);
        });

        [Fact]
        public Task WhatIsTypedWhileTheOpenNotesTabFadesIsSaved() => With(3, async real =>
        {
            long id = real.NoteId;
            Call(real, "CloseTab", id);
            real.Named<TextBox>("TitleBox").Text = "typed at the last moment";
            await real.Until(() => real.NoteId != id, "the next note to open", 30);
            Assert.Equal("typed at the last moment", NoteStore.GetNote(id)!.Title);
        });

        /// <summary>The link belongs into the note that it was asked for, not into the one behind it.</summary>
        [Fact]
        public Task ADialogOpenedWhileTheTabFadesKeepsTheNoteOpen() => With(3, async real =>
        {
            long id = real.NoteId;
            var tab = Set(real).Find(id)!;
            var cell = Cell(real, tab);
            // In one go and slower still, or the tab can be gone before the dialog is there: it reads the clipboard first,
            // and the window goes on working meanwhile. A link for a note that is gone is turned down (IsStillOpen).
            Anim.Speed = .01;
            void Open()
            {
                Call(real, "CloseTab", id);
                Assert.False(cell.IsHitTestVisible);
                real.Press(Key.K, RawInputModifiers.Control);
            }
            await real.InDialog<InputDialog>(Open, _ => { Anim.Speed = .05; return FadeEnds(real, cell); });
            Assert.Equal(id, real.NoteId);
            Assert.Contains(tab, Set(real).Tabs);
            await real.Until(() => Cell(real, tab).Opacity == 1, "the tab to come back", 30);
        });

        [Fact]
        public Task ASketchPadOpenedWhileTheTabFadesKeepsTheNoteOpen() => With(3, async real =>
        {
            long id = real.NoteId;
            var cell = Cell(real, Set(real).Find(id)!);
            Call(real, "CloseTab", id);
            real.Press(Key.F7);
            var pad = RealWindow.Windows.OfType<SketchPadWindow>().Single(w => w.IsVisible);
            try
            {
                await FadeEnds(real, cell);
                Assert.Equal(id, real.NoteId);
            }
            finally { pad.Close(); }
            await real.Until(() => !RealWindow.Windows.OfType<SketchPadWindow>().Any(w => w.IsVisible), "the pad to close", 30);

            // One that was open before is no reason to keep the tab.
            real.Press(Key.F7);
            pad = RealWindow.Windows.OfType<SketchPadWindow>().Single(w => w.IsVisible);
            try
            {
                Call(real, "CloseTab", id);
                await real.Until(() => real.NoteId != id, "the next note to open", 30);
            }
            finally { pad.Close(); }
        });

        [Fact]
        public Task WithoutAnimationsATabIsGoneAtOnce() => With(3, real =>
        {
            AnimationSwitch.On = false;
            Call(real, "CloseTab", Set(real).Tabs[0].NoteId);
            Assert.Equal(2, Set(real).Tabs.Count);
            return Task.CompletedTask;
        });

        /// <summary>The drag slides the tabs itself, and the kit's slide for a tab that moved mustn't add to it.</summary>
        [Fact]
        public Task ADroppedTabGlidesFromWhereItWasDrawn() => With(4, async real =>
        {
            var strip = Strip(real);
            var tabs = Set(real).Tabs.ToArray();
            double wide = Cell(real, tabs[0]).Bounds.Width;
            Assert.True(strip.BeginTabDrag(tabs[0].NoteId, wide / 2));
            strip.DragTabTo(wide * 1.8);
            await Rest(real);
            var drawn = tabs.Select(tab => X(real, tab)).ToArray();
            strip.EndTabDrag(commit: true);
            for (int i = 0; i < tabs.Length; i++) Assert.InRange(X(real, tabs[i]), drawn[i] - wide * .25, drawn[i] + wide * .25);
            await Rest(real);
            Assert.Equal([tabs[1], tabs[0], tabs[2], tabs[3]], Set(real).Tabs);
            for (int i = 0; i < tabs.Length; i++) Assert.Equal(i * wide, X(real, Set(real).Tabs[i]), 1);
        });

        /// <summary>98SE's tab edges are painted by the window, so they have to go along with the tabs.</summary>
        [Fact]
        public Task ClassicEdgesEndWhereTheTabsDo() => With(4, async real =>
        {
            real.Shoot("tab-motion-98-before");
            var tab = Set(real).Tabs[1];
            var cell = Cell(real, tab);
            Call(real, "CloseTab", tab.NoteId);
            await real.Until(() => cell.Opacity < .6, "the tab to fade", 30);
            real.Shoot("tab-motion-98-fading");
            await real.Until(() => Set(real).Tabs.Count == 3, "the tab to go", 30);
            for (int i = 0; i < 3; i++) { real.Settle(); await Task.Delay(100); real.Shoot($"tab-motion-98-sliding-{i}"); }
            await Rest(real);
            var after = TitleBar(real);
            real.Shoot("tab-motion-98-after");
            Strip(real).TabItems.InvalidateArrange();
            real.Settle();
            Assert.Equal(TitleBar(real), after);
        }, Theme.SE98);

        /// <summary>Only for looking at it.</summary>
        [Fact]
        public Task PicturesOfTheMotionInDark() => With(4, async real =>
        {
            var tab = Set(real).Tabs[1];
            var cell = Cell(real, tab);
            Call(real, "CloseTab", tab.NoteId);
            await real.Until(() => cell.Opacity < .6, "the tab to fade", 30);
            real.Shoot("tab-motion-dark-fading");
            await real.Until(() => Set(real).Tabs.Count == 3, "the tab to go", 30);
            for (int i = 0; i < 3; i++) { real.Settle(); await Task.Delay(100); real.Shoot($"tab-motion-dark-sliding-{i}"); }
        }, Theme.Dark);

        /// <summary>The picture's rows above the page. Farther down a caret blinks.</summary>
        private static byte[] TitleBar(RealWindow real)
        {
            using var picture = real.Picture();
            using var pixels = picture.Lock();
            var rows = new byte[pixels.RowBytes * 34];
            System.Runtime.InteropServices.Marshal.Copy(pixels.Address, rows, 0, rows.Length);
            return rows;
        }
    }
}
