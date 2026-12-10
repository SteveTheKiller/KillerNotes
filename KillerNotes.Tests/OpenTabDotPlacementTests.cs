using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>The open-tab dot never sits on the markdown mark. A medium row is the title and one
    /// short line, so a dot centered on the row landed on the mark; there it drops under the mark.</summary>
    [Collection("Application resources")]
    public sealed class OpenTabDotPlacementTests
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void TheDotClearsTheMarkdownMark(int density) => CardColorBehaviorTests.WithShell((window, host) =>
        {
            long open = NoteStore.Create("Markdown notes", Models.Note.FormatMarkdown);
            long active = NoteStore.Create("Active");
            window.Width = 1100; window.Height = 760;
            MarkdownAuthoringTests.Ready(window);
            typeof(MainWindow).GetMethod("ApplyDensity", Any)!.Invoke(window, new object[] { density });
            typeof(MainWindow).GetMethod("RefreshList", Any)!.Invoke(window, new object[] { false });
            host.OpenNote(open);
            host.OpenNote(active);
            for (int i = 0; i < 4; i++) { window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle); window.UpdateLayout(); }

            var list = (ListBox)window.FindName("NotesList");
            var item = list.Items.OfType<Models.Note>().Single(n => n.Id == open);
            var row = (ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(item);
            var dot = Descendants(row).OfType<Ellipse>().Single(e => e.IsVisible && e.Opacity > 0);
            var mark = Descendants(row).OfType<Viewbox>().Single(v => v.IsVisible);
            Rect d = Bounds(dot, row), m = Bounds(mark, row), r = new Rect(row.RenderSize);

            Assert.False(d.IntersectsWith(m), $"density {density}: the dot {d} overlaps the markdown mark {m}");
            Assert.True(d.Top >= m.Bottom, $"density {density}: the dot ({d.Top:0.#}) is not under the mark ({m.Bottom:0.#})");
            Assert.True(r.Contains(d), $"density {density}: the dot {d} leaves the row {r}");
            Assert.True(System.Math.Abs((d.Left + d.Right) / 2 - (m.Left + m.Right) / 2) < 3, $"density {density}: the dot is not under the mark");
        });

        private static Rect Bounds(FrameworkElement element, Visual root) =>
            element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));

        private static System.Collections.Generic.IEnumerable<DependencyObject> Descendants(DependencyObject node)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                var child = VisualTreeHelper.GetChild(node, i);
                yield return child;
                foreach (var deeper in Descendants(child)) yield return deeper;
            }
        }
    }
}
