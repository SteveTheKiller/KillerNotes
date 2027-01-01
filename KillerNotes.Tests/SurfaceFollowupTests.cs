using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Input;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    [Collection("Application resources")]
    public sealed class SurfaceFollowupTests
    {
        [Fact]
        public void ScrolledShortcutsStayInsideOneCardEdge() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            MarkdownAuthoringTests.Ready(window);
            window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, Key.F1)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent, Source = window });
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            var scroller = (ScrollViewer)window.FindName("ShortcutScroller");
            Assert.True(scroller.IsVisible);
            scroller.ScrollToVerticalOffset(160);
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            window.UpdateLayout();
            Assert.True(scroller.VerticalOffset > 0);
            var contents = (Grid)scroller.Parent;
            // The card's corners are square, so what scrolls shows right into them and not a pixel beyond.
            Assert.NotNull(contents.Clip);
            Assert.True(contents.Clip.FillContains(new Point(0.5, 0.5)));
            Assert.False(contents.Clip.FillContains(new Point(-1, 20)));
            Assert.False(contents.Clip.FillContains(new Point(20, contents.ActualHeight + 1)));
            // The viewer's border is the top cue's rule. Its style names a color for whoever asks for one with a thickness.
            Assert.True(scroller.BorderThickness.Top == 0, "The scroll cue must not add a second rule below the card's border.");
        });

        [Fact]
        public void ExportRailOpensTheFolderPickerWithoutAnIntermediateMenu() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            MarkdownAuthoringTests.Ready(window);
            NoteStore.Create("Export sample");
            bool opened = false;
            var deadline = System.DateTime.UtcNow.AddSeconds(5);
            var timer = new DispatcherTimer { Interval = System.TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) =>
            {
                var picker = Application.Current.Windows.OfType<FileDialog>().FirstOrDefault(d => d.IsVisible);
                if (picker == null)
                {
                    if (System.DateTime.UtcNow > deadline) timer.Stop();
                    return;
                }
                timer.Stop();
                opened = picker.Owner == window;
                ((Button)picker.FindName("CaptionCloseButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            try
            {
                timer.Start();
                ((Button)window.FindName("LibraryRailBtn")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(opened);
                Assert.Single(NoteStore.List());
            }
            finally { timer.Stop(); }
        });

        [Fact]
        public void ExportRailRunsExportDirectlyAndDescribesItsShortcut() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            MarkdownAuthoringTests.Ready(window);
            Assert.Empty(NoteStore.List());
            var export = (Button)window.FindName("LibraryRailBtn");
            try
            {
                export.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(Application.Current.FindResource("Str_St_VaultEmpty"), ((TextBlock)window.FindName("StatusText")).Text);
                Assert.Null(export.ContextMenu);
                Assert.Equal("Alt+E", System.Windows.Automation.AutomationProperties.GetAcceleratorKey(export));
            }
            finally { if (export.ContextMenu != null) export.ContextMenu.IsOpen = false; }
        });

        [Fact]
        public void GraphGripBackingAppearsOnlyWithTheClassicFrame() => CardColorBehaviorTests.WithShell((_, _) =>
        {
            var previous = ThemeManager.Current;
            var graph = new GraphWindow(_ => { }, _ => { }, -1, "Graph");
            try
            {
                graph.Show();
                ThemeManager.Apply(Theme.Dark);
                graph.UpdateLayout();
                var patch = Descendants(graph).OfType<Border>().Single(b => b.Width == 21 && b.Height == 21);
                Assert.False(patch.IsVisible);
                ThemeManager.Apply(Theme.SE98);
                graph.UpdateLayout();
                Assert.True(patch.IsVisible);
                ThemeManager.Apply(Theme.Dark);
                graph.UpdateLayout();
                Assert.False(patch.IsVisible);
            }
            finally { graph.Opacity = 0; graph.Close(); ThemeManager.Apply(previous); }
        });

        [Fact]
        public void ManageTagsKeepsTheAddAndDoneActionsOnOneCompactRow() => CardColorBehaviorTests.WithShell((_, _) =>
        {
            var dialog = new TagsDialog();
            try
            {
                dialog.Show();
                dialog.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                var name = (TextBox)dialog.FindName("NewNameBox");
                var done = (Button)dialog.FindName("DoneBtn");
                var list = (ListBox)dialog.FindName("TagList");
                var root = (UIElement)dialog.Content;
                Assert.InRange(System.Math.Abs(name.TranslatePoint(new Point(0, name.ActualHeight / 2), root).Y
                    - done.TranslatePoint(new Point(0, done.ActualHeight / 2), root).Y), 0, 1);
                Assert.False(((TextBlock)dialog.FindName("DlgStatus")).IsVisible);
                var body = (StackPanel)((Grid)((Border)list.Parent).Parent).Parent;
                Assert.InRange(body.Margin.Left, 8, 16);
                Assert.InRange(body.Margin.Right, 8, 16);
                Assert.InRange(body.Margin.Top, 4, 10);
            }
            finally { dialog.Opacity = 0; dialog.Close(); }
        });

        private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                yield return child;
                foreach (var next in Descendants(child)) yield return next;
            }
        }
    }
}
