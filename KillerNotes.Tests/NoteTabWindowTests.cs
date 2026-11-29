using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // The real window: the sidebar and the editor go through OpenNote, so every way of opening a note
    // lands on the same tab, and the rows of notes open in a background tab carry the outline flag.
    [Collection("Application resources")]
    public sealed class NoteTabWindowTests
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private static NoteTabSet Tabs(MainWindow window) => (NoteTabSet)typeof(MainWindow).GetField("_tabs", Any)!.GetValue(window)!;
        private static void Call(MainWindow window, string name, params object[] args) => typeof(MainWindow).GetMethod(name, Any)!.Invoke(window, args);
        private static void Pump(Window window) => window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        private static long[] Ids(MainWindow window) => Tabs(window).Tabs.Select(t => t.NoteId).ToArray();

        private static Note Row(MainWindow window, long id)
            => ((ListBox)window.FindName("NotesList")).Items.OfType<Note>().Single(n => n.Id == id);

        [Fact]
        public void EveryWayOfOpeningANoteSharesOneTabAndTheSidebarMarksTheOpenOnes() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            MarkdownAuthoringTests.Ready(window);
            long a = NoteStore.Create("Tab A"), b = NoteStore.Create("Tab B"), c = NoteStore.Create("Tab C");
            Call(window, "RefreshList", false);
            var list = (ListBox)window.FindName("NotesList");
            var strip = (NoteTabStrip)window.FindName("NoteTabBar");

            host.OpenNote(a);
            list.SelectedItem = Row(window, b);   // the sidebar opens a second note in a new tab
            Pump(window);
            host.OpenNote(a);                     // an open note switches to its tab, never a copy
            Pump(window);
            int before = Ids(window).Length;
            list.SelectedItem = Row(window, a);
            Pump(window);

            Assert.Equal(before, Ids(window).Length);
            Assert.Equal(1, Ids(window).Count(id => id == a));
            Assert.Contains(b, Ids(window));
            Assert.Equal(a, Tabs(window).ActiveId);
            Assert.Equal(Visibility.Visible, strip.Visibility);
            Assert.True(Row(window, b).IsOpenInTab);
            Assert.False(Row(window, c).IsOpenInTab);

            // Closing the active tab hands the editor to its neighbour and drops the outline.
            Call(window, "CloseTab", a);
            Pump(window);
            Assert.DoesNotContain(a, Ids(window));
            Assert.Equal(b, Tabs(window).ActiveId);
            Assert.False(Row(window, a).IsOpenInTab);
            Assert.Equal("Tab B", ((TextBox)window.FindName("TitleBox")).Text);
        });

        [Fact]
        public void NotesOpenedBackToBackBeforeTheStripLaysOutEachGetATab() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            // A tab opened this instant has no template yet; reading its face for the chrome must not throw.
            window.Width = 1100; window.Height = 720;
            MarkdownAuthoringTests.Ready(window);
            long a = NoteStore.Create("Quick A"), b = NoteStore.Create("Quick B"), c = NoteStore.Create("Quick C");
            Call(window, "RefreshList", false);
            // One note laid out first, so the floating bar has a width and the seal looks for the tab's face.
            host.OpenNote(a);
            Pump(window);
            Assert.True(((FrameworkElement)window.FindName("FormatBar")).ActualWidth > 0);
            host.OpenNote(b);
            host.OpenNote(c);
            host.OpenNote(b);
            Pump(window);
            Assert.Equal(new[] { a, b, c }, Ids(window));
            Assert.Equal(b, Tabs(window).ActiveId);
        });

        [Fact]
        public void ARestoredStripDropsMissingNotesTakesItsTitlesFromTheDatabaseAndKeepsItsOrder() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            // What a restart does after RestoreTabsForDatabase read the setting (NoteTabSetTests covers
            // the setting itself): the sidebar refresh prunes and names the tabs, then a note opens.
            MarkdownAuthoringTests.Ready(window);
            long a = NoteStore.Create("Restored A"), b = NoteStore.Create("Restored B");
            const long gone = 987654321;
            Tabs(window).Restore(new[] { a, gone, b });
            Call(window, "RefreshList", false);
            Pump(window);
            Assert.DoesNotContain(gone, Ids(window));
            Assert.Equal("Restored A", Tabs(window).Find(a)!.Title);
            Assert.True(Row(window, a).IsOpenInTab);

            host.OpenNote(b);
            Pump(window);
            long[] ids = Ids(window);
            Assert.Equal(1, ids.Count(id => id == b));
            Assert.True(System.Array.IndexOf(ids, a) < System.Array.IndexOf(ids, b), "the saved order holds");
            Assert.Equal(b, Tabs(window).ActiveId);
        });

        [Fact]
        public void TheStripMovesBelowTheCardAndTheCardMakesRoomOnThatSide() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            MarkdownAuthoringTests.Ready(window);
            long a = NoteStore.Create("Placed");
            Call(window, "RefreshList", false);
            host.OpenNote(a);
            Pump(window);
            var strip = (NoteTabStrip)window.FindName("NoteTabBar");
            var card = (FrameworkElement)window.FindName("NotePaneFace");
            try
            {
                Call(window, "SetTabPlacement", false);
                Pump(window);
                Assert.Equal(VerticalAlignment.Top, strip.VerticalAlignment);
                Assert.True(card.Margin.Top > strip.Margin.Top + strip.ActualHeight - 4, "the card starts under the strip");

                Call(window, "SetTabPlacement", true);
                Pump(window);
                Assert.Equal(VerticalAlignment.Bottom, strip.VerticalAlignment);
                Assert.True(card.Margin.Bottom > strip.Margin.Bottom + strip.ActualHeight - 4, "the card ends above the strip");
                Assert.True(card.Margin.Top < strip.ActualHeight, "the top gives its room back");
            }
            finally { Call(window, "SetTabPlacement", false); }
        });

        // 98SE, tabs on top, bar docked: the bar and the active tab stand on a raised panel above the note,
        // so the card's sunken #808080 and black edge starts under the bar instead of running beside it.
        [Fact]
        public void On98SEADockedBarSitsOnARaisedPanelAboveTheSunkenNote() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            Theme previous = ThemeManager.Current;
            bool wasDocked = MainWindow.FormatBarDocked;
            try
            {
                MarkdownAuthoringTests.Ready(window);
                long a = NoteStore.Create("Behind"), b = NoteStore.Create("In front");
                Call(window, "RefreshList", false);
                host.OpenNote(a);
                Pump(window);
                host.OpenNote(b);
                ThemeManager.Apply(Theme.SE98);
                Call(window, "SetTabPlacement", false);
                if (!MainWindow.FormatBarDocked) Call(window, "ToggleFormatBarPlacement");
                for (int i = 0; i < 4; i++) { Pump(window); window.UpdateLayout(); }

                var root = (FrameworkElement)window.Content;
                Rect card = Bounds((FrameworkElement)window.FindName("NotePaneFace"), root);
                Rect bar = Bounds((FrameworkElement)window.FindName("FormatBar"), root);
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                bitmap.Render(root);
                int stride = bitmap.PixelWidth * 4;
                var pixels = new byte[stride * bitmap.PixelHeight];
                bitmap.CopyPixels(pixels, stride, 0);
                string At(double x, double y)
                {
                    int i = (int)System.Math.Round(y) * stride + (int)System.Math.Round(x) * 4;
                    return $"#{pixels[i + 2]:X2}{pixels[i + 1]:X2}{pixels[i]:X2}";
                }

                double cardLeft = System.Math.Round(card.Left), cardRight = System.Math.Round(card.Right) - 1;
                for (double y = bar.Top + 3; y < bar.Bottom - 3; y += 4)
                {
                    Assert.True(At(cardLeft, y) == "#FFFFFF", $"the card's left edge beside the bar is {At(cardLeft, y)} at row {y:0}, want the raised panel's white");
                    Assert.True(At(cardLeft + 1, y) is not "#808080" and not "#000000", $"the well's inner edge runs beside the bar at row {y:0}: {At(cardLeft + 1, y)}");
                    Assert.True(At(cardRight, y) == "#000000", $"the card's right edge beside the bar is {At(cardRight, y)} at row {y:0}, want the raised panel's black");
                }
                Assert.True(At(cardLeft + 12, System.Math.Round(card.Top) + 1) == "#FFFFFF",
                    $"the inactive tab stands on {At(cardLeft + 12, System.Math.Round(card.Top) + 1)}, want the raised panel's white top");
                Assert.True(At(cardRight - 30, System.Math.Round(card.Top)) == "#C0C0C0",
                    $"past the last tab the card's top row is {At(cardRight - 30, System.Math.Round(card.Top))}, want the window face over the panel's white");
                Assert.True(At(cardLeft, bar.Bottom + 40) == "#808080", $"the note under the bar lost its sunken edge: {At(cardLeft, bar.Bottom + 40)}");
            }
            finally
            {
                if (MainWindow.FormatBarDocked != wasDocked) Call(window, "ToggleFormatBarPlacement");
                ThemeManager.Apply(previous);
            }
        });

        // 98SE, tabs on top, bar floating: the note and its active tab are one raised surface, as KillerPDF's
        // document pane is. The note's white then #dfdfdf edge runs along the card's top, turns up around the
        // tab's left side and top, comes back down its right side in black then #808080, and opens only under
        // the tab, as it would round a note with no tabs.
        [Fact]
        public void On98SETheNotesRaisedEdgeRunsAroundTheActiveTab() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            Theme previous = ThemeManager.Current;
            bool wasDocked = MainWindow.FormatBarDocked;
            try
            {
                MarkdownAuthoringTests.Ready(window);
                long a = NoteStore.Create("Behind"), b = NoteStore.Create("In front");
                Call(window, "RefreshList", false);
                host.OpenNote(a);
                Pump(window);
                host.OpenNote(b);
                ThemeManager.Apply(Theme.SE98);
                Call(window, "SetTabPlacement", false);
                if (MainWindow.FormatBarDocked) Call(window, "ToggleFormatBarPlacement");
                for (int i = 0; i < 4; i++) { Pump(window); window.UpdateLayout(); }

                var root = (FrameworkElement)window.Content;
                var strip = (NoteTabStrip)window.FindName("NoteTabBar");
                Rect card = Bounds((FrameworkElement)window.FindName("NotePaneFace"), root);
                Rect tab = Bounds(Assert.IsAssignableFrom<FrameworkElement>(strip.ActiveTabPart("tabActiveRetroOuterOutline")), root);
                Rect tabs = Bounds(strip.TabItems, root);
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                bitmap.Render(root);
                int stride = bitmap.PixelWidth * 4;
                var pixels = new byte[stride * bitmap.PixelHeight];
                bitmap.CopyPixels(pixels, stride, 0);
                string At(double x, double y)
                {
                    int i = (int)System.Math.Round(y) * stride + (int)System.Math.Round(x) * 4;
                    return $"#{pixels[i + 2]:X2}{pixels[i + 1]:X2}{pixels[i]:X2}";
                }

                double top = System.Math.Round(card.Top), mid = System.Math.Round(tab.Left + tab.Width / 2);
                double past = System.Math.Round((tabs.Right + card.Right) / 2);
                double left = System.Math.Round(tab.Left), right = System.Math.Round(tab.Right) - 1, tabTop = System.Math.Round(tab.Top);
                double side = System.Math.Round((tabTop + top) / 2);
                void Is(string want, double x, double y, string what) =>
                    Assert.True(At(x, y) == want, $"{what} is {At(x, y)} at {x:0},{y:0}, want {want}");

                Is("#FFFFFF", past, top, "past the last tab the note's outer top row");
                Is("#DFDFDF", past, top + 1, "past the last tab the note's inner top row");
                string face = At(left + 4, side);
                for (double y = top; y <= top + 1; y++)
                    Is(face, left + 4, y, "under the active tab the note opens into the tab's face, so the row");
                Is("#FFFFFF", left, side, "the tab's outer left edge");
                Is("#DFDFDF", left + 1, side, "the tab's inner left edge");
                Is("#FFFFFF", mid, tabTop, "the tab's outer top edge");
                Is("#DFDFDF", mid, tabTop + 1, "the tab's inner top edge");
                Is("#000000", right, side, "the tab's outer right edge");
                Is("#808080", right - 1, side, "the tab's inner right edge");
                // The cut top corners of a Win98 tab: window face off each corner, one diagonal pixel.
                foreach (var (x, y) in new[] { (left, tabTop), (left + 1, tabTop), (left, tabTop + 1), (right - 1, tabTop), (right, tabTop), (right, tabTop + 1) })
                    Is("#C0C0C0", x, y, "the tab's cut corner");
                Is("#FFFFFF", left + 1, tabTop + 1, "the tab's top-left diagonal");
                Is("#000000", right - 1, tabTop + 1, "the tab's top-right diagonal");
                Is("#FFFFFF", left + 2, tabTop, "the tab's top row at the left corner");
                Is("#FFFFFF", left, tabTop + 2, "the tab's left side under the corner");
                Is("#000000", right, tabTop + 2, "the tab's right side under the corner");
                // The tab to the left keeps no corner dot beside the active tab's cut corner.
                Assert.True(At(left - 1, tabTop + 1) != "#000000", $"a lone black dot sits beside the active tab's corner at {left - 1:0},{tabTop + 1:0}");
                double cardLeft = System.Math.Round(card.Left), cardRight = System.Math.Round(card.Right) - 1;
                Is("#FFFFFF", cardLeft, card.Top + 100, "the note's raised outer left edge");
                Is("#DFDFDF", cardLeft + 1, card.Top + 100, "the note's raised inner left edge");
                Is("#000000", cardRight, card.Top + 100, "the note's raised outer right edge");
                Is("#808080", cardRight - 1, card.Top + 100, "the note's raised inner right edge");
            }
            finally
            {
                if (MainWindow.FormatBarDocked != wasDocked) Call(window, "ToggleFormatBarPlacement");
                ThemeManager.Apply(previous);
            }
        });

        private static Rect Bounds(FrameworkElement element, Visual root) =>
            element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
    }
}
