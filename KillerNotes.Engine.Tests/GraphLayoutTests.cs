using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>Where the graph's nodes go. A graph of the usual size keeps the layout it always had, and a large one
    /// gets the same kind of picture in seconds.</summary>
    public sealed class GraphLayoutTests
    {
        private static readonly (double, double, double, double) Box = (86, 32, 914, 634);

        private static (double X, double Y)[] Spread(int nodes) =>
            [.. Enumerable.Range(0, nodes).Select(i => (100 + i * 37 % 800 + i * 0.01, 50.0 + i * 53 % 600))];

        private static (double X, double Y)[] OnOneSpot(int nodes) => [.. Enumerable.Repeat((500.0, 350.0), nodes)];

        // A tree, and one more link from each node to somewhere else.
        private static (int A, int B)[] Links(int nodes) => [.. Enumerable.Range(1, nodes - 1).Select(i => (i, i / 2))
            .Concat(Enumerable.Range(0, nodes).Select(i => (i, (i * 7 + 3) % nodes))).Where(l => l.Item1 != l.Item2)];

        private static (double[] X, double[] Y) Solve((double, double)[] start, int exactUpTo = GraphLayout.ExactUpTo) =>
            GraphLayout.Solve(start, Links(start.Length), 1000, 700, Box, default, exactUpTo);

        // The numbers are what 2.0.1 gives for the same nodes.
        [Theory]
        [InlineData(2, false, 374.0810909195751, 52.9299071576266, 376.68453617670241, 142.87059159146568, 750.76562709627751, 195.8004987490923)]
        [InlineData(40, false, 127.70289529128212, 346.77838076197912, 783.20770666460908, 234.95597182376255, 19149.712166103858, 13283.04541973405)]
        [InlineData(600, false, 650.56278614760845, 303.90937611618403, 779.11538146657654, 121.5099788954922, 295699.88842544006, 204209.15782368722)]
        [InlineData(40, true, 143.92153565317457, 432.23757310282525, 752.03411950507166, 165.94854757579222, 19276.933406841134, 13301.680431732728)]
        [InlineData(500, true, 553.83413390165629, 568.88598202974617, 532.61309232514816, 705.52404886439524, 243218.43369588463, 172857.93399203321)]
        public void AGraphOfTheUsualSizeKeepsItsLayout(int nodes, bool onOneSpot, double firstX, double firstY, double lastX, double lastY, double sumX, double sumY)
        {
            var (x, y) = Solve(onOneSpot ? OnOneSpot(nodes) : Spread(nodes));
            Assert.Equal([firstX, firstY, lastX, lastY, sumX, sumY], new[] { x[0], y[0], x[nodes - 1], y[nodes - 1], x.Sum(), y.Sum() });
        }

        [Fact]
        public void ALargeGraphIsLaidOutTheSameWayEachTime()
        {
            var first = Solve(Spread(2500));
            var again = Solve(Spread(2500));
            Assert.Equal(first.X, again.X);
            Assert.Equal(first.Y, again.Y);
        }

        /// <summary>Not the same places, since far nodes count as groups there, but links as long, the picture as
        /// wide, and neighbors as far apart as when every two nodes are compared.</summary>
        [Fact]
        public void ALargeGraphLooksLikeTheExactOne()
        {
            var start = Spread(1500);
            var exact = Shape(Solve(start, exactUpTo: 1500));
            var grouped = Shape(Solve(start, exactUpTo: 0));
            for (int i = 0; i < exact.Length; i++) Assert.InRange(grouped[i] / exact[i], 0.9, 1.1);

            static double[] Shape((double[] X, double[] Y) at)
            {
                int n = at.X.Length;
                double Between(int a, int b) => Math.Sqrt(Math.Pow(at.X[a] - at.X[b], 2) + Math.Pow(at.Y[a] - at.Y[b], 2));
                double cx = at.X.Average(), cy = at.Y.Average();
                return [Links(n).Average(l => Between(l.A, l.B)),
                    Enumerable.Range(0, n).Average(i => Math.Sqrt(Math.Pow(at.X[i] - cx, 2) + Math.Pow(at.Y[i] - cy, 2))),
                    Enumerable.Range(0, n).Average(i => Enumerable.Range(0, n).Where(j => j != i).Min(j => Between(i, j)))];
            }
        }

        [Fact]
        public void NodesOnOneSpotComeApartInALargeGraphToo()
        {
            var (x, y) = Solve(OnOneSpot(2500));
            Assert.All(x.Concat(y), v => Assert.False(double.IsNaN(v) || double.IsInfinity(v)));
            Assert.Equal(2500, x.Zip(y, (a, b) => (Math.Round(a, 1), Math.Round(b, 1))).Distinct().Count());
        }

        // Where the window puts new nodes: at random around its middle.
        private static (double X, double Y)[] Around(int nodes, int seed)
        {
            var rng = new Random(seed);
            return [.. Enumerable.Range(0, nodes).Select(_ =>
            {
                double turn = rng.NextDouble() * Math.PI * 2, far = 60 + rng.NextDouble() * 350;
                return (500 + Math.Cos(turn) * far, 350 + Math.Sin(turn) * far);
            })];
        }

        // Rings of notes, none linked to another ring. Two notes make a line.
        private static (int A, int B)[] Rings(int[] sizes)
        {
            var links = new List<(int, int)>();
            int first = 0;
            foreach (int size in sizes)
            {
                for (int i = 0; i < size; i++) links.Add((first + i, first + (i + 1) % size));
                first += size;
            }
            return [.. links];
        }

        private static (double L, double T, double R, double B)[] Rooms((double[] X, double[] Y) at, int[] sizes)
        {
            int first = 0;
            return [.. sizes.Select(size =>
            {
                var x = at.X.Skip(first).Take(size).ToArray();
                var y = at.Y.Skip(first).Take(size).ToArray();
                first += size;
                return (x.Min(), y.Min(), x.Max(), y.Max());
            })];
        }

        /// <summary>Only the gravity holds groups together that have no link between them, and they pushed each
        /// other flat against the edges.</summary>
        [Theory]
        [InlineData(30, 30)]
        [InlineData(45, 20, 12)]
        [InlineData(1200, 40, 40)]
        public void GroupsWithoutALinkBetweenThemKeepTheirShapes(params int[] sizes)
        {
            for (int seed = 1; seed <= 8; seed++)
            {
                var at = GraphLayout.Solve(Around(sizes.Sum(), seed), Rings(sizes), 1000, 700, Box);
                Assert.All(Rooms(at, sizes), r => Assert.InRange((r.R - r.L) / (r.B - r.T), 0.4, 2.5));
            }
        }

        [Theory]
        [InlineData(30, 30)]
        [InlineData(45, 20, 12)]
        [InlineData(300, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2)]
        public void GroupsWithoutALinkBetweenThemLieBesideEachOther(params int[] sizes)
        {
            for (int seed = 1; seed <= 8; seed++)
            {
                var rooms = Rooms(GraphLayout.Solve(Around(sizes.Sum(), seed), Rings(sizes), 1000, 700, Box), sizes);
                for (int i = 0; i < rooms.Length; i++)
                    for (int j = i + 1; j < rooms.Length; j++)
                        Assert.False(rooms[i].L < rooms[j].R && rooms[j].L < rooms[i].R && rooms[i].T < rooms[j].B && rooms[j].T < rooms[i].B, $"{i} lies over {j}");
            }
        }

        /// <summary>The picture is fitted into the window afterwards, so a long row of groups would be tiny.</summary>
        [Fact]
        public void ManySmallGroupsFillAPictureShapedLikeTheWindow()
        {
            int[] sizes = [.. Enumerable.Repeat(2, 200)];
            var (x, y) = GraphLayout.Solve(Around(400, 1), Rings(sizes), 1000, 700, Box);
            Assert.InRange((x.Max() - x.Min()) / (y.Max() - y.Min()), 0.9, 2.1);
        }

        /// <summary>A note written since the graph was saved, or one that is only named in a link.</summary>
        [Fact]
        public void ANodeWithoutAPlaceComesBesideTheOnesItIsLinkedTo()
        {
            // 0 to 3 have places. 4 is linked to two of them, 5 and 6 to one and the same, 7 only to 6, and 8 to nobody.
            double[] x = [100, 200, 200, 900, 0, 0, 0, 0, 777], y = [100, 100, 200, 600, 0, 0, 0, 0, 33];
            bool[] placed = [true, true, true, true, false, false, false, false, false];
            GraphLayout.PlaceTheRest(x, y, placed, [(0, 1), (1, 2), (0, 4), (4, 2), (3, 5), (6, 3), (7, 6)]);

            Assert.Equal([100, 200, 200, 900], x.Take(4));
            Assert.Equal([100, 100, 200, 600], y.Take(4));
            double Between(int a, int b) => Math.Sqrt(Math.Pow(x[a] - x[b], 2) + Math.Pow(y[a] - y[b], 2));
            Assert.InRange(Between(4, 0), 20, 150);
            Assert.InRange(Between(4, 2), 20, 150);
            Assert.InRange(Between(5, 3), 60, 140);
            Assert.InRange(Between(6, 3), 60, 140);
            Assert.InRange(Between(5, 6), 40, 280);
            Assert.InRange(Between(7, 6), 60, 140);
            Assert.Equal((777, 33), (x[8], y[8]));
        }

        [Theory]
        [InlineData(1000)]
        [InlineData(20_000)]
        public void ItStopsWhenAsked(int nodes)
        {
            using var stop = new CancellationTokenSource(100);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            void OverAndOver() { while (true) GraphLayout.Solve(Spread(nodes), Links(nodes), 1000, 700, Box, stop.Token); }
            Assert.ThrowsAny<OperationCanceledException>(OverAndOver);
            Assert.InRange(clock.Elapsed.TotalSeconds, 0, 20);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void AGraphWithNothingToPushApartIsFine(int nodes)
        {
            foreach (int exact in new[] { 0, GraphLayout.ExactUpTo })
                Assert.Equal(nodes, GraphLayout.Solve(Spread(nodes), [], 1000, 700, Box, default, exact).X.Length);
        }
    }
}
