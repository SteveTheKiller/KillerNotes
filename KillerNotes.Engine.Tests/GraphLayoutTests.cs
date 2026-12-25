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
