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

        /// <summary>Waits for the floating bar's drop-in (FormatBar.PopInFormatBar) to land. The first note opened in a
        /// window starts a 180ms slide, and its clock only advances while the dispatcher runs on the real clock, so a
        /// few pumps can return with the bar still a fraction of a pixel up and its edges blended into the page.</summary>
        private static void Landed(MainWindow window)
        {
            var bar = (FrameworkElement)window.FindName("FormatBar");
            var until = System.DateTime.UtcNow.AddSeconds(3);
            while (bar.RenderTransform is TranslateTransform && System.DateTime.UtcNow < until)
            {
                System.Threading.Thread.Sleep(15);
                Pump(window);
            }
            Assert.False(bar.RenderTransform is TranslateTransform, "the format bar's drop-in never landed");
            // The tabs that opened just now fade in, too.
            var strip = (NoteTabStrip)window.FindName("NoteTabBar");
            bool Moving() => (bool)typeof(NoteTabStrip).GetField("_repainting", Any)!.GetValue(strip)! || strip.VisibleCells(strip).Any(c => c.Opacity < 1);
            until = System.DateTime.UtcNow.AddSeconds(5);
            // More than once, because a fade that ends late is followed by one more round of painting.
            int still = 0;
            while (still < 5 && System.DateTime.UtcNow < until)
            {
                System.Threading.Thread.Sleep(15);
                Pump(window);
                still = Moving() ? 0 : still + 1;
            }
            Assert.True(still >= 5, "the tabs never came to rest");
            window.UpdateLayout();
        }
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

            // Closing the active tab hands the editor to its neighbor and drops the outline.
            Call(window, "CloseTab", a);
            for (int i = 0; i < 200 && Ids(window).Contains(a); i++)   // it fades out first
            {
                System.Threading.Thread.Sleep(10);
                Pump(window);
            }
            Pump(window);
            Assert.DoesNotContain(a, Ids(window));
            Assert.Equal(b, Tabs(window).ActiveId);
            Assert.False(Row(window, a).IsOpenInTab);
            Assert.Equal("Tab B", ((TextBox)window.FindName("TitleBox")).Text);
        });

        [Fact]
        public void WithTabsTurnedOffANoteOpensInPlaceAndTheStripStaysHidden() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            MarkdownAuthoringTests.Ready(window);
            long a = NoteStore.Create("Plain A"), b = NoteStore.Create("Plain B"), c = NoteStore.Create("Plain C");
            Call(window, "RefreshList", false);
            var strip = (NoteTabStrip)window.FindName("NoteTabBar");
            bool TabShortcut(System.Windows.Input.Key key) => (bool)typeof(MainWindow).GetMethod("HandleTabShortcut", Any)!
                .Invoke(window, new object[] { key, true, false })!;
            try
            {
                host.OpenNote(a);
                host.OpenNote(b);
                Pump(window);
                Assert.Equal(new[] { a, b }, Ids(window));

                // Off: the other tabs close, the strip hides, and no row carries the open dot.
                Call(window, "SetTabbedView", false);
                Pump(window);
                Assert.Equal(new[] { b }, Ids(window));
                Assert.Equal(Visibility.Collapsed, strip.Visibility);
                Assert.False(Row(window, a).IsOpenInTab);
                Assert.False(Row(window, b).IsOpenInTab);

                // Another note replaces the one in the editor instead of opening beside it.
                host.OpenNote(c);
                Pump(window);
                Assert.Equal(new[] { c }, Ids(window));
                Assert.Equal(Visibility.Collapsed, strip.Visibility);
                Assert.Equal("Plain C", ((TextBox)window.FindName("TitleBox")).Text);
                Assert.False(Row(window, c).IsOpenInTab);
                // Ctrl+W and Ctrl+Tab belong to the tabs, so they do nothing without them.
                Assert.False(TabShortcut(System.Windows.Input.Key.W));
                Assert.False(TabShortcut(System.Windows.Input.Key.Tab));
                Assert.Equal(c, Tabs(window).ActiveId);

                // Back on: the open note is the first tab and the next one opens beside it.
                Call(window, "SetTabbedView", true);
                Pump(window);
                Assert.Equal(Visibility.Collapsed, strip.Visibility);   // one tab alone has no strip
                host.OpenNote(a);
                Pump(window);
                Assert.Equal(Visibility.Visible, strip.Visibility);
                Assert.Equal(new[] { c, a }, Ids(window));
                Assert.True(Row(window, c).IsOpenInTab);
            }
            finally { Call(window, "SetTabbedView", true); }
        });

        [Fact]
        public void CtrlTabStepsThroughTheTabsAndCtrlShiftTabStepsBack() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            MarkdownAuthoringTests.Ready(window);
            long a = NoteStore.Create("Step A"), b = NoteStore.Create("Step B"), c = NoteStore.Create("Step C");
            Call(window, "RefreshList", false);
            bool Press(System.Windows.Input.Key key, bool shift) => (bool)typeof(MainWindow).GetMethod("HandleTabShortcut", Any)!
                .Invoke(window, new object[] { key, true, shift })!;

            host.OpenNote(a); host.OpenNote(b); host.OpenNote(c);
            Pump(window);
            Assert.Equal(c, Tabs(window).ActiveId);

            // Forward wraps from the last tab to the first; back wraps the other way.
            Assert.True(Press(System.Windows.Input.Key.Tab, false));
            Pump(window);
            Assert.Equal(a, Tabs(window).ActiveId);
            Assert.True(Press(System.Windows.Input.Key.Tab, true));
            Pump(window);
            Assert.Equal(c, Tabs(window).ActiveId);
            Assert.True(Press(System.Windows.Input.Key.Tab, true));
            Pump(window);
            Assert.Equal(b, Tabs(window).ActiveId);
            Assert.Equal("Step B", ((TextBox)window.FindName("TitleBox")).Text);

            // Ctrl+PgUp and Ctrl+PgDn are no longer tab keys.
            Assert.False(Press(System.Windows.Input.Key.PageDown, false));
            Assert.False(Press(System.Windows.Input.Key.PageUp, false));
            Assert.Equal(b, Tabs(window).ActiveId);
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

        /// <summary>On a slow computer one layout of the window can take longer than a frame. A tab's motion asks for a
        /// layout every frame, so its end must not wait for a moment without one: the window would never rest again.</summary>
        [Fact]
        public void ATabsMotionEndsWhenEveryFrameIsSlow() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            var (_, a, _, _, _) = ThreeTabs(window, host);
            int layouts = 0, during = 0, after = 0;
            System.EventHandler count = (_, _) => layouts++;
            window.LayoutUpdated += count;
            // Whether slow frames leave a gap is luck. This never does: there is always something waiting that comes
            // after drawing and before anything in the background.
            bool busy = true;
            void Busy() { if (busy) window.Dispatcher.BeginInvoke(DispatcherPriority.Input, new System.Action(Busy)); }
            Busy();
            Call(window, "CloseTab", a);
            var frame = new DispatcherFrame();
            var look = new DispatcherTimer(DispatcherPriority.Send) { Interval = System.TimeSpan.FromSeconds(2) };
            look.Tick += (_, _) =>
            {
                if (during == 0) { during = layouts; layouts = 0; return; }
                after = layouts;
                look.Stop(); busy = false; frame.Continue = false;
            };
            look.Start();
            Dispatcher.PushFrame(frame);
            window.LayoutUpdated -= count;
            Assert.DoesNotContain(a, Ids(window));
            Assert.True(during > 5, $"the closing tab moved nothing ({during} layouts)");
            Assert.True(after <= 2, $"two seconds after a tab was closed the window still laid itself out, {after} times in two more");
        });

        /// <summary>In 98SE the window paints the tabs' edges after each layout, and painting asks for a layout. While a tab
        /// fades that has to settle all the same, not go on until WPF gives up after some 150 rounds.</summary>
        [Fact]
        public void On98SEAFadingTabSettlesInEveryFrame() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            ThemeManager.Apply(Theme.SE98);
            var (_, a, _, _, _) = ThreeTabs(window, host);
            int inFrame = 0, most = 0, fading = 0;
            var strip = (NoteTabStrip)window.FindName("NoteTabBar");
            System.EventHandler count = (_, _) => most = System.Math.Max(most, ++inFrame);
            System.EventHandler next = (_, _) => { inFrame = 0; if (strip.VisibleCells(strip).Any(c => c.Opacity is > 0 and < 1)) fading++; };
            window.LayoutUpdated += count;
            CompositionTarget.Rendering += next;
            try
            {
                Call(window, "CloseTab", a);
                var frame = new DispatcherFrame();
                var end = new DispatcherTimer(DispatcherPriority.Send) { Interval = System.TimeSpan.FromSeconds(1) };
                end.Tick += (_, _) => { end.Stop(); frame.Continue = false; };
                end.Start();
                Dispatcher.PushFrame(frame);
            }
            finally { window.LayoutUpdated -= count; CompositionTarget.Rendering -= next; }
            Assert.True(fading > 0, "no frame showed the tab half faded");
            Assert.True(most <= 12, $"one frame laid the window out {most} times");
        });

        // Three tabs, laid out, with the strip and each tab's cell left edge in the strip's own space.
        private static (NoteTabStrip Strip, long A, long B, long C, double Cell) ThreeTabs(MainWindow window, KillerNotes.Controls.IGroupManagerHost host)
        {
            window.Width = 1500; window.Height = 720;   // room for all three in the title bar
            MarkdownAuthoringTests.Ready(window);
            long a = NoteStore.Create("Drag A"), b = NoteStore.Create("Drag B"), c = NoteStore.Create("Drag C");
            Call(window, "RefreshList", false);
            host.OpenNote(a); host.OpenNote(b); host.OpenNote(c);
            Pump(window);
            var strip = (NoteTabStrip)window.FindName("NoteTabBar");
            Assert.Equal(new[] { a, b, c }, Ids(window));
            return (strip, a, b, c, strip.TabCellWidth());
        }

        /// <summary>Dragging a tab carries it under the pointer while the tabs it passes slide out of its way by one
        /// tab, the order holding until the drop; the drop moves it there.</summary>
        [Fact]
        public void ADraggedTabSlidesItsNeighborsAsideAndDropsIntoTheGap() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            var (strip, a, b, c, w) = ThreeTabs(window, host);
            Assert.True(w > 0);
            strip.BeginTabDrag(a, w / 2);
            strip.DragTabTo(w / 2 + w * 0.6);           // past half of B: B slides left, C stays
            Assert.Equal(-w, strip.TabShiftTarget(b), 1);
            Assert.Equal(0, strip.TabShiftTarget(c), 1);
            Assert.Equal(w * 0.6, strip.TabDragOffset(), 1);
            strip.DragTabTo(w / 2 + w * 2 + 40);        // past the end: held at the last slot
            Assert.Equal(-w, strip.TabShiftTarget(b), 1);
            Assert.Equal(-w, strip.TabShiftTarget(c), 1);
            Assert.Equal(w * 2, strip.TabDragOffset(), 1);
            Assert.Equal(new[] { a, b, c }, Ids(window));   // nothing moves until the drop
            strip.EndTabDrag(commit: true);
            Pump(window);
            Assert.Equal(new[] { b, c, a }, Ids(window));
            Assert.False(strip.IsTabDragging);
        });

        /// <summary>Escape or a lost mouse puts the tab back where it was and slides the others home.</summary>
        [Fact]
        public void ACanceledTabDragPutsEveryTabBack() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            var (strip, a, b, c, w) = ThreeTabs(window, host);
            strip.BeginTabDrag(c, w * 2.5);
            strip.DragTabTo(w * 0.4);                   // over A: A and B slide right
            Assert.Equal(w, strip.TabShiftTarget(a), 1);
            Assert.Equal(w, strip.TabShiftTarget(b), 1);
            strip.EndTabDrag(commit: false);
            Pump(window);
            Assert.Equal(new[] { a, b, c }, Ids(window));
            Assert.All(new[] { a, b, c }, id => Assert.Equal(0, strip.TabShiftTarget(id), 1));
        });

        /// <summary>A press and release without moving is a click: the tab opens and nothing is dragged.</summary>
        [Fact]
        public void ATabDragUnderTheThresholdMovesNothing() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            var (strip, a, b, c, w) = ThreeTabs(window, host);
            strip.BeginTabDrag(b, w * 1.5);
            strip.DragTabTo(w * 1.5 + 2);
            strip.EndTabDrag(commit: true);
            Pump(window);
            Assert.Equal(new[] { a, b, c }, Ids(window));
        });

        // More tabs than the strip holds, so some sit in the overflow list.
        private static NoteTabStrip Crowded(MainWindow window, KillerNotes.Controls.IGroupManagerHost host)
        {
            window.Width = 1400; window.Height = 720;
            MarkdownAuthoringTests.Ready(window);
            var ids =Enumerable.Range(1, 10).Select(i => NoteStore.Create("Crowd " + i)).ToArray();
            Call(window, "RefreshList", false);
            foreach (long id in ids) host.OpenNote(id);
            host.OpenNote(ids[0]);
            Pump(window);
            var strip = (NoteTabStrip)window.FindName("NoteTabBar");
            Assert.Contains(Tabs(window).Tabs, t => !t.IsStripVisible);
            Assert.True(Shown(window).Length >= 2);
            return strip;
        }

        private static long[] Shown(MainWindow window) => Tabs(window).Tabs.Where(t => t.IsStripVisible).Select(t => t.NoteId).ToArray();

        /// <summary>A row dragged out of the overflow list joins the strip under the pointer, the others slide aside,
        /// and the drop leaves it on the strip as the active tab. The strip keeps its length.</summary>
        [Fact]
        public void AnOverflowTabDraggedOntoTheStripLandsThereAndBecomesActive() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            var strip = Crowded(window, host);
            var before = Shown(window);
            long moving = Tabs(window).Tabs.Last(t => !t.IsStripVisible).NoteId;
            Assert.True(strip.BeginOverflowDrag(moving));
            Assert.True(strip.IsOverflowDragging);
            Assert.True(Tabs(window).Find(moving)!.IsStripVisible);
            Assert.Equal(before.Length, Shown(window).Length);
            strip.DragTabTo(0);                          // all the way left: every other strip tab slides right
            Assert.All(Shown(window).Where(id => id != moving), id => Assert.Equal(strip.TabCellWidth(), strip.TabShiftTarget(id), 1));
            strip.EndTabDrag(commit: true);
            Pump(window);
            Assert.Equal(moving, Shown(window)[0]);
            Assert.Equal(moving, Tabs(window).ActiveId);
            Assert.Equal(before.Length, Shown(window).Length);
            Assert.False(strip.IsTabDragging);
        });

        /// <summary>Escape or a lost mouse sends a tab pulled from the list back into it, the strip as it was.</summary>
        [Fact]
        public void ACanceledOverflowDragPutsTheTabBackInTheList() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            var strip = Crowded(window, host);
            var order = Ids(window);
            var shown = Shown(window);
            long active = Tabs(window).ActiveId;
            long moving = Tabs(window).Tabs.Last(t => !t.IsStripVisible).NoteId;
            Assert.True(strip.BeginOverflowDrag(moving));
            strip.DragTabTo(40);
            strip.EndTabDrag(commit: false);
            Pump(window);
            Assert.Equal(order, Ids(window));
            Assert.Equal(shown, Shown(window));
            Assert.Equal(active, Tabs(window).ActiveId);
            Assert.False(Tabs(window).Find(moving)!.IsStripVisible);
        });

        /// <summary>A strip tab let go on the chevron goes into the list and the next tab takes its place; the active
        /// tab hands over to its strip neighbor first.</summary>
        [Fact]
        public void AStripTabDroppedOnTheChevronGoesIntoTheList() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            var strip = Crowded(window, host);
            var shown = Shown(window);
            long active = Tabs(window).ActiveId;
            long idle = shown.First(id => id != active);
            strip.DropTabOnOverflow(idle);
            Pump(window);
            Assert.False(Tabs(window).Find(idle)!.IsStripVisible);
            Assert.Equal(active, Tabs(window).ActiveId);
            Assert.Equal(shown.Length, Shown(window).Length);

            var now = Shown(window);
            int i = System.Array.IndexOf(now, active);
            long heir = i + 1 < now.Length ? now[i + 1] : now[i - 1];
            strip.DropTabOnOverflow(active);
            Pump(window);
            Assert.False(Tabs(window).Find(active)!.IsStripVisible);
            Assert.Equal(heir, Tabs(window).ActiveId);
            Assert.Equal(shown.Length, Shown(window).Length);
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
            long a = NoteStore.Create("Placed"), b = NoteStore.Create("Beside it");   // one note alone has no strip
            Call(window, "RefreshList", false);
            host.OpenNote(a);
            host.OpenNote(b);
            Pump(window);
            var strip = (NoteTabStrip)window.FindName("NoteTabBar");
            var card = (FrameworkElement)window.FindName("NotePaneFace");
            try
            {
                Call(window, "SetTabsInTitleBar", false);   // the strip's own row, where two tabs would go up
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
            finally { Call(window, "SetTabPlacement", false); Call(window, "SetTabsInTitleBar", true); }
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
                Call(window, "SetTabsInTitleBar", false);
                if (!MainWindow.FormatBarDocked) Call(window, "ToggleFormatBarPlacement");
                for (int i = 0; i < 4; i++) { Pump(window); window.UpdateLayout(); }
                Landed(window);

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
                // The panel's edge is the only bevel: the docked bar lies flat on it with no frame of its own, so
                // inside the panel's white and #808080 edges there is only face down to the well (2026-11-29).
                string[] edges = { "#FFFFFF", "#DFDFDF", "#808080", "#000000" };
                double past = cardRight - 30, mid = System.Math.Round((bar.Top + bar.Bottom) / 2);
                for (double y = System.Math.Round(card.Top) + 3; y < System.Math.Round(bar.Bottom); y++)
                    Assert.True(!edges.Contains(At(past, y)), $"a second bevel runs across the docked bar: {At(past, y)} at {past:0},{y:0}");
                // The panel's own edge is two pixels, white then #dfdfdf, as Win98's page is; a third is a second bevel.
                for (double x = cardLeft + 2; x <= cardLeft + 7; x++)
                    Assert.True(!edges.Contains(At(x, mid)), $"a second bevel runs down the docked bar's left side: {At(x, mid)} at {x:0},{mid:0}");
                for (double x = cardRight - 7; x <= cardRight - 2; x++)
                    Assert.True(!edges.Contains(At(x, mid)), $"a second bevel runs down the docked bar's right side: {At(x, mid)} at {x:0},{mid:0}");
            }
            finally
            {
                if (MainWindow.FormatBarDocked != wasDocked) Call(window, "ToggleFormatBarPlacement");
                ThemeManager.Apply(previous);
            }
        });

        // 98SE, tabs on top, bar floating: the tabs stand on a raised gray page, as Win98's tab control does,
        // and the note's paper lies straight on it, with no sunken frame. The page's white over #dfdfdf top runs
        // past the last tab, opens into gray under the selected tab (never the note's white paper), two face rows
        // follow, then one #808080 row (the floating bar's own bottom edge) and the paper. No black row.
        [Fact]
        public void On98SEAFloatingBarLeavesARaisedGrayPageUnderTheTabs() => CardColorBehaviorTests.WithShell((window, host) =>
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
                Call(window, "SetTabsInTitleBar", false);
                if (MainWindow.FormatBarDocked) Call(window, "ToggleFormatBarPlacement");
                for (int i = 0; i < 4; i++) { Pump(window); window.UpdateLayout(); }
                Landed(window);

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

                void Is(string want, double x, double y, string what) =>
                    Assert.True(At(x, y) == want, $"{what} is {At(x, y)} at {x:0},{y:0}, want {want}");

                // The tab shape itself is On98SETheTabStripIsWindows98sTabControl's; this pins the page under it.
                double page = System.Math.Round(card.Top) + 1, mid = System.Math.Round(tab.Left + tab.Width / 2);
                double cardLeft = System.Math.Round(card.Left), cardRight = System.Math.Round(card.Right) - 1, past = cardRight - 3;
                Assert.True(tabs.Right < past - 4, "the probe column sits past the last tab");
                Is("#FFFFFF", past, page, "past the last tab the page's outer top row");
                Is("#DFDFDF", past, page + 1, "past the last tab the page's inner top row");
                Is("#C0C0C0", past, page + 2, "the page's face");
                Is("#C0C0C0", past, page + 3, "the page's face");
                Is("#808080", past, page + 4, "the strip's bottom edge");
                Assert.True(At(past, page + 5) is not ("#C0C0C0" or "#808080" or "#000000"),
                    $"under the strip's bottom edge is {At(past, page + 5)} at {past:0},{page + 5:0}, want the paper");
                for (double y = page - 1; y <= page + 3; y++)
                    Is("#C0C0C0", mid, y, "under the selected tab the page opens into gray, so the row");
                Is("#FFFFFF", cardLeft, page + 2, "the page's outer left edge");
                Is("#DFDFDF", cardLeft + 1, page + 2, "the page's inner left edge");
                Is("#000000", cardRight, page + 2, "the page's outer right edge");
                Is("#808080", cardRight - 1, page + 2, "the page's inner right edge");
                Is("#FFFFFF", cardLeft, card.Top + 100, "the page's raised outer left edge down the note");
                Is("#000000", cardRight, card.Top + 100, "the page's raised outer right edge down the note");

                // Parked against either side of the page, the bar leaves that side's edge columns and its corner
                // exactly as they are with the bar out in the middle: one unbroken line.
                string Columns()
                {
                    var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    bmp.Render(root);
                    var px = new byte[stride * bmp.PixelHeight];
                    bmp.CopyPixels(px, stride, 0);
                    var sb = new System.Text.StringBuilder();
                    for (double y = page - 1; y <= page + 40; y++)
                        foreach (double x in new[] { cardLeft, cardLeft + 1, cardLeft + 2, cardRight - 2, cardRight - 1, cardRight })
                        {
                            int i = (int)y * stride + (int)x * 4;
                            sb.Append($"{x:0},{y:0} #{px[i + 2]:X2}{px[i + 1]:X2}{px[i]:X2}\n");
                        }
                    return sb.ToString();
                }
                void Park(bool rightSide, double gap)
                {
                    const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
                    typeof(MainWindow).GetField("_fmtAnchorRight", F)!.SetValue(window, rightSide);
                    typeof(MainWindow).GetField("_fmtGap", F)!.SetValue(window, (double?)gap);
                    typeof(MainWindow).GetField("_fmtCenterFrac", F)!.SetValue(window, null);
                    Call(window, "PositionFormatBar");
                    for (int i = 0; i < 4; i++) { Pump(window); window.UpdateLayout(); }
                }
                Park(false, 40);
                string clear = Columns();
                foreach (bool rightSide in new[] { false, true })
                {
                    Park(rightSide, 0);
                    string[] want = clear.Split('\n'), got = Columns().Split('\n');
                    Rect bar = Bounds((FrameworkElement)window.FindName("FormatBar"), root);
                    double barFoot = System.Math.Round(bar.Bottom) - 1;
                    for (int i = 0; i < want.Length; i++)
                    {
                        // Only the side the bar is parked on; the other side's inner column is under the bar's run.
                        // On the left the page's edge is white alone, so under the strip the bar shares it: its face
                        // runs up to that white column, and its #808080 bottom row reaches it.
                        double y = double.Parse(want[i].Split(' ')[0].Split(',').ElementAtOrDefault(1) ?? "0");
                        if (!rightSide && want[i].StartsWith($"{cardLeft + 1:0},") && y > page + 4 && y <= barFoot)
                        {
                            Assert.True(got[i].EndsWith(y < barFoot ? "#C0C0C0" : "#808080"), $"bar parked left: {got[i]}, want the bar's {(y < barFoot ? "face" : "bottom edge")}");
                            continue;
                        }
                        bool leftCol = want[i].StartsWith($"{cardLeft:0},") || want[i].StartsWith($"{cardLeft + 1:0},");
                        bool rightCol = want[i].StartsWith($"{cardRight:0},") || want[i].StartsWith($"{cardRight - 1:0},");
                        if (rightSide ? rightCol : leftCol)
                            Assert.True(want[i] == got[i], $"bar parked {(rightSide ? "right" : "left")}: {got[i]}, want {want[i]}");
                    }
                }
            }
            finally
            {
                if (MainWindow.FormatBarDocked != wasDocked) Call(window, "ToggleFormatBarPlacement");
                ThemeManager.Apply(previous);
            }
        });

        // The Win98 tab painters only draw on 98SE: one for the page and a row of tabs, above or below the note, and one
        // for tabs in the title bar. Every other theme keeps its own chrome, so both must have nothing on them there.
        [Fact]
        public void TheRetroTabPainterStandsDownOutsideTopTabsOn98SE() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            Theme previous = ThemeManager.Current;
            try
            {
                MarkdownAuthoringTests.Ready(window);
                long a = NoteStore.Create("Behind"), b = NoteStore.Create("In front");
                Call(window, "RefreshList", false);
                host.OpenNote(a);
                Pump(window);
                host.OpenNote(b);
                var painter = (RetroTabPainter)window.FindName("RetroTabPaint");
                var title = (RetroTabPainter)window.FindName("RetroTitlePaint");
                void Settle() { for (int i = 0; i < 4; i++) { Pump(window); window.UpdateLayout(); } }

                ThemeManager.Apply(Theme.SE98);
                Call(window, "SetTabPlacement", false);
                Call(window, "SetTabsInTitleBar", false);
                Settle();
                Assert.True(painter.RunCount > 0, "98SE tabs on top are painted");
                Assert.Equal(0, title.RunCount);

                Call(window, "SetTabPlacement", true);
                Settle();
                // Below the note the same painter draws the strip along the card's foot (UpdateRetroTabFootStrip).
                Assert.True(painter.RunCount > 0, "98SE tabs below the note are painted along the foot");
                Call(window, "SetTabPlacement", false);

                window.Width = 1600; window.Height = 860;
                Call(window, "SetTabsInTitleBar", true);
                Settle();
                Assert.True((bool)typeof(MainWindow).GetField("_tabsInTitle", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window), "98SE kept its tabs out of the title bar");
                Assert.True(title.RunCount > 0, "98SE tabs in the title bar are painted there");
                Assert.True(painter.RunCount > 0, "the page under them keeps its painted edge");
                Call(window, "SetTabsInTitleBar", false);
                Settle();

                foreach (Theme theme in System.Enum.GetValues(typeof(Theme)))
                {
                    if (theme == Theme.SE98) continue;
                    ThemeManager.Apply(theme);
                    Settle();
                    Assert.True(painter.RunCount + title.RunCount == 0, $"the Win98 tab painter draws on {theme}");
                }
            }
            finally
            {
                Call(window, "SetTabsInTitleBar", false);
                Call(window, "SetTabPlacement", false);
                ThemeManager.Apply(previous);
            }
        });

        // 98SE tabs on top are Windows 98's tab control, measured pixel by pixel from Win98 SE's System
        // Properties (scratch spec WIN98-TAB-SPEC.md, 2026-11-29). Every face is #C0C0C0, every edge two
        // pixels (W over L on the top and left, G then K on the right), inactive sides run unbroken down to
        // the page's W-over-L top edge, which runs under every inactive tab and opens only under the selected
        // one, and the selected tab stands two rows taller. Checked with the bar docked and floating, with the
        // selected tab last and in the middle, because each case once broke a different way.
        [Theory]
        [InlineData(true, 0)]
        [InlineData(false, 0)]
        [InlineData(true, 1)]
        [InlineData(false, 1)]
        [InlineData(true, 2)]
        [InlineData(false, 2)]
        public void On98SETheTabStripIsWindows98sTabControl(bool docked, int selected) => CardColorBehaviorTests.WithShell((window, host) =>
        {
            Theme previous = ThemeManager.Current;
            bool wasDocked = MainWindow.FormatBarDocked;
            try
            {
                window.Width = 1100; window.Height = 640;
                MarkdownAuthoringTests.Ready(window);
                long[] ids = { NoteStore.Create("Groceries"), NoteStore.Create("Ideas"), NoteStore.Create("Meeting notes") };
                Call(window, "RefreshList", false);
                foreach (long id in ids) { host.OpenNote(id); Pump(window); }
                host.OpenNote(ids[selected]);
                ThemeManager.Apply(Theme.SE98);
                Call(window, "SetTabPlacement", false);
                Call(window, "SetTabsInTitleBar", false);
                if (MainWindow.FormatBarDocked != docked) Call(window, "ToggleFormatBarPlacement");
                for (int i = 0; i < 6; i++) { Pump(window); window.UpdateLayout(); }
                Landed(window);

                var root = (FrameworkElement)window.Content;
                var strip = (NoteTabStrip)window.FindName("NoteTabBar");
                Rect card = Bounds((FrameworkElement)window.FindName("NotePaneFace"), root);
                Rect tabs = Bounds(strip.TabItems, root);
                Rect activeCell = Bounds((FrameworkElement)System.Windows.Media.VisualTreeHelper.GetParent(Assert.IsAssignableFrom<FrameworkElement>(strip.ActiveTabFace())), root);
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
                const string W = "#FFFFFF", L = "#DFDFDF", G = "#808080", K = "#000000", F = "#C0C0C0";
                // The one deliberate difference from Win98: inactive tab faces stay the family's darker gray.
                const string I = "#9F9F9F";
                var faults = new System.Collections.Generic.List<string>();
                var seen = new System.Collections.Generic.Dictionary<string, int>();
                void Is(string want, double x, double y, string what)
                {
                    if (At(x, y) == want) return;
                    seen.TryGetValue(what, out int n);
                    seen[what] = n + 1;
                    if (n == 0) faults.Add($"{what}: {At(x, y)} at {x:0},{y:0}, want {want}");
                }

                double left = System.Math.Round(card.Left), right = System.Math.Round(card.Right) - 1;
                double tabsEnd = System.Math.Round(tabs.Right) + 1;
                // The selected tab is the highest white run on the strip; its sides are two pixels past the run's
                // ends (the cut corners), and it has to stand over the active tab's own cell.
                double aTop = -1, aLeft = -1, aRight = -1;
                for (double y = System.Math.Round(tabs.Top); y < card.Bottom && aTop < 0; y++)
                    for (double x = left; x <= tabsEnd && aTop < 0; x++)
                        if (At(x, y) == W)
                        {
                            aTop = y;
                            double end = x;
                            while (end + 1 <= tabsEnd && At(end + 1, y) == W) end++;
                            aLeft = x - 2; aRight = end + 2;
                        }
                Assert.True(aTop > 0, "no tab top on the strip");
                double center = (aLeft + aRight) / 2;
                Assert.True(center > activeCell.Left && center < activeCell.Right,
                    $"the highest tab top runs {aLeft:0}-{aRight:0}, not over the selected tab's cell {activeCell.Left:0}-{activeCell.Right:0}");
                // The page's top edge: the first white row down the column past the last tab.
                // Three pixels in from the page's right side, inside its cut corner and clear of a floating bar,
                // which can sit anywhere along the top while it slides.
                double past = right - 3, page = -1;
                for (double y = System.Math.Round(tabs.Top); y < card.Bottom && page < 0; y++)
                    if (At(past, y) == W) page = y;
                Assert.True(page > 0, $"no page top edge past the last tab at x {past:0}");

                // As tall as KillerScan's 98SE view tabs: 25 rows from the selected tab's top to
                // the page and 23 from an inactive one's, with every label and close button on one row, as Win98's
                // labels share a row although the selected tab stands taller.
                if (page - aTop != 25) faults.Add($"the selected tab is {page - aTop} rows to the page, want 25 as KillerScan's");
                var rows = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.HashSet<double>>
                    { ["tabLbl"] = new(), ["tabClose"] = new() };
                void Walk(System.Windows.DependencyObject d)
                {
                    for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(d); i++)
                    {
                        var c = System.Windows.Media.VisualTreeHelper.GetChild(d, i);
                        if (c is FrameworkElement fe && rows.TryGetValue(fe.Name, out var set) && fe.IsVisible)
                            set.Add(System.Math.Round(Bounds(fe, root).Top, 2));
                        Walk(c);
                    }
                }
                Walk(strip.TabItems);
                foreach (var part in rows)
                    if (part.Value.Count != 1) faults.Add($"the tabs' {part.Key} tops differ: {string.Join(", ", part.Value)}");
                if (rows["tabLbl"].Count == 1 && System.Linq.Enumerable.Single(rows["tabLbl"]) - aTop != 6)
                    faults.Add($"the labels start {System.Linq.Enumerable.Single(rows["tabLbl"]) - aTop:0.##} rows under the selected tab's top, want 6 (a cap 10 rows down, as KillerScan's)");

                // Rule 8 and 9: W over L along the page top, under every inactive tab and past the last one,
                // open only across the selected tab; the page's own left and right sides.
                for (double x = left + 2; x <= right - 2; x++)
                {
                    if (x >= aLeft && x <= aRight) continue;
                    Is(W, x, page, "the page's top edge");
                    Is(L, x, page + 1, "the page's inner top edge");
                }
                for (double x = aLeft + 2; x <= aRight - 2; x++)
                {
                    Is(F, x, page, "under the selected tab the page opens into its face");
                    Is(F, x, page + 1, "under the selected tab the page opens into its face");
                }
                // The notch: a page corner no selected tab stands on is cut as a tab's corner is.
                if (aLeft > left)
                {
                    Is(F, left, page, "the face outside the page's cut top-left corner");
                    Is(F, left + 1, page, "the face outside the page's cut top-left corner");
                    Is(F, left, page + 1, "the face outside the page's cut top-left corner");
                    Is(W, left + 1, page + 1, "the page's top-left corner diagonal");
                }
                Is(F, right - 1, page, "the face outside the page's cut top-right corner");
                Is(F, right, page, "the face outside the page's cut top-right corner");
                Is(F, right, page + 1, "the face outside the page's cut top-right corner");
                Is(K, right - 1, page + 1, "the page's top-right corner diagonal");
                // Two rows down: the page's own sides, above the note's sunken well in both layouts.
                Is(W, left, page + 2, "the page's left edge");
                Is(L, left + 1, page + 2, "the page's inner left edge");
                Is(K, right, page + 2, "the page's right edge");
                Is(G, right - 1, page + 2, "the page's inner right edge");

                // Rule 4: the selected tab's top is two rows above the inactive tops.
                double inactiveTop = -1;
                double probe = aLeft > left + 40 ? aLeft - 30 : aRight + 40;
                for (double y = aTop - 4; y < page && inactiveTop < 0; y++)
                    if (At(probe, y) == W) inactiveTop = y;
                Assert.True(inactiveTop > 0, $"no inactive tab top at x {probe:0}");
                if (inactiveTop - aTop != 2) faults.Add($"the selected tab's top is at row {aTop:0} and the inactive tops at {inactiveTop:0}; Win98 puts the selected one 2 rows higher");

                // Rules 1, 2, 3, 6 and 7, walking the row just above the page edge from the strip's start: each
                // inactive tab is W, L, face, G, K, and its sides run unbroken from under its corner to the page.
                double row = page - 1, sideTop = inactiveTop + 2;
                bool inside = false;
                for (double x = left; x <= tabsEnd; x++)
                {
                    // The tab after the selected one starts under it, its left side hidden.
                    if (x >= aLeft && x <= aRight) { inside = true; continue; }
                    string c = At(x, row);
                    if (c == W)
                    {
                        inside = true;
                        for (double y = sideTop; y <= row; y++) { Is(W, x, y, "an inactive tab's left side"); Is(L, x + 1, y, "an inactive tab's inner left side"); }
                    }
                    else if (c == K)
                    {
                        inside = false;
                        for (double y = sideTop; y <= row; y++) { Is(K, x, y, "an inactive tab's right side"); Is(G, x - 1, y, "an inactive tab's inner right side"); }
                    }
                    else if (c != L && c != G)
                        Is(inside ? I : F, x, row, inside ? "an inactive tab's face" : "the window face beside the tabs");
                }
                // Rule 3 on the inactive tabs: each white top run stops two pixels short of its sides, joined by
                // one diagonal pixel, with window face outside it.
                for (double x = left; x <= tabsEnd; x++)
                {
                    if (x >= aLeft && x <= aRight || At(x, inactiveTop) != W || At(x - 1, inactiveTop) == W) continue;
                    double end = x;
                    while (end + 1 <= tabsEnd && At(end + 1, inactiveTop) == W) end++;
                    bool hidden = x == aRight + 1;
                    if (!hidden)
                    {
                        Is(W, x - 1, inactiveTop + 1, "an inactive tab's left corner diagonal");
                        Is(F, x - 2, inactiveTop, "the face outside an inactive tab's left corner");
                        Is(F, x - 1, inactiveTop, "the face outside an inactive tab's left corner");
                        Is(F, x - 2, inactiveTop + 1, "the face outside an inactive tab's left corner");
                        Is(W, x - 2, inactiveTop + 2, "an inactive tab's left side under its corner");
                    }
                    if (end + 2 < aLeft || end > aRight)
                    {
                        Is(K, end + 1, inactiveTop + 1, "an inactive tab's right corner diagonal");
                        Is(F, end + 1, inactiveTop, "the face outside an inactive tab's right corner");
                        Is(F, end + 2, inactiveTop, "the face outside an inactive tab's right corner");
                        Is(F, end + 2, inactiveTop + 1, "the face outside an inactive tab's right corner");
                        Is(K, end + 2, inactiveTop + 2, "an inactive tab's right side under its corner");
                    }
                    x = end;
                }
                Is(W, probe, inactiveTop, "an inactive tab's top edge");
                Is(L, probe, inactiveTop + 1, "an inactive tab's inner top edge");
                Is(I, probe, row - 1, "an inactive tab's face");

                // The selected tab: W over L on the top and left, G then K on the right, cut corners.
                double mid = System.Math.Round((aLeft + aRight) / 2), side = System.Math.Round((aTop + page) / 2);
                Is(W, mid, aTop, "the selected tab's top edge");
                Is(L, mid, aTop + 1, "the selected tab's inner top edge");
                Is(W, aLeft, side, "the selected tab's left side");
                Is(L, aLeft + 1, side, "the selected tab's inner left side");
                Is(K, aRight, side, "the selected tab's right side");
                Is(G, aRight - 1, side, "the selected tab's inner right side");
                Is(W, aLeft + 1, aTop + 1, "the selected tab's left corner diagonal");
                Is(K, aRight - 1, aTop + 1, "the selected tab's right corner diagonal");
                // Above the label, which shares the tab's middle row.
                Is(F, mid, aTop + 3, "the selected tab's face");
                // The selected face runs all the way to its edges: no neighbor's darker face shows inside it.
                for (double y = aTop + 2; y < page; y++)
                    foreach (double x in new[] { aLeft + 2, aLeft + 3, aRight - 3, aRight - 2 })
                        Is(F, x, y, "the selected tab's face at its edge");

                if (faults.Count > 0 && System.Environment.GetEnvironmentVariable("KN_TAB_SHOT") is string shot)
                {
                    var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                    using var file = System.IO.File.Create(System.IO.Path.Combine(shot, $"theory-{(docked ? "docked" : "floating")}-{selected}.png"));
                    png.Save(file);
                }
                Assert.True(faults.Count == 0, $"98SE tabs {(docked ? "docked" : "floating")}, tab {selected} selected, card top {card.Top:0}, page top {page:0}, selected {aLeft:0}-{aRight:0} from {aTop:0}:\n"
                    + string.Join("\n", faults.Select(f => { int c = f.IndexOf(':'); return c > 0 && seen.TryGetValue(f.Substring(0, c), out int n) && n > 1 ? $"{f} (and {n - 1} more)" : f; })));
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
