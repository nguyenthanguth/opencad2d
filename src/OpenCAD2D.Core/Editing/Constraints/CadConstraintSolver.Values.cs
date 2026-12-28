using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D
{
    // What a value made or changed keeps, measured in AutoCAD 2021: the point picked first is held, and the line or segment
    // of the other point goes with it as a whole. These rows only choose among the answers that meet the constraints: where
    // there is none with them, the solve is made again without.
    internal static partial class CadConstraintSolver
    {
        // How far a row may be from nought, in millimetres or as the sine of an angle, where the objects meet it.
        private const double MetWithin = 1E-6;

        /// <summary>Whether the objects, where they stand, meet every row from <paramref name="from"/> on.</summary>
        private static bool Met(Problem problem, int from)
        {
            double[] x = problem.X.ToArray();
            return problem.Rows.Skip(from).All(row => Math.Abs(row.F(x)) <= MetWithin);
        }

        /// <summary>
        /// Whether the objects meet one constraint where they stand: a geometric one, or a dimensional one of the value given.
        /// </summary>
        /// <param name="set">The constraints it is one of.</param>
        /// <param name="shapes">The objects it is tied to, by handle.</param>
        /// <param name="geometric">The geometric constraint; null for a dimensional one.</param>
        /// <param name="dimensional">The dimensional constraint, where <paramref name="geometric"/> is null.</param>
        /// <param name="value">Its value.</param>
        internal static bool Meets(
            CadConstraintSet set,
            IReadOnlyDictionary<string, CadShape> shapes,
            CadGeoConstraint geometric,
            CadDimConstraint dimensional,
            double value
        )
        {
            var problem = new Problem(shapes);
            List<string> handles = (geometric?.Refs ?? dimensional.Refs)
                .Select(r => r.Handle)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (!handles.TrueForAll(problem.Shapes.ContainsKey))
            {
                return false;
            }

            ChooseShift(problem, handles);
            AddObjects(problem, set, handles, null);
            AddArcSegments(problem, set, null, null);
            int from = problem.Rows.Count;
            bool fits =
                geometric != null ? AddGeometric(problem, geometric) : AddDimensional(problem, dimensional, value);
            return fits && Met(problem, from);
        }

        // The numbers of a point as one: points joined by GCCOINCIDENT are one point.
        private sealed class Joined
        {
            private readonly Dictionary<int, int> _to = new Dictionary<int, int>();

            internal int Of(int a)
            {
                while (_to.TryGetValue(a, out int next))
                {
                    a = next;
                }

                return a;
            }

            internal void Join(int a, int b)
            {
                int x = Of(a);
                int y = Of(b);

                if (x != y)
                {
                    _to[Math.Max(x, y)] = Math.Min(x, y);
                }
            }
        }

        /// <summary>
        /// Adds the rows that keep what AutoCAD 2021 keeps where the values of <paramref name="changed"/> are made or changed;
        /// false where there are none to add.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Of a distance between two points the first is held, and where it is the start of a line or segment, or a centre,
        /// the whole of that one: a line 100 long picked from its end keeps its end. Of an angle the first line or segment is
        /// held and the second keeps its length. Of a radius or diameter of an arc the ends keep their directions from the
        /// centre, what is joined to the arc stays, and the centre stays where nothing is.
        /// </para>
        /// <para>
        /// With <paramref name="rigid"/> every other line and straight segment keeps its direction and length, but for those
        /// one end of which is held: a line whose second point a dimension moves then moves as a whole.
        /// </para>
        /// </remarks>
        private static bool KeepFirstPicked(
            Problem problem,
            CadConstraintSet set,
            List<CadDimConstraint> changed,
            bool rigid
        )
        {
            var joined = new Joined();

            foreach (CadGeoConstraint g in set.Geometric)
            {
                if (g.Kind == CadGeoKind.Coincident && g.Refs.TrueForAll(r => r.IsPoint))
                {
                    var points = new List<int>();

                    foreach (CadRef r in g.Refs)
                    {
                        if (TryPoint(problem, r, out Pt p) && p.B < 0)
                        {
                            points.Add(p.A);
                        }
                    }

                    points.ForEach(p => joined.Join(points[0], p));
                }
            }

            var held = new HashSet<int>();
            var moved = new HashSet<int>();
            var whole = new HashSet<(int, int)>();
            var numbers = new SortedSet<int>();
            bool any = false;
            bool translate = false;

            void HoldPoint(int a)
            {
                held.Add(joined.Of(a));
                numbers.Add(a);
                numbers.Add(a + 1);
            }

            void HoldSegment(Seg s)
            {
                whole.Add((s.P.A, s.Q.A));
                HoldPoint(s.P.A);
                HoldPoint(s.Q.A);
            }

            foreach (CadDimConstraint d in changed)
            {
                List<CadRef> refs = d.Refs;

                switch (d.Kind)
                {
                    case CadDimKind.Horizontal:
                    case CadDimKind.Vertical:
                    case CadDimKind.Aligned:
                    {
                        if (
                            refs.Count != 2
                            || !TryPoint(problem, refs[0], out Pt first)
                            || !TryPoint(problem, refs[1], out Pt second)
                            || first.B >= 0
                            || second.B >= 0
                            // The ends of one arc: see WeighDimensionedArcs.
                            || (refs[0].SameObject(refs[1]) && IsArcRef(problem, refs[0]))
                        )
                        {
                            continue;
                        }

                        // Several values changed at once are taken one after the other, in the order the constraints were
                        // made: a point an earlier one moved is not held, and where an earlier one holds the second point the
                        // first moves.
                        if (held.Contains(joined.Of(second.A)))
                        {
                            moved.Add(joined.Of(first.A));
                        }
                        else
                        {
                            if (!moved.Contains(joined.Of(first.A)))
                            {
                                if (
                                    refs[0].Part == CadPart.Start
                                    && TrySeg(problem, refs[0].Of(CadPart.Whole), out Seg own)
                                    && joined.Of(own.Q.A) != joined.Of(second.A)
                                )
                                {
                                    HoldSegment(own);
                                }
                                else
                                {
                                    HoldPoint(first.A);
                                }
                            }

                            moved.Add(joined.Of(second.A));
                        }

                        any = true;
                        translate = true;
                        break;
                    }

                    case CadDimKind.Angular:
                    {
                        if (
                            refs.Count != 2
                            || !TrySeg(problem, refs[0], out Seg first)
                            || !TrySeg(problem, refs[1], out Seg second)
                        )
                        {
                            continue;
                        }

                        HoldSegment(first);
                        KeepSegment(problem, second.P.A, second.Q.A, false, true);
                        any = true;
                        break;
                    }

                    case CadDimKind.Radius:
                    case CadDimKind.Diameter:
                    {
                        if (
                            !problem.At.TryGetValue(refs[0].Handle, out int a)
                            || problem.Shapes[refs[0].Handle].Kind != CadShapeKind.Arc
                        )
                        {
                            continue;
                        }

                        var arc = new ArcVars
                        {
                            Centre = a,
                            P = a + 3,
                            Q = a + 5,
                        };
                        KeepAngles(problem, arc);

                        // Heavier than the ends, so that the centre stays where nothing holds them.
                        double over = Math.Max(problem.W[arc.P], problem.W[arc.Q]) * ArcRadius;
                        problem.W[arc.Centre] = over;
                        problem.W[arc.Centre + 1] = over;

                        var own = new HashSet<int> { joined.Of(a), joined.Of(a + 3), joined.Of(a + 5) };

                        foreach (CadRef r in Refs(set))
                        {
                            if (
                                !r.SameObject(refs[0])
                                && r.IsPoint
                                && TryPoint(problem, r, out Pt p)
                                && p.B < 0
                                && own.Contains(joined.Of(p.A))
                            )
                            {
                                numbers.Add(p.A);
                                numbers.Add(p.A + 1);
                            }
                        }

                        any = true;
                        break;
                    }
                }
            }

            if (!any)
            {
                return false;
            }

            foreach (int i in numbers)
            {
                KeepNumber(problem, i);
            }

            if (!rigid || !translate)
            {
                return true;
            }

            // The lines and straight segments the constraints are on, each once, in the order the constraints name them.
            var segments = new List<(int P, int Q)>();
            var seen = new HashSet<(int, int)>();

            foreach (CadRef r in Refs(set))
            {
                if (
                    TrySeg(problem, r.Of(CadPart.Whole), out Seg s)
                    && problem.Shapes[r.Handle].Kind is CadShapeKind.Line or CadShapeKind.Polyline
                    && seen.Add((s.P.A, s.Q.A))
                )
                {
                    segments.Add((s.P.A, s.Q.A));
                }
            }

            // The points whose distance apart a dimension measures or GCEQUAL holds.
            var measured = new HashSet<(int, int)>();

            void Measure(int a, int b) => measured.Add((Math.Min(a, b), Math.Max(a, b)));

            foreach (CadDimConstraint d in set.Dimensional)
            {
                if (
                    !d.IsReference
                    && d.Kind == CadDimKind.Aligned
                    && d.Refs.Count == 2
                    && TryPoint(problem, d.Refs[0], out Pt first)
                    && TryPoint(problem, d.Refs[1], out Pt second)
                )
                {
                    Measure(joined.Of(first.A), joined.Of(second.A));
                }
            }

            foreach (CadGeoConstraint g in set.Geometric)
            {
                if (g.Kind != CadGeoKind.EqualLength)
                {
                    continue;
                }

                foreach (CadRef r in g.Refs)
                {
                    if (TrySeg(problem, r, out Seg s))
                    {
                        Measure(joined.Of(s.P.A), joined.Of(s.Q.A));
                    }
                }
            }

            // What GCFIX holds is not carried: a fixed line would slide along itself.
            foreach (CadGeoConstraint g in set.Geometric)
            {
                if (g.Kind == CadGeoKind.Fix && TrySeg(problem, g.Refs[0], out Seg s))
                {
                    whole.Add((s.P.A, s.Q.A));
                }
            }

            // What hangs from a line or segment held whole, and does not end at a point that moves, is held whole with it.
            var fixedPoints = new HashSet<int>(whole.SelectMany(s => new[] { joined.Of(s.Item1), joined.Of(s.Item2) }));

            for (bool grown = fixedPoints.Count > 0; grown; )
            {
                grown = false;

                foreach ((int p, int q) in segments)
                {
                    int a = joined.Of(p);
                    int b = joined.Of(q);

                    if (moved.Contains(a) || moved.Contains(b) || fixedPoints.Contains(a) == fixedPoints.Contains(b))
                    {
                        continue;
                    }

                    fixedPoints.Add(a);
                    fixedPoints.Add(b);
                    grown = true;
                }
            }

            foreach ((int p, int q) in segments)
            {
                int a = joined.Of(p);
                int b = joined.Of(q);

                if (
                    !whole.Contains((p, q))
                    && !held.Contains(a)
                    && !held.Contains(b)
                    && !fixedPoints.Contains(a)
                    && !fixedPoints.Contains(b)
                )
                {
                    // A length that a row holds already is not said again: said twice by rows that are not straight, the
                    // rounding of their derivatives sends the solve astray.
                    if (measured.Contains((Math.Min(a, b), Math.Max(a, b))))
                    {
                        KeepDirection(problem, p, q);
                    }
                    else
                    {
                        KeepDifference(problem, p, q);
                    }
                }
            }

            return true;
        }

        // The line through two points keeps the way it runs.
        private static void KeepDirection(Problem problem, int p, int q)
        {
            double dx = problem.X[q] - problem.X[p];
            double dy = problem.X[q + 1] - problem.X[p + 1];
            double length = Math.Sqrt(dx * dx + dy * dy);

            if (!(length > 0.0))
            {
                return;
            }

            double ux = dx / length;
            double uy = dy / length;
            AddRow(problem, new[] { p, p + 1, q, q + 1 }, v => ux * (v[q + 1] - v[p + 1]) - uy * (v[q] - v[p]));
        }

        private static bool IsArcRef(Problem problem, CadRef r) =>
            problem.Shapes.TryGetValue(r.Handle, out CadShape shape)
            && (shape.Kind == CadShapeKind.Arc || (shape.Kind == CadShapeKind.Polyline && shape.IsArc(r.Segment)));
    }
}
