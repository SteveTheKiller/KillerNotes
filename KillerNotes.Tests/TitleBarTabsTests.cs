using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // The fit rule of the window card's "Tabs in title bar" (Shell/TitleBarTabs.cs), on its own arithmetic.
    // No window: these run anywhere.
    public sealed class TitleBarTabsFitTests
    {
        [Theory]
        [InlineData(null, true)]   // never picked: up there when they fit, as in KillerScan and KillerShot
        [InlineData("1", true)]
        [InlineData("0", false)]   // turned off in the window card
        public void TheTabsGoInTheTitleBarUnlessThatWasTurnedOff(string? saved, bool on) =>
            Assert.Equal(on, MainWindow.TabsInTitleOn(saved));

        private const double Flare = 8;
        private static double Chrome => NoteTabStrip.ButtonRoom + Flare;
        private static double Least => MainWindow.TitleTabsShown * MainWindow.TitleTabMin + Chrome + NoteTabStrip.ButtonRoom;

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void TheTabsGoUpAsSoonAsEveryOpenOneFits(int tabs)
        {
            double room = tabs * MainWindow.TitleTabMin + Chrome;
            Assert.False(MainWindow.FitTitleTabs(500, 500 + room - 1, tabs, Flare, true, out _, out _));
            Assert.True(MainWindow.FitTitleTabs(500, 500 + room, tabs, Flare, true, out double left, out double width));
            Assert.Equal(500, left, 3);
            Assert.Equal(room, width, 3);
        }

        [Fact]
        public void MoreTabsThanFitStillGoUpWhereThreeAndTheOverflowButtonDo()
        {
            foreach (int tabs in new[] { 4, 7, 40 })
            {
                Assert.False(MainWindow.FitTitleTabs(0, Least - 1, tabs, Flare, true, out _, out _));
                Assert.True(MainWindow.FitTitleTabs(0, Least, tabs, Flare, true, out _, out _));
            }
        }

        [Fact]
        public void WithTheOptionOffAStretchShorterThanTheMinimumKeepsTheTabsInTheirRow()
        {
            Assert.False(MainWindow.FitTitleTabs(500, 500 + Least - 1, 2, Flare, false, out _, out _));
            Assert.True(MainWindow.FitTitleTabs(500, 500 + Least, 2, Flare, false, out _, out _));
        }

        [Fact]
        public void WithTheOptionOffTheDecisionNeverDependsOnHowManyTabsAreOpen()
        {
            // Opening or closing a tab at a borderline width must not move the card between rows.
            foreach (double room in new[] { Least - 0.5, Least, Least + 40, 900 })
            {
                bool one = MainWindow.FitTitleTabs(0, room, 1, Flare, false, out _, out _);
                foreach (int tabs in new[] { 0, 2, 3, 7, 40 })
                    Assert.Equal(one, MainWindow.FitTitleTabs(0, room, tabs, Flare, false, out _, out _));
            }
        }

        [Fact]
        public void FewTabsTakeTheWidestTitleTabAndSitAgainstTheRightEnd()
        {
            Assert.True(MainWindow.FitTitleTabs(400, 1200, 3, Flare, true, out double left, out double width));
            Assert.Equal(3 * MainWindow.TitleTabMax + Chrome, width, 3);
            Assert.Equal(1200 - width, left, 3);
        }

        [Fact]
        public void TabsThatDoNotAllFitAtTheirWidestShareTheStretch()
        {
            double room = 5 * 100 + Chrome;
            Assert.True(MainWindow.FitTitleTabs(0, room, 5, Flare, true, out double left, out double width));
            Assert.Equal(room, width, 3);
            Assert.Equal(0, left, 3);
            double each = (width - Chrome) / 5;
            Assert.InRange(each, MainWindow.TitleTabMin, MainWindow.TitleTabMax);
        }

        [Fact]
        public void ManyTabsFillTheStretchAndLeaveTheRestToTheOverflowButton()
        {
            double room = Least + 100;
            Assert.True(MainWindow.FitTitleTabs(0, room, 30, Flare, true, out double left, out double width));
            Assert.Equal(0, left, 3);
            Assert.True(width <= room + 0.001, $"the strip is {width:0.#} wide in a {room:0.#} stretch");
            double strip = width - Chrome - NoteTabStrip.ButtonRoom;
            int shown = (int)(strip / MainWindow.TitleTabMin + 0.001);
            Assert.True(shown >= MainWindow.TitleTabsShown, $"only {shown} tabs show beside the overflow button");
            Assert.InRange(strip / shown, MainWindow.TitleTabMin - 0.001, MainWindow.TitleTabMax + 0.001);
        }
    }

    // The real window, off the shell harness: on a wide window with the tabs on top they sit in the title bar,
    // narrow, after a stretch of empty bar to drag by and before the caption buttons, with their feet tucked into
    // the note card's top edge. A narrow window, tabs at the bottom, 98SE or the tile turned off puts them back
    // in their own row above the card. Opens a window, so it runs with the window tests, never on Steve's desktop.
    [Collection("Application resources")]
    public sealed class TitleBarTabsWindowTests
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;

        private static void Call(MainWindow window, string name, params object[] args)
            => typeof(MainWindow).GetMethods(Any).First(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(window, args);

        private static NoteTabSet Tabs(MainWindow window) =>
            (NoteTabSet)typeof(MainWindow).GetField("_tabs", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;

        private static void Settle(Window window)
        {
            for (int i = 0; i < 4; i++)
            {
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                window.UpdateLayout();
            }
        }

        private static Rect Bounds(FrameworkElement element, Visual root) =>
            element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));

        [Fact]
        public void TheTabsMoveIntoAWideTitleBarAndBackToTheirRowWhenTheyNoLongerFit() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            Theme previous = ThemeManager.Current;
            var failures = new List<string>();
            try
            {
                window.Width = 1600; window.Height = 860;
                MarkdownAuthoringTests.Ready(window);
                Call(window, "SetTabPlacement", false);
                long a = NoteStore.Create("Title A"), b = NoteStore.Create("Title B"), c = NoteStore.Create("Title C");
                Call(window, "RefreshList", false);
                host.OpenNote(a);
                host.OpenNote(b);
                host.OpenNote(c);
                Settle(window);   // nobody has touched the setting, so this is how a new install looks

                var root = (FrameworkElement)window.Content;
                var strip = (NoteTabStrip)window.FindName("NoteTabBar");
                var title = (Grid)window.FindName("NotesTitleBar");
                var scaleHost = (Panel)window.FindName("ScaleHost");
                var card = (FrameworkElement)window.FindName("NotePaneFace");
                var search = (FrameworkElement)window.FindName("TitleNoteSearch");
                var caption = (FrameworkElement)((FrameworkElement)window.FindName("DatabasesBtn")).Parent;

                void InTitle(string when)
                {
                    Settle(window);
                    if (!ReferenceEquals(strip.Parent, title))
                    {
                        failures.Add($"{when}: the tabs are not in the title bar (bar {title.ActualWidth:0}, card {Bounds(card, root).Left:0}-{Bounds(card, root).Right:0}).");
                        return;
                    }
                    Rect s = Bounds(strip, root), p = Bounds(card, root), t = Bounds(title, root);
                    double grab = s.Left - Bounds(search, root).Right - search.Margin.Right;
                    if (grab < MainWindow.TitleTabGrab - 0.5) failures.Add($"{when}: only {grab:0.#} of empty title bar is left to drag by.");
                    if (s.Right > Bounds(caption, root).Left + 0.5) failures.Add($"{when}: the strip runs under the caption buttons.");
                    if (s.Left < p.Left - 0.5 || s.Right > p.Right + 0.5) failures.Add($"{when}: the strip reaches past the note card ({s.Left:0.#}-{s.Right:0.#} over {p.Left:0.#}-{p.Right:0.#}).");
                    double tuck = s.Bottom - p.Top;
                    if (tuck < 0.5 || tuck > 3) failures.Add($"{when}: the tabs' feet sit {tuck:0.##} into the card's top edge, want the 1px tuck.");
                    if (s.Top < t.Top + 2) failures.Add($"{when}: the tabs reach the top of the title bar ({s.Top:0.#} against {t.Top:0.#}).");
                    if (p.Top > t.Bottom + 1) failures.Add($"{when}: the card kept the tab row's room above it ({p.Top - t.Bottom:0.#}).");
                    foreach (var face in Faces(strip))
                    {
                        double w = Bounds(face, root).Width;
                        if (w > MainWindow.TitleTabMax + 0.5 || w < MainWindow.TitleTabMin - 0.5) failures.Add($"{when}: a tab is {w:0.#} wide.");
                    }
                }

                void InRow(string when)
                {
                    Settle(window);
                    if (!ReferenceEquals(strip.Parent, scaleHost)) { failures.Add($"{when}: the tabs stayed in the title bar."); return; }
                    // The row sits above the card, or below it with the tabs at the bottom; either way the card clears it.
                    Rect c = Bounds(card, root), s = Bounds(strip, root);
                    bool clear = strip.TabsAtBottom ? c.Bottom <= s.Top + 4 : c.Top >= s.Bottom - 4;
                    if (!clear) failures.Add($"{when}: the card did not make room for the tab row.");
                    if (strip.TabMax != 165 || strip.TabMin != 160) failures.Add($"{when}: the row's tabs kept the title bar's widths.");
                }

                InTitle("1600 wide");
                CheckTile(window, enabled: true, on: true, "tabs on top", failures);

                // More tabs than the title bar holds still show the overflow button there.
                var many = Enumerable.Range(0, 12).Select(i => NoteStore.Create("Many " + i)).ToList();
                Call(window, "RefreshList", false);
                foreach (long id in many) { host.OpenNote(id); Settle(window); }
                InTitle("fifteen tabs");
                if (((FrameworkElement)strip.FindName("TabOverflowButton")).Visibility != Visibility.Visible)
                    failures.Add($"fifteen tabs in the title bar showed no overflow button (strip {strip.ActualWidth:0.#}, " +
                        $"{Tabs(window).Tabs.Count} tabs, {Tabs(window).Tabs.Count(t => t.IsStripVisible)} shown).");

                // Between the two rules: one open tab fits, three and the overflow button don't.
                Call(window, "CloseTabsBut", many[many.Count - 1]);
                Call(window, "AfterTabsChanged");
                Settle(window);
                if (Tabs(window).Tabs.Count != 1) failures.Add($"{Tabs(window).Tabs.Count} tabs are open, want one.");
                double Edge(FrameworkElement e) => Bounds(e, root).Right;
                double stretch = Bounds(caption, root).Left - Edge(search) - search.Margin.Right - MainWindow.TitleTabGrab - MainWindow.TitleTabGap;
                window.Width -= stretch - 170;
                InTitle("one tab in a short stretch");
                Call(window, "SetTitleTabsWhenOpenFit", false);
                InRow("one tab in a short stretch with the option off");
                Call(window, "SetTitleTabsWhenOpenFit", true);
                InTitle("the option on again");
                host.OpenNote(a); host.OpenNote(b); host.OpenNote(c); host.OpenNote(many[0]);
                InRow("more tabs than the short stretch holds");

                window.Width = 760;
                InRow("760 wide");
                window.Width = 1600;
                InTitle("back to 1600 wide");

                Call(window, "SetTabPlacement", true);
                InRow("tabs at the bottom");
                CheckTile(window, enabled: false, on: true, "tabs at the bottom", failures);
                Call(window, "SetTabPlacement", false);
                InTitle("tabs back on top");

                Call(window, "SetTabsInTitleBar", false);
                InRow("tile off");
                CheckTile(window, enabled: true, on: false, "tile off", failures);
                Call(window, "SetTabsInTitleBar", true);
                InTitle("tile on again");

                ThemeManager.Apply(Theme.Light);
                InTitle("Light");
                ThemeManager.Apply(Theme.SE98);
                InRow("98SE");
                CheckTile(window, enabled: false, on: true, "98SE", failures);
                ThemeManager.Apply(Theme.Dark);
                InTitle("back to Dark");
            }
            finally
            {
                Call(window, "SetTabsInTitleBar", false);
                ThemeManager.Apply(previous);
            }
            Assert.True(failures.Count == 0, string.Join(System.Environment.NewLine, failures));
        });

        private static IEnumerable<FrameworkElement> Faces(DependencyObject node)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                var child = VisualTreeHelper.GetChild(node, i);
                if (child is FrameworkElement { Name: "tabBd", IsVisible: true } face) yield return face;
                foreach (var inner in Faces(child)) yield return inner;
            }
        }

        // The window card: the tile sits in the last row before Close, after Full screen took the Move and Size
        // row's free spot, and the search bar's show or hide follows it, so the card packs nine tiles in rows of three.
        private static void CheckTile(MainWindow window, bool enabled, bool on, string when, List<string> failures)
        {
            System.Func<string, string, string> text = (_, fallback) => fallback;
            var tiles = (List<List<KillerFamily.Controls.CardTile>>)typeof(MainWindow).GetMethod("SystemMenuTiles", Any)!
                .Invoke(null, new object[] { false, text, new System.Action<int>(_ => { }) })!;
            typeof(MainWindow).GetMethod("AddSystemMenuTiles", Any)!.Invoke(window, new object[] { tiles });
            var tile = tiles.SelectMany(g => g).FirstOrDefault(t => t.Id == "TabsInTitle");
            if (tile == null) { failures.Add($"{when}: the window card has no Tabs in title bar tile."); return; }
            var packed = MainWindow.PackSystemMenuTiles(tiles);
            if (tile.Enabled != enabled) failures.Add($"{when}: the tile is {(tile.Enabled ? "enabled" : "dimmed")}, want {(enabled ? "enabled" : "dimmed")}.");
            if (tile.Checked != on) failures.Add($"{when}: the tile shows {(tile.Checked == true ? "on" : "off")}, want {(on ? "on" : "off")}.");
            if (packed.Count != 9) failures.Add($"{when}: the window card packs {packed.Count} tiles, want nine.");
            if (tiles[2].Count < 2 || tiles[2][1].Id != "SearchBar") failures.Add($"{when}: the search bar tile does not follow Tabs in title bar.");
            if (tiles[2].IndexOf(tile) != 0 || tiles[2][tiles[2].Count - 1].Id == "TabsInTitle") failures.Add($"{when}: the tile is not first in the last row, before Close.");
            if (tile.Caption != "Tabs in title bar") failures.Add($"{when}: the tile reads '{tile.Caption}'.");
        }
    }
}
