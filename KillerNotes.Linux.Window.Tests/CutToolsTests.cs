using System.Collections;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using KillerNotes.Controls;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;
using Theme = KillerNotes.Services.Theme;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>What the app draws itself in the cut-paper look: the sidebar's resize line and the graph's notes.</summary>
    public sealed class CutToolsTests
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private static object? Do(object on, string method, params object[] with) => on.GetType().GetMethod(method, Hidden)!.Invoke(on, with);

        [Theory]
        [InlineData(Theme.Dark, false)]
        [InlineData(Theme.Dark, true)]
        [InlineData(Theme.SE98, false)]
        public Task TheResizeLineGoesFullLengthBesideTheRail(Theme theme, bool right) => RealWindow.Run(async real =>
        {
            var was = ThemeManager.Current;
            var main = (MainWindow)real.Window;
            try
            {
                ThemeManager.Apply(theme);
                Do(main, "SelectSidebarSide", right);
                await real.Until(() => real.Find<Control>().Any(c => c.Name == "SidebarResizeGrip"), "the grip");
                var grip = real.Named<Control>("SidebarResizeGrip");
                var line = grip.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "line");
                Assert.Equal(0, line.Opacity);
                real.Window.MouseMove(grip.TranslatePoint(new Point(2, grip.Bounds.Height / 2), real.Window)!.Value);
                await real.Until(() => line.Opacity == 1, "the line to show");
                real.Shoot($"grip-{theme}-{(right ? "right" : "left")}");
                Assert.Equal(grip.Bounds.Height, line.Bounds.Height);
                Assert.Equal(right ? HorizontalAlignment.Left : HorizontalAlignment.Right, line.HorizontalAlignment);
                Assert.Equal(theme == Theme.SE98, grip.OpacityMask != null);
            }
            finally
            {
                Do(main, "SelectSidebarSide", false);
                ThemeManager.Apply(was);
                real.Settle();
            }
        });

        [Fact]
        public Task ANoteInTheGraphIsAlwaysTheSamePieceAndShowsThatItIsPicked() => RealWindow.Run(async real =>
        {
            var was = ThemeManager.Current;
            NoteStore.DeleteGraphLayout("");
            for (int i = 0; i < 6; i++) NoteStore.SetLinks(NoteStore.Create("Piece " + i), ["Piece " + (i + 1) % 6, "Not written"]);
            try
            {
                ThemeManager.Apply(Theme.Dark);
                var before = await Graph(real, async graph =>
                {
                    var nodes = Nodes(graph);
                    object picked = nodes.First(n => !Get<bool>(n, "Ghost")), over = nodes.Last(n => !Get<bool>(n, "Ghost"));
                    Assert.All(nodes, n => Assert.Equal(4, Get<Point[]?>(n, "Piece")!.Length));
                    Do(graph, "SetSelected", picked, true);
                    Do(graph, "Hover", over, true);
                    real.Settle();
                    var label = Get<TextBlock>(picked, "Label");
                    Assert.Same(label.FindResource("SelectionBg"), label.Background);
                    Assert.Null(Get<TextBlock>(over, "Label").Background);
                    Assert.NotEqual(Ring(picked), Ring(over));
                    Assert.NotEqual(Ring(over), Ring(nodes.First(n => n != over && n != picked && !Get<bool>(n, "Ghost"))));
                    RealWindow.Shoot("graph-pieces", graph);
                    await Task.CompletedTask;
                    return Pieces(nodes);
                });
                Assert.True(before.Values.Distinct().Count() > 2);
                Assert.Equal(before, await Graph(real, graph => Task.FromResult(Pieces(Nodes(graph)))));

                ThemeManager.Apply(Theme.SE98);
                await Graph(real, graph =>
                {
                    Assert.All(Nodes(graph), n => { Assert.Null(Get<Point[]?>(n, "Piece")); Assert.IsAssignableFrom<EllipseGeometry>(Get<Avalonia.Controls.Shapes.Path>(n, "Dot").Data); });
                    return Task.FromResult(0);
                });
            }
            finally
            {
                ThemeManager.Apply(was);
                NoteStore.DeleteGraphLayout("");
                real.Settle();
            }
        });

        // Notes of other tests can share a name.
        private static Dictionary<(string, long), string> Pieces(List<object> nodes) =>
            nodes.ToDictionary(n => (Get<string>(n, "Title"), Get<long>(n, "Id")), n => string.Join(" ", Get<Point[]?>(n, "Piece")!));
        private static double Ring(object node) => Get<Avalonia.Controls.Shapes.Path>(node, "Dot").StrokeThickness;
        private static T Get<T>(object from, string field) => (T)from.GetType().GetField(field, Hidden)!.GetValue(from)!;
        private static List<object> Nodes(GraphWindow graph) => [.. Get<IEnumerable>(graph, "_nodes").Cast<object>()];

        private static async Task<T> Graph<T>(RealWindow real, Func<GraphWindow, Task<T>> look)
        {
            var graph = new GraphWindow(_ => { }, _ => { }, -1, "Graph");
            graph.Show();
            await real.Until(() => graph.IsMoving, "the nodes to start moving");
            await real.Until(() => !graph.IsMoving, "the nodes to arrive");
            try { return await look(graph); }
            finally
            {
                graph.Close();
                await real.Until(() => !RealWindow.Windows.Contains(graph), "the graph to close");
            }
        }
    }
}
