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
    // The fit rule of the window card's "Tabs in title bar" (Shell/TitleBarTabs.cs), KillerUI's with this strip's buttons.
    // No window: these run anywhere.
    public sealed class TitleBarTabsFitTests
    {
        [Theory]
        [InlineData(null, true)]   // never picked: up there when they fit, as in KillerScan and KillerShot
        [InlineData("1", true)]
        [InlineData("0", false)]   // turned off in the window card
        public void TheTabsGoInTheTitleBarUnlessThatWasTurnedOff(string? saved, bool on) =>
            Assert.Equal(on, MainWindow.TabsInTitleOn(saved));

        // One button beside the tabs, the overflow button and a foot curve at each end: 26 + 26 + 8 + 8 around a 100px tab.
        [Theory]
        [InlineData(168, 2, true, 168)]
        [InlineData(167, 2, false, 0)]
        [InlineData(242, 2, true, 242)]    // two crowded ones, with no overflow button
        [InlineData(282, 2, true, 282)]    // two at 120
        [InlineData(800, 3, true, 537)]    // three at 165
        [InlineData(420, 30, true, 420)]   // three, and the rest in the overflow menu
        public void TheStripGoesUpWhereOneTabAndItsButtonsFit(double room, int tabs, bool up, double width)
        {
            Assert.Equal(up, KillerFamily.Windowing.TitleTabs.Fit(500, 500 + room, tabs, 16, NoteTabStrip.ButtonRoom, NoteTabStrip.ButtonRoom, out var strip));
            Assert.Equal(width, strip.Width, 3);
            if (up) Assert.Equal(500 + room - width, strip.Left, 3);
        }
    }

    // The real window, off the shell harness: on a wide window with the tabs on top they sit in the title bar,
    // filling its height, after a stretch of empty bar to drag by and before the caption buttons, with their feet tucked into
    // the note card's top edge. A narrow window, tabs at the bottom or the tile turned off puts them back
    // in their own row above the card. Opens a window, so it runs with the window tests on a lab VM.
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
                    // The whole bar, with the room over and under its parts (TitleBarSize).
                    Rect s = Bounds(strip, root), p = Bounds(card, root), t = Bounds((FrameworkElement)window.FindName("TitleBarFrame"), root);
                    double grab = s.Left - Bounds(search, root).Right - search.Margin.Right;
                    if (grab < 7.5) failures.Add($"{when}: the tabs are {grab:0.#} from the search.");
                    if (s.Right > Bounds(caption, root).Left + 0.5) failures.Add($"{when}: the strip runs under the caption buttons.");
                    if (s.Left < p.Left - 0.5 || s.Right > p.Right + 0.5) failures.Add($"{when}: the strip reaches past the note card ({s.Left:0.#}-{s.Right:0.#} over {p.Left:0.#}-{p.Right:0.#}).");
                    double tuck = s.Bottom - p.Top;
                    if (tuck < 0.5 || tuck > 3) failures.Add($"{when}: the tabs' feet sit {tuck:0.##} into the card's top edge, want the 1px tuck.");
                    if (s.Top < t.Top + 2) failures.Add($"{when}: the tabs reach the top of the title bar ({s.Top:0.#} against {t.Top:0.#}).");
                    if (p.Top > t.Bottom + 1) failures.Add($"{when}: the card kept the tab row's room above it ({p.Top - t.Bottom:0.#}).");
                    foreach (var face in Faces(strip))
                    {
                        Rect f = Bounds(face, root);
                        if (f.Width is > 165.5 or < 99.5) failures.Add($"{when}: a tab is {f.Width:0.#} wide.");
                        // 98SE's open tab runs on over the page's two edge lines, and a closed one starts 2 lower and ends at the page.
                        double tall = t.Height - 2;
                        if (ThemeManager.Current == Theme.SE98) tall += ((NoteTab)face.DataContext).IsActive ? 2 : -2;
                        if (System.Math.Abs(f.Height - tall) > 0.6) failures.Add($"{when}: a tab is {f.Height:0.#} tall in a {t.Height:0.#} title bar, want {tall:0.#}.");
                    }
                    // The strip Windows drags the window by ends with the bar. It counts from the foot of the resize edge.
                    var chrome = System.Windows.Shell.WindowChrome.GetWindowChrome(window);
                    double drag = chrome.ResizeBorderThickness.Top + chrome.CaptionHeight, foot = root.TranslatePoint(new Point(0, t.Bottom), window).Y;
                    if (System.Math.Abs(drag - foot) > 0.1) failures.Add($"{when}: the window drags by its top {drag:0.#}, and the title bar ends at {foot:0.#}.");
                }

                void InRow(string when)
                {
                    Settle(window);
                    if (!ReferenceEquals(strip.Parent, scaleHost)) { failures.Add($"{when}: the tabs stayed in the title bar."); return; }
                    // The row sits above the card, or below it with the tabs at the bottom; either way the card clears it.
                    Rect c = Bounds(card, root), s = Bounds(strip, root);
                    bool clear = strip.TabsAtBottom ? c.Bottom <= s.Top + 4 : c.Top >= s.Bottom - 4;
                    if (!clear) failures.Add($"{when}: the card did not make room for the tab row.");
                    if (strip.TabMax != 165 || strip.TabMin != 120) failures.Add($"{when}: the row's tabs kept the title bar's widths.");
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

                // The default window keeps the tabs up there with the note search narrowed, not folded.
                window.Width = 1080;
                InTitle("fifteen tabs at 1080 wide");
                if (System.Math.Abs(search.ActualWidth - 200) > 1) failures.Add($"The search is {search.ActualWidth:0.#} wide at 1080, want 200.");
                if (Faces(strip).Count() < 2) failures.Add("Only one tab shows at 1080 wide.");
                window.Width = 1600;

                // One open note has no strip. The second brings it back, and with room for two tabs that aren't crowded beside
                // the folded search it stays in the title bar. With more notes open the overflow button needs its room too.
                Call(window, "CloseTabsBut", many[many.Count - 1]);
                Call(window, "AfterTabsChanged");
                Settle(window);
                if (Tabs(window).Tabs.Count != 1) failures.Add($"{Tabs(window).Tabs.Count} tabs are open, want one.");
                double Edge(FrameworkElement e) => Bounds(e, root).Right;
                // From the folded search (308 open, 30 folded) or the note's own edge, whichever is further in.
                double stretch = Bounds(caption, root).Left - 8 - System.Math.Max(Edge(search) - 278 + search.Margin.Right + 8, Bounds(card, root).Left);
                if (strip.Visibility != Visibility.Collapsed) failures.Add("The strip shows with one note open.");
                host.OpenNote(a);
                if (System.Math.Abs(search.ActualWidth - 308) > 0.6) failures.Add($"The search is {search.ActualWidth:0.#} wide beside one note, want 308.");
                window.Width -= stretch - 284;   // two tabs at 120 take 282 with their curves and the button
                InTitle("two tabs in a short stretch");
                if (System.Math.Abs(search.ActualWidth - 30) > 0.6) failures.Add($"The search is {search.ActualWidth:0.#} wide in the short stretch, want its icon.");
                if (Faces(strip).Count() != 2) failures.Add($"{Faces(strip).Count()} tabs show in the short stretch, want both.");
                window.Width -= 6;
                InRow("two tabs a few pixels short");
                if (System.Math.Abs(search.ActualWidth - 308) > 0.6) failures.Add($"The search is {search.ActualWidth:0.#} wide with the tabs in their row, want 308.");
                window.Width += 6;
                host.OpenNote(b); host.OpenNote(c); host.OpenNote(many[0]);
                InRow("five tabs without room for the overflow button");
                window.Width += 26;
                InTitle("five tabs in a short stretch");
                if (Faces(strip).Count() != 2) failures.Add($"{Faces(strip).Count()} of five tabs show in the short stretch, want two.");
                if (!Tabs(window).Tabs.Any(t => t.IsStripVisible && t.NoteId == many[0])) failures.Add("The open note has no tab in the short stretch.");

                window.Width = window.MinWidth;
                InRow("the narrowest window");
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
                InTitle("98SE");
                CheckTile(window, enabled: true, on: true, "98SE", failures);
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
