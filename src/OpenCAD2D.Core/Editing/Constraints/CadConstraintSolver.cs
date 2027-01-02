using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenCAD2D
{
    /// <summary>The kinds of object the constraint solver works on.</summary>
    internal enum CadShapeKind
    {
        /// <summary>A LINE: x1, y1, x2, y2.</summary>
        Line,

        /// <summary>A CIRCLE: centre x, centre y, radius.</summary>
        Circle,

        /// <summary>An ARC: centre x, centre y, radius, start x, start y, end x, end y (its ends are points, so that every number is a length).</summary>
        Arc,

        /// <summary>A light polyline: x, y of each vertex, then where a segment is an arc the bulge of each vertex.</summary>
        Polyline,

        /// <summary>An ELLIPSE: centre x, centre y, major-axis end x, major-axis end y, radius ratio.</summary>
        Ellipse,

        /// <summary>A TEXT or MTEXT baseline: origin x, origin y, direction end x, direction end y.</summary>
        Text,

        /// <summary>A SPLINE: x, y of each control point.</summary>
        Spline,
    }

    /// <summary>One object as the solver sees it: its kind and the numbers that place it.</summary>
    internal sealed class CadShape
    {
        internal CadShape(string handle, CadShapeKind kind, double[] values, bool closed = false)
        {
            Handle = handle ?? throw new ArgumentNullException(nameof(handle));
            Kind = kind;
            Values = values ?? throw new ArgumentNullException(nameof(values));
            Closed = closed;
        }

        /// <summary>The handle of the object.</summary>
        internal string Handle { get; }

        /// <summary>The kind.</summary>
        internal CadShapeKind Kind { get; }

        /// <summary>The numbers, as the kind lists them.</summary>
        internal double[] Values { get; }

        /// <summary>Whether a polyline is closed, its last segment running back to its first vertex.</summary>
        internal bool Closed { get; }

        /// <summary>Whether the numbers of a polyline end with the bulge of each vertex, as one with an arc segment has.</summary>
        internal bool Bulged { get; set; }

        /// <summary>The number of vertices of a polyline.</summary>
        internal int Vertices => Values.Length / (Bulged ? 3 : 2);

        /// <summary>The number of segments of a polyline.</summary>
        internal int Segments => Closed ? Vertices : Vertices - 1;

        /// <summary>Whether a segment of a polyline is an arc.</summary>
        internal bool IsArc(int segment) =>
            Bulged && segment >= 0 && segment < Segments && Values[2 * Vertices + segment] != 0.0;

        /// <summary>
        /// An arc segment of a polyline as the ARC it is a part of: centre x, centre y, radius, then the ends of the segment
        /// in the order of the vertices. Any other shape, and a segment that is straight, is given back as it is.
        /// </summary>
        internal CadShape RoundOf(CadRef r)
        {
            if (Kind != CadShapeKind.Polyline || !IsArc(r.Segment))
            {
                return this;
            }

            int a = 2 * r.Segment;
            int b = 2 * ((r.Segment + 1) % Vertices);

            return DisplayItem2.TryBulgeArc(
                Values[a],
                Values[a + 1],
                Values[b],
                Values[b + 1],
                Values[2 * Vertices + r.Segment],
                out double cx,
                out double cy,
                out double radius,
                out _,
                out _
            )
                ? new CadShape(
                    Handle,
                    CadShapeKind.Arc,
                    new[] { cx, cy, radius, Values[a], Values[a + 1], Values[b], Values[b + 1] }
                )
                : this;
        }

        /// <summary>For a spline, the degree/knot multiplier in the start-endpoint curvature formula.</summary>
        internal double StartCurvatureFactor { get; set; } = 2.0 / 3.0;

        /// <summary>For a spline, the degree/knot multiplier in the end-endpoint curvature formula.</summary>
        internal double EndCurvatureFactor { get; set; } = 2.0 / 3.0;

        /// <summary>Returns a copy of this shape with updated coordinate values, keeping metadata such as spline curvature factors.</summary>
        internal CadShape WithValues(double[] values) =>
            new CadShape(Handle, Kind, values, Closed)
            {
                StartCurvatureFactor = StartCurvatureFactor,
                EndCurvatureFactor = EndCurvatureFactor,
                Bulged = Bulged,
            };
    }

    /// <summary>What a solve came to.</summary>
    internal sealed class CadSolveResult
    {
        /// <summary>Whether the circle of an arc segment an edit left alone was held: what was placed may give way to it.</summary>
        internal bool CirclesHeld { get; set; }

        /// <summary>Whether every constraint holds at the values given back.</summary>
        internal bool Succeeded { get; set; }

        /// <summary>Why it did not; null where it did.</summary>
        internal string Message { get; set; }

        /// <summary>The numbers of each object solved, by handle (ordinal order); every object the set ties.</summary>
        internal SortedDictionary<string, double[]> Values { get; } =
            new SortedDictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The number of numbers the constraints may still move freely: the unknowns less the rank of the constraints.</summary>
        internal int Freedom => Math.Max(0, Unknowns - Rank);

        /// <summary>The number of numbers solved for.</summary>
        internal int Unknowns { get; set; }

        /// <summary>The number of constraint equations.</summary>
        internal int Equations { get; set; }

        private int? _rank;

        // Whether a figure was too large to be solved with the rounding a smaller one is solved with.
        internal bool Exact { get; set; }

        /// <summary>The rank of the equations; less than <see cref="Equations"/> where one repeats another.</summary>
        internal int Rank => _rank ??= RankNow?.Invoke() ?? 0;

        /// <summary>Works <see cref="Rank"/> out the first time it is asked for, which after an edit is never.</summary>
        internal Func<int> RankNow { get; set; }

        /// <summary>Whether some equation repeats others (or contradicts them): the set is over-constrained.</summary>
        internal bool Redundant => Rank < Equations;
    }

    /// <summary>What a solve tries to keep of the objects beside meeting the constraints, where that can be done.</summary>
    internal enum CadKeep
    {
        /// <summary>The angles of the arc segments of polylines, as AutoCAD 2021 keeps an arc's when it moves it.</summary>
        Arcs,

        /// <summary>
        /// The shape and the direction of every object, so that a line or an arc beside what was edited is moved bodily; where
        /// that cannot be done, its shape; where not that either, nothing.
        /// </summary>
        Shapes,
    }

    /// <summary>
    /// A small solver for the constraints of a space, of the kind AutoCAD 2021's constraint solver is for the common cases:
    /// the numbers of the lines, circles, arcs and polylines are the unknowns, each constraint is an equation (or two), and
    /// the answer is the point nearest to where the objects stand that meets every equation. The distance is measured with a
    /// weight on each number, so that what an edit has just placed (a grip dragged, a line moved) stays and the rest moves.
    /// Each step is the least change of the linearised equations, Newton's method on a constrained least-squares problem; the
    /// same input always gives the same answer.
    /// </summary>
    internal static partial class CadConstraintSolver
    {
        private const double Tolerance = 1E-9;
        private const double Target = 1E-13;
        private const double AsItStands = 1E-12;
        private const int Steps = 80;

        // The distance from the origin, in millimetres, past which the numbers are solved about the middle of the objects instead.
        private const double ShiftAbove = 1E6;

        // What the radius of an arc segment weighs against its centre: the centre gives way first.
        private const double ArcRadius = 1E6;

        // The weight from which a number is one an edit placed.
        private const double ArcPlaced = 1E25;

        // The weight from which a number is one an edit left where it was in an object it changed.
        private const double ArcAnchored = 1E19;

        // What the centre of an arc segment a stretch left alone weighs: under what was placed, over what was not.
        private const double CircleHeld = 1E24;

        // The weights of an arc segment a dimension of its ends moves: the end held, and the end that moves for a distance.
        private const double DimensionHeld = 1E16;
        private const double DimensionMoving = 1E10;

        // The most a number weighs where the preferred rows hold what is held.
        private const double PreferredWeight = 1E4;

        /// <summary>The weight of a number: what the caller gives each of the numbers of an object, 1 for every one not asked about.</summary>
        internal delegate double Weighter(string handle, int index);

        private sealed class Row
        {
            internal Func<double[], double> F;
            internal int[] Vars;
            internal bool IsAngle;
            internal int CuspVars;
        }

        private struct Pt
        {
            internal int A;
            internal int B;

            internal double X(double[] v) => B < 0 ? v[A] : (v[A] + v[B]) / 2.0;

            internal double Y(double[] v) => B < 0 ? v[A + 1] : (v[A + 1] + v[B + 1]) / 2.0;

            internal void AddVars(List<int> vars)
            {
                vars.Add(A);
                vars.Add(A + 1);

                if (B >= 0)
                {
                    vars.Add(B);
                    vars.Add(B + 1);
                }
            }
        }

        private struct Seg
        {
            internal Pt P;
            internal Pt Q;
        }

        private struct Round
        {
            internal Pt C;
            internal int R;
        }

        /// <summary>A figure that hangs together: its numbers, the equations over them and the objects they are of.</summary>
        private sealed class Figure
        {
            internal readonly List<int> Vars = new List<int>();
            internal readonly List<Row> Rows = new List<Row>();
            internal readonly List<(CadShape Shape, int At)> Shapes = new List<(CadShape, int)>();

            // Whether a step of it was worked out exactly, and not with the rounding of SolveWeightedStep.
            internal bool Exact;
        }

        // The numbers of an arc segment of a polyline: its centre and radius (three in a row), its two ends and its bulge.
        private struct ArcVars
        {
            internal int Centre;
            internal int P;
            internal int Q;
            internal int Bulge;
        }

        // Two references to one object: the handle and, of a polyline, the segment.
        internal sealed class SameObject : IEqualityComparer<CadRef>
        {
            internal static readonly SameObject Instance = new SameObject();

            public bool Equals(CadRef a, CadRef b) => a.SameObject(b);

            public int GetHashCode(CadRef r) => StringComparer.OrdinalIgnoreCase.GetHashCode(r.Handle) ^ r.Segment;
        }

        private sealed class Problem
        {
            internal readonly SortedDictionary<string, ArcVars> Arcs = new SortedDictionary<string, ArcVars>(
                StringComparer.Ordinal
            );
            internal readonly List<double> X = new List<double>();
            internal readonly List<double> W = new List<double>();
            internal readonly Dictionary<string, int> At = new Dictionary<string, int>(
                StringComparer.OrdinalIgnoreCase
            );
            internal readonly Dictionary<string, CadShape> Shapes;
            internal readonly List<Row> Rows = new List<Row>();
            internal string Failure;

            // Rows that only choose among the answers: they count neither as equations nor towards the rank.
            internal readonly HashSet<Row> Chosen = new HashSet<Row>();

            // Whether the circle of an arc segment is held where the edit would have to give way to it.
            internal bool CirclesHeld;

            // The lines a distance of nought between their own ends makes a point of, which AutoCAD 2021 does.
            internal readonly HashSet<string> Collapsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Where the origin of the numbers is taken to be, so that objects far from the drawing's own are solved where the rounding of
            // their coordinates is no larger than at the origin: the numbers of an object are put there and given back at the end.
            internal double ShiftX;
            internal double ShiftY;

            internal Problem(IReadOnlyDictionary<string, CadShape> shapes)
            {
                Shapes = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase);

                foreach (KeyValuePair<string, CadShape> pair in shapes)
                {
                    Shapes[pair.Key] = pair.Value;
                }
            }
        }

        /// <summary>
        /// Solves the constraints of a set for the objects given.
        /// </summary>
        /// <param name="set">The constraints.</param>
        /// <param name="shapes">Every object a constraint is tied to, by handle, where it stands now.</param>
        /// <param name="parameter">The value of a parameter by name, a length or an angle in degrees; null for none.</param>
        /// <param name="weight">The weight of each number of each object; null for 1 everywhere.</param>
        /// <param name="keepLengths">Optional temporary segment lengths to preserve while positioning a newly applied constraint.</param>
        /// <param name="turnLoneAngles">Whether the second line of an angle's constraint that nothing else is tied to is turned about the crossing before the solve (<see cref="TurnLoneAngle"/>).</param>
        /// <param name="placed">The objects an edit has just placed; the other line of an angle of three points that nothing else is tied to is moved to them before the solve (<see cref="CarryLoneAngle"/>). Null where there is no edit.</param>
        /// <param name="keep">What is kept of the objects where it can be.</param>
        /// <param name="edited">The objects an edit has changed in part, of which only the lengths are kept.</param>
        /// <param name="locked">The objects no number of which may change; null where there are none.</param>
        /// <param name="heldNumbers">The numbers of each object that may not change; null where there are none.</param>
        /// <param name="dimensioned">Whether the solve is for a value made or changed, no edit having placed anything: what AutoCAD 2021 holds then is kept where it can be (<see cref="KeepFirstPicked"/>).</param>
        /// <param name="turning">The lines that follow a stretched one by turning: they keep their length and not their direction.</param>
        /// <returns>The result: the numbers solved, or why there are none.</returns>
        internal static CadSolveResult Solve(
            CadConstraintSet set,
            IReadOnlyDictionary<string, CadShape> shapes,
            Func<string, double?> parameter,
            Weighter weight,
            IReadOnlyList<KeyValuePair<CadRef, double>> keepLengths = null,
            bool turnLoneAngles = false,
            ISet<string> placed = null,
            CadKeep keep = CadKeep.Arcs,
            ISet<string> edited = null,
            ISet<string> locked = null,
            IReadOnlyDictionary<string, SortedSet<int>> heldNumbers = null,
            bool dimensioned = false,
            ISet<string> turning = null
        )
        {
            // A value made or changed: first the point picked first is held and everything else keeps its shape, then that
            // point alone is held, and where neither can be met the constraints are solved as they are below.
            foreach (Kept level in dimensioned ? new[] { Kept.DimensionRigid, Kept.DimensionHeld } : new Kept[0])
            {
                CadSolveResult kept = SolveKeeping(
                    set,
                    shapes,
                    parameter,
                    weight,
                    keepLengths,
                    turnLoneAngles,
                    placed,
                    level,
                    edited,
                    locked,
                    heldNumbers,
                    turning,
                    out bool held
                );

                if (!held)
                {
                    break;
                }

                if (kept.Succeeded)
                {
                    return kept;
                }
            }

            // What is kept goes by steps: first the most, then less, and last nothing but the constraints.
            foreach (Kept level in keep == CadKeep.Shapes ? new[] { Kept.Rigid, Kept.Lengths } : new[] { Kept.Arcs })
            {
                CadSolveResult kept = SolveKeeping(
                    set,
                    shapes,
                    parameter,
                    weight,
                    keepLengths,
                    turnLoneAngles,
                    placed,
                    level,
                    edited,
                    locked,
                    heldNumbers,
                    turning,
                    out bool held
                );

                if (!held)
                {
                    break;
                }

                // What an edit placed is not given up to keep something else; to keep a direction, neither is the rest of what
                // was edited.
                if (
                    kept.Succeeded
                    && (
                        keep == CadKeep.Arcs
                        || (kept.CirclesHeld && !RunsOff(kept, shapes))
                        || PlacedStand(kept, shapes, weight, level == Kept.Rigid ? ArcAnchored : ArcPlaced)
                    )
                )
                {
                    return kept;
                }
            }

            return SolveKeeping(
                set,
                shapes,
                parameter,
                weight,
                keepLengths,
                turnLoneAngles,
                placed,
                Kept.Nothing,
                edited,
                locked,
                heldNumbers,
                turning,
                out _
            );
        }

        // The numbers of the objects, in the order of the handles, and the rows that hold each together.
        private static void AddObjects(Problem problem, CadConstraintSet set, List<string> handles, Weighter weight)
        {
            // The texts a constraint gives a direction: one that ties the whole text, not its point.
            var turned = new HashSet<string>(
                set.Geometric.SelectMany(c => c.Refs)
                    .Concat(set.Dimensional.SelectMany(c => c.Refs))
                    .Where(r => !r.IsPoint)
                    .Select(r => r.Handle),
                StringComparer.OrdinalIgnoreCase
            );

            foreach (string handle in handles)
            {
                CadShape shape = problem.Shapes[handle];
                problem.At[handle] = problem.X.Count;

                for (int i = 0; i < shape.Values.Length; i++)
                {
                    problem.X.Add(shape.Values[i] - ShiftOf(problem, shape, i));
                    problem.W.Add(Math.Max(1E-12, weight == null ? 1.0 : weight(handle, i)));
                }

                // The ends of an elliptical arc lie on its ellipse.
                if (shape.Kind == CadShapeKind.Ellipse && shape.Values.Length > 5)
                {
                    int a = problem.At[handle];
                    AddOnEllipse(problem, a, a + 5);
                    AddOnEllipse(problem, a, a + 7);
                }

                // The ends of an arc lie on its circle.
                if (shape.Kind == CadShapeKind.Arc)
                {
                    int a = problem.At[handle];
                    AddRound(problem, a, a + 3);
                    AddRound(problem, a, a + 5);
                }
                else if (shape.Kind == CadShapeKind.Text)
                {
                    int a = problem.At[handle];
                    int[] both = { a, a + 1, a + 2, a + 3 };

                    if (turned.Contains(handle))
                    {
                        // A text baseline keeps unit length so rotating it never shrinks it to a point.
                        AddRow(problem, both, v => Math.Sqrt(Sq(v[a + 2] - v[a]) + Sq(v[a + 3] - v[a + 1])) - 1.0);
                    }
                    else
                    {
                        // Tied by its point alone a text moves as it stands: AutoCAD 2021 keeps a text of 30 degrees at
                        // 30 where a coincidence takes it 110 away.
                        double dx = shape.Values[2] - shape.Values[0];
                        double dy = shape.Values[3] - shape.Values[1];
                        AddRow(problem, both, v => v[a + 2] - v[a] - dx);
                        AddRow(problem, both, v => v[a + 3] - v[a + 1] - dy);
                    }
                }
            }
        }

        // With a circle held the straight segments beside it keep no length, and nothing then holds a vertex near: a solve
        // that ends one farther from where it was than its polyline is large is no answer. A rectangle 80 by 60 with
        // rounded corners had a corner thrown 470 away.
        private static bool RunsOff(CadSolveResult result, IReadOnlyDictionary<string, CadShape> shapes)
        {
            foreach (KeyValuePair<string, double[]> pair in result.Values)
            {
                CadShape shape = shapes[pair.Key];

                if (shape.Kind != CadShapeKind.Polyline)
                {
                    continue;
                }

                IEnumerable<int> vertices = Enumerable.Range(0, shape.Vertices);
                double size = Math.Max(
                    vertices.Max(i => shape.Values[2 * i]) - vertices.Min(i => shape.Values[2 * i]),
                    vertices.Max(i => shape.Values[2 * i + 1]) - vertices.Min(i => shape.Values[2 * i + 1])
                );

                if (
                    vertices.Any(i =>
                        Math.Abs(pair.Value[2 * i] - shape.Values[2 * i]) > size
                        || Math.Abs(pair.Value[2 * i + 1] - shape.Values[2 * i + 1]) > size
                    )
                )
                {
                    return true;
                }
            }

            return false;
        }

        private static bool PlacedStand(
            CadSolveResult result,
            IReadOnlyDictionary<string, CadShape> shapes,
            Weighter weight,
            double from
        ) =>
            weight == null
            || result.Values.All(pair =>
                pair.Value.Select(
                        (v, i) =>
                            weight(pair.Key, i) < from || !CadConstraintShapes.Differs(shapes[pair.Key].Values[i], v)
                    )
                    .All(stands => stands)
            );

        // What one solve keeps of the objects beside the constraints.
        private enum Kept
        {
            Nothing,
            Arcs,
            Lengths,
            Rigid,
            DimensionHeld,
            DimensionRigid,
        }

        // One solve with the rows of what is kept; held is false where those are no rows at all.
        private static CadSolveResult SolveKeeping(
            CadConstraintSet set,
            IReadOnlyDictionary<string, CadShape> shapes,
            Func<string, double?> parameter,
            Weighter weight,
            IReadOnlyList<KeyValuePair<CadRef, double>> keepLengths,
            bool turnLoneAngles,
            ISet<string> placed,
            Kept level,
            ISet<string> edited,
            ISet<string> locked,
            IReadOnlyDictionary<string, SortedSet<int>> heldNumbers,
            ISet<string> turning,
            out bool held
        )
        {
            held = false;
            var result = new CadSolveResult();
            var problem = new Problem(shapes);
            var handles = new List<string>();

            foreach (string handle in set.Handles())
            {
                if (!problem.Shapes.ContainsKey(handle))
                {
                    result.Message = CadTexts.Get("cmd.constraint-solver.an-object-of-the-constraints-is");
                    return result;
                }

                handles.Add(handle);
            }

            ChooseShift(problem, handles);

            AddObjects(problem, set, handles, weight);
            int ofObjects = problem.X.Count;

            AddArcSegments(problem, set, weight, parameter);

            // Only where no edit placed anything: a dimension made or a parameter changed.
            if (placed == null)
            {
                WeighDimensionedArcs(problem, set, parameter);
            }

            HoldLocked(problem, handles, locked, heldNumbers);
            int before = problem.Rows.Count;

            bool dimension = level == Kept.DimensionHeld || level == Kept.DimensionRigid;

            if (level != Kept.Nothing)
            {
                AddKept(problem, set, dimension ? Kept.Arcs : level, edited, locked, turning);
                held = problem.Rows.Count > before;

                if (!held && !dimension)
                {
                    return result;
                }
            }

            foreach (CadGeoConstraint constraint in set.Geometric)
            {
                if (!AddGeometric(problem, constraint))
                {
                    result.Message = problem.Failure
                        ?? CadTexts.Get("cmd.constraint-solver.a-constraint-is-tied-to-an");
                    return result;
                }
            }

            // The dimensional constraints the objects do not meet where they stand.
            var changed = new List<CadDimConstraint>();

            foreach (CadDimConstraint constraint in set.Dimensional)
            {
                if (constraint.IsReference)
                {
                    continue;
                }

                double? target = parameter?.Invoke(constraint.Name);

                if (!target.HasValue)
                {
                    result.Message = CadTexts.Format(
                        "cmd.constraint-solver.the-parameter-has-no-value",
                        constraint.Name
                    );
                    return result;
                }

                int first = problem.Rows.Count;

                if (!AddDimensional(problem, constraint, target.Value))
                {
                    result.Message = problem.Failure
                        ?? CadTexts.Get("cmd.constraint-solver.a-constraint-is-tied-to-an");
                    return result;
                }

                if (dimension && !Met(problem, first))
                {
                    changed.Add(constraint);
                }
            }

            HashSet<Row> preferred = problem.Chosen;

            if (dimension)
            {
                int from = problem.Rows.Count;
                // What is held has rows of its own, and weights far apart would leave them no answer the rounding can find.
                for (int i = 0; i < ofObjects; i++)
                {
                    problem.W[i] = Math.Min(problem.W[i], PreferredWeight);
                }

                held = changed.Count > 0 && KeepFirstPicked(problem, set, changed, level == Kept.DimensionRigid);
                preferred.UnionWith(problem.Rows.Skip(from));

                if (!held)
                {
                    return result;
                }
            }

            if (keepLengths != null)
            {
                foreach (KeyValuePair<CadRef, double> keep in keepLengths)
                {
                    if (TrySeg(problem, keep.Key, out Seg seg))
                    {
                        double targetLength = keep.Value;
                        AddRow(problem, VarsOf(seg.P, seg.Q), v =>
                            Math.Sqrt(Sq(seg.Q.X(v) - seg.P.X(v)) + Sq(seg.Q.Y(v) - seg.P.Y(v))) - targetLength
                        );
                    }
                }
            }

            if (placed != null && placed.Count > 0)
            {
                foreach (CadDimConstraint constraint in set.Dimensional)
                {
                    if (!constraint.IsReference && constraint.Kind == CadDimKind.Angular && constraint.Refs.Count == 3)
                    {
                        CarryLoneAngle(problem, set, constraint, parameter(constraint.Name).Value, placed);
                    }
                }
            }

            if (turnLoneAngles)
            {
                foreach (CadDimConstraint constraint in set.Dimensional)
                {
                    if (!constraint.IsReference && constraint.Kind == CadDimKind.Angular && constraint.Refs.Count == 2)
                    {
                        TurnLoneAngle(problem, set, constraint, parameter(constraint.Name).Value);
                    }
                    else if (
                        !constraint.IsReference
                        && constraint.Kind == CadDimKind.Angular
                        && constraint.Refs.Count == 3
                    )
                    {
                        TurnLoneEnd(problem, set, constraint, parameter(constraint.Name).Value);
                    }
                }
            }

            double[] x = problem.X.ToArray();
            double[] x0 = (double[])x.Clone();
            double[] w = problem.W.ToArray();
            result.Equations = problem.Rows.Count;
            result.CirclesHeld = problem.CirclesHeld;
            bool converged = true;

            List<Figure> figures = Figures(problem, x.Length);
            // Of several figures, one met where it stands is not solved: the rounding of its equations, some of them said twice
            // (two collinear lines, each kept as it is), was taken for an equation of its own, and every edit of the drawing
            // moved two such lines nobody had touched, by 8E-5 mm.
            var solving = new List<Figure>(figures.Count);

            foreach (Figure figure in figures)
            {
                // Esc is heard between the figures too: many of them may stand as they are.
                CadProgressMeter.Current?.ThrowIfCancelled();

                // Far from the origin the equations of a figure left alone are off by the rounding of its coordinates.
                double largest = figure.Vars.Count == 0 ? 0.0 : figure.Vars.Max(v => Math.Abs(x[v]));
                double rounding = AsItStands + 4E-16 * (largest + Math.Abs(problem.ShiftX) + Math.Abs(problem.ShiftY));

                if (figures.Count == 1 || MaxAbs(Residuals(figure.Rows, x)) > rounding)
                {
                    solving.Add(figure);
                }
            }

            foreach (Figure figure in solving)
            {
                if (!SolveFigure(figure, x, w))
                {
                    converged = false;
                }
            }

            // A number the solution left where it was but for a speck of rounding is put back exactly where it was and held
            // there, and the others are brought to meet the equations as closely as the numbers allow.
            if (converged)
            {
                for (int i = 0; i < x.Length; i++)
                {
                    if (Math.Abs(x[i] - x0[i]) <= Math.Min(1E-9, 5E-10 * Math.Max(1.0, Math.Abs(x0[i]))))
                    {
                        x[i] = x0[i];
                        w[i] = Math.Max(w[i], 1E20);
                    }
                }

                foreach (Figure figure in solving)
                {
                    if (!SolveFigure(figure, x, w))
                    {
                        converged = false;
                    }
                }
            }

            if (converged)
            {
                HoldSpecks(problem, handles, solving, x0, ref x, w);
                Polish(figures, x);
            }

            for (int i = 0; i < x.Length; i++)
            {
                if (Math.Abs(x[i]) < 1E-14)
                {
                    x[i] = 0.0;
                }
            }

            if (converged && !Bulges(problem, x))
            {
                converged = false;
            }

            if (preferred.Count > 0)
            {
                figures.ForEach(figure => figure.Rows.RemoveAll(preferred.Contains));
                result.Equations -= preferred.Count;
            }

            // No equation of one figure reads a number of another, so the rank of all of them is the sum of the ranks.
            double[] solved = x;
            result.Exact = figures.Any(figure => figure.Exact);
            result.Unknowns = solved.Length;
            result.RankNow = () => figures.Sum(figure => RankOf(figure, solved));

            foreach (string handle in handles)
            {
                CadShape shape = problem.Shapes[handle];
                var values = new double[shape.Values.Length];
                Array.Copy(x, problem.At[handle], values, 0, values.Length);

                for (int i = 0; i < values.Length; i++)
                {
                    values[i] += ShiftOf(problem, shape, i);
                }

                result.Values[handle] = values;
            }

            if (!converged)
            {
                result.Message = CadTexts.Get("cmd.constraint-solver.constraints-cannot-be-satisfied");
                return result;
            }

            string broken = Degenerate(problem, handles, x);

            if (broken != null)
            {
                result.Message = broken;
                return result;
            }

            result.Succeeded = true;
            return result;
        }

        /// <summary>The coordinates of an object that are an x (0) or a y (1) of a point, and -1 for a radius or ratio: the layout of <see cref="CadShapeKind"/>.</summary>
        internal static int Axis(CadShape shape, int index) =>
            shape.Kind == CadShapeKind.Circle ? (index < 2 ? index : -1)
            : shape.Kind == CadShapeKind.Arc
                ? (
                    index < 2 ? index
                    : index == 2 ? -1
                    : (index - 3) % 2
                )
            : shape.Kind == CadShapeKind.Ellipse
                ? (
                    index < 4 ? index % 2
                    : index == 4 ? -1
                    : (index - 5) % 2
                )
            : shape.Bulged && index >= 2 * shape.Vertices ? -1
            : index % 2;

        /// <summary>What the origin of the numbers is moved by for a number of an object: the shift of x or of y, nought for a radius.</summary>
        // A number moved by a speck (CadConstraintShapes.Differs) from where the drawing has it stays there where the others can
        // meet the equations as closely without it: with the two ends of a line 100 long made equal to a fixed one and then
        // level with it, the fixed line's end moved by 3E-9 along itself.
        private static void HoldSpecks(
            Problem problem,
            List<string> handles,
            List<Figure> figures,
            double[] x0,
            ref double[] x,
            double[] w
        )
        {
            // Where the drawing has each number: what a turn of a lone angle started from is a speck off it.
            var had = (double[])x0.Clone();
            var still = new List<int>();

            foreach (string handle in handles)
            {
                CadShape shape = problem.Shapes[handle];
                int at = problem.At[handle];

                for (int i = 0; i < shape.Values.Length; i++)
                {
                    int k = at + i;
                    had[k] = shape.Values[i] - ShiftOf(problem, shape, i);

                    if (
                        x[k] != had[k]
                        && !CadConstraintShapes.Differs(shape.Values[i], x[k] + ShiftOf(problem, shape, i))
                    )
                    {
                        still.Add(k);
                    }
                }
            }

            if (still.Count == 0)
            {
                return;
            }

            double Left(double[] solved) =>
                figures.Count == 0 ? 0.0 : figures.Max(f => MaxAbs(Residuals(f.Rows, solved)));

            // An equation of a direction is a sine: AutoCAD 2021 drops a perpendicular of a DXF off by 2.5E-12 of one, on a side 400
            // long, so what the held numbers may leave is no more than the rounding of the coordinates.
            double allowed = Math.Max(Left(x), 4E-13);
            var held = (double[])x.Clone();

            foreach (int k in still)
            {
                held[k] = had[k];
            }

            // Where they are not all needed, the others are brought to meet the equations without them.
            if (Left(held) > allowed)
            {
                var weights = (double[])w.Clone();

                foreach (int k in still)
                {
                    weights[k] = Math.Max(weights[k], 1E20);
                }

                foreach (Figure figure in figures)
                {
                    if (!SolveFigure(figure, held, weights))
                    {
                        return;
                    }
                }

                // The solve leaves a held number where it was but for its rounding.
                foreach (int k in still)
                {
                    held[k] = had[k];
                }

                if (Left(held) > allowed)
                {
                    return;
                }
            }

            x = held;
        }

        // The solve takes an answer off by 1E-9 where it gets no nearer, as where the numbers it put back stand in the way; AutoCAD
        // 2021 drops a constraint of a DXF off by 3E-10. Such a figure is brought on with every number as free as the next, and
        // taken where it comes nearer and nothing is moved by more than 1E-9.
        private static void Polish(List<Figure> figures, double[] x)
        {
            double[] free = null;

            foreach (Figure figure in figures)
            {
                double left = MaxAbs(Residuals(figure.Rows, x));

                if (!(left > 1E-11))
                {
                    continue;
                }

                free ??= Enumerable.Repeat(1.0, x.Length).ToArray();
                var polished = (double[])x.Clone();
                SolveFigure(figure, polished, free);

                if (
                    MaxAbs(Residuals(figure.Rows, polished)) < left
                    && figure.Vars.All(v => Math.Abs(polished[v] - x[v]) <= 1E-9)
                )
                {
                    foreach (int v in figure.Vars)
                    {
                        x[v] = polished[v];
                    }
                }
            }
        }

        private static double ShiftOf(Problem problem, CadShape shape, int index)
        {
            int axis = Axis(shape, index);
            return axis == 0 ? problem.ShiftX
                : axis == 1 ? problem.ShiftY
                : 0.0;
        }

        /// <summary>
        /// Moves the origin of the numbers to the middle of the objects, in whole millimetres so that no coordinate loses a digit
        /// by it, where they stand farther than <see cref="ShiftAbove"/> from the origin: the solver's steps and thresholds are
        /// the size of what drawings near the origin need, and a coordinate of 2.3E9 is rounded to 5E-7 before any equation is
        /// written. A drawing nearer is solved as it stands.
        /// </summary>
        private static void ChooseShift(Problem problem, List<string> handles)
        {
            double lowX = double.MaxValue;
            double highX = double.MinValue;
            double lowY = double.MaxValue;
            double highY = double.MinValue;
            double largest = 0.0;

            foreach (string handle in handles)
            {
                CadShape shape = problem.Shapes[handle];

                for (int i = 0; i < shape.Values.Length; i++)
                {
                    int axis = Axis(shape, i);

                    if (axis < 0)
                    {
                        continue;
                    }

                    double value = shape.Values[i];
                    largest = Math.Max(largest, Math.Abs(value));
                    lowX = axis == 0 ? Math.Min(lowX, value) : lowX;
                    highX = axis == 0 ? Math.Max(highX, value) : highX;
                    lowY = axis == 1 ? Math.Min(lowY, value) : lowY;
                    highY = axis == 1 ? Math.Max(highY, value) : highY;
                }
            }

            if (!(largest > ShiftAbove) || lowX > highX || lowY > highY)
            {
                return;
            }

            problem.ShiftX = Math.Round((lowX + highX) / 2.0);
            problem.ShiftY = Math.Round((lowY + highY) / 2.0);
        }

        /// <summary>Whether a line has shrunk to a point or a circle to nothing in the solution.</summary>
        private static string Degenerate(Problem problem, List<string> handles, double[] x)
        {
            foreach (string handle in handles)
            {
                CadShape shape = problem.Shapes[handle];
                int a = problem.At[handle];

                switch (shape.Kind)
                {
                    case CadShapeKind.Line:
                        if (
                            Math.Abs(x[a + 2] - x[a]) + Math.Abs(x[a + 3] - x[a + 1]) < 1E-7
                            && !problem.Collapsed.Contains(handle)
                        )
                        {
                            return CadTexts.Get("cmd.constraint-solver.constraints-cannot-be-satisfied");
                        }

                        break;
                    case CadShapeKind.Circle:
                    case CadShapeKind.Arc:
                        if (x[a + 2] < 1E-7)
                        {
                            return CadTexts.Get("cmd.constraint-solver.constraints-cannot-be-satisfied");
                        }

                        break;
                    case CadShapeKind.Polyline:
                        for (int i = 0; i < shape.Segments; i++)
                        {
                            int p = a + 2 * i;
                            int q = a + 2 * ((i + 1) % shape.Vertices);

                            if (Math.Abs(x[q] - x[p]) + Math.Abs(x[q + 1] - x[p + 1]) < 1E-7)
                            {
                                return CadTexts.Get("cmd.constraint-solver.constraints-cannot-be-satisfied");
                            }
                        }

                        break;
                    case CadShapeKind.Ellipse:
                        if (Math.Abs(x[a + 2] - x[a]) + Math.Abs(x[a + 3] - x[a + 1]) < 1E-7 || x[a + 4] < 1E-6)
                        {
                            return CadTexts.Get("cmd.constraint-solver.constraints-cannot-be-satisfied");
                        }

                        // An elliptical arc drawn out to ten times its axes, or flattened to a tenth of the shorter, to pass
                        // through a point is no answer.
                        double[] was = shape.Values;

                        if (was.Length > 5)
                        {
                            double major = Math.Sqrt(Sq(x[a + 2] - x[a]) + Sq(x[a + 3] - x[a + 1]));
                            double first = Math.Sqrt(Sq(was[2] - was[0]) + Sq(was[3] - was[1]));

                            if (
                                major * Math.Max(1.0, x[a + 4]) > 10.0 * first
                                || major * Math.Min(1.0, x[a + 4]) < first * was[4] / 10.0
                            )
                            {
                                return CadTexts.Get("cmd.constraint-solver.constraints-cannot-be-satisfied");
                            }
                        }

                        break;
                    case CadShapeKind.Text:
                        if (Math.Abs(x[a + 2] - x[a]) + Math.Abs(x[a + 3] - x[a + 1]) < 1E-7)
                        {
                            return CadTexts.Get("cmd.constraint-solver.constraints-cannot-be-satisfied");
                        }

                        break;
                }
            }

            return null;
        }

        // The arc segments of polylines a constraint is tied to: each has a centre and a radius of its own, which its two
        // vertices lie on. The bulge of the answer is told from them.
        private static void AddArcSegments(
            Problem problem,
            CadConstraintSet set,
            Weighter weight,
            Func<string, double?> parameter
        )
        {
            foreach (CadRef r in Refs(set))
            {
                if (
                    !problem.At.TryGetValue(r.Handle, out int a)
                    || problem.Shapes[r.Handle] is not CadShape shape
                    || shape.Kind != CadShapeKind.Polyline
                    || !shape.IsArc(r.Segment)
                    || problem.Arcs.ContainsKey(ArcKey(r))
                )
                {
                    continue;
                }

                CadShape round = shape.RoundOf(r);

                if (round.Kind != CadShapeKind.Arc)
                {
                    continue;
                }

                int bulge = 2 * shape.Vertices + r.Segment;
                // The centre gives way before the vertices, unless an edit placed the arc.
                double w = weight == null ? 1.0 : weight(r.Handle, bulge);
                w = w < ArcPlaced ? 1.0 : w;

                // An edit that changed the bulge of an arc a radius or diameter holds did not place its centre.
                if (w > 1.0 && !RadiusStands(set, r, parameter, round.Values[2]))
                {
                    w = 1.0;
                }

                int c = problem.X.Count;
                problem.X.Add(round.Values[0] - problem.ShiftX);
                problem.X.Add(round.Values[1] - problem.ShiftY);
                problem.X.Add(round.Values[2]);
                problem.W.Add(w);
                problem.W.Add(w);
                problem.W.Add(w * ArcRadius);
                int p = a + 2 * r.Segment;
                int q = a + 2 * ((r.Segment + 1) % shape.Vertices);
                AddRound(problem, c, p);
                AddRound(problem, c, q);
                problem.Arcs.Add(
                    ArcKey(r),
                    new ArcVars
                    {
                        Centre = c,
                        P = p,
                        Q = q,
                        Bulge = a + bulge,
                    }
                );
            }
        }

        // Every number of a locked object stays as it is, and of another the numbers held; of an arc segment whose two
        // vertices stay, its centre and radius too.
        private static void HoldLocked(
            Problem problem,
            List<string> handles,
            ISet<string> locked,
            IReadOnlyDictionary<string, SortedSet<int>> held
        )
        {
            foreach (string handle in handles)
            {
                SortedSet<int> numbers = null;
                bool all = locked != null && locked.Contains(handle);

                if (!all && (held == null || !held.TryGetValue(handle, out numbers)))
                {
                    continue;
                }

                int at = problem.At[handle];

                foreach (int i in all ? Enumerable.Range(0, problem.Shapes[handle].Values.Length) : numbers)
                {
                    KeepNumber(problem, at + i);
                }

                string arcs = ArcsOf(handle);

                foreach (KeyValuePair<string, ArcVars> arc in problem.Arcs)
                {
                    if (
                        arc.Key.StartsWith(arcs, StringComparison.Ordinal)
                        && (all || (numbers.Contains(arc.Value.P - at) && numbers.Contains(arc.Value.Q - at)))
                    )
                    {
                        for (int i = 0; i < 3; i++)
                        {
                            KeepNumber(problem, arc.Value.Centre + i);
                        }
                    }
                }
            }
        }

        // What the keys of the arc segments of one polyline begin with.
        private static string ArcsOf(string handle) => handle.ToUpperInvariant() + "#";

        private static string ArcKey(CadRef r) =>
            r.Handle.ToUpperInvariant() + "#" + r.Segment.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static IEnumerable<CadRef> Refs(CadConstraintSet set) =>
            set.Geometric.SelectMany(g => g.Refs).Concat(set.Dimensional.SelectMany(d => d.Refs));

        // The bulge of each arc segment from where its ends and its centre came to, running the way it did; false where the
        // ends have come together.
        private static bool Bulges(Problem problem, double[] x)
        {
            foreach (ArcVars arc in problem.Arcs.Values)
            {
                double was = problem.X[arc.Bulge];
                double cx = x[arc.Centre];
                double cy = x[arc.Centre + 1];
                double from = Math.Atan2(x[arc.P + 1] - cy, x[arc.P] - cx);
                double to = Math.Atan2(x[arc.Q + 1] - cy, x[arc.Q] - cx);
                double sweep = was > 0.0 ? to - from : from - to;
                sweep -= 2.0 * Math.PI * Math.Floor(sweep / (2.0 * Math.PI));

                if (sweep < 1E-9 || sweep > 2.0 * Math.PI - 1E-9)
                {
                    return false;
                }

                double bulge = Math.Sign(was) * Math.Tan(sweep / 4.0);
                x[arc.Bulge] = Math.Abs(bulge - was) <= 1E-9 * Math.Max(1.0, Math.Abs(was)) ? was : bulge;
            }

            return true;
        }

        // The rows that keep the objects as they are while the constraints are met: see CadKeep. What an edit changed in part
        // keeps only its length, an object a dimension or GCEQUAL measures keeps no size.
        private static void AddKept(
            Problem problem,
            CadConstraintSet set,
            Kept level,
            ISet<string> edited,
            ISet<string> locked,
            ISet<string> turning
        )
        {
            var equal = new HashSet<CadRef>(SameObject.Instance);

            foreach (CadGeoConstraint g in set.Geometric)
            {
                if (g.Kind == CadGeoKind.EqualLength || g.Kind == CadGeoKind.EqualRadius)
                {
                    equal.UnionWith(g.Refs);
                }
            }

            // A dimension measures the size of an object where it runs from the object to itself.
            var measured = new HashSet<CadRef>(SameObject.Instance);
            measured.UnionWith(
                set.Dimensional.Where(d => !d.IsReference && d.Refs.All(r => r.SameObject(d.Refs[0])))
                    .SelectMany(d => d.Refs)
            );
            var seen = new HashSet<CadRef>(SameObject.Instance);

            foreach (CadRef r in Refs(set))
            {
                if (!seen.Add(r) || !problem.At.TryGetValue(r.Handle, out int a))
                {
                    continue;
                }

                // Every number of a locked object is held already. A length said again beside them is one equation too many, and
                // weights far apart can leave of it a speck the solve takes for a new one: a line symmetric to a rotated one then
                // lost its length about a locked axis, where AutoCAD 2021 keeps it.
                if (locked != null && locked.Contains(r.Handle))
                {
                    continue;
                }

                CadShape shape = problem.Shapes[r.Handle];
                bool part = edited != null && edited.Contains(r.Handle);
                bool rigid = level == Kept.Rigid && !part && turning?.Contains(r.Handle) != true;

                if (level == Kept.Arcs)
                {
                    if (problem.Arcs.TryGetValue(ArcKey(r), out ArcVars own))
                    {
                        // A dimension between its ends or of its angle moves them: see WeighDimensionedArcs.
                        if (OfEnds(set, r).Any())
                        {
                            continue;
                        }

                        KeepAngles(problem, own);

                        // Where its radius is asked for, the arc grows about its centre.
                        if (IsRadiusDimensioned(set, r))
                        {
                            // Heavier than its ends, even those of the object a dimension was made on first.
                            double over = Math.Max(problem.W[own.P], problem.W[own.Q]) * ArcRadius;
                            problem.W[own.Centre] = over;
                            problem.W[own.Centre + 1] = over;
                        }
                        else if (equal.Contains(r) || measured.Contains(r))
                        {
                            problem.W[own.Centre] *= ArcRadius;
                            problem.W[own.Centre + 1] *= ArcRadius;
                        }
                    }
                    else if (shape.Kind == CadShapeKind.Ellipse)
                    {
                        // Met by an ellipse turned to its constraint already, they would count that constraint as a repeat.
                        int from = problem.Rows.Count;
                        KeepDifference(problem, a, a + 2);
                        KeepNumber(problem, a + 4);

                        // An elliptical arc keeps where its ends are on it, so that it is moved whole to meet a constraint,
                        // as AutoCAD 2021 moves it.
                        if (shape.Values.Length > 5)
                        {
                            KeepParameter(problem, a, a + 5);
                            KeepParameter(problem, a, a + 7);
                        }

                        problem.Chosen.UnionWith(problem.Rows.Skip(from));
                    }

                    continue;
                }

                // What GCEQUAL measures against an edited object takes its new size; what a dimension measures has its own.
                bool size = !measured.Contains(r) && (!equal.Contains(r) || part);

                switch (shape.Kind)
                {
                    case CadShapeKind.Line:
                        KeepSegment(problem, a, a + 2, rigid, size);
                        break;
                    case CadShapeKind.Polyline:
                        if (problem.Arcs.TryGetValue(ArcKey(r), out ArcVars arc))
                        {
                            // AutoCAD 2021 keeps the circle of an arc segment a stretch moved neither end of: its ends go
                            // round it after what they are joined to, and what was stretched gives way where they cannot.
                            if (part && level == Kept.Lengths && size && Stays(problem, arc))
                            {
                                problem.W[arc.Centre] = CircleHeld;
                                problem.W[arc.Centre + 1] = CircleHeld;
                                KeepNumber(problem, arc.Centre + 2);
                                problem.CirclesHeld = true;
                            }

                            if (!part)
                            {
                                if (size)
                                {
                                    KeepNumber(problem, arc.Centre + 2);
                                }

                                KeepAngles(problem, arc);
                            }
                        }
                        else if (r.Segment >= 0 && r.Segment < shape.Segments && !shape.IsArc(r.Segment))
                        {
                            // Beside such a circle the straight segments of the polyline keep no length.
                            if (part && level == Kept.Lengths && HasStayingArc(problem, ArcsOf(r.Handle)))
                            {
                                break;
                            }

                            KeepSegment(
                                problem,
                                a + 2 * r.Segment,
                                a + 2 * ((r.Segment + 1) % shape.Vertices),
                                rigid,
                                size
                            );
                        }

                        break;
                    case CadShapeKind.Ellipse:
                        if (rigid)
                        {
                            KeepDifference(problem, a, a + 2);
                            KeepNumber(problem, a + 4);

                            if (shape.Values.Length > 5)
                            {
                                KeepParameter(problem, a, a + 5);
                                KeepParameter(problem, a, a + 7);
                            }
                        }
                        else if (size && shape.Values.Length > 5)
                        {
                            // An arc that cannot go whole keeps its ratio, as a circle keeps its radius: without it an arc
                            // moved away from a fixed end of it is drawn out without bound.
                            KeepNumber(problem, a + 4);
                        }

                        break;
                    case CadShapeKind.Circle:
                    case CadShapeKind.Arc:
                        // What an edit did not touch stands where it can.
                        if (!part && edited != null && edited.Count > 0)
                        {
                            problem.W[a] *= ArcRadius;
                            problem.W[a + 1] *= ArcRadius;
                        }

                        bool whole = rigid && shape.Kind == CadShapeKind.Arc;

                        // Ends kept about the centre keep the radius with them: said again, the equations repeat one another
                        // and an arc tied to a line a MOVE took away was not moved whole.
                        if (size && !whole)
                        {
                            KeepNumber(problem, a + 2);
                        }

                        if (whole)
                        {
                            KeepDifference(problem, a, a + 3);
                            KeepDifference(problem, a, a + 5);
                        }

                        break;
                }
            }
        }

        // Whether a polyline has an arc segment an edit left both ends of where they were.
        private static bool HasStayingArc(Problem problem, string arcs) =>
            problem.Arcs.Any(a => a.Key.StartsWith(arcs, StringComparison.Ordinal) && Stays(problem, a.Value));

        // Whether an edit left both ends of an arc segment where they were.
        private static bool Stays(Problem problem, ArcVars arc) =>
            problem.W[arc.P] < ArcPlaced
            && problem.W[arc.P + 1] < ArcPlaced
            && problem.W[arc.Q] < ArcPlaced
            && problem.W[arc.Q + 1] < ArcPlaced;

        private static bool IsRadiusDimensioned(CadConstraintSet set, CadRef r) =>
            set.Dimensional.Any(d =>
                !d.IsReference
                && (d.Kind == CadDimKind.Radius || d.Kind == CadDimKind.Diameter)
                && d.Refs[0].SameObject(r)
            );

        // Whether no radius or diameter of an arc asks for another radius than it has.
        private static bool RadiusStands(
            CadConstraintSet set,
            CadRef r,
            Func<string, double?> parameter,
            double radius
        ) =>
            set.Dimensional.All(d =>
                d.IsReference
                || (d.Kind != CadDimKind.Radius && d.Kind != CadDimKind.Diameter)
                || !d.Refs[0].SameObject(r)
                || !(parameter?.Invoke(d.Name) is double value)
                || Math.Abs(Math.Abs(value) / (d.Kind == CadDimKind.Diameter ? 2.0 : 1.0) - radius) <= 1E-6
            );

        // The dimensions between the ends of an arc segment, or of its angle.
        private static IEnumerable<CadDimConstraint> OfEnds(CadConstraintSet set, CadRef r) =>
            set.Dimensional.Where(d => !d.IsReference && d.Refs.All(e => e.IsPoint && e.SameObject(r)));

        // Where a dimension of the ends of an arc segment is made or changed, AutoCAD 2021 holds the end picked first and
        // moves the other: for an angle round the same centre at the same radius, for a distance keeping the other
        // coordinate and the radius, about a new centre, and where the ends come further apart than the radius reaches the
        // arc is a half circle.
        private static void WeighDimensionedArcs(Problem problem, CadConstraintSet set, Func<string, double?> parameter)
        {
            foreach (CadRef r in Refs(set))
            {
                if (!problem.Arcs.TryGetValue(ArcKey(r), out ArcVars arc))
                {
                    if (
                        !problem.At.TryGetValue(r.Handle, out int a)
                        || problem.Shapes[r.Handle].Kind != CadShapeKind.Arc
                    )
                    {
                        continue;
                    }

                    // An ARC's numbers are its centre, radius, start and end.
                    arc = new ArcVars
                    {
                        Centre = a,
                        P = a + 3,
                        Q = a + 5,
                    };
                }

                CadDimConstraint own = OfEnds(set, r).FirstOrDefault();

                if (own == null)
                {
                    continue;
                }

                bool angle = own.Kind == CadDimKind.Angular;
                CadRef first = own.Refs.First(e => e.Part == CadPart.Start || e.Part == CadPart.End);
                int held = first.Part == CadPart.Start ? arc.P : arc.Q;
                int moving = first.Part == CadPart.Start ? arc.Q : arc.P;

                for (int k = 0; k < 2; k++)
                {
                    problem.W[held + k] = DimensionHeld;
                    problem.W[moving + k] = angle ? 1.0 : DimensionMoving;
                    problem.W[arc.Centre + k] = angle ? DimensionHeld : 1.0;
                }

                problem.W[arc.Centre + 2] = angle ? DimensionHeld * ArcRadius : ArcRadius;

                if (!angle && !own.IsReference && parameter?.Invoke(own.Name) is double value)
                {
                    PlaceEnd(problem, arc, held, moving, own.Kind, Math.Abs(value));
                }
            }
        }

        // Starts a distance between the ends of an arc segment at its answer, which steps find slowly or not at all where it
        // is a half circle: the end that moves where the distance puts it, the arc at its radius on the side its centre was,
        // or half the chord where that reaches no further.
        private static void PlaceEnd(Problem problem, ArcVars arc, int held, int moving, CadDimKind kind, double value)
        {
            List<double> x = problem.X;
            double dx = x[moving] - x[held];
            double dy = x[moving + 1] - x[held + 1];
            double now =
                kind == CadDimKind.Horizontal ? Math.Abs(dx)
                : kind == CadDimKind.Vertical ? Math.Abs(dy)
                : Math.Sqrt(dx * dx + dy * dy);

            if (Math.Abs(now - value) <= 1E-9 || now <= 1E-9)
            {
                return;
            }

            if (kind == CadDimKind.Horizontal)
            {
                x[moving] = x[held] + Math.Sign(dx) * value;
            }
            else if (kind == CadDimKind.Vertical)
            {
                x[moving + 1] = x[held + 1] + Math.Sign(dy) * value;
            }
            else
            {
                x[moving] = x[held] + dx / now * value;
                x[moving + 1] = x[held + 1] + dy / now * value;
            }

            double cx = x[moving] - x[held];
            double cy = x[moving + 1] - x[held + 1];
            double chord = Math.Sqrt(cx * cx + cy * cy);

            if (!(chord > 1E-9))
            {
                return;
            }

            // The side of the old chord the centre was on.
            double side = dx * (x[arc.Centre + 1] - x[held + 1]) - dy * (x[arc.Centre] - x[held]) >= 0.0 ? 1.0 : -1.0;
            double radius = Math.Max(x[arc.Centre + 2], chord / 2.0);
            double out1 = side * Math.Sqrt(Math.Max(0.0, radius * radius - chord * chord / 4.0)) / chord;
            x[arc.Centre] = x[held] + cx / 2.0 - out1 * cy;
            x[arc.Centre + 1] = x[held + 1] + cy / 2.0 + out1 * cx;
            x[arc.Centre + 2] = radius;
        }

        // A line keeps its direction and length together, or its length alone.
        private static void KeepSegment(Problem problem, int p, int q, bool rigid, bool size)
        {
            if (rigid && size)
            {
                KeepDifference(problem, p, q);
                return;
            }

            if (!size)
            {
                // What takes its size from another still runs the way it ran.
                if (rigid)
                {
                    KeepDirection(problem, p, q);
                }

                return;
            }

            double length = Math.Sqrt(Sq(problem.X[q] - problem.X[p]) + Sq(problem.X[q + 1] - problem.X[p + 1]));
            AddRow(problem, new[] { p, p + 1, q, q + 1 }, v =>
                Math.Sqrt(Sq(v[q] - v[p]) + Sq(v[q + 1] - v[p + 1])) - length
            );
        }

        private static void KeepDifference(Problem problem, int p, int q)
        {
            for (int k = 0; k < 2; k++)
            {
                int i = p + k;
                int j = q + k;
                double apart = problem.X[j] - problem.X[i];
                AddRow(problem, new[] { i, j }, v => v[j] - v[i] - apart);
            }
        }

        private static void KeepNumber(Problem problem, int i)
        {
            double was = problem.X[i];
            AddRow(problem, new[] { i }, v => v[i] - was);
        }

        // Each end of an arc segment stays in the direction it had from the centre.
        private static void KeepAngles(Problem problem, ArcVars arc)
        {
            int c = arc.Centre;

            foreach (int p in new[] { arc.P, arc.Q })
            {
                double dx = problem.X[p] - problem.X[c];
                double dy = problem.X[p + 1] - problem.X[c + 1];
                double length = Math.Sqrt(dx * dx + dy * dy);

                if (!(length > 0.0))
                {
                    continue;
                }

                double ux = dx / length;
                double uy = dy / length;
                int end = p;
                AddRow(problem, new[] { c, c + 1, end, end + 1 }, v =>
                    ux * (v[end + 1] - v[c + 1]) - uy * (v[end] - v[c])
                );
            }
        }

        private static void AddRound(Problem problem, int c, int e)
        {
            problem.Rows.Add(
                new Row
                {
                    Vars = new[] { c, c + 1, c + 2, e, e + 1 },
                    F = v =>
                        Math.Sqrt((v[e] - v[c]) * (v[e] - v[c]) + (v[e + 1] - v[c + 1]) * (v[e + 1] - v[c + 1]))
                        - v[c + 2],
                }
            );
        }

        // A point on an ellipse, its numbers from c: the centre, the end of the major axis and the ratio; measured as a length.
        private static void AddOnEllipse(Problem problem, int c, int e) =>
            AddRow(problem, new[] { c, c + 1, c + 2, c + 3, c + 4, e, e + 1 }, v =>
            {
                double ux = v[c + 2] - v[c];
                double uy = v[c + 3] - v[c + 1];
                double major = Math.Sqrt(ux * ux + uy * uy);
                double x = v[e] - v[c];
                double y = v[e + 1] - v[c + 1];
                double along = (x * ux + y * uy) / (major * major);
                double across = (ux * y - uy * x) / (major * major * v[c + 4]);
                return (Math.Sqrt(along * along + across * across) - 1.0) * major * v[c + 4];
            });

        // Keeps the eccentric angle of an end of an elliptical arc, measured as a length along it. With the row that holds the
        // end on the ellipse it fixes the end; its offset from the centre kept would say the same once more, and a solve from
        // rows that say a thing twice can end at the mirrored end.
        private static void KeepParameter(Problem problem, int c, int e)
        {
            double Angle(double[] v)
            {
                double ux = v[c + 2] - v[c];
                double uy = v[c + 3] - v[c + 1];
                double x = v[e] - v[c];
                double y = v[e + 1] - v[c + 1];
                return Math.Atan2((ux * y - uy * x) / v[c + 4], x * ux + y * uy);
            }

            double[] start = problem.X.ToArray();
            double was = Angle(start);
            double size = Math.Sqrt(Sq(start[c + 2] - start[c]) + Sq(start[c + 3] - start[c + 1])) * start[c + 4];
            AddRow(problem, new[] { c, c + 1, c + 2, c + 3, c + 4, e, e + 1 }, v =>
                Math.IEEERemainder(Angle(v) - was, 2.0 * Math.PI) * size
            );
        }

        #region Resolving a reference

        private static bool TryPoint(Problem problem, CadRef r, out Pt point)
        {
            point = default;

            if (!problem.At.TryGetValue(r.Handle, out int a))
            {
                return false;
            }

            CadShape shape = problem.Shapes[r.Handle];

            switch (shape.Kind)
            {
                case CadShapeKind.Line:
                    switch (r.Part)
                    {
                        case CadPart.Start:
                            point = new Pt { A = a, B = -1 };
                            return true;
                        case CadPart.End:
                            point = new Pt { A = a + 2, B = -1 };
                            return true;
                        case CadPart.Mid:
                            point = new Pt { A = a, B = a + 2 };
                            return true;
                    }

                    return false;
                case CadShapeKind.Circle:
                    point = new Pt { A = a, B = -1 };
                    return r.Part == CadPart.Center;
                case CadShapeKind.Arc:
                    switch (r.Part)
                    {
                        case CadPart.Center:
                            point = new Pt { A = a, B = -1 };
                            return true;
                        case CadPart.Start:
                            point = new Pt { A = a + 3, B = -1 };
                            return true;
                        case CadPart.End:
                            point = new Pt { A = a + 5, B = -1 };
                            return true;
                    }

                    return false;
                case CadShapeKind.Polyline:
                    if (r.Segment < 0 || r.Segment >= shape.Segments)
                    {
                        return false;
                    }

                    int first = a + 2 * r.Segment;
                    int second = a + 2 * ((r.Segment + 1) % shape.Vertices);

                    switch (r.Part)
                    {
                        case CadPart.Center when problem.Arcs.TryGetValue(ArcKey(r), out ArcVars arc):
                            point = new Pt { A = arc.Centre, B = -1 };
                            return true;
                        case CadPart.Start:
                            point = new Pt { A = first, B = -1 };
                            return true;
                        case CadPart.End:
                            point = new Pt { A = second, B = -1 };
                            return true;
                        case CadPart.Mid:
                            point = new Pt { A = first, B = second };
                            return true;
                    }

                    return false;
                case CadShapeKind.Ellipse:
                    bool arced = shape.Values.Length > 5;
                    point = new Pt
                    {
                        A =
                            r.Part == CadPart.Start ? a + 5
                            : r.Part == CadPart.End ? a + 7
                            : a,
                        B = -1,
                    };
                    return r.Part == CadPart.Center || (arced && (r.Part == CadPart.Start || r.Part == CadPart.End));
                case CadShapeKind.Text:
                    point = new Pt { A = a, B = -1 };
                    return r.Part == CadPart.Start;
                case CadShapeKind.Spline:
                    if (shape.Values.Length < 4)
                    {
                        return false;
                    }

                    switch (r.Part)
                    {
                        case CadPart.Start:
                            point = new Pt { A = a, B = -1 };
                            return true;
                        case CadPart.End:
                            point = new Pt { A = a + shape.Values.Length - 2, B = -1 };
                            return true;
                    }

                    return false;
            }

            return false;
        }

        /// <summary>
        /// Turns the second line of an angle's constraint, a line or the segment of a polyline, to meet the angle, its length
        /// kept, where no other constraint is tied to it: AutoCAD 2021 keeps the first picked line as it is. It turns about the
        /// point where the two cross where that is under 1000 from the origin (of lines from (0, 0) to (100, 0) and to
        /// (70, 70), ang1 = 30 moves the end of the second to (85.73, 49.50)), and about the second's own start where it is
        /// farther, whether or not they touch (of lines from (3010, 0) to (3100, 0) and from (3020, 20) to (3070, 70), the
        /// second keeps (3020, 20) and ends at (3081.23, 55.35)). Parallel lines cross nowhere and are left to the solve.
        /// Where a fix constraint holds one point of the second line and nothing
        /// else does, it turns about that point. Where fix constraints hold the whole second line, or both its ends, and nothing
        /// is tied to the first, the first turns about its own start: from (10, 0) to (100, 0) against a held line at 45 degrees,
        /// ang1 = 30 moves its end to (96.93, 23.29).
        /// </summary>
        private static void TurnLoneAngle(Problem problem, CadConstraintSet set, CadDimConstraint angle, double degrees)
        {
            CadRef first = angle.Refs[0];
            CadRef second = angle.Refs[1];

            if (Of(first, second.Handle) || !TrySeg(problem, first, out Seg a) || !TrySeg(problem, second, out Seg b))
            {
                return;
            }

            // Which line turns: the second, unless something is tied to it that fix constraints alone do not explain.
            Pt? pivot = null;
            bool turnFirst = false;
            List<string> chain = null;

            // A line with others tied to it end to end, and nothing else holding any of them, turns with them as a lone one does.
            List<string> carried = null;
            bool lone =
                IsLone(problem, set, angle, second.Handle)
                || (carried = Carried(problem, set, angle, first.Handle, second.Handle)) != null;

            if (!lone)
            {
                List<CadGeoConstraint> held = set.Geometric.Where(c => c.Refs.Any(r => Of(r, second.Handle))).ToList();

                if (
                    held.Count == 0
                    || held.Any(c => c.Kind != CadGeoKind.Fix || c.Refs[0].Segment != second.Segment)
                    || set.Dimensional.Any(c => c != angle && !c.IsReference && c.Refs.Any(r => Of(r, second.Handle)))
                )
                {
                    return;
                }

                if (held.Count == 1 && held[0].Refs[0].IsPoint)
                {
                    if (
                        problem.Shapes[second.Handle].Kind != CadShapeKind.Line
                        || !TryPoint(problem, held[0].Refs[0], out Pt point)
                    )
                    {
                        return;
                    }

                    pivot = point;
                }
                else if (
                    (held.Count == 1 || BothEnds(held))
                    && (chain = Chain(problem, set, angle, first.Handle, second.Handle)) != null
                )
                {
                    turnFirst = true;
                    pivot = a.P;
                }
                else
                {
                    return;
                }
            }

            double[] v = problem.X.ToArray();
            double ux = a.Q.X(v) - a.P.X(v);
            double uy = a.Q.Y(v) - a.P.Y(v);
            double wx = b.Q.X(v) - b.P.X(v);
            double wy = b.Q.Y(v) - b.P.Y(v);
            double cross = ux * wy - uy * wx;

            if (!pivot.HasValue && Math.Abs(cross) <= 1E-9 * Math.Sqrt((ux * ux + uy * uy) * (wx * wx + wy * wy)))
            {
                return;
            }

            double cx;
            double cy;

            if (pivot.HasValue)
            {
                cx = pivot.Value.X(v);
                cy = pivot.Value.Y(v);
            }
            else
            {
                double along = ((b.P.X(v) - a.P.X(v)) * wy - (b.P.Y(v) - a.P.Y(v)) * wx) / cross;
                cx = a.P.X(v) + along * ux;
                cy = a.P.Y(v) + along * uy;
            }

            // How far the second line is from the angle: the first turned by it, against the second.
            double radians = CadDimConstraint.AngleBetween(angle.Direction, degrees) * Math.PI / 180.0;
            double rx = ux * Math.Cos(radians) - uy * Math.Sin(radians);
            double ry = ux * Math.Sin(radians) + uy * Math.Cos(radians);
            double turn = -Math.Atan2(rx * wy - ry * wx, rx * wx + ry * wy);
            Seg turned = turnFirst ? a : b;
            turn = turnFirst ? -turn : turn;

            // AutoCAD 2021 measured, 120 cases: a lone line whose crossing is 999.999 from the origin turns about the crossing,
            // one at 1000 about its own start. An angle already met turns by rounding only and keeps the crossing.
            if (lone && Math.Abs(turn) > 1E-9 && Math.Sqrt(cx * cx + cy * cy) > LoneTurnReach - 1E-6)
            {
                cx = b.P.X(v);
                cy = b.P.Y(v);
            }
            double cos = Math.Cos(turn);
            double sin = Math.Sin(turn);

            // Of a polyline the segment of the angle turns and the other vertices stay; the lines tied to it turn whole.
            var points = new List<int> { turned.P.A, turned.Q.A };

            if (turnFirst)
            {
                points.AddRange(PointsOf(problem, chain.Skip(1)));
            }
            else if (carried != null)
            {
                // The whole chain is turned about the same point, rigidly: each point of each object in it.
                points = carried.SelectMany(h => PointsIn(problem, h)).Distinct().ToList();
            }

            foreach (int at in points)
            {
                double x = v[at] - cx;
                double y = v[at + 1] - cy;
                problem.X[at] = cx + x * cos - y * sin;
                problem.X[at + 1] = cy + x * sin + y * cos;
            }
        }

        // The lines that turn with the first where the second is held: the first and what is tied to it by coincidences, in the
        // order found. Null where the second is one of them, one is no line, or something else holds one: another relation, or a
        // dimension that is an angle or reaches outside them. AutoCAD 2021 turns a chain of coincident lines, and a line with a
        // length, as one about the first line's start.
        private static List<string> Chain(
            Problem problem,
            CadConstraintSet set,
            CadDimConstraint angle,
            string first,
            string second
        )
        {
            var chain = new List<string> { first };

            for (int i = 0; i < chain.Count; i++)
            {
                if (
                    !problem.Shapes.TryGetValue(chain[i], out CadShape shape)
                    || (shape.Kind != CadShapeKind.Line && (i > 0 || shape.Kind != CadShapeKind.Polyline))
                )
                {
                    return null;
                }

                foreach (CadGeoConstraint c in set.Geometric.Where(c => c.Refs.Any(r => Of(r, chain[i]))))
                {
                    if (c.Kind != CadGeoKind.Coincident)
                    {
                        return null;
                    }

                    // What is tied to the first line's start alone stays with that point, which the turn does not move.
                    if (i == 0 && c.Refs.Any(r => Of(r, first) && r.Part == CadPart.Start))
                    {
                        continue;
                    }

                    foreach (CadRef r in c.Refs)
                    {
                        if (Of(r, second))
                        {
                            return null;
                        }

                        if (!chain.Contains(r.Handle, StringComparer.OrdinalIgnoreCase))
                        {
                            chain.Add(r.Handle);
                        }
                    }
                }
            }

            bool other = set.Dimensional.Any(c =>
                c != angle
                && !c.IsReference
                && c.Refs.Any(r => chain.Contains(r.Handle, StringComparer.OrdinalIgnoreCase))
                && (
                    c.Kind == CadDimKind.Angular
                    || !c.Refs.All(r => chain.Contains(r.Handle, StringComparer.OrdinalIgnoreCase))
                )
            );

            return other ? null : chain;
        }

        // Where in the numbers each point of the lines begins.
        // The lines, polylines and arcs tied to the second line of an angle by coincident ends, directly or through others, the
        // second among them; null where nothing is tied, or anything else holds one of them: another constraint, a dimension, or a
        // tie to the first line.
        private static List<string> Carried(
            Problem problem,
            CadConstraintSet set,
            CadDimConstraint angle,
            string first,
            string second
        )
        {
            var chain = new List<string> { second };

            for (int i = 0; i < chain.Count; i++)
            {
                if (
                    !problem.Shapes.TryGetValue(chain[i], out CadShape shape)
                    || (
                        shape.Kind != CadShapeKind.Line
                        && shape.Kind != CadShapeKind.Polyline
                        && shape.Kind != CadShapeKind.Arc
                    )
                    || set.Dimensional.Any(c => c != angle && !c.IsReference && c.Refs.Any(r => Of(r, chain[i])))
                )
                {
                    return null;
                }

                foreach (CadGeoConstraint c in set.Geometric.Where(c => c.Refs.Any(r => Of(r, chain[i]))))
                {
                    if (c.Kind != CadGeoKind.Coincident || c.Refs.Any(r => !r.IsPoint || Of(r, first)))
                    {
                        return null;
                    }

                    foreach (CadRef r in c.Refs)
                    {
                        if (!chain.Contains(r.Handle, StringComparer.OrdinalIgnoreCase))
                        {
                            chain.Add(r.Handle);
                        }
                    }
                }
            }

            return chain.Count > 1 ? chain : null;
        }

        // Where the x of each point of an object stands among the numbers: the ends of a line, the vertices of a polyline, the
        // centre and ends of an arc.
        private static IEnumerable<int> PointsIn(Problem problem, string handle)
        {
            CadShape shape = problem.Shapes[handle];
            int at = problem.At[handle];
            return shape.Kind == CadShapeKind.Arc
                ? new[] { at, at + 3, at + 5 }
                : Enumerable.Range(0, shape.Vertices).Select(i => at + 2 * i);
        }

        private static IEnumerable<int> PointsOf(Problem problem, IEnumerable<string> lines) =>
            lines.SelectMany(h => Enumerable.Range(0, problem.Shapes[h].Vertices).Select(i => problem.At[h] + 2 * i));

        // How far from the origin two lines may cross for a lone one of an angle still to turn about the crossing.
        private const double LoneTurnReach = 1000.0;

        // Whether no constraint but this one is tied to the object, a line or a polyline.
        private static bool IsLone(Problem problem, CadConstraintSet set, CadDimConstraint own, string handle) =>
            problem.Shapes.TryGetValue(handle, out CadShape shape)
            && (shape.Kind == CadShapeKind.Line || shape.Kind == CadShapeKind.Polyline)
            && !set.Geometric.Any(c => c.Refs.Any(r => Of(r, handle)))
            && !set.Dimensional.Any(c => c != own && !c.IsReference && c.Refs.Any(r => Of(r, handle)));

        // Whether no constraint but this one is tied to the object, a line.
        private static bool IsLoneLine(Problem problem, CadConstraintSet set, CadDimConstraint own, string handle) =>
            IsLone(problem, set, own, handle) && problem.Shapes[handle].Kind == CadShapeKind.Line;

        private static bool BothEnds(List<CadGeoConstraint> held) =>
            held.Count == 2
            && held.Any(c => c.Refs[0].Part == CadPart.Start)
            && held.Any(c => c.Refs[0].Part == CadPart.End);

        private static bool Of(CadRef r, string handle) =>
            string.Equals(r.Handle, handle, StringComparison.OrdinalIgnoreCase);

        // An angle of three points that nothing else holds: the line of the end picked second turns about the vertex, keeping
        // its length, as AutoCAD 2021 turns it. The line of the first end stays.
        private static void TurnLoneEnd(Problem problem, CadConstraintSet set, CadDimConstraint angle, double degrees)
        {
            CadRef second = angle.Refs[2];

            if (Of(angle.Refs[0], second.Handle) && Of(angle.Refs[1], second.Handle))
            {
                TurnEndOfPolyline(problem, set, angle, degrees);
                return;
            }

            if (
                Of(angle.Refs[1], second.Handle)
                || !IsLoneLine(problem, set, angle, second.Handle)
                || !TryPoint(problem, angle.Refs[0], out Pt vertex)
                || !TryPoint(problem, angle.Refs[1], out Pt first)
                || !TryPoint(problem, second, out Pt end)
                || !problem.At.TryGetValue(second.Handle, out int at)
            )
            {
                return;
            }

            double[] v = problem.X.ToArray();
            double cx = vertex.X(v);
            double cy = vertex.Y(v);
            double ux = first.X(v) - cx;
            double uy = first.Y(v) - cy;
            double wx = end.X(v) - cx;
            double wy = end.Y(v) - cy;

            if (ux * ux + uy * uy <= 1E-18 || wx * wx + wy * wy <= 1E-18)
            {
                return;
            }

            double turn =
                Math.Atan2(uy, ux)
                + CadDimConstraint.AngleBetween(angle.Direction, degrees) * Math.PI / 180.0
                - Math.Atan2(wy, wx);
            double cos = Math.Cos(turn);
            double sin = Math.Sin(turn);

            for (int i = at; i < at + 4; i += 2)
            {
                double x = v[i] - cx;
                double y = v[i + 1] - cy;
                problem.X[i] = cx + x * cos - y * sin;
                problem.X[i + 1] = cy + x * sin + y * cos;
            }
        }

        // An angle of three points on the segments of one polyline that nothing else holds: AutoCAD 2021 turns the point
        // picked third about the vertex, keeping its distance, and leaves the rest, an arc from the vertex to it with it.
        private static void TurnEndOfPolyline(
            Problem problem,
            CadConstraintSet set,
            CadDimConstraint angle,
            double degrees
        )
        {
            CadRef second = angle.Refs[2];

            if (
                !IsLone(problem, set, angle, second.Handle)
                || !problem.Shapes.TryGetValue(second.Handle, out CadShape shape)
                || shape.Kind != CadShapeKind.Polyline
                || !TryPoint(problem, angle.Refs[0], out Pt vertex)
                || !TryPoint(problem, angle.Refs[1], out Pt first)
                || !TryPoint(problem, second, out Pt end)
                || end.A < 0
                || end.B >= 0
            )
            {
                return;
            }

            double[] v = problem.X.ToArray();
            double cx = vertex.X(v);
            double cy = vertex.Y(v);
            double ux = first.X(v) - cx;
            double uy = first.Y(v) - cy;
            double wx = end.X(v) - cx;
            double wy = end.Y(v) - cy;

            if (ux * ux + uy * uy <= 1E-18 || wx * wx + wy * wy <= 1E-18)
            {
                return;
            }

            double turn =
                Math.Atan2(uy, ux)
                + CadDimConstraint.AngleBetween(angle.Direction, degrees) * Math.PI / 180.0
                - Math.Atan2(wy, wx);
            double cos = Math.Cos(turn);
            double sin = Math.Sin(turn);
            var moved = new List<int> { end.A };

            foreach (KeyValuePair<string, ArcVars> arc in problem.Arcs)
            {
                if (
                    arc.Key.StartsWith(ArcsOf(second.Handle), StringComparison.Ordinal)
                    && (
                        (arc.Value.P == end.A && arc.Value.Q == vertex.A)
                        || (arc.Value.Q == end.A && arc.Value.P == vertex.A)
                    )
                )
                {
                    moved.Add(arc.Value.Centre);
                }
            }

            foreach (int i in moved)
            {
                double x = v[i] - cx;
                double y = v[i + 1] - cy;
                problem.X[i] = cx + x * cos - y * sin;
                problem.X[i + 1] = cy + x * sin + y * cos;
            }
        }

        // An angle of three points over two lines that nothing else holds, one of them just placed by an edit: the other is
        // moved, keeping its length and direction, by the least that gives the angle, as AutoCAD 2021 moves it.
        private static void CarryLoneAngle(
            Problem problem,
            CadConstraintSet set,
            CadDimConstraint angle,
            double degrees,
            ISet<string> placed
        )
        {
            CadRef vertexRef = angle.Refs[0];
            CadRef firstRef = angle.Refs[1];
            CadRef secondRef = angle.Refs[2];
            string free = null;
            string held = null;

            foreach (CadRef r in angle.Refs)
            {
                if (placed.Contains(r.Handle))
                {
                    held = r.Handle;
                }
                else if (free == null || Of(r, free))
                {
                    free = r.Handle;
                }
                else
                {
                    return;
                }
            }

            if (
                free == null
                || held == null
                || angle.Refs.Any(r => !Of(r, free) && !Of(r, held))
                || !IsLoneLine(problem, set, angle, free)
                || !IsLoneLine(problem, set, angle, held)
                || !TryPoint(problem, vertexRef, out Pt vertex)
                || !TryPoint(problem, firstRef, out Pt first)
                || !TryPoint(problem, secondRef, out Pt second)
                || !problem.At.TryGetValue(free, out int at)
            )
            {
                return;
            }

            double[] v = problem.X.ToArray();
            bool hasVertex = Of(vertexRef, free);
            bool hasFirst = Of(firstRef, free);

            // With the vertex, one end moves along; without it, one end moves alone.
            if (hasFirst == Of(secondRef, free))
            {
                return;
            }

            // The end that stays on its side of the angle, and the one whose ray from the vertex is to be met: the end on the
            // moved line without the vertex, else the end that was just placed.
            bool meetFirst = hasVertex ? !hasFirst : hasFirst;
            Pt met = meetFirst ? first : second;
            Pt other = meetFirst ? second : first;
            double between = CadDimConstraint.AngleBetween(angle.Direction, degrees) * Math.PI / 180.0;
            double ox = other.X(v) - vertex.X(v);
            double oy = other.Y(v) - vertex.Y(v);
            double ray = Math.Atan2(oy, ox) + (meetFirst ? -between : between);
            double ux = Math.Cos(ray);
            double uy = Math.Sin(ray);
            double mx = met.X(v) - vertex.X(v);
            double my = met.Y(v) - vertex.Y(v);
            double along = mx * ux + my * uy;

            if (ox * ox + oy * oy <= 1E-18 || along <= 0.0)
            {
                return;
            }

            // The end met moves onto its ray where it goes without the vertex; with the vertex, the vertex moves the other way.
            double dx = along * ux - mx;
            double dy = along * uy - my;

            if (hasVertex)
            {
                dx = -dx;
                dy = -dy;
            }

            for (int i = at; i < at + 4; i += 2)
            {
                problem.X[i] += dx;
                problem.X[i + 1] += dy;
            }
        }

        private static bool TrySeg(Problem problem, CadRef r, out Seg seg)
        {
            seg = default;

            if (r.Part != CadPart.Whole || !problem.At.TryGetValue(r.Handle, out int a))
            {
                return false;
            }

            CadShape shape = problem.Shapes[r.Handle];

            if (
                shape.Kind == CadShapeKind.Line
                || shape.Kind == CadShapeKind.Text
                || shape.Kind == CadShapeKind.Ellipse
            )
            {
                seg = new Seg
                {
                    P = new Pt { A = a, B = -1 },
                    Q = new Pt { A = a + 2, B = -1 },
                };
                return true;
            }

            if (
                shape.Kind == CadShapeKind.Polyline
                && r.Segment >= 0
                && r.Segment < shape.Segments
                && !shape.IsArc(r.Segment)
            )
            {
                int first = a + 2 * r.Segment;
                int second = a + 2 * ((r.Segment + 1) % shape.Vertices);
                seg = new Seg
                {
                    P = new Pt { A = first, B = -1 },
                    Q = new Pt { A = second, B = -1 },
                };
                return true;
            }

            return false;
        }

        private static bool TryRound(Problem problem, CadRef r, out Round round)
        {
            round = default;

            if (r.Part != CadPart.Whole || !problem.At.TryGetValue(r.Handle, out int a))
            {
                return false;
            }

            CadShape shape = problem.Shapes[r.Handle];

            if (shape.Kind == CadShapeKind.Polyline && problem.Arcs.TryGetValue(ArcKey(r), out ArcVars arc))
            {
                round = new Round
                {
                    C = new Pt { A = arc.Centre, B = -1 },
                    R = arc.Centre + 2,
                };
                return true;
            }

            if (shape.Kind != CadShapeKind.Circle && shape.Kind != CadShapeKind.Arc)
            {
                return false;
            }

            round = new Round
            {
                C = new Pt { A = a, B = -1 },
                R = a + 2,
            };
            return true;
        }

        private static bool TryCenter(Problem problem, CadRef r, out Pt center)
        {
            center = default;

            if (r.Part != CadPart.Whole || !problem.At.TryGetValue(r.Handle, out int a))
            {
                return false;
            }

            CadShapeKind kind = problem.Shapes[r.Handle].Kind;

            if (kind == CadShapeKind.Polyline && problem.Arcs.TryGetValue(ArcKey(r), out ArcVars arc))
            {
                center = new Pt { A = arc.Centre, B = -1 };
                return true;
            }

            if (kind != CadShapeKind.Circle && kind != CadShapeKind.Arc && kind != CadShapeKind.Ellipse)
            {
                return false;
            }

            center = new Pt { A = a, B = -1 };
            return true;
        }

        #endregion

        #region Equations

        private static bool Fail(Problem problem, string why)
        {
            problem.Failure = why;
            return false;
        }

        private static int[] VarsOf(params Pt[] points)
        {
            var vars = new List<int>();

            foreach (Pt p in points)
            {
                p.AddVars(vars);
            }

            return vars.ToArray();
        }

        private static int[] VarsOf(Seg a, Seg b)
        {
            var vars = new List<int>();
            a.P.AddVars(vars);
            a.Q.AddVars(vars);
            b.P.AddVars(vars);
            b.Q.AddVars(vars);
            return vars.ToArray();
        }

        private static void AddRow(
            Problem problem,
            int[] vars,
            Func<double[], double> f,
            bool isAngle = false,
            int cuspVars = 0
        ) =>
            problem.Rows.Add(
                new Row
                {
                    Vars = vars,
                    F = f,
                    IsAngle = isAngle,
                    CuspVars = cuspVars,
                }
            );

        private static bool AddGeometric(Problem problem, CadGeoConstraint c)
        {
            List<CadRef> refs = c.Refs;
            string bad = CadTexts.Format("cmd.constraint-solver.a-constraint-is-tied-to-objects", c.Label);

            switch (c.Kind)
            {
                case CadGeoKind.Coincident:
                {
                    if (
                        refs.Count != 2
                        || !TryPoint(problem, refs[0], out Pt p)
                        || !TryPoint(problem, refs[1], out Pt q)
                    )
                    {
                        return Fail(problem, bad);
                    }

                    PointsEqual(problem, p, q);
                    return true;
                }

                case CadGeoKind.PointOnCurve:
                {
                    if (refs.Count != 2 || !TryPoint(problem, refs[0], out Pt p))
                    {
                        return Fail(problem, bad);
                    }

                    if (
                        problem.Shapes.TryGetValue(refs[1].Handle, out CadShape elShape)
                        && elShape.Kind == CadShapeKind.Ellipse
                        && !refs[1].IsPoint
                        && problem.At.TryGetValue(refs[1].Handle, out int ea)
                    )
                    {
                        var vars = new List<int>();
                        p.AddVars(vars);
                        vars.Add(ea);
                        vars.Add(ea + 1);
                        vars.Add(ea + 2);
                        vars.Add(ea + 3);
                        vars.Add(ea + 4);
                        AddRow(problem, vars.ToArray(), v =>
                        {
                            double mx = v[ea + 2] - v[ea];
                            double my = v[ea + 3] - v[ea + 1];
                            double aLen = Math.Sqrt(mx * mx + my * my);
                            double bLen = aLen * v[ea + 4];

                            if (aLen < 1E-12 || bLen < 1E-12)
                            {
                                return 0.0;
                            }

                            double ux = mx / aLen;
                            double uy = my / aLen;
                            double dx = p.X(v) - v[ea];
                            double dy = p.Y(v) - v[ea + 1];
                            double lx = (dx * ux + dy * uy) / aLen;
                            double ly = (-dx * uy + dy * ux) / bLen;
                            return Math.Sqrt(lx * lx + ly * ly) - 1.0;
                        });
                        return true;
                    }

                    if (TrySeg(problem, refs[1], out Seg s))
                    {
                        OnLine(problem, p, s);
                        return true;
                    }

                    if (TryRound(problem, refs[1], out Round r))
                    {
                        int[] vars = VarsOf(p, r.C);
                        var withRadius = new int[vars.Length + 1];
                        Array.Copy(vars, withRadius, vars.Length);
                        withRadius[vars.Length] = r.R;
                        AddRow(
                            problem,
                            withRadius,
                            v => Math.Sqrt(Sq(p.X(v) - r.C.X(v)) + Sq(p.Y(v) - r.C.Y(v))) - v[r.R],
                            cuspVars: vars.Length
                        );
                        return true;
                    }

                    return Fail(problem, bad);
                }

                case CadGeoKind.Collinear:
                {
                    if (refs.Count != 2 || !TrySeg(problem, refs[0], out Seg a) || !TrySeg(problem, refs[1], out Seg b))
                    {
                        return Fail(problem, bad);
                    }

                    OnLine(problem, b.P, a);
                    OnLine(problem, b.Q, a);
                    return true;
                }

                case CadGeoKind.Concentric:
                {
                    if (
                        refs.Count != 2
                        || !TryCenter(problem, refs[0], out Pt ca)
                        || !TryCenter(problem, refs[1], out Pt cb)
                    )
                    {
                        return Fail(problem, bad);
                    }

                    PointsEqual(problem, ca, cb);
                    return true;
                }

                case CadGeoKind.Fix:
                {
                    if (refs.Count != 1 || c.Place == null)
                    {
                        return Fail(problem, bad);
                    }

                    if (refs[0].IsPoint)
                    {
                        if (c.Place.Length < 2 || !TryPoint(problem, refs[0], out Pt p))
                        {
                            return Fail(problem, bad);
                        }

                        double fx = c.Place[0] - problem.ShiftX;
                        double fy = c.Place[1] - problem.ShiftY;
                        AddRow(problem, VarsOf(p), v => p.X(v) - fx);
                        AddRow(problem, VarsOf(p), v => p.Y(v) - fy);
                        return true;
                    }

                    if (
                        problem.At.TryGetValue(refs[0].Handle, out int held)
                        && problem.Shapes[refs[0].Handle].Kind == CadShapeKind.Ellipse
                    )
                    {
                        if (c.Place.Length < 5)
                        {
                            return Fail(problem, bad);
                        }

                        double[] at =
                        {
                            c.Place[0] - problem.ShiftX,
                            c.Place[1] - problem.ShiftY,
                            c.Place[2] - problem.ShiftX,
                            c.Place[3] - problem.ShiftY,
                            c.Place[4],
                        };

                        for (int i = 0; i < at.Length; i++)
                        {
                            int k = held + i;
                            double was = at[i];
                            AddRow(problem, new[] { k }, v => v[k] - was);
                        }

                        return true;
                    }

                    if (TrySeg(problem, refs[0], out Seg s))
                    {
                        if (c.Place.Length < 4)
                        {
                            return Fail(problem, bad);
                        }

                        double px = c.Place[0] - problem.ShiftX;
                        double py = c.Place[1] - problem.ShiftY;
                        double dx = c.Place[2];
                        double dy = c.Place[3];
                        AddRow(problem, VarsOf(s.P), v => dx * (s.P.Y(v) - py) - dy * (s.P.X(v) - px));
                        AddRow(problem, VarsOf(s.Q), v => dx * (s.Q.Y(v) - py) - dy * (s.Q.X(v) - px));
                        return true;
                    }

                    if (TryRound(problem, refs[0], out Round r))
                    {
                        if (c.Place.Length < 3)
                        {
                            return Fail(problem, bad);
                        }

                        double cx = c.Place[0] - problem.ShiftX;
                        double cy = c.Place[1] - problem.ShiftY;
                        double rad = c.Place[2];
                        AddRow(problem, VarsOf(r.C), v => r.C.X(v) - cx);
                        AddRow(problem, VarsOf(r.C), v => r.C.Y(v) - cy);
                        AddRow(problem, new[] { r.R }, v => v[r.R] - rad);
                        return true;
                    }

                    return Fail(problem, bad);
                }

                case CadGeoKind.Parallel:
                case CadGeoKind.Perpendicular:
                {
                    if (refs.Count != 2 || !TrySeg(problem, refs[0], out Seg a) || !TrySeg(problem, refs[1], out Seg b))
                    {
                        return Fail(problem, bad);
                    }

                    bool parallel = c.Kind == CadGeoKind.Parallel;
                    AddRow(problem, VarsOf(a, b), v =>
                    {
                        double ux = a.Q.X(v) - a.P.X(v);
                        double uy = a.Q.Y(v) - a.P.Y(v);
                        double wx = b.Q.X(v) - b.P.X(v);
                        double wy = b.Q.Y(v) - b.P.Y(v);
                        double n = Math.Sqrt((ux * ux + uy * uy) * (wx * wx + wy * wy));

                        if (n < 1E-14)
                        {
                            return 0.0;
                        }

                        return parallel ? (ux * wy - uy * wx) / n : (ux * wx + uy * wy) / n;
                    });
                    return true;
                }

                case CadGeoKind.Horizontal:
                case CadGeoKind.Vertical:
                {
                    bool horizontal = c.Kind == CadGeoKind.Horizontal;

                    if (refs.Count == 1 && TrySeg(problem, refs[0], out Seg s))
                    {
                        AddRow(problem, VarsOf(s.P, s.Q), v => horizontal ? s.Q.Y(v) - s.P.Y(v) : s.Q.X(v) - s.P.X(v));
                        return true;
                    }

                    if (refs.Count == 2 && TryPoint(problem, refs[0], out Pt p) && TryPoint(problem, refs[1], out Pt q))
                    {
                        AddRow(problem, VarsOf(p, q), v => horizontal ? q.Y(v) - p.Y(v) : q.X(v) - p.X(v));
                        return true;
                    }

                    return Fail(problem, bad);
                }

                case CadGeoKind.Tangent:
                    return AddTangent(problem, c, bad);

                case CadGeoKind.Symmetric:
                    return AddSymmetric(problem, c, bad);

                case CadGeoKind.EqualLength:
                {
                    if (refs.Count != 2 || !TrySeg(problem, refs[0], out Seg a) || !TrySeg(problem, refs[1], out Seg b))
                    {
                        return Fail(problem, bad);
                    }

                    AddRow(problem, VarsOf(a, b), v =>
                        Math.Sqrt(Sq(a.Q.X(v) - a.P.X(v)) + Sq(a.Q.Y(v) - a.P.Y(v)))
                        - Math.Sqrt(Sq(b.Q.X(v) - b.P.X(v)) + Sq(b.Q.Y(v) - b.P.Y(v)))
                    );
                    return true;
                }

                case CadGeoKind.EqualRadius:
                {
                    if (
                        refs.Count != 2
                        || !TryRound(problem, refs[0], out Round a)
                        || !TryRound(problem, refs[1], out Round b)
                    )
                    {
                        return Fail(problem, bad);
                    }

                    AddRow(problem, new[] { a.R, b.R }, v => v[a.R] - v[b.R]);
                    return true;
                }

                case CadGeoKind.Smooth:
                    return AddSmooth(problem, c, bad);
            }

            return Fail(problem, bad);
        }

        private static double Sq(double d) => d * d;

        private static void PointsEqual(Problem problem, Pt p, Pt q)
        {
            AddRow(problem, VarsOf(p, q), v => p.X(v) - q.X(v));
            AddRow(problem, VarsOf(p, q), v => p.Y(v) - q.Y(v));
        }

        private static void OnLine(Problem problem, Pt p, Seg s) => AddRow(problem, VarsOf(new[] { p, s.P, s.Q }), v =>
            {
                double dx = s.Q.X(v) - s.P.X(v);
                double dy = s.Q.Y(v) - s.P.Y(v);
                double n = Math.Sqrt(dx * dx + dy * dy);
                return n < 1E-14 ? 0.0 : (dx * (p.Y(v) - s.P.Y(v)) - dy * (p.X(v) - s.P.X(v))) / n;
            });

        private static bool AddTangent(Problem problem, CadGeoConstraint c, string bad)
        {
            if (c.Refs.Count != 2)
            {
                return Fail(problem, bad);
            }

            for (int k = 0; k < 2; k++)
            {
                if (
                    problem.Shapes.TryGetValue(c.Refs[k].Handle, out CadShape shape)
                    && shape.Kind == CadShapeKind.Ellipse
                )
                {
                    return AddEllipseTangent(problem, c, k, bad);
                }
            }

            bool firstLine = TrySeg(problem, c.Refs[0], out Seg line);
            Round round;

            if (firstLine || TrySeg(problem, c.Refs[1], out line))
            {
                CadRef other = firstLine ? c.Refs[1] : c.Refs[0];

                if (!TryRound(problem, other, out round))
                {
                    return Fail(problem, bad);
                }

                int side = c.Side >= 0 ? 1 : -1;
                Seg l = line;
                Round r = round;

                AddRow(problem, new[] { l.P.A, l.P.A + 1, l.Q.A, l.Q.A + 1, r.C.A, r.C.A + 1, r.R }, v =>
                {
                    double dx = l.Q.X(v) - l.P.X(v);
                    double dy = l.Q.Y(v) - l.P.Y(v);
                    double n = Math.Sqrt(dx * dx + dy * dy);

                    if (n < 1E-14)
                    {
                        return 0.0;
                    }

                    double across = (dx * (r.C.Y(v) - l.P.Y(v)) - dy * (r.C.X(v) - l.P.X(v))) / n;
                    return side * across - v[r.R];
                });
                return true;
            }

            if (!TryRound(problem, c.Refs[0], out Round a) || !TryRound(problem, c.Refs[1], out Round b))
            {
                return Fail(problem, bad);
            }

            int kind = c.Side == 0 ? 1 : c.Side;
            AddRow(
                problem,
                new[] { a.C.A, a.C.A + 1, b.C.A, b.C.A + 1, a.R, b.R },
                v =>
                {
                    double dist = Math.Sqrt(Sq(a.C.X(v) - b.C.X(v)) + Sq(a.C.Y(v) - b.C.Y(v)));
                    double wanted = kind == 1 ? v[a.R] + v[b.R] : Math.Abs(v[a.R] - v[b.R]);
                    return dist - wanted;
                },
                cuspVars: 4
            );
            return true;
        }

        // A line, circle or arc touching an ellipse, the one at the place given among the two: a line stands off the centre by
        // as far as the ellipse reaches the line's way, a circle's centre off the ellipse by its radius.
        private static bool AddEllipseTangent(Problem problem, CadGeoConstraint c, int place, string bad)
        {
            CadRef other = c.Refs[1 - place];

            if (
                c.Refs[place].Part != CadPart.Whole
                || !problem.At.TryGetValue(c.Refs[place].Handle, out int e)
                || problem.Shapes.TryGetValue(other.Handle, out CadShape its) && its.Kind == CadShapeKind.Ellipse
            )
            {
                return Fail(problem, bad);
            }

            int side = c.Side >= 0 ? 1 : -1;
            int[] ellipse = { e, e + 1, e + 2, e + 3, e + 4 };

            if (TrySeg(problem, other, out Seg l))
            {
                AddRow(problem, new[] { l.P.A, l.P.A + 1, l.Q.A, l.Q.A + 1 }.Concat(ellipse).ToArray(), v =>
                {
                    double dx = l.Q.X(v) - l.P.X(v);
                    double dy = l.Q.Y(v) - l.P.Y(v);
                    double n = Math.Sqrt(dx * dx + dy * dy);

                    if (n < 1E-14)
                    {
                        return 0.0;
                    }

                    double across = (dx * (v[e + 1] - l.P.Y(v)) - dy * (v[e] - l.P.X(v))) / n;
                    double reach = EllipseReach(v[e + 2] - v[e], v[e + 3] - v[e + 1], v[e + 4], -dy / n, dx / n);
                    return side * across - reach;
                });
                return true;
            }

            if (!TryRound(problem, other, out Round r))
            {
                return Fail(problem, bad);
            }

            AddRow(problem, new[] { r.C.A, r.C.A + 1, r.R }.Concat(ellipse).ToArray(), v =>
                side
                    * EllipseDistance(
                        v[e],
                        v[e + 1],
                        v[e + 2] - v[e],
                        v[e + 3] - v[e + 1],
                        v[e + 4],
                        r.C.X(v),
                        r.C.Y(v),
                        out _,
                        out _
                    )
                - v[r.R]
            );
            return true;
        }

        /// <summary>How far an ellipse, its long half axis (mx, my) and its ratio given, reaches from its centre the way of a unit vector.</summary>
        internal static double EllipseReach(double mx, double my, double ratio, double nx, double ny) =>
            Math.Sqrt(Sq(mx * nx + my * ny) + Sq(ratio * (mx * ny - my * nx)));

        /// <summary>
        /// How far a point stands from an ellipse, above nought outside it and below inside, and the way out of the ellipse at
        /// the point of it nearest, found by halving the quarter it lies in.
        /// </summary>
        internal static double EllipseDistance(
            double cx,
            double cy,
            double mx,
            double my,
            double ratio,
            double px,
            double py,
            out double outX,
            out double outY
        )
        {
            double a = Math.Sqrt(mx * mx + my * my);
            double b = a * Math.Abs(ratio);
            outX = 1.0;
            outY = 0.0;

            if (!(a > 0.0) || !(b > 0.0))
            {
                return Math.Sqrt(Sq(px - cx) + Sq(py - cy));
            }

            double ux = mx / a;
            double uy = my / a;
            double u = (px - cx) * ux + (py - cy) * uy;
            double w = (py - cy) * ux - (px - cx) * uy;
            double low = 0.0;
            double high = Math.PI / 2.0;

            for (int i = 0; i < 60; i++)
            {
                double t = (low + high) / 2.0;
                double cos = Math.Cos(t);
                double sin = Math.Sin(t);

                if ((a * a - b * b) * sin * cos - Math.Abs(u) * a * sin + Math.Abs(w) * b * cos > 0.0)
                {
                    low = t;
                }
                else
                {
                    high = t;
                }
            }

            double qu = (u < 0.0 ? -a : a) * Math.Cos(low);
            double qw = (w < 0.0 ? -b : b) * Math.Sin(low);
            double nu = qu / (a * a);
            double nw = qw / (b * b);
            double length = Math.Sqrt(nu * nu + nw * nw);
            nu /= length;
            nw /= length;
            outX = nu * ux - nw * uy;
            outY = nu * uy + nw * ux;
            return (u - qu) * nu + (w - qw) * nw;
        }

        private static bool AddSymmetric(Problem problem, CadGeoConstraint c, string bad)
        {
            if (c.Refs.Count != 3 || !TrySeg(problem, c.Refs[2], out Seg axis))
            {
                return Fail(problem, bad);
            }

            if (TryPoint(problem, c.Refs[0], out Pt p) && TryPoint(problem, c.Refs[1], out Pt q))
            {
                Mirror(problem, p, q, axis);
                return true;
            }

            if (TrySeg(problem, c.Refs[0], out Seg a) && TrySeg(problem, c.Refs[1], out Seg b))
            {
                MirrorLine(problem, a, b, axis);
                return true;
            }

            if (TryRound(problem, c.Refs[0], out Round m) && TryRound(problem, c.Refs[1], out Round n))
            {
                Mirror(problem, m.C, n.C, axis);
                AddRow(problem, new[] { m.R, n.R }, v => v[m.R] - v[n.R]);
                return true;
            }

            return Fail(problem, bad);
        }

        private static void Mirror(Problem problem, Pt p, Pt q, Seg axis)
        {
            int[] vars = VarsOf(new[] { p, q, axis.P, axis.Q });

            // The middle of the two lies on the axis, and the way from one to the other is square to it.
            AddRow(problem, vars, v =>
            {
                double dx = axis.Q.X(v) - axis.P.X(v);
                double dy = axis.Q.Y(v) - axis.P.Y(v);
                double len = Math.Sqrt(dx * dx + dy * dy);

                if (len < 1E-14)
                {
                    return 0.0;
                }

                double mx = (p.X(v) + q.X(v)) / 2.0 - axis.P.X(v);
                double my = (p.Y(v) + q.Y(v)) / 2.0 - axis.P.Y(v);
                return (dx * my - dy * mx) / len;
            });
            AddRow(problem, vars, v =>
            {
                double dx = axis.Q.X(v) - axis.P.X(v);
                double dy = axis.Q.Y(v) - axis.P.Y(v);
                double len = Math.Sqrt(dx * dx + dy * dy);
                return len < 1E-14 ? 0.0 : (dx * (q.X(v) - p.X(v)) + dy * (q.Y(v) - p.Y(v))) / len;
            });
        }

        private struct SmoothEnd
        {
            internal Pt End;
            internal Pt Tan;
            internal Pt Third;
            internal Pt Center;
            internal int RadiusVar;
            internal double CurvFactor;
            internal bool IsArc;
            internal bool IsSpline;
            internal bool Ccw;
            internal bool Leaving;

            internal void Tangent(double[] v, out double tx, out double ty)
            {
                if (IsArc)
                {
                    double rx = End.X(v) - Center.X(v);
                    double ry = End.Y(v) - Center.Y(v);
                    tx = Ccw ? -ry : ry;
                    ty = Ccw ? rx : -rx;
                    return;
                }

                if (Leaving)
                {
                    tx = End.X(v) - Tan.X(v);
                    ty = End.Y(v) - Tan.Y(v);
                }
                else
                {
                    tx = Tan.X(v) - End.X(v);
                    ty = Tan.Y(v) - End.Y(v);
                }
            }

            internal double Curvature(double[] v)
            {
                if (IsArc)
                {
                    double r = v[RadiusVar];
                    return r < 1E-12 ? 0.0 : (Ccw ? 1.0 / r : -1.0 / r);
                }

                if (!IsSpline || CurvFactor <= 0.0)
                {
                    return 0.0;
                }

                Tangent(v, out double tx, out double ty);
                double len = Math.Sqrt(tx * tx + ty * ty);

                if (len < 1E-12)
                {
                    return 0.0;
                }

                double sx = Third.X(v) - Tan.X(v);
                double sy = Third.Y(v) - Tan.Y(v);
                return CurvFactor * (tx * sy - ty * sx) / (len * len * len);
            }

            internal int[] Vars()
            {
                if (IsArc)
                {
                    var list = new List<int>(5) { End.A, End.A + 1, Center.A, Center.A + 1, RadiusVar };
                    return list.ToArray();
                }

                if (IsSpline)
                {
                    return VarsOf(End, Tan, Third);
                }

                return VarsOf(End, Tan);
            }
        }

        private static bool AddSmooth(Problem problem, CadGeoConstraint c, string bad)
        {
            if (
                c.Refs.Count != 2
                || !TrySmoothEnd(problem, c.Refs[0], leaving: true, out SmoothEnd a)
                || !TrySmoothEnd(problem, c.Refs[1], leaving: false, out SmoothEnd b)
            )
            {
                return Fail(problem, bad);
            }

            // G0 position continuity: the two joined endpoints coincide.
            PointsEqual(problem, a.End, b.End);

            var tanVars = new SortedSet<int>();

            foreach (int i in a.Vars())
            {
                tanVars.Add(i);
            }

            foreach (int i in b.Vars())
            {
                tanVars.Add(i);
            }

            int[] allVars = new int[tanVars.Count];
            tanVars.CopyTo(allVars);

            // G1 tangent continuity: leaving unit tangent of curve 1 matches entering unit tangent of curve 2.
            AddRow(problem, allVars, v =>
            {
                a.Tangent(v, out double ux, out double uy);
                b.Tangent(v, out double wx, out double wy);
                double n = Math.Sqrt((ux * ux + uy * uy) * (wx * wx + wy * wy));
                return n < 1E-14 ? 0.0 : (ux * wy - uy * wx) / n;
            });

            // G2 curvature continuity: signed curvatures match at the join (AcG2SmoothConstraint).
            AddRow(problem, allVars, v => a.Curvature(v) - b.Curvature(v));
            return true;
        }

        private static bool TrySmoothEnd(Problem problem, CadRef r, bool leaving, out SmoothEnd end)
        {
            end = default;
            end.Leaving = leaving;

            if (!problem.At.TryGetValue(r.Handle, out int a) || !TryPoint(problem, r, out Pt pt))
            {
                return false;
            }

            end.End = pt;
            CadShape shape = problem.Shapes[r.Handle];

            switch (shape.Kind)
            {
                case CadShapeKind.Spline:
                    if (shape.Values.Length < 6)
                    {
                        return false;
                    }

                    end.IsSpline = true;

                    if (r.Part == CadPart.Start)
                    {
                        end.Tan = new Pt { A = a + 2, B = -1 };
                        end.Third = new Pt { A = a + 4, B = -1 };
                        end.CurvFactor = shape.StartCurvatureFactor;
                        return true;
                    }

                    if (r.Part == CadPart.End)
                    {
                        end.Tan = new Pt { A = a + shape.Values.Length - 4, B = -1 };
                        end.Third = new Pt { A = a + shape.Values.Length - 6, B = -1 };
                        end.CurvFactor = shape.EndCurvatureFactor;
                        return true;
                    }

                    return false;
                case CadShapeKind.Arc:
                    if (r.Part != CadPart.Start && r.Part != CadPart.End)
                    {
                        return false;
                    }

                    end.IsArc = true;
                    end.Center = new Pt { A = a, B = -1 };
                    end.RadiusVar = a + 2;
                    // Arc runs CCW from Start to End: leaving End or entering Start travels CCW (+1/R).
                    end.Ccw = (leaving && r.Part == CadPart.End) || (!leaving && r.Part == CadPart.Start);
                    return true;
                case CadShapeKind.Line:
                    if (r.Part == CadPart.Start)
                    {
                        end.Tan = new Pt { A = a + 2, B = -1 };
                        return true;
                    }

                    if (r.Part == CadPart.End)
                    {
                        end.Tan = new Pt { A = a, B = -1 };
                        return true;
                    }

                    return false;
                case CadShapeKind.Polyline:
                    if (r.Segment < 0 || r.Segment >= shape.Segments)
                    {
                        return false;
                    }

                    int first = a + 2 * r.Segment;
                    int second = a + 2 * ((r.Segment + 1) % shape.Vertices);

                    if (r.Part == CadPart.Start)
                    {
                        end.Tan = new Pt { A = second, B = -1 };
                        return true;
                    }

                    if (r.Part == CadPart.End)
                    {
                        end.Tan = new Pt { A = first, B = -1 };
                        return true;
                    }

                    return false;
                default:
                    return false;
            }
        }

        private static void MirrorLine(Problem problem, Seg a, Seg b, Seg axis)
        {
            // Symmetry between two lines is symmetry of the infinite lines (2 equations), not of each endpoint pair:
            // both endpoints of b lie on the reflection of the infinite line of a across axis.
            AddRow(problem, VarsOf(new[] { a.P, a.Q, b.P, axis.P, axis.Q }), v =>
                DistanceToReflectedLine(v, a, axis, b.P)
            );
            AddRow(problem, VarsOf(new[] { a.P, a.Q, b.Q, axis.P, axis.Q }), v =>
                DistanceToReflectedLine(v, a, axis, b.Q)
            );
        }

        private static double DistanceToReflectedLine(double[] v, Seg a, Seg axis, Pt point)
        {
            double ax = axis.Q.X(v) - axis.P.X(v);
            double ay = axis.Q.Y(v) - axis.P.Y(v);
            double aLen2 = ax * ax + ay * ay;

            if (aLen2 < 1E-28)
            {
                return 0.0;
            }

            double ox = axis.P.X(v);
            double oy = axis.P.Y(v);
            ReflectPoint(a.P.X(v), a.P.Y(v), ox, oy, ax, ay, aLen2, out double rx1, out double ry1);
            ReflectPoint(a.Q.X(v), a.Q.Y(v), ox, oy, ax, ay, aLen2, out double rx2, out double ry2);

            double dx = rx2 - rx1;
            double dy = ry2 - ry1;
            double len = Math.Sqrt(dx * dx + dy * dy);
            return len < 1E-14 ? 0.0 : (dx * (point.Y(v) - ry1) - dy * (point.X(v) - rx1)) / len;
        }

        private static void ReflectPoint(
            double x,
            double y,
            double ox,
            double oy,
            double ax,
            double ay,
            double aLen2,
            out double rx,
            out double ry
        )
        {
            double scale = 2.0 * (ax * (y - oy) - ay * (x - ox)) / aLen2;
            rx = x + scale * ay;
            ry = y - scale * ax;
        }

        private static bool AddDimensional(Problem problem, CadDimConstraint c, double target)
        {
            string bad = CadTexts.Format("cmd.constraint-solver.a-dimensional-constraint-is-tied-to", c.Kind);
            List<CadRef> refs = c.Refs;

            switch (c.Kind)
            {
                case CadDimKind.Horizontal:
                case CadDimKind.Vertical:
                case CadDimKind.Aligned:
                {
                    if (refs.Count != 2)
                    {
                        return Fail(problem, bad);
                    }

                    int sign = c.Direction >= 0 ? 1 : -1;

                    if (
                        c.Kind == CadDimKind.Aligned
                        && TryPoint(problem, refs[0], out Pt pt)
                        && TrySeg(problem, refs[1], out Seg seg)
                    )
                    {
                        AddRow(problem, VarsOf(new[] { pt, seg.P, seg.Q }), v =>
                        {
                            double dx = seg.Q.X(v) - seg.P.X(v);
                            double dy = seg.Q.Y(v) - seg.P.Y(v);
                            double len = Math.Sqrt(dx * dx + dy * dy);
                            return len < 1E-14
                                ? Math.Sqrt(Sq(pt.X(v) - seg.P.X(v)) + Sq(pt.Y(v) - seg.P.Y(v))) - target
                                : sign * ((dx * (pt.Y(v) - seg.P.Y(v)) - dy * (pt.X(v) - seg.P.X(v))) / len) - target;
                        });
                        return true;
                    }

                    if (
                        c.Kind == CadDimKind.Aligned
                        && TrySeg(problem, refs[0], out Seg lineA)
                        && TrySeg(problem, refs[1], out Seg lineB)
                    )
                    {
                        int[] vars = VarsOf(lineA, lineB);
                        // Parallel condition between the two lines.
                        AddRow(problem, vars, v =>
                        {
                            double ux = lineA.Q.X(v) - lineA.P.X(v);
                            double uy = lineA.Q.Y(v) - lineA.P.Y(v);
                            double wx = lineB.Q.X(v) - lineB.P.X(v);
                            double wy = lineB.Q.Y(v) - lineB.P.Y(v);
                            double n = Math.Sqrt((ux * ux + uy * uy) * (wx * wx + wy * wy));
                            return n < 1E-14 ? 0.0 : (ux * wy - uy * wx) / n;
                        });
                        // Signed perpendicular distance from line B's start point to line A.
                        AddRow(problem, vars, v =>
                        {
                            double ux = lineA.Q.X(v) - lineA.P.X(v);
                            double uy = lineA.Q.Y(v) - lineA.P.Y(v);
                            double uLen = Math.Sqrt(ux * ux + uy * uy);

                            if (uLen < 1E-14)
                            {
                                return 0.0;
                            }

                            double signed =
                                (ux * (lineB.P.Y(v) - lineA.P.Y(v)) - uy * (lineB.P.X(v) - lineA.P.X(v))) / uLen;
                            return sign * signed - target;
                        });
                        return true;
                    }

                    if (!TryPoint(problem, refs[0], out Pt p) || !TryPoint(problem, refs[1], out Pt q))
                    {
                        return Fail(problem, bad);
                    }

                    // AutoCAD 2021 takes -5 for a distance between two points: 5 long to the side it was, d1=-5.
                    CadDimKind kind = c.Kind;
                    double length = Math.Abs(target);

                    if (
                        length == 0.0
                        && string.Equals(refs[0].Handle, refs[1].Handle, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        problem.Collapsed.Add(refs[0].Handle);
                    }

                    // A line that is a point has no direction of its own: given a length again, AutoCAD 2021 lays it along X.
                    if (
                        kind == CadDimKind.Aligned
                        && length > 0.0
                        && p.B < 0
                        && q.B < 0
                        && string.Equals(refs[0].Handle, refs[1].Handle, StringComparison.OrdinalIgnoreCase)
                        && Math.Abs(problem.X[q.A] - problem.X[p.A]) + Math.Abs(problem.X[q.A + 1] - problem.X[p.A + 1])
                            < 1E-7
                    )
                    {
                        problem.X[q.A] = problem.X[p.A] + length;
                    }

                    AddRow(problem, VarsOf(p, q), v =>
                    {
                        switch (kind)
                        {
                            case CadDimKind.Horizontal:
                                return sign * (q.X(v) - p.X(v)) - length;
                            case CadDimKind.Vertical:
                                return sign * (q.Y(v) - p.Y(v)) - length;
                            default:
                                return Math.Sqrt(Sq(q.X(v) - p.X(v)) + Sq(q.Y(v) - p.Y(v))) - length;
                        }
                    });
                    return true;
                }

                case CadDimKind.Angular:
                {
                    double radians = CadDimConstraint.AngleBetween(c.Direction, target) * Math.PI / 180.0;
                    double cosTarget = Math.Cos(radians);
                    double sinTarget = Math.Sin(radians);

                    if (
                        refs.Count == 3
                        && TryPoint(problem, refs[0], out Pt vtx)
                        && TryPoint(problem, refs[1], out Pt p1)
                        && TryPoint(problem, refs[2], out Pt p2)
                    )
                    {
                        AddRow(
                            problem,
                            VarsOf(vtx, p1, p2),
                            v =>
                            {
                                double ux = p1.X(v) - vtx.X(v);
                                double uy = p1.Y(v) - vtx.Y(v);
                                double wx = p2.X(v) - vtx.X(v);
                                double wy = p2.Y(v) - vtx.Y(v);
                                double uLen = Math.Sqrt(ux * ux + uy * uy);
                                double wLen = Math.Sqrt(wx * wx + wy * wy);

                                if (uLen < 1E-14 || wLen < 1E-14)
                                {
                                    return 0.0;
                                }

                                double rx = (ux * cosTarget - uy * sinTarget) / uLen;
                                double ry = (ux * sinTarget + uy * cosTarget) / uLen;
                                double qx = wx / wLen;
                                double qy = wy / wLen;
                                return Math.Atan2(rx * qy - ry * qx, rx * qx + ry * qy);
                            },
                            isAngle: true
                        );
                        return true;
                    }

                    if (refs.Count != 2 || !TrySeg(problem, refs[0], out Seg a) || !TrySeg(problem, refs[1], out Seg b))
                    {
                        return Fail(problem, bad);
                    }

                    AddRow(
                        problem,
                        VarsOf(a, b),
                        v =>
                        {
                            double ux = a.Q.X(v) - a.P.X(v);
                            double uy = a.Q.Y(v) - a.P.Y(v);
                            double wx = b.Q.X(v) - b.P.X(v);
                            double wy = b.Q.Y(v) - b.P.Y(v);
                            double uLen = Math.Sqrt(ux * ux + uy * uy);
                            double wLen = Math.Sqrt(wx * wx + wy * wy);

                            if (uLen < 1E-14 || wLen < 1E-14)
                            {
                                return 0.0;
                            }

                            double rx = (ux * cosTarget - uy * sinTarget) / uLen;
                            double ry = (ux * sinTarget + uy * cosTarget) / uLen;
                            double qx = wx / wLen;
                            double qy = wy / wLen;
                            double cross = rx * qy - ry * qx;
                            double dot = rx * qx + ry * qy;
                            return Math.Atan2(cross, dot);
                        },
                        isAngle: true
                    );
                    return true;
                }

                case CadDimKind.Radius:
                case CadDimKind.Diameter:
                {
                    if (refs.Count != 1 || !TryRound(problem, refs[0], out Round r))
                    {
                        return Fail(problem, bad);
                    }

                    double factor = c.Kind == CadDimKind.Diameter ? 2.0 : 1.0;

                    // AutoCAD 2021 takes -5 for a radius: 5, rad1=-5, as for a distance.
                    double size = Math.Abs(target);
                    AddRow(problem, new[] { r.R }, v => factor * v[r.R] - size);
                    return true;
                }
            }

            return Fail(problem, bad);
        }

        #endregion

        #region Solving

        /// <summary>The groups of unknowns that some equation joins, each in ordinal order of its first unknown.</summary>
        // The figures of a problem in the order of their first numbers, each with its equations and objects gathered in one pass:
        // 200 angles between 400 lines are 200 figures of 8 numbers, and each is solved as if it stood alone.
        private static List<Figure> Figures(Problem problem, int n)
        {
            var parent = new int[n];

            for (int i = 0; i < n; i++)
            {
                parent[i] = i;
            }

            int Find(int i)
            {
                while (parent[i] != i)
                {
                    parent[i] = parent[parent[i]];
                    i = parent[i];
                }

                return i;
            }

            foreach (Row row in problem.Rows)
            {
                for (int k = 1; k < row.Vars.Length; k++)
                {
                    int a = Find(row.Vars[0]);
                    int b = Find(row.Vars[k]);

                    if (a != b)
                    {
                        parent[Math.Max(a, b)] = Math.Min(a, b);
                    }
                }
            }

            var byRoot = new SortedDictionary<int, Figure>();
            var used = new bool[n];

            foreach (Row row in problem.Rows)
            {
                foreach (int v in row.Vars)
                {
                    used[v] = true;
                }
            }

            for (int i = 0; i < n; i++)
            {
                if (!used[i])
                {
                    continue;
                }

                int root = Find(i);

                if (!byRoot.TryGetValue(root, out Figure figure))
                {
                    byRoot[root] = figure = new Figure();
                }

                figure.Vars.Add(i);
            }

            foreach (Row row in problem.Rows)
            {
                byRoot[Find(row.Vars[0])].Rows.Add(row);
            }

            var shapeKeys = new List<string>(problem.Shapes.Keys);
            shapeKeys.Sort(StringComparer.OrdinalIgnoreCase);

            foreach (string key in shapeKeys)
            {
                CadShape shape = problem.Shapes[key];

                if (!problem.At.TryGetValue(key, out int start))
                {
                    continue;
                }

                // An object may stand in two figures: a circle's centre in one, its radius in another.
                var roots = new List<int>();

                for (int i = 0; i < shape.Values.Length; i++)
                {
                    int root = Find(start + i);

                    if (used[start + i] && !roots.Contains(root))
                    {
                        roots.Add(root);
                        byRoot[root].Shapes.Add((shape, start));
                    }
                }
            }

            return new List<Figure>(byRoot.Values);
        }

        private static bool SolveFigure(Figure figure, double[] x, double[] w)
        {
            List<int> vars = figure.Vars;
            List<Row> rows = figure.Rows;
            int m = rows.Count;
            int n = vars.Count;

            if (m == 0)
            {
                return true;
            }

            var local = new Dictionary<int, int>();

            for (int i = 0; i < n; i++)
            {
                local[vars[i]] = i;
            }

            double[] r = Residuals(rows, x);

            // The size of the things the equations tie, counted deterministically for any shape touching this figure.
            double extent = 0.0;
            int counted = figure.Shapes.Count;

            foreach ((CadShape shape, int start) in figure.Shapes)
            {
                extent += SizeOf(shape, x, start);
            }

            double baseReach = Math.Max(1E-6, counted == 0 ? 1.0 : 0.3 * extent / counted);

            // Whether the rows of the sparse Gram-Schmidt filled up at a step of this figure.
            bool filled = false;

            // The meter of a long solve: Esc is heard between the steps and between the pivots of a step.
            CadProgressMeter stop = CadProgressMeter.Current;

            for (int step = 0; step < Steps; step++)
            {
                stop?.ThrowIfCancelled();
                double maxResidual = MaxAbs(r);

                if (maxResidual <= Target)
                {
                    return true;
                }

                double reach = Math.Max(baseReach, maxResidual);
                JacobianRow[] j = Jacobian(rows, r, x, local);

                // The least change of the numbers (by weight) that meets the linearised equations:
                // min ||W^(1/2) dx||_2 s.t. J dx = r, solved via pivoted Gram-Schmidt QR on B = J W^(-1/2)
                // so that large weight ratios never square the condition number or lose precision.
                double[] stepDx = null;
                bool dense = (double)m * m * n <= DenseWork;

                if (m >= SparseFrom && !filled)
                {
                    long budget = dense ? SharedPerEquation * m : SharedWork;
                    stepDx = SolveSharedStep(j, r, w, vars, n, budget, out filled);
                }

                if (m < SparseFrom || filled)
                {
                    if (m < SparseFrom || dense)
                    {
                        stepDx = SolveWeightedStep(Dense(j, n), r, w, vars, m, n);
                    }
                    else
                    {
                        figure.Exact = true;
                        stepDx = SolveEliminationStep(j, r, w, vars, n);
                    }
                }

                if (stepDx == null)
                {
                    return false;
                }

                var next = new double[n];

                for (int k = 0; k < n; k++)
                {
                    next[k] = x[vars[k]] - stepDx[k];
                }

                // A step is kept short of the size of what it moves, so that the objects are brought to the equations by the
                // nearest way and not thrown far where the equations are bent.
                double longest = 0.0;

                for (int k = 0; k < n; k++)
                {
                    longest = Math.Max(longest, Math.Abs(next[k] - x[vars[k]]));
                }

                if (longest > reach)
                {
                    double damp = reach / longest;

                    for (int k = 0; k < n; k++)
                    {
                        next[k] = x[vars[k]] + damp * (next[k] - x[vars[k]]);
                    }
                }

                // Take the whole step, or a half, a quarter ... while the equations do not come nearer.
                double before = MaxAbs(r);
                double scale = 1.0;
                var saved = new double[n];

                for (int k = 0; k < n; k++)
                {
                    saved[k] = x[vars[k]];
                }

                double[] after = null;

                for (int tries = 0; tries < 12; tries++)
                {
                    for (int k = 0; k < n; k++)
                    {
                        x[vars[k]] = saved[k] + scale * (next[k] - saved[k]);
                    }

                    after = Residuals(rows, x);

                    if (MaxAbs(after) < before)
                    {
                        break;
                    }

                    scale /= 2.0;
                }

                double afterMax = MaxAbs(after);

                if (
                    double.IsNaN(afterMax)
                    || double.IsInfinity(afterMax)
                    || (afterMax >= before && afterMax > Tolerance)
                )
                {
                    for (int k = 0; k < n; k++)
                    {
                        x[vars[k]] = saved[k];
                    }

                    return MaxAbs(r) <= Tolerance;
                }

                r = after;
            }

            return MaxAbs(r) <= Tolerance;
        }

        /// <summary>How large an object is: the longer side of the box of a line or polyline, the radius of a circle or arc.</summary>
        private static double SizeOf(CadShape shape, double[] x, int at)
        {
            if (shape.Kind == CadShapeKind.Circle || shape.Kind == CadShapeKind.Arc)
            {
                return Math.Abs(x[at + 2]);
            }

            double lowX = double.MaxValue;
            double highX = double.MinValue;
            double lowY = double.MaxValue;
            double highY = double.MinValue;

            int coordinates = shape.Bulged ? 2 * shape.Vertices : shape.Values.Length;

            for (int i = 0; i + 1 < coordinates; i += 2)
            {
                lowX = Math.Min(lowX, x[at + i]);
                highX = Math.Max(highX, x[at + i]);
                lowY = Math.Min(lowY, x[at + i + 1]);
                highY = Math.Max(highY, x[at + i + 1]);
            }

            return Math.Max(highX - lowX, highY - lowY);
        }

        private static double[] Residuals(List<Row> rows, double[] x)
        {
            var r = new double[rows.Count];

            for (int i = 0; i < r.Length; i++)
            {
                r[i] = rows[i].F(x);
            }

            return r;
        }

        private static double MaxAbs(double[] r)
        {
            double max = 0.0;

            foreach (double d in r)
            {
                if (double.IsNaN(d))
                {
                    return double.NaN;
                }

                max = Math.Max(max, Math.Abs(d));
            }

            return max;
        }

        /// <summary>The derivatives of one equation by the unknowns of its figure that it is written in, each unknown once.</summary>
        private struct JacobianRow
        {
            public int[] Columns;
            public double[] Values;
        }

        private static JacobianRow[] Jacobian(
            List<Row> rows,
            double[] residuals,
            double[] x,
            Dictionary<int, int> local
        )
        {
            var j = new JacobianRow[rows.Count];

            for (int p = 0; p < rows.Count; p++)
            {
                Row row = rows[p];
                double rowNorm = 0.0;
                int cuspCount = row.CuspVars > 0 ? row.CuspVars : row.Vars.Length;
                var columns = new int[row.Vars.Length];
                var values = new double[row.Vars.Length];
                int count = 0;

                void Put(int column, double value)
                {
                    int at = Array.IndexOf(columns, column, 0, count);

                    if (at < 0)
                    {
                        at = count++;
                        columns[at] = column;
                    }

                    values[at] = value;
                }

                for (int k = 0; k < row.Vars.Length; k++)
                {
                    int v = row.Vars[k];
                    double deriv = Derivative(row, x, v, true);
                    Put(local[v], deriv);

                    if (k < cuspCount)
                    {
                        rowNorm = Math.Max(rowNorm, Math.Abs(deriv));
                    }
                }

                // At a symmetric cusp (e.g. distance between two coincident points), central differences cancel to 0;
                // evaluate at a tiny offset on the first variable to break symmetry.
                if (rowNorm < 1E-12 && Math.Abs(residuals[p]) > Target && row.Vars.Length > 0)
                {
                    int seed = row.Vars[0];
                    double seedOld = x[seed];
                    double bump = 1E-5 * Math.Max(1.0, Math.Abs(seedOld));
                    x[seed] = seedOld + bump;

                    foreach (int v in row.Vars)
                    {
                        Put(local[v], Derivative(row, x, v, true));
                    }

                    x[seed] = seedOld;
                }

                if (count < columns.Length)
                {
                    Array.Resize(ref columns, count);
                    Array.Resize(ref values, count);
                }

                j[p] = new JacobianRow { Columns = columns, Values = values };
            }

            return j;
        }

        private static double[,] Dense(JacobianRow[] rows, int n)
        {
            var j = new double[rows.Length, n];

            for (int p = 0; p < rows.Length; p++)
            {
                for (int k = 0; k < rows[p].Columns.Length; k++)
                {
                    j[p, rows[p].Columns[k]] = rows[p].Values[k];
                }
            }

            return j;
        }

        private static double Derivative(Row row, double[] x, int v, bool unwrapAngle)
        {
            double old = x[v];
            double h = 1E-6 * Math.Max(1.0, Math.Abs(old));
            x[v] = old + h;
            double up = row.F(x);
            x[v] = old - h;
            double down = row.F(x);
            x[v] = old;
            double delta = up - down;

            if (unwrapAngle && row.IsAngle)
            {
                if (delta > Math.PI)
                {
                    delta -= 2.0 * Math.PI;
                }
                else if (delta <= -Math.PI)
                {
                    delta += 2.0 * Math.PI;
                }
            }

            // A difference of a few ULPs when a coordinate does not affect f would be amplified by 1/(2h)
            // and could rival heavily weighted real derivatives in the QR step; treat ULP noise as zero.
            if (Math.Abs(delta) <= 1E-14 * Math.Max(1.0, Math.Abs(up) + Math.Abs(down)))
            {
                return 0.0;
            }

            return delta / (2.0 * h);
        }

        /// <summary>
        /// Computes the minimum-weighted-norm step <c>dx</c> solving <c>J dx = r</c> (minimising <c>||W^(1/2) dx||_2</c>)
        /// via row-pivoted re-orthogonalised Modified Gram-Schmidt QR on <c>B = J W^(-1/2)</c>. Dependent rows are skipped
        /// without diagonal perturbation so heavy variables are never drowned when a lighter variable is fixed.
        /// </summary>
        private static double[] SolveWeightedStep(double[,] j, double[] r, double[] w, List<int> vars, int m, int n)
        {
            var invSqrtW = new double[n];

            for (int k = 0; k < n; k++)
            {
                invSqrtW[k] = 1.0 / Math.Sqrt(w[vars[k]]);
            }

            var v = new double[m][];
            var origNorm = new double[m];

            for (int p = 0; p < m; p++)
            {
                var row = new double[n];
                double sumSq = 0.0;

                for (int k = 0; k < n; k++)
                {
                    double val = j[p, k] * invSqrtW[k];
                    row[k] = val;
                    sumSq += val * val;
                }

                v[p] = row;
                origNorm[p] = Math.Sqrt(sumSq);
            }

            var used = new bool[m];
            var qBasis = new List<double[]>();
            var rFactors = new double[m, m];
            var y = new double[m];

            CadProgressMeter stop = CadProgressMeter.Current;

            for (int step = 0; step < m; step++)
            {
                stop?.ThrowIfCancelled();
                int best = -1;
                double bestNorm = 0.0;

                for (int p = 0; p < m; p++)
                {
                    if (used[p] || origNorm[p] <= 1E-300)
                    {
                        continue;
                    }

                    double norm = Norm(v[p]);

                    if (norm > bestNorm && norm > 1E-13 * origNorm[p])
                    {
                        bestNorm = norm;
                        best = p;
                    }
                }

                if (best < 0)
                {
                    break;
                }

                used[best] = true;
                int rankIndex = qBasis.Count;
                double[] vec = v[best];
                var q = new double[n];

                for (int k = 0; k < n; k++)
                {
                    q[k] = vec[k] / bestNorm;
                }

                qBasis.Add(q);
                double rhs = r[best];

                for (int prev = 0; prev < rankIndex; prev++)
                {
                    rhs -= rFactors[prev, best] * y[prev];
                }

                y[rankIndex] = rhs / bestNorm;

                // Two-pass Modified Gram-Schmidt orthogonalisation of all remaining rows against q.
                for (int p = 0; p < m; p++)
                {
                    if (used[p])
                    {
                        continue;
                    }

                    double[] rem = v[p];
                    double totalDot = 0.0;

                    for (int pass = 0; pass < 2; pass++)
                    {
                        double dot = 0.0;

                        for (int k = 0; k < n; k++)
                        {
                            dot += rem[k] * q[k];
                        }

                        totalDot += dot;

                        for (int k = 0; k < n; k++)
                        {
                            rem[k] -= dot * q[k];
                        }
                    }

                    rFactors[rankIndex, p] = totalDot;
                }
            }

            if (qBasis.Count == 0)
            {
                return null;
            }

            var dx = new double[n];

            for (int i = 0; i < qBasis.Count; i++)
            {
                double yi = y[i];
                double[] qi = qBasis[i];

                for (int k = 0; k < n; k++)
                {
                    dx[k] += yi * qi[k];
                }
            }

            for (int k = 0; k < n; k++)
            {
                dx[k] *= invSqrtW[k];
            }

            return dx;
        }

        /// <summary>
        /// The rank of the equations at a place: how many of them are independent, by Gram-Schmidt on their rows with each
        /// column scaled by the weight of its number, a row counting where it leaves more than a thousandth of its length.
        /// </summary>
        private static int RankOf(Figure figure, double[] x)
        {
            List<Row> rows = figure.Rows;

            if (rows.Count == 0)
            {
                return 0;
            }

            int n = figure.Vars.Count;
            var local = new Dictionary<int, int>(n);

            for (int i = 0; i < n; i++)
            {
                local[figure.Vars[i]] = i;
            }

            // Each row of the basis with the first and the last of its numbers that are not nought: a row whose numbers stand
            // beside them takes nothing from it, so a chain of 500 lines is counted in a tenth of the time.
            var basis = new List<(double[] Row, int First, int Last)>();

            CadProgressMeter stop = CadProgressMeter.Current;

            foreach (Row row in rows)
            {
                stop?.ThrowIfCancelled();
                var d = new double[n];
                int first = n;
                int last = -1;

                foreach (int v in row.Vars)
                {
                    int at = local[v];
                    d[at] = Derivative(row, x, v, false);
                    first = Math.Min(first, at);
                    last = Math.Max(last, at);
                }

                double length = Norm(d);

                if (length < 1E-12)
                {
                    continue;
                }

                for (int k = first; k <= last; k++)
                {
                    d[k] /= length;
                }

                foreach ((double[] other, int from, int to) in basis)
                {
                    double dot = 0.0;

                    for (int k = Math.Max(first, from); k <= Math.Min(last, to); k++)
                    {
                        dot += d[k] * other[k];
                    }

                    if (dot == 0.0)
                    {
                        continue;
                    }

                    for (int k = from; k <= to; k++)
                    {
                        d[k] -= dot * other[k];
                    }

                    first = Math.Min(first, from);
                    last = Math.Max(last, to);
                }

                double left = Norm(d);

                if (left > 1E-3)
                {
                    for (int k = first; k <= last; k++)
                    {
                        d[k] /= left;
                    }

                    basis.Add((d, first, last));
                }
            }

            return basis.Count;
        }

        private static double Norm(double[] d)
        {
            double s = 0.0;

            foreach (double v in d)
            {
                s += v * v;
            }

            return Math.Sqrt(s);
        }

        #endregion

        /// <summary>Writes a number as the history of the command line writes a length: four places.</summary>
        internal static string Text(double value) =>
            (Math.Abs(value) < 5E-5 ? 0.0 : value).ToString("0.####", CultureInfo.InvariantCulture);
    }
}
