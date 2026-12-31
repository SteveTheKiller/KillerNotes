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
    /// <summary>A group name too long for the sidebar ends in an ellipsis inside the row, like a note title,
    /// instead of running off the edge, and its count badge stays in view.</summary>
    [Collection("Application resources")]
    public sealed class GroupHeaderTrimTests
    {
        [Fact]
        public void ALongGroupNameTrimsInsideTheRowAndKeepsItsCount() => CardColorBehaviorTests.WithShell((window, host) =>
        {
            const string Long = "ConnectWise PSA MCP integration research and rollout";
            NoteStore.AddGroup(Long);
            NoteStore.SetNoteGroup(NoteStore.Create("Inside"), Long);
            NoteStore.AddGroup("Short");
            NoteStore.SetNoteGroup(NoteStore.Create("Inside too"), "Short");
            window.Width = 1100; window.Height = 760;
            MarkdownAuthoringTests.Ready(window);
            typeof(MainWindow).GetMethod("RefreshList", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, new object[] { false });
            for (int i = 0; i < 4; i++) { window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle); window.UpdateLayout(); }

            var list = (ListBox)window.FindName("NotesList");
            (ListBoxItem row, TextBlock name, Border badge) Header(string group)
            {
                var item = list.Items.OfType<Models.GroupHeader>().Single(h => h.Name == group);
                var row = (ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(item);
                var text = Descendants(row).OfType<TextBlock>().Single(t => t.Name == "GroupNameText");
                var badge = Descendants(row).OfType<Border>().Single(b => b.Child is TextBlock c && c.Text == item.CountDisplay);
                return (row, text, badge);
            }

            var (longRow, longName, longBadge) = Header(Long);
            Rect rowBox = Bounds(longRow, list), nameBox = Bounds(longName, list), badgeBox = Bounds(longBadge, list);
            longName.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.True(longName.DesiredSize.Width > nameBox.Width + 1, $"the long name was not trimmed ({nameBox.Width:0.#} shown of {longName.DesiredSize.Width:0.#})");
            Assert.True(badgeBox.Right <= rowBox.Right + 0.5, $"the count badge ran off the row ({badgeBox.Right:0.#} past {rowBox.Right:0.#})");

            var (_, shortName, shortBadge) = Header("Short");
            // The name's stroke reaches 10 past it.
            Assert.True(Bounds(shortBadge, list).Left - Bounds(shortName, list).Right < 18, "a short name's count drifted away from it");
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
