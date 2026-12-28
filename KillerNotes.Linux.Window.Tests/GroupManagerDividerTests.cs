using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerNotes.Controls;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The divider between the groups and their notes in the group manager is dragged to share out the room,
    /// as on Windows.</summary>
    public sealed class GroupManagerDividerTests
    {
        /// <summary>Opens the group manager with its shortcut, and gives its panes. One closed earlier can still be
        /// listed for a moment, so only a new one counts.</summary>
        private static async Task<Grid> Open(RealWindow real)
        {
            var before = RealWindow.Shown<Grid>().Where(g => g.Name == "PanesGrid").ToList();
            real.Window.Activate();   // the shortcut is the main window's
            real.Settle();
            real.Press(Key.O, RawInputModifiers.Alt | RawInputModifiers.Shift);
            Grid? panes = null;
            await real.Until(() => (panes = RealWindow.Shown<Grid>().FirstOrDefault(g => g.Name == "PanesGrid" && !before.Contains(g))) != null, "the group manager");
            return panes!;
        }

        [Fact]
        public Task DraggingTheDividerWidensTheGroups() => RealWindow.Run(async real =>
        {
            var panes = await Open(real);
            var manager = (GroupManagerWindow)TopLevel.GetTopLevel(panes)!;
            try
            {
                panes.ColumnDefinitions[0].Width = new GridLength(200);   // the manager is kept between openings
                real.Settle();
                double was = panes.ColumnDefinitions[0].ActualWidth;
                var wall = panes.TranslatePoint(new Point(was + 5, panes.Bounds.Height / 2), manager)!.Value;
                manager.MouseDown(wall, MouseButton.Left);
                manager.MouseMove(wall + new Point(60, 0), RawInputModifiers.LeftMouseButton);
                manager.MouseUp(wall + new Point(60, 0), MouseButton.Left);
                real.Settle();
                RealWindow.Shoot("group-manager-divider", manager);
                Assert.InRange(panes.ColumnDefinitions[0].ActualWidth, was + 50, was + 70);
            }
            finally { await Close(real, manager); }
        });

        [Fact]
        public Task ALongTitleStopsWhereTheDateBegins() => RealWindow.Run(async real =>
        {
            var panes = await Open(real);
            var manager = (GroupManagerWindow)TopLevel.GetTopLevel(panes)!;
            try
            {
                panes.ColumnDefinitions[0].Width = new GridLength(400);   // the divider dragged over, leaving the notes little room
                real.Settle();
                RealWindow.Shoot("group-manager-narrow-notes", manager);
                var rows = panes.GetVisualDescendants().OfType<Grid>()
                    .Where(g => g.DataContext is NoteRowItem && g.ColumnDefinitions.Count == 3).ToList();
                Assert.NotEmpty(rows);
                int long_ = 0;
                foreach (var row in rows)
                {
                    var title = row.GetVisualDescendants().OfType<TextBlock>().First();
                    if (title.TranslatePoint(new Point(title.Bounds.Width, 0), row)!.Value.X > row.ColumnDefinitions[0].ActualWidth) long_++;
                    // What the title draws, in window terms, ends where the date column starts.
                    double date = row.TranslatePoint(new Point(row.ColumnDefinitions[0].ActualWidth, 0), manager)!.Value.X;
                    var drawn = title.GetTransformedBounds()!.Value;
                    double right = System.Math.Min(drawn.Clip.Right, drawn.Bounds.TransformToAABB(drawn.Transform).Right);
                    Assert.True(right <= date + 0.5, $"{title.Text} draws to {right}, the date starts at {date}");
                }
                Assert.True(long_ > 0, "no title is longer than its cell, so nothing was there to stop");
            }
            finally { await Close(real, manager); }
        });

        /// <summary>Closes the manager and gives the main window back its focus, where the next test types. It fades first, and
        /// asked for meanwhile it would only be brought to the front.</summary>
        private static async Task Close(RealWindow real, Avalonia.Controls.Window manager)
        {
            manager.Close();
            await real.Until(() => !RealWindow.Windows.Contains(manager), "the group manager to close", 30);
            real.Window.Activate();
            real.Surface.Focus();
            real.Settle();
        }
    }
}
