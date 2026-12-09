using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    [Collection("Application resources")]
    public sealed class FormatBarPlacementTests
    {
        private static void Open(MainWindow window)
        {
            MarkdownAuthoringTests.Ready(window);
            ((Button)window.FindName("NewNoteBtn")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
        }

        /// <summary>The bar card's Docked or Floating tile (1.7.1: the bar's own right-click is a tile card).</summary>
        private static Button PlacementTile(MainWindow window)
        {
            var bar = (Border)window.FindName("FormatBar");
            bar.RaiseEvent(new ContextMenuEventArgsShim(bar).Args);
            return Assert.IsType<Button>(NoteCards.Tile(bar.ContextMenu!, "toolmenu"));
        }

        [Fact]
        public void TheFormatBarFloatsByDefaultAndDocksFromItsMenu() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            Open(window);
            var dock = (FormatBarDock)window.FindName("FormatBarHost");
            var bar = (Border)window.FindName("FormatBar");
            var title = (TextBox)window.FindName("TitleBox");
            Assert.False(MainWindow.FormatBarDocked);
            Assert.False(dock.Docked);
            Assert.Equal("Dock toolbar", System.Windows.Automation.AutomationProperties.GetName(PlacementTile(window)));

            PlacementTile(window).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Assert.True(MainWindow.FormatBarDocked);
            Assert.Equal("1", App.GetSetting("FmtBarDocked"));
            Assert.True(dock.Docked);
            Assert.Equal(HorizontalAlignment.Stretch, bar.HorizontalAlignment);
            Assert.Null(bar.Effect);
            Assert.Equal(12, title.Margin.Left);
            Assert.Equal(12, title.Margin.Right);
            Assert.Equal("Float toolbar", System.Windows.Automation.AutomationProperties.GetName(PlacementTile(window)));

            window.ToggleFormatBarPlacement();
            window.UpdateLayout();
            Assert.False(MainWindow.FormatBarDocked);
            Assert.False(dock.Docked);
            Assert.NotEqual(HorizontalAlignment.Stretch, bar.HorizontalAlignment);
        });

        [Fact]
        public void DockedTheTitleRidesAtTheTopOfTheNoteAndFloatingPutsItBack() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            Open(window);
            var dock = (FormatBarDock)window.FindName("FormatBarHost");
            var host = (Grid)window.FindName("TitleScrollHost");
            var title = (StackPanel)window.FindName("TitleArea");
            var editor = (RichTextBox)window.FindName("Editor");
            double floatingTop = editor.Document.PagePadding.Top;
            Assert.Same(title, dock.Content);

            window.ToggleFormatBarPlacement();
            window.UpdateLayout();
            Assert.Null(dock.Content);
            Assert.Same(host, title.Parent);
            Assert.Equal(floatingTop + title.ActualHeight, editor.Document.PagePadding.Top, 3);

            window.ToggleFormatBarPlacement();
            window.UpdateLayout();
            Assert.Same(title, dock.Content);
            Assert.Empty(host.Children);
            Assert.Equal(floatingTop, editor.Document.PagePadding.Top, 3);
        });

        [Fact]
        public void DockedAWheelOverTheTitleScrollsTheNoteAndTheTitleMovesWithTheText() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            Open(window);
            var host = (Grid)window.FindName("TitleScrollHost");
            var title = (StackPanel)window.FindName("TitleArea");
            var editor = (RichTextBox)window.FindName("Editor");
            editor.Document.Blocks.Clear();
            for (int i = 0; i < 200; i++) editor.Document.Blocks.Add(new System.Windows.Documents.Paragraph(new System.Windows.Documents.Run("line " + i)));
            window.ToggleFormatBarPlacement();
            window.UpdateLayout();
            Assert.Equal(0, editor.VerticalOffset);
            double titleBefore = title.TranslatePoint(new Point(0, 0), editor).Y;
            double textBefore = editor.Document.ContentStart.GetCharacterRect(System.Windows.Documents.LogicalDirection.Forward).Top;

            host.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, -120)
                { RoutedEvent = UIElement.PreviewMouseWheelEvent });
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);

            Assert.True(editor.VerticalOffset > 0, "A wheel over the title did not scroll the note.");
            double titleMoved = title.TranslatePoint(new Point(0, 0), editor).Y - titleBefore;
            double textMoved = editor.Document.ContentStart.GetCharacterRect(System.Windows.Documents.LogicalDirection.Forward).Top - textBefore;
            Assert.Equal(-editor.VerticalOffset, titleMoved, 1);
            Assert.Equal(textMoved, titleMoved, 1);
            window.ToggleFormatBarPlacement();
        });

        [Fact]
        public void DockedTheBarCannotBeMinimizedAndComesBackMinimizedWhenFloatedAgain() => CardColorBehaviorTests.WithShell((window, _) =>
        {
            Open(window);
            var buttons = (WrapPanel)window.FindName("FmtButtons");
            window.ToggleFormatBar(animate: false);
            Assert.True(window.FormatBarMinimized);

            window.ToggleFormatBarPlacement();
            window.UpdateLayout();
            Assert.False(window.FormatBarMinimized);
            Assert.Equal(Visibility.Visible, buttons.Visibility);
            window.ToggleFormatBar(animate: false);   // F6 and the chevron do nothing while docked
            Assert.False(window.FormatBarMinimized);
            Assert.Equal("1", App.GetSetting("FmtBarMin"));

            window.ToggleFormatBarPlacement();
            window.UpdateLayout();
            Assert.True(window.FormatBarMinimized);
        });

        // Opens the bar's own right-click menu the way WPF does, so its items are built.
        private sealed class ContextMenuEventArgsShim
        {
            public RoutedEventArgs Args { get; }
            public ContextMenuEventArgsShim(FrameworkElement source)
            {
                var ctor = typeof(ContextMenuEventArgs).GetConstructor(
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance,
                    null, new[] { typeof(object), typeof(bool) }, null)!;
                Args = (RoutedEventArgs)ctor.Invoke(new object[] { source, true });
                Args.RoutedEvent = FrameworkElement.ContextMenuOpeningEvent;
                Args.Source = source;
            }
        }
    }
}
