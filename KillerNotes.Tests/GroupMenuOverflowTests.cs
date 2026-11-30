using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    [Collection("Application resources")]
    public sealed class GroupMenuOverflowTests
    {
        /// <summary>A long group list scrolls on its own; the tile row under it stays put, so New group and the group
        /// manager are always in view. A short list does not scroll.</summary>
        [Theory]
        [InlineData(3)]
        [InlineData(120)]
        public void GroupListScrollsOnlyWhenNeededAndTheTilesStayPinned(int groups) => WithGroupFlyout(groups, (window, menu) =>
        {
            var list = GroupList(menu);
            var outer = Elements(menu).OfType<ScrollViewer>().First(s => s != list);
            Assert.True(menu.ActualHeight <= SystemParameters.WorkArea.Height, "The group list must stay within the work area.");
            Assert.Equal(groups > 20 ? Visibility.Visible : Visibility.Collapsed, list.ComputedVerticalScrollBarVisibility);
            Assert.True(outer.ScrollableHeight < 1, "Only the group rows scroll, never the whole flyout.");
            var tiles = Elements(menu).OfType<Button>().ToList();
            Assert.Equal(3, tiles.Count);
            foreach (var tile in tiles)
            {
                var b = tile.TransformToAncestor(menu).TransformBounds(new Rect(tile.RenderSize));
                Assert.True(b.Top >= 0 && b.Bottom <= menu.ActualHeight + 1, "The tile row is pinned in view.");
                Assert.False(list.IsAncestorOf(tile), "The tiles sit outside the scrolling list.");
            }
            // A group row still lights up under the pointer inside the scrolling list.
            var first = Elements(list).OfType<MenuItem>().First();
            first.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
            Assert.True(first.IsHighlighted, "A group row lights up under the pointer.");
            // The last group scrolls into the list's view.
            var last = Elements(list).OfType<MenuItem>().Last();
            last.BringIntoView();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            if (groups > 20) Assert.True(list.VerticalOffset > 0);
            var bounds = last.TransformToAncestor(list).TransformBounds(new Rect(last.RenderSize));
            Assert.True(bounds.Bottom <= list.ViewportHeight + 1 && bounds.Top >= -1, "The last group must scroll into view.");
        });

        /// <summary>The family scroll fades: none at the top of a long list, a bottom fade while groups are hidden
        /// below, both in the middle, and only the top one at the end. A list that fits has neither.</summary>
        [Fact]
        public void TheGroupListFadesOnlyTheEdgesWithMorePastThem() => WithGroupFlyout(120, (window, menu) =>
        {
            var list = GroupList(menu);
            var top = Elements(menu).OfType<FrameworkElement>().Single(e => e.Name == "GroupFadeTop");
            var bottom = Elements(menu).OfType<FrameworkElement>().Single(e => e.Name == "GroupFadeBottom");
            void Settle() => window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            Assert.False(top.IsHitTestVisible || bottom.IsHitTestVisible, "Fades never take clicks.");
            Assert.Equal(0, top.Opacity, 3);
            Assert.Equal(1, bottom.Opacity, 3);
            list.ScrollToVerticalOffset(list.ScrollableHeight / 2); Settle();
            Assert.Equal(1, top.Opacity, 3);
            Assert.Equal(1, bottom.Opacity, 3);
            list.ScrollToVerticalOffset(4); Settle();
            Assert.InRange(top.Opacity, 0.01, 0.99);   // ramped over the fade's height, never a pop
            list.ScrollToEnd(); Settle();
            Assert.Equal(1, top.Opacity, 3);
            Assert.Equal(0, bottom.Opacity, 3);
        });

        [Fact]
        public void AShortGroupListHasNoFades() => WithGroupFlyout(3, (window, menu) =>
        {
            var fades = Elements(menu).OfType<FrameworkElement>().Where(e => e.Name is "GroupFadeTop" or "GroupFadeBottom").ToList();
            Assert.Equal(2, fades.Count);
            Assert.All(fades, f => Assert.Equal(0, f.Opacity, 3));
        });

        /// <summary>The group list ends with one row of three tiles: Remove from group (dimmed for a note in no group),
        /// New group and Group manager. Every row above it is a group.</summary>
        [Fact]
        public void TheGroupListEndsWithARowOfThreeTiles() => WithGroupFlyout(0, (window, menu) =>
        {
            var rows = menu.Items.Cast<object>().ToList();
            var tiles = Elements((DependencyObject)rows[rows.Count - 1]).OfType<Button>().ToList();
            Assert.Equal(new[] { LocaleManager.Loc("Str_Ctx_RemoveFromGroup"), LocaleManager.Loc("Str_Ctx_NewGroup").TrimEnd('.', '…').TrimEnd(),
                LocaleManager.Loc("Str_Ctx_ManageGroups") }, tiles.Select(b => System.Windows.Automation.AutomationProperties.GetName(b)));
            Assert.False(tiles[0].IsEnabled, "Remove from group keeps its spot, dimmed, for a note in no group.");
            Assert.Equal(new[] { "Ctrl+G", "Alt+Shift+O" }, tiles.Skip(1).Select(b => System.Windows.Automation.AutomationProperties.GetAcceleratorKey(b)));
            // Every row in the list is a group, and the tiles sit side by side in one row.
            Assert.Equal(NoteStore.ListGroupTree().Count(), Elements(GroupList(menu)).OfType<MenuItem>().Count());
            double top = tiles[0].TranslatePoint(new Point(0, 0), menu).Y;
            Assert.All(tiles, b => Assert.Equal(top, b.TranslatePoint(new Point(0, 0), menu).Y, 1));
        });

        // Opens the note card on an ungrouped note with this many extra groups (plus Alpha and Beta) and hands over
        // its Group flyout, laid out.
        private static void WithGroupFlyout(int groups, Action<Window, ContextMenu> body) => CardColorBehaviorTests.WithShell((window, host) =>
        {
            NoteStore.AddGroup("Alpha");
            NoteStore.AddGroup("Beta");
            for (int i = 0; i < groups; i++) NoteStore.AddGroup($"Group {i:000}");
            long id = NoteStore.Create("Ungrouped sample");
            var target = new Button { Content = "Group card target" };
            var owner = new Window { Content = target, Width = 240, Height = 120, ShowInTaskbar = false };
            var card = (ContextMenu)window.FindName("NoteCard");
            ContextMenu? menu = null;
            try
            {
                owner.Show();
                host.ShowNoteCard(new[] { id }, target, false);
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                menu = CardTileHelper.OpenFlyout(card, "group");
                menu.UpdateLayout();
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                body(window, menu);
            }
            finally { if (menu != null) menu.IsOpen = false; card.IsOpen = false; owner.Close(); }
        });

        private static ScrollViewer GroupList(ContextMenu menu) =>
            Elements(menu).OfType<ScrollViewer>().Single(s => s.Name == "GroupList");

        private static IEnumerable<DependencyObject> Elements(DependencyObject root)
        {
            yield return root;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var child in Elements(VisualTreeHelper.GetChild(root, i))) yield return child;
        }
    }
}
