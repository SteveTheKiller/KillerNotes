using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The graph remembers where its nodes were when it was closed. Closed before they had their places, it has
    /// nothing to remember, and what it kept would come back each time it's opened.</summary>
    public sealed class GraphClosedEarlyTests
    {
        private static GraphWindow Graph() => new(_ => { }, _ => { }, -1, "Graph");

        private static List<NoteStore.GraphNodePos> Kept() => [.. NoteStore.LoadGraphLayout("").OrderBy(p => p.NoteId)];

        private static void LinkSomeNotes()
        {
            NoteStore.DeleteGraphLayout("");
            for (int i = 0; i < 12; i++)
                NoteStore.SetLinks(NoteStore.Create("Node " + i), ["Node " + (i + 1) % 12, "Node " + i / 2]);
        }

        /// <summary>How long the drawn links are against the picture's width. The ring the nodes start on has long
        /// ones, and the layout pulls linked notes together.</summary>
        private static double LinkLength(List<NoteStore.GraphNodePos> kept)
        {
            var at = kept.ToDictionary(p => p.NoteId);
            return NoteStore.AllLinks().Where(l => at.ContainsKey(l.SrcId) && at.ContainsKey(l.DstId) && l.SrcId != l.DstId)
                .Average(l => Math.Sqrt(Math.Pow(at[l.SrcId].X - at[l.DstId].X, 2) + Math.Pow(at[l.SrcId].Y - at[l.DstId].Y, 2)))
                / (kept.Max(p => p.X) - kept.Min(p => p.X));
        }

        /// <summary>Closes it and waits, because it fades out first.</summary>
        private static async Task<List<NoteStore.GraphNodePos>> Close(RealWindow real, GraphWindow graph)
        {
            bool closed = false;
            graph.Closed += (_, _) => closed = true;
            graph.Close();
            await real.Until(() => closed, "the graph to close");
            return Kept();
        }

        private static async Task<List<NoteStore.GraphNodePos>> LeftAlone(RealWindow real)
        {
            var graph = Graph();
            graph.Show();
            await real.Until(() => graph.IsMoving, "the nodes to start moving");
            await real.Until(() => !graph.IsMoving, "the nodes to arrive");
            await Task.Delay(400);   // the fit after a resize comes a moment after the window
            await real.Until(() => !graph.IsMoving, "the nodes to arrive");
            return await Close(real, graph);
        }

        [Fact]
        public Task ClosedBeforeTheNodesHaveTheirPlacesItKeepsNothing() => RealWindow.Run(async real =>
        {
            LinkSomeNotes();
            var graph = Graph();
            graph.Show();
            Assert.Empty(await Close(real, graph));
        });

        [Fact]
        public Task ClosedWhileTheLayoutIsWorkedOutItKeepsNothing() => RealWindow.Run(async real =>
        {
            LinkSomeNotes();
            var graph = Graph();
            bool closed = false;
            graph.Closed += (_, _) => closed = true;
            graph.Loaded += (_, _) => graph.Close();   // after its own handler, which starts the layout on a worker
            graph.Show();
            await real.Until(() => closed, "the graph to close");
            Assert.Empty(Kept());
        });

        [Fact]
        public Task ANewGraphEndsInTheLayoutThatWasWorkedOut() => RealWindow.Run(async real =>
        {
            LinkSomeNotes();
            var kept = await LeftAlone(real);
            Assert.NotEmpty(kept);
            Assert.InRange(LinkLength(kept), 0.05, 0.3);
        });

        /// <summary>Nor is a note there that is only named in a link, and it is on the same way in.</summary>
        [Fact]
        public Task NotesTheKeptGraphDoesNotKnowComeBesideTheOnesTheyLinkTo() => RealWindow.Run(async real =>
        {
            LinkSomeNotes();
            var before = await LeftAlone(real);
            var added = Enumerable.Range(0, 6).Select(i => NoteStore.Create("Newcomer " + i)).ToList();
            for (int i = 0; i < added.Count; i++) NoteStore.SetLinks(added[i], ["Node " + i * 2]);
            var graph = Graph();
            graph.Show();
            await Task.Delay(100);
            var after = (await Close(real, graph)).ToDictionary(p => p.NoteId);
            double width = before.Max(p => p.X) - before.Min(p => p.X);
            Assert.All(NoteStore.AllLinks().Where(l => added.Contains(l.SrcId)), l =>
                Assert.InRange(Math.Sqrt(Math.Pow(after[l.SrcId].X - after[l.DstId].X, 2) + Math.Pow(after[l.SrcId].Y - after[l.DstId].Y, 2)) / width, 0.01, 0.3));
        });

        [Fact]
        public Task ALockedNoteStaysPutWhenASavedArrangementDoesNotKnowIt() => RealWindow.Run(async real =>
        {
            LinkSomeNotes();
            var all = (await LeftAlone(real)).Select(p => new NoteStore.GraphNodePos(p.NoteId, p.X, p.Y, true)).ToList();
            var some = all.Where((_, i) => i % 2 == 0).Select(p => new NoteStore.GraphNodePos(p.NoteId, p.X + 5, p.Y, false)).ToList();
            NoteStore.SaveGraphLayout("All locked", all);
            NoteStore.SaveGraphLayout("Every other one", some);
            var graph = Graph();
            graph.Show();
            await Task.Delay(600);   // the fit after the window has its size
            await real.Until(() => !graph.IsMoving, "the nodes to arrive");
            Assert.True(graph.ApplyLayout("All locked"));
            Assert.True(graph.ApplyLayout("Every other one"));
            var kept = await Close(real, graph);
            NoteStore.DeleteGraphLayout("All locked");
            NoteStore.DeleteGraphLayout("Every other one");
            Assert.Equal(all.Select((p, i) => i % 2 == 0 ? some[i / 2] : p), kept);
        });

        [Fact]
        public Task ClosedWhileTheNodesAreStillMovingItKeepsWhereTheyWereGoing() => RealWindow.Run(async real =>
        {
            LinkSomeNotes();
            var settled = await LeftAlone(real);
            NoteStore.DeleteGraphLayout("");
            var graph = Graph();
            graph.Show();
            await real.Until(() => graph.IsMoving, "the nodes to start moving");
            var early = await Close(real, graph);
            Assert.Equal(settled.Select(p => p.NoteId), early.Select(p => p.NoteId));
            Assert.All(settled.Zip(early), p => Assert.InRange(Math.Abs(p.First.X - p.Second.X) + Math.Abs(p.First.Y - p.Second.Y), 0, 2));
        });
    }

    public sealed class GraphThemeTests
    {
        [Fact]
        public Task ANoteWithoutAGroupTakesTheNewAccentWhileTheGraphIsOpen() => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            NoteStore.DeleteGraphLayout("");
            NoteStore.SetLinks(NoteStore.Create("Loose one"), ["Loose two"]);
            var graph = new GraphWindow(_ => { }, _ => { }, -1, "Graph");
            try
            {
                ThemeManager.Apply(Theme.Dark);
                graph.Show();
                await Task.Delay(300);
                var old = Accent(graph);
                ThemeManager.Apply(Theme.Delirium);
                real.Settle();
                Assert.NotEqual(old, Accent(graph));
                Assert.All(Dots(graph), dot => Assert.Equal(Accent(graph), dot));
            }
            finally
            {
                bool closed = false;
                graph.Closed += (_, _) => closed = true;
                graph.Close();
                await real.Until(() => closed, "the graph to close");
                ThemeManager.Apply(before);
                real.Settle();
            }
        });

        private const System.Reflection.BindingFlags Inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;

        private static string Look(object? brush) => brush switch
        {
            Avalonia.Media.ISolidColorBrush flat => flat.Color.ToString(),
            Avalonia.Media.IGradientBrush blend => string.Join(" ", blend.GradientStops.Select(s => s.Color)),
            _ => brush?.ToString() ?? "",
        };

        private static string Accent(GraphWindow graph) => Look(graph.GetType().GetMethod("Res", Inside | System.Reflection.BindingFlags.Static)!
            .Invoke(graph, ["AccentFillBrush", default(Avalonia.Media.Color)]));

        // The notes that exist and have no group's color. One that is only named in a link has no fill.
        private static List<string> Dots(GraphWindow graph)
        {
            var nodes = ((System.Collections.IEnumerable)graph.GetType().GetField("_nodes", Inside)!.GetValue(graph)!).Cast<object>()
                .Where(n => string.IsNullOrEmpty((string?)n.GetType().GetField("GroupHex", Inside)!.GetValue(n))).ToList();
            Assert.NotEmpty(nodes);
            return [.. nodes.Where(n => !(bool)n.GetType().GetField("Ghost", Inside)!.GetValue(n)!)
                .Select(n => Look(((Avalonia.Controls.Shapes.Shape)n.GetType().GetField("Dot", Inside)!.GetValue(n)!).Fill))];
        }
    }
}
