using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerNotes.Services
{
    /// <summary>
    /// Where the graph's nodes go: every two push each other apart, every link pulls its two together, and a
    /// little gravity keeps loose ends in reach. Groups without a link between them are laid out one by one and
    /// put beside each other. Numbers only, so it runs on a worker thread. The window fits the result into its
    /// own room afterwards.
    ///
    /// Up to ExactUpTo nodes each one is compared with every other. That grows with the square of their number,
    /// and 10,000 linked notes took minutes. Beyond it, nodes far away count as one group at their middle
    /// (Barnes and Hut's method), which takes seconds and gives the same kind of picture.
    /// </summary>
    internal static class GraphLayout
    {
        internal const int ExactUpTo = 1000;
        internal const double Gravity = 0.022;
        private const double Cool = 0.982, TempFloor = 0.35;
        private const int Passes = 600;
        private const int WorthSharing = 500;   // with fewer nodes, a busy processor loses more time on starting threads than it saves

        /// <summary>Lays the nodes out from where they are. The same start always gives the same result, on any
        /// number of processors.</summary>
        internal static (double[] X, double[] Y) Solve((double X, double Y)[] start, (int A, int B)[] links,
            double w, double h, (double L, double T, double R, double B) box, CancellationToken stop = default, int exactUpTo = ExactUpTo)
        {
            int n = start.Length;
            // The ideal separation, CAPPED. Plain sqrt(area/n) is the textbook value and is wrong
            // for a small graph in a big window: 30 nodes maximized asks for ~250px between every
            // pair, repulsion overwhelms the springs, and everything ends up flung against the
            // edges with the middle empty.
            double k = Math.Min(Math.Sqrt(w * h / Math.Max(1, n)) * 0.62, 130);

            // Groups of nodes without a link between them only push each other away, much farther than there is
            // room for, and end up flat against the outer limit. So each one is laid out alone, and then they
            // are put beside each other.
            var groups = Groups(n, links);
            if (groups.Count < 2) return SolveOne(start, links, k, w, h, box, stop, exactUpTo);

            var x = new double[n];
            var y = new double[n];
            var within = new int[n];   // a node's place in its group
            var groupOf = new int[n];
            var linksOf = new List<(int, int)>[groups.Count];
            for (int g = 0; g < groups.Count; g++)
            {
                linksOf[g] = [];
                for (int i = 0; i < groups[g].Count; i++) { within[groups[g][i]] = i; groupOf[groups[g][i]] = g; }
            }
            foreach (var (a, b) in links)
                if (a >= 0 && b >= 0) linksOf[groupOf[a]].Add((within[a], within[b]));

            var rooms = new Room[groups.Count];
            for (int g = 0; g < groups.Count; g++)
            {
                var nodes = groups[g];
                var from = new (double, double)[nodes.Count];
                for (int i = 0; i < from.Length; i++) from[i] = start[nodes[i]];
                var (gx, gy) = SolveOne(from, [.. linksOf[g]], k, w, h, box, stop, exactUpTo);
                double l = gx[0], r = gx[0], t = gy[0], b = gy[0];
                for (int i = 0; i < from.Length; i++)
                {
                    x[nodes[i]] = gx[i]; y[nodes[i]] = gy[i];
                    l = Math.Min(l, gx[i]); r = Math.Max(r, gx[i]);
                    t = Math.Min(t, gy[i]); b = Math.Max(b, gy[i]);
                }
                rooms[g] = new Room { L = l, T = t, W = r - l, H = b - t };
            }

            Pack(rooms, k * 2, Math.Max(1, box.R - box.L) / Math.Max(1, box.B - box.T));
            for (int i = 0; i < n; i++)
            {
                var room = rooms[groupOf[i]];
                x[i] += room.ToX - room.L;
                y[i] += room.ToY - room.T;
            }
            return (x, y);
        }

        /// <summary>The nodes that hang together by links, each group in the order of its nodes.</summary>
        private static List<List<int>> Groups(int n, (int A, int B)[] links)
        {
            var up = new int[n];
            for (int i = 0; i < n; i++) up[i] = i;
            int Top(int i)
            {
                while (up[i] != i) i = up[i] = up[up[i]];
                return i;
            }
            foreach (var (a, b) in links)
                if (a >= 0 && b >= 0) up[Top(a)] = Top(b);

            var groups = new List<List<int>>();
            var number = new Dictionary<int, int>();
            for (int i = 0; i < n; i++)
            {
                int top = Top(i);
                if (!number.TryGetValue(top, out int g)) { number[top] = g = groups.Count; groups.Add([]); }
                groups[g].Add(i);
            }
            return groups;
        }

        /// <summary>The room a group takes up, and where it goes.</summary>
        private sealed class Room
        {
            internal double L, T, W, H, ToX, ToY;
        }

        /// <summary>Puts the rooms beside each other in rows, the tallest first, with low ones on top of each other
        /// in a tall row. Of many row lengths it takes the one that comes out largest in a picture of this shape.</summary>
        private static void Pack(Room[] rooms, double gap, double shape)
        {
            var order = rooms.OrderByDescending(r => r.H).ThenByDescending(r => r.W).ToArray();
            double longest = order.Sum(r => r.W + gap), best = double.MaxValue, bestLength = 0;
            for (double length = order.Max(r => r.W) + gap; ; length *= 1.1)
            {
                var (wide, high) = Rows(order, gap, length);
                double size = Math.Max(wide, high * shape);
                if (size < best) { best = size; bestLength = length; }
                if (length >= longest) break;
            }
            Rows(order, gap, bestLength);
        }

        private static (double Wide, double High) Rows(Room[] order, double gap, double length)
        {
            const double Hair = 0.001;   // sums of the same numbers in another order differ in the last digits
            double top = 0, wide = 0;
            var ends = new List<(int Until, double Width)>();   // where each row ends, to center it afterwards
            for (int i = 0; i < order.Length;)
            {
                double high = order[i].H + gap, left = 0;
                while (i < order.Length)
                {
                    double column = order[i].W + gap;
                    if (left > 0 && left + column > length + Hair) break;
                    int first = i;
                    double down = 0;
                    while (i < order.Length && down + order[i].H + gap <= high + Hair && order[i].W + gap <= column + Hair)
                    {
                        order[i].ToY = top + down;
                        down += order[i++].H + gap;
                    }
                    for (int j = first; j < i; j++)
                    {
                        order[j].ToX = left + (column - gap - order[j].W) / 2;
                        order[j].ToY += (high - down) / 2;
                    }
                    left += column;
                }
                ends.Add((i, left));
                wide = Math.Max(wide, left);
                top += high;
            }
            int from = 0;
            foreach (var (until, width) in ends)
                for (; from < until; from++) order[from].ToX += (wide - width) / 2;
            return (wide - gap, top - gap);
        }

        /// <summary>Nodes that have no place yet, such as a note written since the graph was saved, come beside the
        /// ones they are linked to. The others stay where they are, and so does one without such a link.</summary>
        internal static void PlaceTheRest(double[] x, double[] y, bool[] placed, (int A, int B)[] links)
        {
            int n = x.Length;
            var next = new List<int>[n];
            double length = 0;
            int drawn = 0;
            foreach (var (a, b) in links)
            {
                (next[a] ??= []).Add(b);
                (next[b] ??= []).Add(a);
                if (!placed[a] || !placed[b]) continue;
                length += Math.Sqrt((x[a] - x[b]) * (x[a] - x[b]) + (y[a] - y[b]) * (y[a] - y[b]));
                drawn++;
            }
            double step = drawn > 0 && length > 0 ? length / drawn : 60;

            bool Free(double atX, double atY)
            {
                double near = step * 0.4;
                for (int j = 0; j < n; j++)
                    if (placed[j] && (x[j] - atX) * (x[j] - atX) + (y[j] - atY) * (y[j] - atY) < near * near) return false;
                return true;
            }

            var open = new Queue<int>();
            for (int i = 0; i < n; i++)
                if (placed[i] && next[i] != null) open.Enqueue(i);
            while (open.Count > 0)
                foreach (int i in next[open.Dequeue()])
                {
                    if (placed[i]) continue;
                    double midX = 0, midY = 0;
                    var beside = next[i].Where(j => placed[j]).Distinct().ToList();
                    foreach (int j in beside) { midX += x[j] / beside.Count; midY += y[j] / beside.Count; }
                    x[i] = midX; y[i] = midY;
                    // In the middle of its neighbors. With only one, or where another node is, a step away.
                    for (int turn = 0; turn < 12 && ((turn == 0 && beside.Count == 1) || !Free(x[i], y[i])); turn++)
                    {
                        x[i] = midX + Math.Cos(i + turn * 2.399963) * step;
                        y[i] = midY + Math.Sin(i + turn * 2.399963) * step;
                    }
                    placed[i] = true;
                    open.Enqueue(i);
                }
        }

        private static (double[] X, double[] Y) SolveOne((double X, double Y)[] start, (int A, int B)[] links, double k,
            double w, double h, (double L, double T, double R, double B) box, CancellationToken stop, int exactUpTo)
        {
            int n = start.Length;
            var x = new double[n];
            var y = new double[n];
            var dx = new double[n];
            var dy = new double[n];
            for (int i = 0; i < n; i++) { x[i] = start[i].X; y[i] = start[i].Y; }

            double k2 = k * k;
            double temp = Math.Max(w, h) / 12.0;
            double cx = (box.L + box.R) / 2, cy = (box.T + box.B) / 2;
            var rng = new Random(4242);
            var far = n > exactUpTo ? new Quadrants(n) : null;
            bool shared = far == null && n >= WorthSharing && Environment.ProcessorCount > 2;

            for (int pass = 0; pass < Passes && temp > TempFloor; pass++)
            {
                stop.ThrowIfCancellationRequested();
                if (far != null) far.Push(x, y, dx, dy, k2, stop);
                else if (!shared || !PushShared(x, y, dx, dy, k2, stop)) Push(x, y, dx, dy, k2, rng);

                foreach (var (a, b) in links)
                {
                    if (a < 0 || b < 0) continue;
                    double ddx = x[a] - x[b], ddy = y[a] - y[b];
                    double d = Math.Sqrt(ddx * ddx + ddy * ddy);
                    if (d < 0.01) continue;
                    double f = d * d / k, ux = ddx / d, uy = ddy / d;
                    dx[a] -= ux * f; dy[a] -= uy * f;
                    dx[b] += ux * f; dy[b] += uy * f;
                }

                for (int i = 0; i < n; i++)
                {
                    dx[i] += (cx - x[i]) * Gravity;
                    dy[i] += (cy - y[i]) * Gravity;
                    double d = Math.Sqrt(dx[i] * dx[i] + dy[i] * dy[i]);
                    if (d > 0.001)
                    {
                        double step = Math.Min(d, temp);
                        x[i] += dx[i] / d * step;
                        y[i] += dy[i] / d * step;
                    }
                    // Roomier than the window, because the fit comes afterwards. Clamping to the frame itself
                    // is what produced a ring around the edge: a node pushed outward sticks to the wall, and
                    // repulsion cannot pull it back through the clamp.
                    x[i] = Math.Max(-w, Math.Min(w * 2, x[i]));
                    y[i] = Math.Max(-h, Math.Min(h * 2, y[i]));
                }
                temp *= Cool;
            }
            return (x, y);
        }

        /// <summary>Every two nodes push each other apart, one pair after the other.</summary>
        private static void Push(double[] x, double[] y, double[] dx, double[] dy, double k2, Random rng)
        {
            int n = x.Length;
            Array.Clear(dx, 0, n);
            Array.Clear(dy, 0, n);
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    double ddx = x[i] - x[j], ddy = y[i] - y[j];
                    double d = Math.Sqrt(ddx * ddx + ddy * ddy);
                    if (d < 0.01) { ddx = rng.NextDouble() - 0.5; ddy = rng.NextDouble() - 0.5; d = 0.01; }
                    double f = k2 / d, ux = ddx / d, uy = ddy / d;
                    dx[i] += ux * f; dy[i] += uy * f;
                    dx[j] -= ux * f; dy[j] -= uy * f;
                }
        }

        /// <summary>The same sums on all processors: each node adds up its own row in the same order, so the result
        /// is the same to the last bit. False when two nodes lie on one spot, because which way those go is drawn
        /// by lot, pair after pair, and that needs the plain loop.</summary>
        private static bool PushShared(double[] x, double[] y, double[] dx, double[] dy, double k2, CancellationToken stop)
        {
            int n = x.Length;
            bool apart = true;
            Parallel.For(0, n, new ParallelOptions { CancellationToken = stop }, (i, loop) =>
            {
                double xi = x[i], yi = y[i], sx = 0, sy = 0;
                for (int j = 0; j < n; j++)
                {
                    if (j == i) continue;
                    double ddx = xi - x[j], ddy = yi - y[j];
                    double d = Math.Sqrt(ddx * ddx + ddy * ddy);
                    if (d < 0.01) { Volatile.Write(ref apart, false); loop.Stop(); return; }
                    double f = k2 / d;
                    sx += ddx / d * f; sy += ddy / d * f;
                }
                dx[i] = sx; dy[i] = sy;
            });
            return apart;
        }

        /// <summary>The nodes in a square that is cut into four again and again, until each part holds one node or
        /// is tiny. A part that looks small from where a node stands pushes it as one.</summary>
        private sealed class Quadrants(int nodes)
        {
            private const double Small = 0.7;   // a part's side against its distance; a node is never far from the part it is in
            private const int Deepest = 32;     // nodes on one spot stay together there

            private int[] _child = new int[nodes * 8];   // four for each part: 0 for none
            private int[] _first = new int[nodes * 2];   // the nodes of an uncut part, -1 for a cut one
            private int[] _count = new int[nodes * 2];
            private double[] _x = new double[nodes * 2], _y = new double[nodes * 2], _side = new double[nodes * 2];
            private readonly int[] _next = new int[nodes];
            private int _parts;

            internal void Push(double[] x, double[] y, double[] dx, double[] dy, double k2, CancellationToken stop)
            {
                Build(x, y);
                Parallel.For(0, x.Length, new ParallelOptions { CancellationToken = stop }, () => new Stack<int>(128), (i, _, open) =>
                {
                    double xi = x[i], yi = y[i], sx = 0, sy = 0;
                    open.Push(0);
                    while (open.Count > 0)
                    {
                        int p = open.Pop();
                        double ddx = xi - _x[p], ddy = yi - _y[p];
                        double d2 = ddx * ddx + ddy * ddy;
                        if (_first[p] < 0)
                        {
                            if (_side[p] * _side[p] >= Small * Small * d2)
                            {
                                for (int c = p * 4; c < p * 4 + 4; c++) if (_child[c] != 0) open.Push(_child[c]);
                                continue;
                            }
                            double f = _count[p] * k2 / d2;
                            sx += ddx * f; sy += ddy * f;
                            continue;
                        }
                        for (int j = _first[p] - 1; j >= 0; j = _next[j] - 1)
                        {
                            if (j == i) continue;
                            ddx = xi - x[j]; ddy = yi - y[j];
                            d2 = ddx * ddx + ddy * ddy;
                            if (d2 < 0.0001)
                            {
                                // On one spot: apart along a line of their own, one each way.
                                double turn = Math.Min(i, j) * 2.399963 + Math.Max(i, j);
                                double way = i < j ? 0.01 : -0.01;
                                ddx = Math.Cos(turn) * way; ddy = Math.Sin(turn) * way;
                                d2 = 0.0001;
                            }
                            sx += ddx * k2 / d2; sy += ddy * k2 / d2;
                        }
                    }
                    dx[i] = sx; dy[i] = sy;
                    return open;
                }, _ => { });
            }

            private void Build(double[] x, double[] y)
            {
                double l = x[0], r = x[0], t = y[0], b = y[0];
                for (int i = 1; i < x.Length; i++)
                {
                    l = Math.Min(l, x[i]); r = Math.Max(r, x[i]);
                    t = Math.Min(t, y[i]); b = Math.Max(b, y[i]);
                }
                _parts = 0;
                Part(Math.Max(Math.Max(r - l, b - t), 1));
                for (int i = 0; i < x.Length; i++) Add(i, x, y, l, t);
                for (int p = 0; p < _parts; p++) { _x[p] /= _count[p]; _y[p] /= _count[p]; }
            }

            private int Part(double side)
            {
                if (_parts == _count.Length)
                {
                    int more = _parts * 2;
                    Array.Resize(ref _child, more * 4); Array.Resize(ref _first, more); Array.Resize(ref _count, more);
                    Array.Resize(ref _x, more); Array.Resize(ref _y, more); Array.Resize(ref _side, more);
                }
                int p = _parts++;
                Array.Clear(_child, p * 4, 4);
                _first[p] = 0; _count[p] = 0; _x[p] = 0; _y[p] = 0; _side[p] = side;
                return p;
            }

            // _first and _next hold a node's number plus one, so 0 is the end.
            private void Add(int i, double[] x, double[] y, double left, double top)
            {
                int p = 0;
                for (int deep = 0; ; deep++)
                {
                    bool empty = _count[p] == 0;
                    _count[p]++; _x[p] += x[i]; _y[p] += y[i];
                    if (empty || deep == Deepest) { _next[i] = _first[p]; _first[p] = i + 1; return; }
                    double half = _side[p] / 2;
                    if (_first[p] > 0)
                    {
                        // The one node in here moves down a part, and this one becomes a cut one.
                        int j = _first[p] - 1;
                        int under = Child(p, x[j] >= left + half, y[j] >= top + half, half);
                        _count[under] = 1; _x[under] = x[j]; _y[under] = y[j];
                        _first[under] = j + 1; _next[j] = 0;
                        _first[p] = -1;
                    }
                    bool right = x[i] >= left + half, low = y[i] >= top + half;
                    p = Child(p, right, low, half);
                    if (right) left += half;
                    if (low) top += half;
                }
            }

            private int Child(int p, bool right, bool low, double side)
            {
                int at = p * 4 + (right ? 1 : 0) + (low ? 2 : 0);
                if (_child[at] != 0) return _child[at];
                int made = Part(side);   // may move the arrays, so it comes first
                return _child[at] = made;
            }
        }
    }
}
