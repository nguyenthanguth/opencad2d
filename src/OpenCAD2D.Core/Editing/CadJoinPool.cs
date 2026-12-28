using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What JOIN still has to join, and for each curve it joins into the few others the library could take, so that 20 000
    /// curves are not each handed all the rest. What is handed over always holds every curve the library would take, in the
    /// order all of them would have been handed in, so the library chooses as before: the lines near the line of a LINE, the
    /// arcs and elliptical arcs about the same centre with the same radii, and the curves connected to the source end to end.
    /// The cells and slacks only have to be generous; the library keeps its own tolerance.
    /// </summary>
    internal sealed class CadJoinPool
    {
        private static readonly double Slack = Math.Max(1E-3, 100.0 * Tolerance.Default.EqualPoint);

        private readonly DxfCurve[] _curves;
        private readonly bool[] _alive;
        private readonly Dictionary<Type, int> _counts = new Dictionary<Type, int>();
        private readonly int[] _handleRank;
        private bool _byHandle;
        private int _count;

        private LineTree _lines;
        private CadPointCells _rounds;
        private CadPointCells _ends;

        // The curves connected end to end: each one's way to the one that stands for its set, and the members of each set.
        private int[] _set;
        private List<int>[] _members;

        /// <summary>Holds the curves in the order they are first handed over, each with the handle it is known by.</summary>
        internal CadJoinPool(IReadOnlyList<string> handles, IReadOnlyList<DxfCurve> curves)
        {
            _curves = new DxfCurve[curves.Count];
            _alive = new bool[curves.Count];
            _handleRank = new int[curves.Count];
            var byHandle = new int[curves.Count];

            for (int i = 0; i < curves.Count; i++)
            {
                _curves[i] = curves[i];
                _alive[i] = true;
                byHandle[i] = i;
                Count(curves[i].GetType(), 1);
            }

            _count = curves.Count;
            Array.Sort(byHandle, (a, b) =>
            {
                int order = string.CompareOrdinal(handles[a], handles[b]);
                return order != 0 ? order : a.CompareTo(b);
            });

            for (int i = 0; i < byHandle.Length; i++)
            {
                _handleRank[byHandle[i]] = i;
            }
        }

        /// <summary>How many are still to join.</summary>
        internal int Left => _count;

        internal DxfCurve this[int at] => _curves[at];

        internal bool Has(int at) => _alive[at];

        /// <summary>Those still to join that a test takes, in the order they are handed over in now.</summary>
        internal List<int> Where(Func<DxfCurve, bool> test)
        {
            var found = new List<int>();

            for (int i = 0; i < _curves.Length; i++)
            {
                if (_alive[i] && test(_curves[i]))
                {
                    found.Add(i);
                }
            }

            Order(found);
            return found;
        }

        /// <summary>Whether any other than a curve is still to join, of a kind where one is given.</summary>
        internal bool Others(int seed, Type kind)
        {
            int count = _count;

            if (kind != null)
            {
                _counts.TryGetValue(kind, out count);
            }

            return count > (_alive[seed] && (kind == null || _curves[seed].GetType() == kind) ? 1 : 0);
        }

        internal void Take(int at)
        {
            if (_alive[at])
            {
                _alive[at] = false;
                _count--;
                Count(_curves[at].GetType(), -1);
            }
        }

        /// <summary>
        /// Puts back a curve joined into, to join again end to end; from then on they are handed over in the order of their
        /// handles.
        /// </summary>
        internal void Return(int at)
        {
            _alive[at] = true;
            _count++;
            Count(_curves[at].GetType(), 1);
            _byHandle = true;

            if (_ends != null)
            {
                AddEnds(at);
            }
        }

        /// <summary>The others that could be joined into a curve, of a kind where one is given.</summary>
        internal List<int> Candidates(int seed, Type kind)
        {
            List<int> found =
                kind == typeof(DxfLine) ? Along((DxfLine)_curves[seed])
                : kind == typeof(DxfArc) || kind == typeof(DxfEllipse) ? About(_curves[seed])
                : Reached(_curves[seed], seed);
            found.RemoveAll(i => i == seed || !_alive[i] || (kind != null && _curves[i].GetType() != kind));
            Order(found);
            return found;
        }

        private void Count(Type kind, int step)
        {
            _counts.TryGetValue(kind, out int count);
            _counts[kind] = count + step;
        }

        private void Order(List<int> found)
        {
            if (_byHandle)
            {
                found.Sort((a, b) => _handleRank[a].CompareTo(_handleRank[b]));
            }
            else
            {
                found.Sort();
            }
        }

        // The lines whose middle is near the line of one. A line joined into grows along its own line, so the middle it had
        // is still between its ends and near any line the whole of it runs along.
        private List<int> Along(DxfLine seed)
        {
            if (_lines == null)
            {
                var at = new List<int>();
                var middles = new List<GeoPoint3>();

                for (int i = 0; i < _curves.Length; i++)
                {
                    if (_curves[i] is DxfLine line)
                    {
                        GeoPoint3 a = line.StartPoint;
                        at.Add(i);
                        middles.Add(a.Add(a.GetVectorTo(line.EndPoint).Multiply(0.5)));
                    }
                }

                _lines = new LineTree(at, middles);
            }

            GeoPoint3 start = seed.StartPoint;
            GeoVector3 run = start.GetVectorTo(seed.EndPoint);
            var found = new List<int>();

            if (run.Length > 0.0)
            {
                _lines.Near(start, run.Divide(run.Length), 2.0 * Slack, found);
            }

            return found;
        }

        // The arcs and elliptical arcs whose centre is near that of one and whose radii are its own.
        private List<int> About(DxfCurve seed)
        {
            if (_rounds == null)
            {
                _rounds = new CadPointCells(Slack);

                for (int i = 0; i < _curves.Length; i++)
                {
                    if (_curves[i] is DxfArc || _curves[i] is DxfEllipse)
                    {
                        _rounds.Add(Center(_curves[i]), i);
                    }
                }
            }

            var found = new List<int>();
            _rounds.Near(Center(seed), found);
            (double a, double b) = Radii(seed);
            found.RemoveAll(i =>
            {
                (double x, double y) = Radii(_curves[i]);
                return Math.Abs(x - a) > Slack || Math.Abs(y - b) > Slack;
            });
            return found;
        }

        private static GeoPoint3 Center(DxfCurve curve) =>
            curve is DxfArc arc ? arc.Center : ((DxfEllipse)curve).Center;

        private static (double, double) Radii(DxfCurve curve) =>
            curve is DxfArc arc
                ? (arc.Radius, arc.Radius)
                : (((DxfEllipse)curve).MajorAxis.Length, ((DxfEllipse)curve).MinorAxis.Length);

        // Every curve still to join that is connected to one end to end. The sets are kept, not walked from the seed each
        // time: in a mesh of 3,280 polylines that walk doubled the time JOIN took. A set may hold more than the seed's ends
        // still lead to, which the library passes over.
        private List<int> Reached(DxfCurve seed, int at)
        {
            if (_ends == null)
            {
                _ends = new CadPointCells(Slack);
                _set = new int[_curves.Length];
                _members = new List<int>[_curves.Length];

                for (int i = 0; i < _curves.Length; i++)
                {
                    _set[i] = i;
                    _members[i] = new List<int> { i };
                }

                for (int i = 0; i < _curves.Length; i++)
                {
                    if (_alive[i])
                    {
                        CadProgressMeter.Current?.ThrowIfCancelled();
                        AddEnds(i);
                    }
                }
            }

            if (!Ends(seed, out _, out _))
            {
                return new List<int>();
            }

            // Those joined away are dropped as they are met; one taken and returned is returned before anything is asked.
            List<int> members = _members[SetOf(at)];
            members.RemoveAll(i => !_alive[i]);
            return new List<int>(members);
        }

        private int SetOf(int at)
        {
            while (_set[at] != at)
            {
                at = _set[at] = _set[_set[at]];
            }

            return at;
        }

        private void Unite(int a, int b)
        {
            a = SetOf(a);
            b = SetOf(b);

            if (a == b)
            {
                return;
            }

            if (_members[a].Count < _members[b].Count)
            {
                (a, b) = (b, a);
            }

            _set[b] = a;
            _members[a].AddRange(_members[b]);
            _members[b] = null;
        }

        private void AddEnds(int at)
        {
            if (Ends(_curves[at], out GeoPoint3 first, out GeoPoint3 last))
            {
                AddEnd(first, at);
                AddEnd(last, at);
            }
        }

        // One of each cell around is enough to unite with: those of a cell are of one set already.
        private void AddEnd(GeoPoint3 end, int at)
        {
            var near = new List<int>();
            _ends.FirstNear(end, near);

            foreach (int i in near)
            {
                Unite(at, i);
            }

            _ends.Add(end, at);
        }

        // A curve with no points has no ends, and nothing is joined to it or it to anything.
        private static bool Ends(DxfCurve curve, out GeoPoint3 first, out GeoPoint3 last)
        {
            try
            {
                first = curve.StartPoint;
                last = curve.EndPoint;
                return true;
            }
            catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
            {
                first = last = GeoPoint3.Origin;
                return false;
            }
        }

        /// <summary>Points halved along their longest spread, to find those near an endless line.</summary>
        private sealed class LineTree
        {
            private const int Leaf = 8;

            private readonly int[] _ids;
            private readonly GeoPoint3[] _points;
            private readonly Node _root;

            internal LineTree(List<int> ids, List<GeoPoint3> points)
            {
                _ids = ids.ToArray();
                _points = points.ToArray();
                _root = _ids.Length == 0 ? null : Build(0, _ids.Length);
            }

            internal void Near(GeoPoint3 origin, GeoVector3 unit, double slack, List<int> found)
            {
                if (_root != null)
                {
                    Near(_root, origin, unit, slack, found);
                }
            }

            private void Near(Node node, GeoPoint3 origin, GeoVector3 unit, double slack, List<int> found)
            {
                if (!(Off(origin, unit, node.Middle) <= node.Radius + slack))
                {
                    return;
                }

                if (node.Low == null)
                {
                    for (int i = node.From; i < node.To; i++)
                    {
                        if (Off(origin, unit, _points[i]) <= slack)
                        {
                            found.Add(_ids[i]);
                        }
                    }

                    return;
                }

                Near(node.Low, origin, unit, slack, found);
                Near(node.High, origin, unit, slack, found);
            }

            private static double Off(GeoPoint3 origin, GeoVector3 unit, GeoPoint3 point)
            {
                GeoVector3 d = origin.GetVectorTo(point);
                return d.Subtract(unit.Multiply(d.DotProduct(unit))).Length;
            }

            private Node Build(int from, int to)
            {
                double x0 = double.MaxValue,
                    y0 = double.MaxValue,
                    z0 = double.MaxValue;
                double x1 = double.MinValue,
                    y1 = double.MinValue,
                    z1 = double.MinValue;

                for (int i = from; i < to; i++)
                {
                    GeoPoint3 p = _points[i];
                    x0 = Math.Min(x0, p.X);
                    y0 = Math.Min(y0, p.Y);
                    z0 = Math.Min(z0, p.Z);
                    x1 = Math.Max(x1, p.X);
                    y1 = Math.Max(y1, p.Y);
                    z1 = Math.Max(z1, p.Z);
                }

                double dx = x1 - x0,
                    dy = y1 - y0,
                    dz = z1 - z0;
                var node = new Node
                {
                    From = from,
                    To = to,
                    Middle = new GeoPoint3((x0 + x1) / 2.0, (y0 + y1) / 2.0, (z0 + z1) / 2.0),
                    Radius = Math.Sqrt(dx * dx + dy * dy + dz * dz) / 2.0,
                };

                if (to - from <= Leaf)
                {
                    return node;
                }

                Comparison<GeoPoint3> along =
                    dx >= dy && dx >= dz ? (a, b) => a.X.CompareTo(b.X)
                    : dy >= dz ? (a, b) => a.Y.CompareTo(b.Y)
                    : (Comparison<GeoPoint3>)((a, b) => a.Z.CompareTo(b.Z));

                // Sorted together; what is found is put in order afterwards, so points at one place may stand either way.
                Array.Sort(_points, _ids, from, to - from, Comparer<GeoPoint3>.Create(along));
                int middle = (from + to) / 2;
                node.Low = Build(from, middle);
                node.High = Build(middle, to);
                return node;
            }

            private sealed class Node
            {
                public int From;
                public int To;
                public GeoPoint3 Middle;
                public double Radius;
                public Node Low;
                public Node High;
            }
        }
    }

    /// <summary>Numbers kept by the cell of a point, to find those of points within a cell's size of another.</summary>
    internal sealed class CadPointCells
    {
        private readonly double _size;
        private readonly Dictionary<(double, double, double), List<int>> _cells =
            new Dictionary<(double, double, double), List<int>>();

        internal CadPointCells(double size)
        {
            _size = size;
        }

        internal void Add(GeoPoint3 point, int id)
        {
            (double, double, double) key = (
                Math.Floor(point.X / _size),
                Math.Floor(point.Y / _size),
                Math.Floor(point.Z / _size)
            );

            if (!_cells.TryGetValue(key, out List<int> ids))
            {
                _cells.Add(key, ids = new List<int>());
            }

            // A number added again at once, as an end that stayed where a curve grew, is kept once.
            if (ids.Count == 0 || ids[ids.Count - 1] != id)
            {
                ids.Add(id);
            }
        }

        /// <summary>Adds the numbers of the point's cell and of the cells around it, which holds all within a cell's size.</summary>
        internal void Near(GeoPoint3 point, List<int> found) => Near(point, found, false);

        /// <summary>Adds the first number added to each of those cells.</summary>
        internal void FirstNear(GeoPoint3 point, List<int> found) => Near(point, found, true);

        private void Near(GeoPoint3 point, List<int> found, bool first)
        {
            double x = Math.Floor(point.X / _size);
            double y = Math.Floor(point.Y / _size);
            double z = Math.Floor(point.Z / _size);

            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (_cells.TryGetValue((x + dx, y + dy, z + dz), out List<int> ids))
                        {
                            if (first)
                            {
                                found.Add(ids[0]);
                            }
                            else
                            {
                                found.AddRange(ids);
                            }
                        }
                    }
                }
            }
        }
    }
}
