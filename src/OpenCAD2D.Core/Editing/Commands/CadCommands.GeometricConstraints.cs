using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The geometric constraints of AutoCAD 2021's Parametric tab, asked as it asks them (the prompts read from its console):
    /// GCCOINCIDENT, GCCOLLINEAR, GCCONCENTRIC, GCFIX, GCPARALLEL, GCPERPENDICULAR, GCHORIZONTAL, GCVERTICAL, GCTANGENT,
    /// GCSYMMETRIC and GCEQUAL, GEOMCONSTRAINT which asks which, and GCSMOOTH (the presenter has no splines to smooth). A
    /// constraint is applied by moving the objects to meet it, the object picked first held (the second moves to it, as
    /// AutoCAD's does), and is one undo step. Where no place meets it with the constraints there already, nothing changes and
    /// the history says "Constraints cannot be satisfied."
    /// </summary>
    internal static partial class CadCommands
    {
        private static void AddGeometricConstraintsTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("GCCOINCIDENT", GcCoincident));
            registry.Add(new CadCommand("GCCOLLINEAR", GcCollinear));
            registry.Add(new CadCommand("GCCONCENTRIC", GcConcentric));
            registry.Add(new CadCommand("GCFIX", GcFix));
            registry.Add(new CadCommand("GCPARALLEL", GcParallel));
            registry.Add(new CadCommand("GCPERPENDICULAR", GcPerpendicular));
            registry.Add(new CadCommand("GCHORIZONTAL", c => GcLevel(c, true)));
            registry.Add(new CadCommand("GCVERTICAL", c => GcLevel(c, false)));
            registry.Add(new CadCommand("GCTANGENT", GcTangent));
            registry.Add(new CadCommand("GCSMOOTH", GcSmooth));
            registry.Add(new CadCommand("GCSYMMETRIC", GcSymmetric));
            registry.Add(new CadCommand("GCEQUAL", GcEqual));
            registry.Add(new CadCommand("GEOMCONSTRAINT", GeomConstraint));
        }

        #region Picking

        /// <summary>The work on the constraints of the working space, or null with the reason written where the drawing cannot hold them.</summary>
        private static CadConstraints.Work ConstraintWork(
            CadCommandContext c,
            bool beginCommand = true,
            bool geometric = false
        )
        {
            if (beginCommand)
            {
                // The bars of what the last constraint command made show until this one starts.
                c.Document.ConstraintBars.EndCommand();
            }

            if (!CadConstraints.CanHold(c.Database))
            {
                c.Write(CadConstraints.CannotHold);
                return null;
            }

            CadConstraints.Work work = CadConstraints.Open(c.Document, c.Space);

            // A geometric constraint of a block with parameters is written by the library.
            if (work.Set.Refusal != null && !(geometric && work.Set.BlockParameters))
            {
                c.Write(work.Set.Refusal);
                return null;
            }

            return work;
        }

        // An object asked for by a constraint command: a pick on a constraint dimension takes what lies under it, as AutoCAD
        // 2021, whose constraint dimensions these commands do not see.
        private static CadPrompt Asking(CadConstraints.Work work, CadPrompt prompt) =>
            prompt.PickingPast(entity =>
                work.Set.Dimensional.Any(d =>
                    string.Equals(d.DimensionHandle, entity.Handle, StringComparison.OrdinalIgnoreCase)
                )
            );

        /// <summary>
        /// The reference the object picked gives: the object whole, or the point of it nearest where it was picked; false, with
        /// the reason written, for an object constraints cannot be tied to.
        /// </summary>
        private static bool PickedRef(
            CadCommandContext c,
            CadConstraints.Work work,
            bool point,
            out CadRef reference,
            bool arcs = false
        ) => PickedRef(c, work, point, out reference, out _, arcs);

        private static bool PickedRef(
            CadCommandContext c,
            CadConstraints.Work work,
            bool point,
            out CadRef reference,
            out CadPart pickedEnd,
            bool arcs = false
        )
        {
            reference = null;
            pickedEnd = CadPart.Start;
            string handle = c.Input.Handles[0];
            DxfEntity entity = c.Document.FindEntity(handle);

            if (entity != null && RefusedAsLocked(c, entity))
            {
                return false;
            }

            if (entity == null || !work.Take(entity.Handle))
            {
                c.Write(CadTexts.Get("cmd.geometric-constraints.invalid-selection-select-a-line-circle"));
                return false;
            }

            CadShape shape = work.Shapes[entity.Handle];
            GeoPoint2? at = c.Input.IsPickedAt ? c.Input.Point : (GeoPoint2?)null;
            int segment = -1;

            if (shape.Kind == CadShapeKind.Polyline)
            {
                segment = SegmentNear(shape, at);
            }

            if (!point)
            {
                // An arc segment is taken by the commands that constrain an arc.
                if (!arcs && shape.IsArc(segment))
                {
                    c.Write(CadTexts.Get("cmd.geometric-constraints.invalid-selection-select-a-line-circle"));
                    return false;
                }

                reference = new CadRef(entity.Handle, segment, CadPart.Whole);
                pickedEnd = NearestEnd(shape, segment, at);
                return true;
            }

            List<KeyValuePair<CadPart, GeoPoint2>> parts = CadConstraintShapes.PartsOf(shape, segment);
            KeyValuePair<CadPart, GeoPoint2> best = at.HasValue
                ? CadConstraintShapes.NearestPart(parts, at.Value)
                : parts[0];
            reference = new CadRef(entity.Handle, segment, best.Key);

            // A vertex picked on an arc segment is taken as the end of the straight segment beside it, where there is one, as
            // AutoCAD 2021 takes it; a pick out on the arc itself, further from the vertex than a quarter of its chord, is of
            // the arc.
            double chord = shape.IsArc(segment) ? (parts[1].Value - parts[0].Value).Length : 0.0;

            bool nearVertex = at.HasValue && (at.Value - best.Value).Length <= chord / 4.0;

            // AutoCAD 2021 takes the middle of an arc's curve too, which is not worked out here.
            bool ofMiddle =
                shape.IsArc(segment)
                && at.HasValue
                && CadConstraintShapes.ArcMiddle(shape, segment) is GeoPoint2 middle
                && (at.Value - middle).Length < (at.Value - best.Value).Length;

            if (shape.IsArc(segment) && (ofMiddle || ((!nearVertex || !StraightAt(shape, ref reference)) && !arcs)))
            {
                c.Write(CadTexts.Get("cmd.geometric-constraints.invalid-selection-select-a-line-circle"));
                return false;
            }

            return true;
        }

        // The same vertex of a polyline as an end of a straight segment, where the one named is an arc; kept as it is where
        // both sides of it are arcs, or it has no other side, or it is the arc's centre.
        private static bool StraightAt(CadShape shape, ref CadRef reference)
        {
            bool atStart = reference.Part == CadPart.Start;
            int beside = reference.Segment + (atStart ? -1 : 1);
            beside = shape.Closed ? (beside + shape.Segments) % shape.Segments : beside;

            if (reference.Part == CadPart.Center || beside < 0 || beside >= shape.Segments || shape.IsArc(beside))
            {
                return false;
            }

            reference = new CadRef(reference.Handle, beside, atStart ? CadPart.End : CadPart.Start);
            return true;
        }

        // Whether what was picked may not be constrained for its layer or a reference edited in place, said where it is so.
        private static bool RefusedAsLocked(CadCommandContext c, DxfEntity entity)
        {
            Func<string, bool> held = c.Document.RefEditLockTest();

            if (!CadLayerEditor.IsLocked(c.Database, entity.Layer) && (held == null || !held(entity.Handle)))
            {
                return false;
            }

            c.Write(CadTexts.Get("cmd.geometric-constraints.object-is-on-a-locked-layer"));
            return true;
        }

        /// <summary>Which end of a line or polyline segment is nearer to <paramref name="at"/>; ties and unpicked inputs keep Start.</summary>
        private static CadPart NearestEnd(CadShape shape, int segment, GeoPoint2? at)
        {
            if (!at.HasValue || (shape.Kind != CadShapeKind.Line && shape.Kind != CadShapeKind.Polyline))
            {
                return CadPart.Start;
            }

            GeoPoint2? start = CadConstraintShapes.PointOf(shape, new CadRef(shape.Handle, segment, CadPart.Start));
            GeoPoint2? end = CadConstraintShapes.PointOf(shape, new CadRef(shape.Handle, segment, CadPart.End));

            if (!start.HasValue || !end.HasValue)
            {
                return CadPart.Start;
            }

            // A pick at the middle is a tie that keeps Start; the doubles of a coordinate far from the origin are coarser than
            // 1E-9, so the margin grows with the largest coordinate, as the 1E-10 write-back test of the solver does.
            double scale = Math.Max(
                Math.Max(Math.Abs(start.Value.X), Math.Abs(start.Value.Y)),
                Math.Max(
                    Math.Max(Math.Abs(end.Value.X), Math.Abs(end.Value.Y)),
                    Math.Max(Math.Abs(at.Value.X), Math.Abs(at.Value.Y))
                )
            );
            double margin = 1E-9 + 1E-14 * scale;

            return (end.Value - at.Value).Length < (start.Value - at.Value).Length - margin
                ? CadPart.End
                : CadPart.Start;
        }

        /// <summary>The segment of a polyline nearest a point; the first where none is given.</summary>
        private static int SegmentNear(CadShape shape, GeoPoint2? at)
        {
            if (!at.HasValue)
            {
                return 0;
            }

            int best = 0;
            double least = double.MaxValue;

            for (int i = 0; i < shape.Segments; i++)
            {
                GeoPoint2 a = CadConstraintShapes.PointOf(shape, new CadRef(shape.Handle, i, CadPart.Start)).Value;
                GeoPoint2 b = CadConstraintShapes.PointOf(shape, new CadRef(shape.Handle, i, CadPart.End)).Value;
                double d = GcDistanceToSegment(a, b, at.Value);

                if (d < least - 1E-12)
                {
                    least = d;
                    best = i;
                }
            }

            return best;
        }

        private static double GcDistanceToSegment(GeoPoint2 a, GeoPoint2 b, GeoPoint2 p)
        {
            GeoVector2 ab = b - a;
            double len2 = ab.X * ab.X + ab.Y * ab.Y;
            double t = len2 <= 0.0 ? 0.0 : Math.Max(0.0, Math.Min(1.0, ((p - a).X * ab.X + (p - a).Y * ab.Y) / len2));
            GeoPoint2 foot = a + ab * t;
            return (p - foot).Length;
        }

        private static bool IsLine(CadConstraints.Work work, CadRef r) =>
            r != null
            && !r.IsPoint
            && (
                work.Shapes[r.Handle].Kind == CadShapeKind.Line
                || (work.Shapes[r.Handle].Kind == CadShapeKind.Polyline && !work.Shapes[r.Handle].IsArc(r.Segment))
            );

        private static bool IsArcSegment(CadConstraints.Work work, CadRef r) =>
            r != null && !r.IsPoint && work.Shapes[r.Handle].IsArc(r.Segment);

        private static bool IsAxis(CadConstraints.Work work, CadRef r) =>
            r != null
            && !r.IsPoint
            && (
                work.Shapes[r.Handle].Kind == CadShapeKind.Line
                || (work.Shapes[r.Handle].Kind == CadShapeKind.Polyline && !work.Shapes[r.Handle].IsArc(r.Segment))
                || work.Shapes[r.Handle].Kind == CadShapeKind.Text
                || work.Shapes[r.Handle].Kind == CadShapeKind.Ellipse
            );

        // The object picked as the solver rounds it: an arc segment of a polyline as its arc.
        private static CadShape RoundOrOwn(CadConstraints.Work work, CadRef r) => work.Shapes[r.Handle].RoundOf(r);

        private static bool IsRound(CadConstraints.Work work, CadRef r) =>
            r != null
            && !r.IsPoint
            && (RoundOrOwn(work, r).Kind == CadShapeKind.Circle || RoundOrOwn(work, r).Kind == CadShapeKind.Arc);

        private static bool IsCenterable(CadConstraints.Work work, CadRef r) =>
            r != null
            && !r.IsPoint
            && (
                RoundOrOwn(work, r).Kind == CadShapeKind.Circle
                || RoundOrOwn(work, r).Kind == CadShapeKind.Arc
                || work.Shapes[r.Handle].Kind == CadShapeKind.Ellipse
            );

        private static bool IsSmoothCurve(CadConstraints.Work work, CadRef r) =>
            r != null
            && !r.IsPoint
            && (
                work.Shapes[r.Handle].Kind == CadShapeKind.Spline
                || work.Shapes[r.Handle].Kind == CadShapeKind.Line
                || (work.Shapes[r.Handle].Kind == CadShapeKind.Polyline && !work.Shapes[r.Handle].IsArc(r.Segment))
                || work.Shapes[r.Handle].Kind == CadShapeKind.Arc
            );

        private static readonly string[] LineWords =
        {
            CadTexts.Get("cmd.geometric-constraints.select-a-line-segment-or-polyline"),
        };

        private static readonly string OverConstrains = CadTexts.Get(
            "cmd.geometric-constraints.the-constraint-would-over-constrain-the"
        );

        // Of a straight and an arc segment of one polyline with a vertex between them, whether the radius at it stands square
        // to the straight one; null for any other two.
        private static bool? TangentBeside(CadConstraints.Work work, List<CadRef> refs)
        {
            if (refs.Count != 2 || !string.Equals(refs[0].Handle, refs[1].Handle, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            CadShape shape = work.Shapes[refs[0].Handle];
            CadRef arc = shape.IsArc(refs[0].Segment) ? refs[0] : refs[1];
            CadRef line = ReferenceEquals(arc, refs[0]) ? refs[1] : refs[0];

            if (shape.Kind != CadShapeKind.Polyline || !shape.IsArc(arc.Segment) || shape.IsArc(line.Segment))
            {
                return null;
            }

            int shared =
                (arc.Segment + 1) % shape.Vertices == line.Segment ? line.Segment
                : (line.Segment + 1) % shape.Vertices == arc.Segment ? arc.Segment
                : -1;

            if (
                shared < 0
                || CadConstraintShapes.PointOf(shape, arc.Of(CadPart.Center)) is not GeoPoint2 centre
                || CadConstraintShapes.PointOf(shape, line.Of(CadPart.Start)) is not GeoPoint2 from
                || CadConstraintShapes.PointOf(shape, line.Of(CadPart.End)) is not GeoPoint2 to
            )
            {
                return null;
            }

            var vertex = new GeoPoint2(shape.Values[2 * shared], shape.Values[2 * shared + 1]);
            GeoVector2 radius = vertex - centre;
            GeoVector2 along = to - from;
            return Math.Abs(radius.X * along.X + radius.Y * along.Y) <= 1E-6 * radius.Length * along.Length;
        }

        /// <summary>
        /// Applies a constraint: the objects moved to meet it (the first picked held), the constraint written; one undo step.
        /// False, with the reason written and nothing changed, where it cannot be met or only repeats the constraints there are.
        /// </summary>
        private static bool ApplyGeometric(
            CadCommandContext c,
            CadConstraints.Work work,
            CadGeoConstraint constraint,
            bool allowPartialRank = false,
            IReadOnlyDictionary<string, HashSet<int>> pivotVars = null,
            string anchorOverride = null,
            CadRef pickedSecond = null
        )
        {
            // What the solver does not read it does not move either: the library writes the constraint where the objects meet it.
            if (work.Set.BlockParameters && (work.Set.Unread != null || constraint.Kind == CadGeoKind.Smooth))
            {
                return ApplyToBlock(c, constraint);
            }

            if (work.Set.Geometric.Any(g => g.Kind == constraint.Kind && SameRefs(g.Refs, constraint.Refs)))
            {
                c.Write(AlreadyExists);
                return false;
            }

            // AutoCAD 2021 adds nothing, and says nothing, where fixed objects are asked to lie or stand in a new way:
            // GCHORIZONTAL of a line fixed whole or at both ends, GCPARALLEL or GCCOLLINEAR of two such, GCCONCENTRIC, GCEQUAL or
            // GCTANGENT of two circles or arcs fixed whole, met already or not. Two exceptions, where it is added and the free
            // ends run along the lines: GCEQUAL of lines fixed whole, and two points of them asked to be level or upright.
            if (
                IsHeldByFixesAsked(constraint.Kind)
                && constraint.Refs.All(r =>
                    IsHeldByFixes(c, work, r, constraint.Kind == CadGeoKind.EqualLength || r.IsPoint)
                )
            )
            {
                return false;
            }

            // A segment and the arc segment beside it that touch already, a rounded corner, are taken as they stand.
            bool? beside = constraint.Kind == CadGeoKind.Tangent ? TangentBeside(work, constraint.Refs) : null;

            string anchor = anchorOverride ?? (constraint.Refs.Count > 0 ? constraint.Refs[0].Handle : null);

            // An arc segment touching what is fixed moves as a body: held as the first object, only its bulge would change.
            if (
                constraint.Kind == CadGeoKind.Tangent
                && work.Shapes[constraint.Refs[0].Handle].IsArc(constraint.Refs[0].Segment)
                && IsHeldByFixes(c, work, constraint.Refs[1], false)
            )
            {
                anchor = null;
            }

            var held =
                constraint.Kind == CadGeoKind.Symmetric
                    ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) { constraint.Refs[2].Handle }
                    : null;
            // GCTANGENT keeps the radii, as AutoCAD 2021: a circle of radius 30 touching a fixed one of 20 moves its centre to 50
            // from the other's. GCEQUAL of fixed polyline segments moves one free vertex of the second along its line.
            HashSet<string> radii =
                constraint.Kind == CadGeoKind.Tangent
                    ? new HashSet<string>(
                        work.Shapes.Where(s => s.Value.Kind == CadShapeKind.Circle || s.Value.Kind == CadShapeKind.Arc)
                            .Select(s => s.Key),
                        StringComparer.OrdinalIgnoreCase
                    )
                    : null;
            IReadOnlyDictionary<string, HashSet<int>> freed =
                pivotVars == null ? FreeVertexOfEqual(c, work, constraint) : null;
            pivotVars = pivotVars ?? freed ?? StartOfEqualSegment(work, constraint);
            CadSolveResult before = CadConstraints.Solve(work, held, anchor, pivotVars: pivotVars);

            if (!before.Succeeded)
            {
                c.Write(before.Message ?? CadConstraints.CannotSatisfy);
                return false;
            }

            ShapeSide(work, constraint);
            work.Set.Geometric.Add(constraint);
            CadSolveResult result;
            // A tool's constraint moves what it ties and no object bodily, as AutoCAD 2021's: of two points made one the
            // second's other end stays.
            KeyValuePair<string, CadShape>? carried =
                c.Tool != null
                    ? null
                    : CarriedToFirst(work, constraint)
                        ?? CarriedOntoCurve(work, constraint, pickedSecond)
                        ?? CarriedToTouch(work, constraint);

            // Where the objects are turned to what is asked, the solver starts from there too. A tool's two points made level
            // carry no line, as AutoCAD 2021's: the second point moves alone.
            bool alone =
                c.Tool != null
                && (constraint.Kind == CadGeoKind.Horizontal || constraint.Kind == CadGeoKind.Vertical)
                && constraint.Refs.Count == 2
                && !constraint.Refs[0].SameObject(constraint.Refs[1]);
            Dictionary<string, CadShape> turned =
                carried.HasValue || alone
                    ? new Dictionary<string, CadShape>()
                    : CadConstraints.TurnAsAdded(work, constraint, pivotVars);

            // Where the second object is moved bodily the solver starts from there; what it changes is told from where it stands.
            try
            {
                if (carried is KeyValuePair<string, CadShape> moved)
                {
                    carried = new KeyValuePair<string, CadShape>(moved.Key, work.Shapes[moved.Key]);
                    work.Shapes[moved.Key] = moved.Value;
                }

                // A circle or an arc that touches others already stays where it was carried to, and they follow, as AutoCAD
                // 2021 closes a ring of three circles.
                result = null;

                if (
                    carried is KeyValuePair<string, CadShape> first
                    && constraint.Kind == CadGeoKind.Tangent
                    && work.Set.Geometric.Any(g => g != constraint && g.Refs.Any(r => SameHandle(r.Handle, first.Key)))
                )
                {
                    var stays = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { first.Key };
                    result = CadConstraints.Solve(work, stays, anchor, keepRadii: radii);
                }

                if (result == null || !result.Succeeded)
                {
                    result = CadConstraints.Solve(work, held, anchor, pivotVars: pivotVars, keepRadii: radii);
                }

                // Where the solve finds no answer from the turned objects, it is made from where they stand.
                if (!result.Succeeded && turned.Count > 0)
                {
                    CadConstraints.RestoreTurned(work, turned);
                    turned.Clear();
                    result = CadConstraints.Solve(work, held, anchor, pivotVars: pivotVars, keepRadii: radii);
                }

                // Where that vertex cannot move, a dimension on its segment holding it, the first object gives way.
                if (!result.Succeeded && freed != null)
                {
                    pivotVars = null;
                    result = CadConstraints.Solve(work, held, anchor, keepRadii: radii);
                }

                // Of GCTANGENT the free object moves, the first picked too where the second is fixed: a line then moves by
                // both its ends alike.
                if (!result.Succeeded && constraint.Kind == CadGeoKind.Tangent)
                {
                    var level = constraint
                        .Refs.Where(r => IsLine(work, r))
                        .ToDictionary(r => r.Handle, r => new HashSet<int>(), StringComparer.OrdinalIgnoreCase);
                    result = CadConstraints.Solve(work, held, null, pivotVars: level, keepRadii: radii);
                    anchor = result.Succeeded ? null : anchor;
                }
            }
            finally
            {
                if (carried is KeyValuePair<string, CadShape> was)
                {
                    work.Shapes[was.Key] = was.Value;
                }
            }

            if (!result.Succeeded)
            {
                work.Set.Geometric.Remove(constraint);
                c.Write(result.Message ?? CadConstraints.CannotSatisfy);
                return false;
            }

            if (CadConstraints.BreaksFigure(work, constraint, result, turned))
            {
                work.Set.Geometric.Remove(constraint);
                c.Write(CadConstraints.CannotSatisfy);
                return false;
            }

            // Where two neighbours touch, or are moved to touch, the distance of the centre from the line is as large as it can be, which the
            // count of independent equations takes for a repeat: AutoCAD 2021 takes it.
            // Two of equal radii brought to touch lie on each other, which the count takes for a repeat too: AutoCAD 2021 lays
            // one circle of 20 on another.
            bool overConstrained =
                beside == null
                && !LieOnEachOther(work, constraint)
                && !(carried != null && SharedVertex(work, constraint.Refs) >= 0)
                && (
                    allowPartialRank
                        ? result.Rank <= before.Rank
                        : result.Equations - result.Rank > before.Equations - before.Rank
                );

            // AutoCAD 2021 takes GCFIX of an object held by fixed points, or by them and HORIZONTAL or VERTICAL (both ends of a
            // line fixed, then the line).
            if (overConstrained && constraint.Kind == CadGeoKind.Fix && !constraint.Refs[0].IsPoint)
            {
                overConstrained =
                    AddedRedundancy(work, constraint, held, anchor, pivotVars, g =>
                        IsPointFix(g) || g.Kind == CadGeoKind.Horizontal || g.Kind == CadGeoKind.Vertical
                    ) > 0;
            }

            if (overConstrained)
            {
                work.Set.Geometric.Remove(constraint);
                c.Write(OverConstrains);
                return false;
            }

            if (RepeatsWhatHolds(work, constraint, held, anchor, pivotVars))
            {
                work.Set.Geometric.Remove(constraint);
                c.Write(CadConstraints.Inconsistent);
                return false;
            }

            // Preserve original line segment length(s) when orienting/aligning lines (AutoCAD 2021 rotates rigidly
            // rather than projecting endpoints), falling back cleanly if another constraint forces a length change.
            result = PreserveLineLengths(work, constraint, held, anchor, pivotVars, result, c.Tool != null);
            CadConstraints.RestoreTurned(work, turned);

            if (work.Set.BlockParameters)
            {
                return ApplyToBlock(c, constraint, work, result);
            }

            List<CadEditRecord> planned = CadConstraints.Moves(work, result);

            if (planned.Count == 0)
            {
                planned.Add(
                    new CadEditRecord(
                        CadEditRecordKind.PropertyChanged,
                        constraint.Refs[0].Handle,
                        CadConstraints.OwnProperty
                    )
                );
            }

            if (c.Tool != null)
            {
                ReadyForTool(c.Tool, constraint, planned);

                // One of several evaluated together: the shapes take the solution, which is written when all are solved.
                if (c.Tool.Held)
                {
                    Take(work, result);
                    return true;
                }
            }

            CadEditResult applied = c.Apply(planned, s =>
            {
                if (c.Tool?.Later == true)
                {
                    // The group keeps the places the solve found while the objects stay, as AutoCAD 2021 writes them
                    // before an evaluation, and is marked as waiting: unmarked, AutoCAD reads such a DXF with no
                    // network at all.
                    Take(work, result);
                    work.Set.Unevaluated = true;
                    CadConstraints.Write(work);
                }
                else
                {
                    CadConstraints.Commit(work, result);
                }
            });

            if (!applied.Succeeded)
            {
                c.Write(applied.Message);
                return false;
            }

            c.Document.ConstraintBars.Added(constraint);
            return true;
        }

        // Whether a new GCFIX only repeats what holds its object already, as AutoCAD 2021 judges it; HORIZONTAL and VERTICAL it
        // does not count. Of a circle or an arc: a radius or diameter of its own. Of a whole object: what the other objects fixed
        // whole and the relations hold, as GCFIX of the second of two parallel lines does; its own length, or a radius it takes
        // from an equal one, is no repeat. Of a point: what fixed points, relations and dimensions hold, as the second end of a
        // line with a length, the first end fixed.
        private static bool RepeatsWhatHolds(
            CadConstraints.Work work,
            CadGeoConstraint constraint,
            ISet<string> held,
            string anchor,
            IReadOnlyDictionary<string, HashSet<int>> pivotVars
        )
        {
            if (constraint.Kind != CadGeoKind.Fix)
            {
                return false;
            }

            bool Uncounted(CadGeoConstraint g) => g.Kind == CadGeoKind.Horizontal || g.Kind == CadGeoKind.Vertical;
            bool WholeFix(CadGeoConstraint g) => g.Kind == CadGeoKind.Fix && !g.Refs[0].IsPoint;

            if (constraint.Refs[0].IsPoint)
            {
                return AddedRedundancy(work, constraint, held, anchor, pivotVars, g => Uncounted(g) || WholeFix(g)) > 0;
            }

            CadRef whole = constraint.Refs[0];

            if (
                work.Set.Dimensional.Any(d =>
                    !d.IsReference
                    && (d.Kind == CadDimKind.Radius || d.Kind == CadDimKind.Diameter)
                    && d.Refs.Any(r =>
                        string.Equals(r.Handle, whole.Handle, StringComparison.OrdinalIgnoreCase)
                        && r.Segment == whole.Segment
                    )
                )
            )
            {
                return true;
            }

            if (!work.Set.Geometric.Any(g => g != constraint && WholeFix(g)))
            {
                return false;
            }

            return AddedRedundancy(work, constraint, held, anchor, pivotVars, g => Uncounted(g) || IsPointFix(g))
                > AddedRedundancy(work, constraint, held, anchor, pivotVars, g =>
                    Uncounted(g) || g.Kind == CadGeoKind.Fix
                );
        }

        // For GCEQUAL of two segments fixed whole, one of them a polyline's: every number held heavy but those of the one
        // vertex AutoCAD 2021 slides along the second's line, its end, or its start where a segment a fix holds joins the end.
        private static IReadOnlyDictionary<string, HashSet<int>> FreeVertexOfEqual(
            CadCommandContext c,
            CadConstraints.Work work,
            CadGeoConstraint constraint
        )
        {
            if (
                constraint.Kind != CadGeoKind.EqualLength
                || constraint.Refs.Count != 2
                || !constraint.Refs.Any(r => work.Shapes[r.Handle].Kind == CadShapeKind.Polyline)
                || !constraint.Refs.All(r => IsLine(work, r) && IsHeldByFixes(c, work, r, false))
            )
            {
                return null;
            }

            CadRef second = constraint.Refs[1];
            CadShape shape = work.Shapes[second.Handle];
            int start = 0;
            int end = 1;
            bool moveStart = false;

            if (shape.Kind == CadShapeKind.Polyline)
            {
                start = second.Segment;
                end = (second.Segment + 1) % shape.Vertices;
                moveStart =
                    !shape.Closed
                    && start == 0
                    && end < shape.Vertices - 1
                    && IsHeldByFixes(c, work, new CadRef(second.Handle, end, CadPart.Whole), false);
            }

            var held = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);

            foreach (CadRef r in constraint.Refs)
            {
                held[r.Handle] = new HashSet<int>(Enumerable.Range(0, work.Shapes[r.Handle].Values.Length));
            }

            int moving = moveStart ? start : end;
            held[second.Handle].Remove(2 * moving);
            held[second.Handle].Remove(2 * moving + 1);
            return held;
        }

        private static bool SameHandle(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static bool IsPointFix(CadGeoConstraint g) => g.Kind == CadGeoKind.Fix && g.Refs[0].IsPoint;

        // The second object of GCCOINCIDENT of two points moved bodily so that its point meets the first, as AutoCAD 2021 moves
        // it: a line or an arc whole, of a polyline the segment picked, at a vertex the one that starts there; null where it is
        // not moved so: a constraint other than Horizontal or Vertical is tied to it already. Where GCFIX holds the second
        // point, the first object is moved so to it: a line from (0, 0) to (45, -5) whose end is put on a fixed (60, 50) goes
        // to (15, 55)-(60, 50) and is not stretched.
        private static KeyValuePair<string, CadShape>? CarriedToFirst(
            CadConstraints.Work work,
            CadGeoConstraint constraint
        )
        {
            if (
                constraint.Kind != CadGeoKind.Coincident
                || constraint.Refs.Count != 2
                || !constraint.Refs.All(r => r.IsPoint)
            )
            {
                return null;
            }

            CadRef mover = constraint.Refs[1];
            CadRef stays = constraint.Refs[0];

            // Held by a fix of the object, or of that very point of it.
            if (
                CadConstraintShapes.PointOf(work.Shapes[mover.Handle], mover) is GeoPoint2 held
                && work.Set.Geometric.Any(g =>
                    g.Kind == CadGeoKind.Fix
                    && SameHandle(g.Refs[0].Handle, mover.Handle)
                    && (
                        g.Refs[0].IsPoint
                            ? CadConstraintShapes.PointOf(work.Shapes[mover.Handle], g.Refs[0]) is GeoPoint2 at
                                && at.DistanceTo(held) <= GeometryHelper.Tolerance.Default.EqualPoint
                            : g.Refs[0].SameObject(mover)
                    )
                )
            )
            {
                (mover, stays) = (stays, mover);
            }

            CadShape shape = work.Shapes[mover.Handle];
            bool Same(CadRef r) => SameHandle(r.Handle, mover.Handle);

            if (
                Same(stays)
                || (
                    shape.Kind != CadShapeKind.Line
                    && shape.Kind != CadShapeKind.Arc
                    && shape.Kind != CadShapeKind.Polyline
                )
                || work.Set.Geometric.Any(g =>
                    g != constraint
                    && g.Kind != CadGeoKind.Horizontal
                    && g.Kind != CadGeoKind.Vertical
                    && g.Refs.Any(Same)
                )
                || work.Set.Dimensional.Any(d => d.Refs.Any(Same))
                || !(CadConstraintShapes.PointOf(work.Shapes[stays.Handle], stays) is GeoPoint2 to)
                || !(CadConstraintShapes.PointOf(shape, mover) is GeoPoint2 from)
            )
            {
                return null;
            }

            return new KeyValuePair<string, CadShape>(mover.Handle, Translated(shape, mover, to - from));
        }

        // Of GCCOINCIDENT of a point and an object AutoCAD 2021 moves the object of the second pick as it is, straight onto
        // the other, the first where GCFIX holds the second whole: a line 50.99 long whose end is put on a line 10 away stays
        // 50.99 long. So for one no other constraint but Horizontal or Vertical ties.
        private static KeyValuePair<string, CadShape>? CarriedOntoCurve(
            CadConstraints.Work work,
            CadGeoConstraint constraint,
            CadRef pickedSecond
        )
        {
            if (constraint.Kind != CadGeoKind.PointOnCurve || pickedSecond == null)
            {
                return null;
            }

            CadRef onIt = constraint.Refs[0];
            CadRef curve = constraint.Refs[1];

            if (
                SameHandle(onIt.Handle, curve.Handle)
                || !(CadConstraintShapes.PointOf(work.Shapes[onIt.Handle], onIt) is GeoPoint2 from)
                || !(Foot(work.Shapes[curve.Handle], curve, from) is GeoPoint2 foot)
            )
            {
                return null;
            }

            bool Fixed(CadRef r) =>
                work.Set.Geometric.Any(g =>
                    g.Kind == CadGeoKind.Fix && !g.Refs[0].IsPoint && SameHandle(g.Refs[0].Handle, r.Handle)
                );

            CadRef mover =
                !Fixed(pickedSecond) ? pickedSecond
                : pickedSecond.Equals(onIt) ? curve
                : onIt;
            CadShape shape = work.Shapes[mover.Handle];

            if (
                (
                    shape.Kind != CadShapeKind.Line
                    && shape.Kind != CadShapeKind.Circle
                    && shape.Kind != CadShapeKind.Arc
                    && shape.Kind != CadShapeKind.Polyline
                )
                || work.Set.Geometric.Any(g =>
                    g != constraint
                    && g.Kind != CadGeoKind.Horizontal
                    && g.Kind != CadGeoKind.Vertical
                    && g.Refs.Any(r => SameHandle(r.Handle, mover.Handle))
                )
            )
            {
                return null;
            }

            GeoVector2 by = mover.Equals(onIt) ? foot - from : from - foot;
            return new KeyValuePair<string, CadShape>(mover.Handle, Translated(shape, mover, by));
        }

        // Where a point goes straight onto a line, a straight segment, a circle or an arc; null for another curve.
        private static GeoPoint2? Foot(CadShape shape, CadRef curve, GeoPoint2 from)
        {
            CadShape round = shape.RoundOf(curve);

            if (round.Kind == CadShapeKind.Circle || round.Kind == CadShapeKind.Arc)
            {
                var centre = new GeoPoint2(round.Values[0], round.Values[1]);
                GeoVector2 out_ = from - centre;
                return out_.Length > 1E-9 ? centre + out_ * (round.Values[2] / out_.Length) : (GeoPoint2?)null;
            }

            if (
                (shape.Kind != CadShapeKind.Line && shape.Kind != CadShapeKind.Polyline)
                || !(CadConstraintShapes.PointOf(shape, curve.Of(CadPart.Start)) is GeoPoint2 p)
                || !(CadConstraintShapes.PointOf(shape, curve.Of(CadPart.End)) is GeoPoint2 q)
                || !((q - p).Length > 1E-9)
            )
            {
                return null;
            }

            GeoVector2 along = (q - p) * (1.0 / (q - p).Length);
            return p + along * ((from - p).X * along.X + (from - p).Y * along.Y);
        }

        // The object moved bodily: all of it, of a polyline the segment the reference names, at a vertex the one that starts
        // there, where there is one.
        private static CadShape Translated(CadShape shape, CadRef reference, GeoVector2 by)
        {
            int segment =
                reference.Part == CadPart.End && (shape.Closed || reference.Segment + 1 < shape.Segments)
                    ? (reference.Segment + 1) % shape.Vertices
                    : reference.Segment;
            double[] values = (double[])shape.Values.Clone();

            for (int i = 0; i < values.Length; i++)
            {
                int axis = CadConstraintSolver.Axis(shape, i);

                if (
                    axis >= 0
                    && (
                        shape.Kind != CadShapeKind.Polyline
                        || i / 2 == segment
                        || i / 2 == (segment + 1) % shape.Vertices
                    )
                )
                {
                    values[i] += axis == 0 ? by.X : by.Y;
                }
            }

            return shape.WithValues(values);
        }

        // Of GCEQUAL AutoCAD 2021 keeps the start of a polyline segment picked second and runs its end along it: a segment
        // from (0, 0) to (100, 30) made equal to a line 80.62 long ends at (77.22, 23.17).
        private static IReadOnlyDictionary<string, HashSet<int>> StartOfEqualSegment(
            CadConstraints.Work work,
            CadGeoConstraint constraint
        )
        {
            if (
                constraint.Kind != CadGeoKind.EqualLength
                || constraint.Refs.Count != 2
                || work.Shapes[constraint.Refs[1].Handle].Kind != CadShapeKind.Polyline
                || constraint.Refs[1].SameObject(constraint.Refs[0])
            )
            {
                return null;
            }

            int segment = constraint.Refs[1].Segment;
            return new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase)
            {
                [constraint.Refs[1].Handle] = new HashSet<int> { 2 * segment, 2 * segment + 1 },
            };
        }

        // Of GCTANGENT with a line or an ellipse, AutoCAD 2021 moves the second object picked as it is, the first where the
        // second is fixed: a line along its normal, an ellipse or a circle straight towards the other until they touch. So
        // for one no other constraint ties; the solver finds the constraint met.
        private static KeyValuePair<string, CadShape>? CarriedToTouch(
            CadConstraints.Work work,
            CadGeoConstraint constraint
        )
        {
            if (constraint.Kind != CadGeoKind.Tangent || constraint.Refs.Count != 2)
            {
                return null;
            }

            if (constraint.Refs.Any(r => work.Shapes[r.Handle].Kind == CadShapeKind.Polyline))
            {
                return CarriedSegment(work, constraint);
            }

            bool Fixed(CadRef r) =>
                work.Set.Geometric.Any(g =>
                    g.Kind == CadGeoKind.Fix
                    && string.Equals(g.Refs[0].Handle, r.Handle, StringComparison.OrdinalIgnoreCase)
                );

            int place = !Fixed(constraint.Refs[1]) ? 1 : 0;
            CadRef mover = constraint.Refs[place];
            CadRef still = constraint.Refs[1 - place];

            if (
                Fixed(mover)
                || mover.SameObject(still)
                || work.Set.Geometric.Any(g =>
                    g != constraint
                    && g.Refs.Any(r => r.SameObject(mover))
                    && !(g.Kind == CadGeoKind.Tangent && g.Refs.All(r => IsRound(work, r)))
                )
                || work.Set.Dimensional.Any(d => d.Refs.Any(r => r.SameObject(mover)))
            )
            {
                return null;
            }

            CadShape moving = work.Shapes[mover.Handle];
            CadShape held = RoundOrOwn(work, still);
            int side = constraint.Side >= 0 ? 1 : -1;
            double dx;
            double dy;

            if (moving.Kind == CadShapeKind.Line || held.Kind == CadShapeKind.Line)
            {
                CadShape line = moving.Kind == CadShapeKind.Line ? moving : held;
                CadShape round = moving.Kind == CadShapeKind.Line ? held : moving;
                double[] l = line.Values;
                double[] o = round.Values;
                double length = Math.Sqrt((l[2] - l[0]) * (l[2] - l[0]) + (l[3] - l[1]) * (l[3] - l[1]));

                if (
                    !(length > 0.0)
                    || (
                        round.Kind != CadShapeKind.Circle
                        && round.Kind != CadShapeKind.Arc
                        && round.Kind != CadShapeKind.Ellipse
                    )
                )
                {
                    return null;
                }

                double nx = -(l[3] - l[1]) / length;
                double ny = (l[2] - l[0]) / length;
                double reach =
                    round.Kind == CadShapeKind.Ellipse
                        ? CadConstraintSolver.EllipseReach(o[2] - o[0], o[3] - o[1], o[4], nx, ny)
                        : o[2];
                double across = nx * (o[0] - l[0]) + ny * (o[1] - l[1]);

                // How far the line goes along its normal; the round object goes as far the other way.
                double step = (across - side * reach) * (moving == line ? 1.0 : -1.0);
                dx = step * nx;
                dy = step * ny;
            }
            else if (moving.Kind == CadShapeKind.Ellipse ^ held.Kind == CadShapeKind.Ellipse)
            {
                CadShape ellipse = moving.Kind == CadShapeKind.Ellipse ? moving : held;
                CadShape circle = moving.Kind == CadShapeKind.Ellipse ? held : moving;

                if (circle.Kind != CadShapeKind.Circle && circle.Kind != CadShapeKind.Arc)
                {
                    return null;
                }

                double[] o = ellipse.Values;
                double distance = CadConstraintSolver.EllipseDistance(
                    o[0],
                    o[1],
                    o[2] - o[0],
                    o[3] - o[1],
                    o[4],
                    circle.Values[0],
                    circle.Values[1],
                    out double outX,
                    out double outY
                );
                double step = (side * circle.Values[2] - distance) * (moving == circle ? 1.0 : -1.0);
                dx = step * outX;
                dy = step * outY;
            }
            else if (
                (
                    moving.Kind == CadShapeKind.Arc
                    || work.Set.Geometric.Any(g => g != constraint && g.Refs.Any(r => r.SameObject(mover)))
                )
                && (moving.Kind == CadShapeKind.Circle || moving.Kind == CadShapeKind.Arc)
                && (held.Kind == CadShapeKind.Circle || held.Kind == CadShapeKind.Arc)
            )
            {
                // An arc, or a circle that touches others already, is moved straight towards the one picked, or away from it.
                // A circle without others the solver takes that way of itself; an arc it would open or close instead.
                double ox = moving.Values[0] - held.Values[0];
                double oy = moving.Values[1] - held.Values[1];
                double apart = Math.Sqrt(ox * ox + oy * oy);

                if (!(apart > 0.0))
                {
                    return null;
                }

                double wanted =
                    side == 1 && constraint.Side != 0 || constraint.Side == 0
                        ? moving.Values[2] + held.Values[2]
                        : Math.Abs(moving.Values[2] - held.Values[2]);
                dx = ox * (wanted / apart - 1.0);
                dy = oy * (wanted / apart - 1.0);
            }
            else
            {
                return null;
            }

            double[] values = (double[])moving.Values.Clone();

            for (int i = 0; i < values.Length; i++)
            {
                int axis = CadConstraintSolver.Axis(moving, i);

                if (axis >= 0)
                {
                    values[i] += axis == 0 ? dx : dy;
                }
            }

            return new KeyValuePair<string, CadShape>(mover.Handle, moving.WithValues(values));
        }

        // Whether a tangency brings the centres of two arcs or circles of one radius together, one then lying on the other.
        private static bool LieOnEachOther(CadConstraints.Work work, CadGeoConstraint constraint)
        {
            if (constraint.Kind != CadGeoKind.Tangent || constraint.Side >= 0 || constraint.Refs.Count != 2)
            {
                return false;
            }

            CadShape a = work.Shapes[constraint.Refs[0].Handle].RoundOf(constraint.Refs[0]);
            CadShape b = work.Shapes[constraint.Refs[1].Handle].RoundOf(constraint.Refs[1]);
            return (a.Kind == CadShapeKind.Circle || a.Kind == CadShapeKind.Arc)
                && (b.Kind == CadShapeKind.Circle || b.Kind == CadShapeKind.Arc)
                && Math.Abs(a.Values[2] - b.Values[2]) <= 1E-9 * (a.Values[2] + b.Values[2])
                && Math.Abs(a.Values[0] - b.Values[0]) + Math.Abs(a.Values[1] - b.Values[1]) > 1E-9 * a.Values[2];
        }

        // The vertex two segments of one polyline share; -1 where they are no neighbours, or meet at both their ends.
        private static int SharedVertex(CadConstraints.Work work, IReadOnlyList<CadRef> refs)
        {
            if (refs.Count != 2 || !SameHandle(refs[0].Handle, refs[1].Handle))
            {
                return -1;
            }

            CadShape shape = work.Shapes[refs[0].Handle];

            if (shape.Kind != CadShapeKind.Polyline)
            {
                return -1;
            }

            int a = refs[0].Segment;
            int b = refs[1].Segment;
            bool after = (a + 1) % shape.Vertices == b;
            bool before = (b + 1) % shape.Vertices == a;
            return after == before ? -1 : (after ? b : a);
        }

        // CarriedToTouch where a segment of a polyline is one of the two, as AutoCAD 2021 (60 cases). The second goes as it
        // is, its two vertices alike: a line along its normal, an arc or a circle along the line of centres. Of neighbours the
        // first keeps its line, or its centre, radius and far end, and the vertex they share goes to where they touch: a line
        // from (140, 30) to (170, 30) after an arc of radius 31.25 about (108.75, 30) goes up to y = 61.25, the vertex to
        // (108.75, 61.25). One that a constraint ties is left to the solver.
        private static KeyValuePair<string, CadShape>? CarriedSegment(
            CadConstraints.Work work,
            CadGeoConstraint constraint
        )
        {
            const double Near = 1E-9;

            bool FixedWhole(CadRef r) =>
                work.Set.Geometric.Any(g => g.Kind == CadGeoKind.Fix && !g.Refs[0].IsPoint && g.Refs[0].SameObject(r));

            int place = !FixedWhole(constraint.Refs[1]) ? 1 : 0;
            CadRef mover = constraint.Refs[place];
            CadRef still = constraint.Refs[1 - place];
            CadShape moving = work.Shapes[mover.Handle];
            CadShape held = work.Shapes[still.Handle];

            bool Taken(CadShape s) =>
                s.Kind == CadShapeKind.Line
                || s.Kind == CadShapeKind.Circle
                || s.Kind == CadShapeKind.Arc
                || s.Kind == CadShapeKind.Polyline;

            if (mover.SameObject(still) || FixedWhole(mover) || !Taken(moving) || !Taken(held))
            {
                return null;
            }

            CadShape a = moving.RoundOf(mover);
            CadShape b = held.RoundOf(still);
            bool aRound = a.Kind == CadShapeKind.Circle || a.Kind == CadShapeKind.Arc;
            bool bRound = b.Kind == CadShapeKind.Circle || b.Kind == CadShapeKind.Arc;
            int shared = SharedVertex(work, constraint.Refs);
            GeoPoint2 corner =
                shared < 0 ? default : new GeoPoint2(moving.Values[2 * shared], moving.Values[2 * shared + 1]);

            // A fix of a point at an end of a segment, by whichever object the point was picked.
            bool PinnedAt(GeoPoint2 p) =>
                work.Set.Geometric.Any(g =>
                    IsPointFix(g)
                    && CadConstraintShapes.PointOf(work.Shapes[g.Refs[0].Handle], g.Refs[0]) is GeoPoint2 at
                    && at.DistanceTo(p) <= Near
                );

            // What a segment may carry and go: level, upright and a radius stay as they are.
            bool Tied(CadRef r) =>
                work.Set.Geometric.Any(g =>
                    g != constraint
                    && g.Kind != CadGeoKind.Horizontal
                    && g.Kind != CadGeoKind.Vertical
                    && g.Kind != CadGeoKind.Fix
                    && g.Refs.Any(x => x.SameObject(r))
                    && !(g.Kind == CadGeoKind.Tangent && g.Refs.All(x => IsRound(work, x)))
                )
                || work.Set.Dimensional.Any(d =>
                    d.Kind != CadDimKind.Radius && d.Kind != CadDimKind.Diameter && d.Refs.Any(x => x.SameObject(r))
                );

            bool Ends(CadShape s, CadRef r, out GeoPoint2 from, out GeoPoint2 to)
            {
                from = to = default;

                if (
                    CadConstraintShapes.PointOf(s, r.Of(CadPart.Start)) is not GeoPoint2 p
                    || CadConstraintShapes.PointOf(s, r.Of(CadPart.End)) is not GeoPoint2 q
                )
                {
                    return false;
                }

                from = p;
                to = q;
                return true;
            }

            if (!(aRound || bRound) || Tied(mover) || (shared >= 0 && (Tied(still) || PinnedAt(corner))))
            {
                return null;
            }

            double dx = 0.0;
            double dy = 0.0;
            GeoPoint2 meet = corner;
            GeoPoint2? pivot = null;

            if (moving.Kind != CadShapeKind.Circle && Ends(moving, mover, out GeoPoint2 m0, out GeoPoint2 m1))
            {
                if (PinnedAt(m0) || PinnedAt(m1))
                {
                    // A line after an arc, its far end fixed, turns about that end; any other fixed one the solver moves.
                    if (shared < 0 || aRound || !bRound)
                    {
                        return null;
                    }

                    pivot = m0.DistanceTo(corner) > m1.DistanceTo(corner) ? m0 : m1;
                }
            }

            if (pivot is GeoPoint2 about)
            {
                double ox = about.X - b.Values[0];
                double oy = about.Y - b.Values[1];
                double apart = Math.Sqrt(ox * ox + oy * oy);

                if (!(apart > b.Values[2] + Near))
                {
                    return null;
                }

                // Of the two lines from the point that touch the circle, the one whose touching point is nearer.
                double toward = Math.Atan2(oy, ox);
                double open = Math.Acos(b.Values[2] / apart);

                GeoPoint2 At(double angle) =>
                    new GeoPoint2(
                        b.Values[0] + b.Values[2] * Math.Cos(angle),
                        b.Values[1] + b.Values[2] * Math.Sin(angle)
                    );

                meet =
                    At(toward + open).DistanceTo(corner) <= At(toward - open).DistanceTo(corner)
                        ? At(toward + open)
                        : At(toward - open);
                GeoPoint2 from = mover.Segment == shared ? meet : about;
                GeoPoint2 to = mover.Segment == shared ? about : meet;
                constraint.Side =
                    (to.X - from.X) * (b.Values[1] - from.Y) - (to.Y - from.Y) * (b.Values[0] - from.X) >= 0.0 ? 1 : -1;
            }
            else if (aRound && bRound)
            {
                double ox = a.Values[0] - b.Values[0];
                double oy = a.Values[1] - b.Values[1];
                double apart = Math.Sqrt(ox * ox + oy * oy);

                if (!(apart > Near))
                {
                    return null;
                }

                double outside = a.Values[2] + b.Values[2];
                double inside = Math.Abs(a.Values[2] - b.Values[2]);

                // Where the two ways are as long, AutoCAD 2021 takes the one inside.
                bool within = Math.Abs(apart - inside) <= Math.Abs(apart - outside) + Near * apart;
                double wanted = within ? inside : outside;
                constraint.Side =
                    !within ? 1
                    : (constraint.Refs[0] == mover ? a : b).Values[2] >= (constraint.Refs[0] == mover ? b : a).Values[2]
                        ? -1
                    : -2;
                dx = ox * (wanted / apart - 1.0);
                dy = oy * (wanted / apart - 1.0);

                if (shared >= 0)
                {
                    // Of equal radii the two circles come to lie on each other, every point of them a touching point: the vertex
                    // goes with the second arc.
                    double way = !within || b.Values[2] >= a.Values[2] ? 1.0 : -1.0;
                    meet =
                        within && inside <= Near * outside
                            ? new GeoPoint2(corner.X + dx, corner.Y + dy)
                            : new GeoPoint2(
                                b.Values[0] + way * b.Values[2] * ox / apart,
                                b.Values[1] + way * b.Values[2] * oy / apart
                            );
                }
            }
            else
            {
                CadShape round = aRound ? a : b;

                if (!Ends(aRound ? held : moving, aRound ? still : mover, out GeoPoint2 p, out GeoPoint2 q))
                {
                    return null;
                }

                double length = p.DistanceTo(q);

                if (!(length > Near))
                {
                    return null;
                }

                double nx = -(q.Y - p.Y) / length;
                double ny = (q.X - p.X) / length;
                double cx = round.Values[0];
                double cy = round.Values[1];
                double radius = round.Values[2];
                double across = nx * (cx - p.X) + ny * (cy - p.Y);

                if (shared >= 0 && aRound)
                {
                    // The line stays: the arc touches it at the vertex they share, on the side its centre is nearer to.
                    double side = nx * (cx - corner.X) + ny * (cy - corner.Y) >= -Near ? 1.0 : -1.0;
                    constraint.Side = side > 0.0 ? 1 : -1;
                    dx = corner.X + side * radius * nx - cx;
                    dy = corner.Y + side * radius * ny - cy;
                }
                else
                {
                    double side =
                        shared >= 0 ? (across > Near ? 1.0 : -1.0)
                        : constraint.Side >= 0 ? 1.0
                        : -1.0;
                    constraint.Side = side > 0.0 ? 1 : -1;
                    double step = (across - side * radius) * (aRound ? -1.0 : 1.0);
                    dx = step * nx;
                    dy = step * ny;

                    if (shared >= 0)
                    {
                        meet = new GeoPoint2(cx - side * radius * nx, cy - side * radius * ny);
                    }
                }
            }

            double[] values = (double[])moving.Values.Clone();

            if (moving.Kind == CadShapeKind.Polyline)
            {
                foreach (int vertex in new[] { mover.Segment, (mover.Segment + 1) % moving.Vertices })
                {
                    values[2 * vertex] += dx;
                    values[2 * vertex + 1] += dy;
                }
            }
            else
            {
                for (int i = 0; i < values.Length; i++)
                {
                    int axis = CadConstraintSolver.Axis(moving, i);

                    if (axis >= 0)
                    {
                        values[i] += axis == 0 ? dx : dy;
                    }
                }
            }

            if (shared >= 0)
            {
                values[2 * shared] = meet.X;
                values[2 * shared + 1] = meet.Y;

                // Each arc of the two about its own centre, from its far end to the new vertex, turning the way it did.
                if (
                    !Bend(values, moving, mover.Segment, aRound, a, dx, dy)
                    || !Bend(values, moving, still.Segment, bRound, b, 0.0, 0.0)
                )
                {
                    return null;
                }

                if (!aRound)
                {
                    int far = mover.Segment == shared ? (shared + 1) % moving.Vertices : mover.Segment;
                    var end = new GeoPoint2(values[2 * far], values[2 * far + 1]);
                    GeoPoint2 from = mover.Segment == shared ? meet : end;
                    GeoPoint2 to = mover.Segment == shared ? end : meet;
                    constraint.Side =
                        (to.X - from.X) * (b.Values[1] - from.Y) - (to.Y - from.Y) * (b.Values[0] - from.X) >= 0.0
                            ? 1
                            : -1;
                }
            }

            return CadConstraintShapes.Differ(moving.Values, values)
                ? new KeyValuePair<string, CadShape>(mover.Handle, moving.WithValues(values))
                : null;
        }

        // The bulge of an arc segment whose ends have moved on its circle, the centre gone by (dx, dy); false where the arc
        // would be gone, its ends met.
        private static bool Bend(
            double[] values,
            CadShape shape,
            int segment,
            bool arc,
            CadShape round,
            double dx,
            double dy
        )
        {
            if (!arc)
            {
                return true;
            }

            int end = (segment + 1) % shape.Vertices;
            int bulge = 2 * shape.Vertices + segment;
            double cx = round.Values[0] + dx;
            double cy = round.Values[1] + dy;
            double way = Math.Sign(shape.Values[bulge]);
            double turned =
                way
                * (
                    Math.Atan2(values[2 * end + 1] - cy, values[2 * end] - cx)
                    - Math.Atan2(values[2 * segment + 1] - cy, values[2 * segment] - cx)
                );
            turned -= 2.0 * Math.PI * Math.Floor(turned / (2.0 * Math.PI));

            if (turned < 1E-9 || turned > 2.0 * Math.PI - 1E-9)
            {
                return false;
            }

            values[bulge] = way * Math.Tan(turned / 4.0);
            return true;
        }

        /// <summary>What AutoCAD writes where a constraint is there already on the same objects or points.</summary>
        private static readonly string AlreadyExists = CadTexts.Get(
            "cmd.geometric-constraints.the-constraint-already-exists-on-the"
        );

        // The same objects or points, in any order.
        private static bool SameRefs(IReadOnlyList<CadRef> a, IReadOnlyList<CadRef> b) =>
            a.Count == b.Count && a.All(b.Contains) && b.All(a.Contains);

        private static bool IsHeldByFixesAsked(CadGeoKind kind) =>
            kind == CadGeoKind.Horizontal
            || kind == CadGeoKind.Vertical
            || kind == CadGeoKind.Parallel
            || kind == CadGeoKind.Perpendicular
            || kind == CadGeoKind.Collinear
            || kind == CadGeoKind.Concentric
            || kind == CadGeoKind.Tangent
            || kind == CadGeoKind.EqualLength
            || kind == CadGeoKind.EqualRadius;

        // Whether fixes hold an object: a line or polyline segment fixed whole (unless pointsAlone) or at the points of its two
        // ends, a circle or an arc fixed whole.
        private static bool IsHeldByFixes(CadCommandContext c, CadConstraints.Work work, CadRef r, bool pointsAlone)
        {
            CadShape shape = RoundOrOwn(work, r);
            bool round = shape.Kind == CadShapeKind.Circle || shape.Kind == CadShapeKind.Arc;

            if (!round && shape.Kind != CadShapeKind.Line && shape.Kind != CadShapeKind.Polyline)
            {
                return false;
            }

            if (
                !pointsAlone
                && work.Set.Geometric.Any(g =>
                    g.Kind == CadGeoKind.Fix && !g.Refs[0].IsPoint && g.Refs[0].SameObject(r)
                )
            )
            {
                return true;
            }

            if (round)
            {
                return false;
            }

            var fixedAt = work
                .Set.Geometric.Where(IsPointFix)
                .Select(g => CadConstraintShapes.PointOf(work.Shapes[g.Refs[0].Handle], g.Refs[0]))
                .Where(p => p.HasValue)
                .Select(p => p.Value)
                .ToList();

            return new[] { r.Of(CadPart.Start), r.Of(CadPart.End) }.All(e =>
                CadConstraintShapes.PointOf(shape, e) is GeoPoint2 at
                && fixedAt.Any(f => f.DistanceTo(at) <= c.Session.Tolerance.EqualPoint)
            );
        }

        // How many equations the constraint, in the set already, adds beyond the rank it adds, the constraints left out aside.
        private static int AddedRedundancy(
            CadConstraints.Work work,
            CadGeoConstraint constraint,
            ISet<string> held,
            string anchor,
            IReadOnlyDictionary<string, HashSet<int>> pivotVars,
            Func<CadGeoConstraint, bool> leftOut
        )
        {
            var all = work.Set.Geometric.ToList();
            work.Set.Geometric.RemoveAll(g => g != constraint && leftOut(g));
            CadSolveResult with = CadConstraints.Solve(work, held, anchor, pivotVars: pivotVars);
            work.Set.Geometric.Remove(constraint);
            CadSolveResult without = CadConstraints.Solve(work, held, anchor, pivotVars: pivotVars);
            work.Set.Geometric.Clear();
            work.Set.Geometric.AddRange(all);

            return with.Equations - with.Rank - (without.Equations - without.Rank);
        }

        // In a block with parameters the library writes the constraint, once the objects are moved to meet it.
        private static bool ApplyToBlock(
            CadCommandContext c,
            CadGeoConstraint constraint,
            CadConstraints.Work work = null,
            CadSolveResult result = null
        )
        {
            DxfGeometricConstraintType type;

            switch (constraint.Kind)
            {
                case CadGeoKind.PointOnCurve:
                    type = DxfGeometricConstraintType.Coincident;
                    break;
                case CadGeoKind.EqualLength:
                case CadGeoKind.EqualRadius:
                    type = DxfGeometricConstraintType.Equal;
                    break;
                case CadGeoKind.Smooth:
                    c.Write(CadTexts.Get("cmd.geometric-constraints.a-smooth-constraint-cannot-be-written"));
                    return false;
                default:
                    type = (DxfGeometricConstraintType)
                        Enum.Parse(typeof(DxfGeometricConstraintType), constraint.Kind.ToString());
                    break;
            }

            string blockName = c.Document.BlockEditor?.Name;
            CadEditResult applied = ChangeBlock(c, blockName, type + " constraint", block => // not translated: the name of an edit, read by programs
            {
                try
                {
                    if (result != null)
                    {
                        CadConstraints.CommitToBlock(work, result);
                    }

                    block.AddGeometricConstraint(
                        type,
                        constraint
                            .Refs.Select(r => CadBlockAuthoring.ReferenceOf(c.Document.FindEntity(r.Handle), r))
                            .ToArray()
                    );
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    throw new InvalidOperationException(CadBlockAuthoring.Readable(exception), exception);
                }
            });
            return applied.Succeeded;
        }

        private static Dictionary<string, HashSet<int>> PivotMap(
            CadConstraints.Work work,
            params KeyValuePair<CadRef, CadPart>[] picks
        )
        {
            var map = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<CadRef, CadPart> pick in picks)
            {
                if (pick.Key == null || !work.Shapes.TryGetValue(pick.Key.Handle, out CadShape shape))
                {
                    continue;
                }

                int at = CadConstraints.EndIndex(shape, pick.Key.Segment, pick.Value);

                if (at < 0)
                {
                    continue;
                }

                if (!map.TryGetValue(pick.Key.Handle, out HashSet<int> indices))
                {
                    map[pick.Key.Handle] = indices = new HashSet<int>();
                }

                indices.Add(at);
                indices.Add(at + 1);
            }

            return map.Count == 0 ? null : map;
        }

        private static CadSolveResult PreserveLineLengths(
            CadConstraints.Work work,
            CadGeoConstraint constraint,
            ISet<string> held,
            string anchor,
            IReadOnlyDictionary<string, HashSet<int>> pivotVars,
            CadSolveResult fallback,
            bool tool
        )
        {
            var lines = new List<KeyValuePair<CadRef, double>>();

            void AddLine(CadRef r)
            {
                if (!IsLine(work, r))
                {
                    return;
                }

                CadShape shape = work.Shapes[r.Handle];
                GeoPoint2? p = CadConstraintShapes.PointOf(shape, r.Of(CadPart.Start));
                GeoPoint2? q = CadConstraintShapes.PointOf(shape, r.Of(CadPart.End));

                if (p.HasValue && q.HasValue)
                {
                    double len = (q.Value - p.Value).Length;

                    if (len > 1E-7)
                    {
                        lines.Add(new KeyValuePair<CadRef, double>(r, len));
                    }
                }
            }

            switch (constraint.Kind)
            {
                case CadGeoKind.Horizontal:
                case CadGeoKind.Vertical:
                    if (constraint.Refs.Count == 1)
                    {
                        AddLine(constraint.Refs[0]);
                    }

                    break;
                case CadGeoKind.Parallel:
                case CadGeoKind.Perpendicular:
                case CadGeoKind.Collinear:
                case CadGeoKind.Symmetric:
                    if (
                        constraint.Refs.Count >= 2
                        && IsLine(work, constraint.Refs[0])
                        && IsLine(work, constraint.Refs[1])
                    )
                    {
                        AddLine(constraint.Refs[0]);
                        AddLine(constraint.Refs[1]);
                    }

                    break;

                // The commands carry such a line bodily; a tool's is turned, and as long as it was, as AutoCAD 2021's.
                case CadGeoKind.Tangent when tool:
                    AddLine(constraint.Refs[0]);
                    AddLine(constraint.Refs[1]);
                    break;
                case CadGeoKind.PointOnCurve when tool:
                    AddLine(constraint.Refs[1]);
                    break;
            }

            if (lines.Count == 0)
            {
                return fallback;
            }

            CadSolveResult attempt = CadConstraints.Solve(work, held, anchor, pivotVars: pivotVars, keepLengths: lines);

            if (attempt.Succeeded)
            {
                return attempt;
            }

            if (lines.Count == 2)
            {
                attempt = CadConstraints.Solve(
                    work,
                    held,
                    anchor,
                    pivotVars: pivotVars,
                    keepLengths: new[] { lines[1] }
                );

                if (attempt.Succeeded)
                {
                    return attempt;
                }

                attempt = CadConstraints.Solve(
                    work,
                    held,
                    anchor,
                    pivotVars: pivotVars,
                    keepLengths: new[] { lines[0] }
                );

                if (attempt.Succeeded)
                {
                    return attempt;
                }
            }

            return fallback;
        }

        /// <summary>Makes a tangent remember the side it was made on, and a fix the place it holds, from where the objects stand.</summary>
        private static void ShapeSide(CadConstraints.Work work, CadGeoConstraint constraint)
        {
            if (constraint.Kind == CadGeoKind.Fix)
            {
                constraint.Place = CadConstraints.FixPlace(work.Shapes[constraint.Refs[0].Handle], constraint.Refs[0]);
                return;
            }

            if (constraint.Kind != CadGeoKind.Tangent)
            {
                return;
            }

            CadShape a = RoundOrOwn(work, constraint.Refs[0]);
            CadShape b = RoundOrOwn(work, constraint.Refs[1]);

            // A circle outside an ellipse stands on side 1, inside it on -1; a line by the side of its normal the centre is on.
            if (a.Kind == CadShapeKind.Ellipse || b.Kind == CadShapeKind.Ellipse)
            {
                CadShape ellipse = a.Kind == CadShapeKind.Ellipse ? a : b;
                CadShape with = ellipse == a ? b : a;

                if (with.Kind == CadShapeKind.Circle || with.Kind == CadShapeKind.Arc)
                {
                    double[] o = ellipse.Values;
                    constraint.Side =
                        CadConstraintSolver.EllipseDistance(
                            o[0],
                            o[1],
                            o[2] - o[0],
                            o[3] - o[1],
                            o[4],
                            with.Values[0],
                            with.Values[1],
                            out _,
                            out _
                        ) >= 0.0
                            ? 1
                            : -1;
                    return;
                }
            }

            bool aLine = a.Kind == CadShapeKind.Line || a.Kind == CadShapeKind.Polyline;
            bool bLine = b.Kind == CadShapeKind.Line || b.Kind == CadShapeKind.Polyline;

            if (aLine || bLine)
            {
                CadRef lineRef = aLine ? constraint.Refs[0] : constraint.Refs[1];
                CadShape line = aLine ? a : b;
                CadShape round = aLine ? b : a;
                GeoPoint2 p = CadConstraintShapes.PointOf(line, lineRef.Of(CadPart.Start)).Value;
                GeoPoint2 q = CadConstraintShapes.PointOf(line, lineRef.Of(CadPart.End)).Value;
                double across = (q.X - p.X) * (round.Values[1] - p.Y) - (q.Y - p.Y) * (round.Values[0] - p.X);
                constraint.Side = across >= 0.0 ? 1 : -1;
                return;
            }

            double dist = Math.Sqrt(
                (a.Values[0] - b.Values[0]) * (a.Values[0] - b.Values[0])
                    + (a.Values[1] - b.Values[1]) * (a.Values[1] - b.Values[1])
            );
            double outside = Math.Abs(dist - (a.Values[2] + b.Values[2]));
            double inside = Math.Abs(dist - Math.Abs(a.Values[2] - b.Values[2]));
            constraint.Side = outside <= inside ? 1 : (a.Values[2] >= b.Values[2] ? -1 : -2);
        }

        #endregion

        #region Commands

        private static IEnumerable<CadPrompt> GcCoincident(CadCommandContext c)
        {
            CadConstraints.Work work = ConstraintWork(c, geometric: true);

            if (work == null)
            {
                yield break;
            }

            yield return Asking(
                work,
                CadPrompt.ForEntity(
                    CadTexts.Get("cmd.geometric-constraints.select-first-point"),
                    new[] { "Object", "Autoconstrain" },
                    "Object"
                )
            );

            if (c.Input.Is("Autoconstrain"))
            {
                foreach (CadPrompt p in AutoConstrainBody(c, work, CadConstraintSettings.OnlyCoincident))
                {
                    yield return p;
                }

                yield break;
            }

            if (c.Input.IsNone || c.Input.Is("Object"))
            {
                CadRef curve;

                while (true)
                {
                    yield return Asking(work, CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-object")));

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (PickedRef(c, work, false, out curve, arcs: true))
                    {
                        break;
                    }
                }

                bool multiple = false;

                while (true)
                {
                    yield return multiple
                        ? Asking(work, CadPrompt.ForEntity(CadTexts.Get("cmd.geometric-constraints.select-point")))
                        : Asking(
                            work,
                            CadPrompt.ForEntity(
                                CadTexts.Get("cmd.geometric-constraints.select-point-2"),
                                new[] { "Multiple" }
                            )
                        );

                    if (!multiple && c.Input.Is("Multiple"))
                    {
                        multiple = true;
                        continue;
                    }

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (!PickedRef(c, work, true, out CadRef onIt, arcs: true) || !onIt.IsPoint)
                    {
                        continue;
                    }

                    onIt = NameVertex(work, onIt);
                    ApplyGeometric(
                        c,
                        work,
                        new CadGeoConstraint(CadGeoKind.PointOnCurve, new[] { onIt, curve }),
                        anchorOverride: curve.Handle,
                        pickedSecond: onIt
                    );

                    if (!multiple)
                    {
                        yield break;
                    }

                    work = ConstraintWork(c, beginCommand: false, geometric: true);

                    if (work == null || !work.Take(curve.Handle))
                    {
                        yield break;
                    }
                }
            }

            if (c.Input.Kind != CadInputKind.Selection || !PickedRef(c, work, true, out CadRef first, arcs: true))
            {
                yield break;
            }

            while (true)
            {
                yield return Asking(
                    work,
                    CadPrompt.ForEntity(
                        CadTexts.Get("cmd.geometric-constraints.select-second-point"),
                        new[] { "Object" },
                        "Object"
                    )
                );

                if (c.Input.Is("Object") || c.Input.IsNone)
                {
                    while (true)
                    {
                        yield return Asking(work, CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-object")));

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            yield break;
                        }

                        if (PickedRef(c, work, false, out CadRef curve2, arcs: true))
                        {
                            ApplyGeometric(
                                c,
                                work,
                                new CadGeoConstraint(
                                    CadGeoKind.PointOnCurve,
                                    new[] { NameVertex(work, first), curve2 }
                                ),
                                pickedSecond: curve2
                            );
                            yield break;
                        }
                    }
                }

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                if (PickedRef(c, work, true, out CadRef second))
                {
                    if (first.Equals(second))
                    {
                        c.Write(CadTexts.Get("cmd.geometric-constraints.invalid-selection-select-a-second-point"));
                        continue;
                    }

                    ApplyGeometric(c, work, new CadGeoConstraint(CadGeoKind.Coincident, new[] { first, second }));
                    yield break;
                }
            }
        }

        /// <summary>Asks for two objects of kinds a test says are right, and applies the constraint to them.</summary>
        private static IEnumerable<CadPrompt> Pair(
            CadCommandContext c,
            CadGeoKind kind,
            string name,
            Func<CadConstraints.Work, CadRef, bool> fits,
            string rule,
            Func<CadConstraints.Work, CadRef, CadRef, string> pairRefusal = null
        )
        {
            CadConstraints.Work work = ConstraintWork(c, geometric: true);

            if (work == null)
            {
                yield break;
            }

            CadRef first;
            CadPart firstEnd;

            while (true)
            {
                yield return Asking(
                    work,
                    CadPrompt.ForEntity(CadTexts.Get("cmd.geometric-constraints.select-first-object"))
                );

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                if (!PickedRef(c, work, false, out first, out firstEnd, arcs: true))
                {
                    continue;
                }

                if (fits(work, first))
                {
                    break;
                }

                c.Write(CadTexts.Format("cmd.geometric-constraints.invalid-selection-for", name, rule));
            }

            while (true)
            {
                yield return Asking(
                    work,
                    CadPrompt.ForEntity(CadTexts.Get("cmd.geometric-constraints.select-second-object"))
                );

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                if (!PickedRef(c, work, false, out CadRef second, out CadPart secondEnd, arcs: true))
                {
                    continue;
                }

                if (!fits(work, second))
                {
                    // After a straight first object GCTANGENT asks for a curve, as AutoCAD 2021 writes.
                    string wanted =
                        kind == CadGeoKind.Tangent && IsLine(work, first)
                            ? CadTexts.Get("cmd.geometric-constraints.select-a-circle-arc-or-ellipse")
                            : rule;
                    c.Write(CadTexts.Format("cmd.geometric-constraints.invalid-selection-for", name, wanted));
                    continue;
                }

                if (first.SameObject(second))
                {
                    c.Write(CadTexts.Format("cmd.geometric-constraints.invalid-selection-for-select-a-second", name));
                    continue;
                }

                string bothRefused = pairRefusal?.Invoke(work, first, second);

                if (bothRefused != null)
                {
                    c.Write(CadTexts.Format("cmd.geometric-constraints.invalid-selection-for", name, bothRefused));
                    continue;
                }

                Dictionary<string, HashSet<int>> pivots =
                    kind == CadGeoKind.Parallel || kind == CadGeoKind.Perpendicular
                        ? PivotMap(
                            work,
                            new KeyValuePair<CadRef, CadPart>(first, firstEnd),
                            new KeyValuePair<CadRef, CadPart>(second, secondEnd)
                        )
                        : null;
                ApplyGeometric(c, work, new CadGeoConstraint(kind, new[] { first, second }), pivotVars: pivots);
                yield break;
            }
        }

        private static IEnumerable<CadPrompt> GcParallel(CadCommandContext c) =>
            Pair(
                c,
                CadGeoKind.Parallel,
                "Parallel", // not translated: the keyword of the constraint
                IsAxis,
                CadTexts.Get("cmd.geometric-constraints.select-a-line-segment-polyline-segment")
            );

        private static IEnumerable<CadPrompt> GcPerpendicular(CadCommandContext c) =>
            Pair(
                c,
                CadGeoKind.Perpendicular,
                "Perpendicular", // not translated: the keyword of the constraint
                IsAxis,
                CadTexts.Get("cmd.geometric-constraints.select-a-line-segment-polyline-segment")
            );

        private static IEnumerable<CadPrompt> GcConcentric(CadCommandContext c) =>
            Pair(
                c,
                CadGeoKind.Concentric,
                "Concentric",
                IsCenterable,
                CadTexts.Get("cmd.geometric-constraints.select-a-circle-arc-or-ellipse")
            );

        private static IEnumerable<CadPrompt> GcTangent(CadCommandContext c) =>
            Pair(
                c,
                CadGeoKind.Tangent,
                "Tangent", // not translated: the keyword of the constraint
                (w, r) => IsLine(w, r) || IsCenterable(w, r),
                CadTexts.Get("cmd.geometric-constraints.select-a-line-polyline-segment-circle"),
                (w, a, b) =>
                    IsLine(w, a) && IsLine(w, b)
                        ? CadTexts.Get("cmd.geometric-constraints.select-a-circle-arc-or-ellipse")
                        : null
            );

        private static IEnumerable<CadPrompt> GcSmooth(CadCommandContext c)
        {
            CadConstraints.Work work = ConstraintWork(c, geometric: true);

            if (work == null)
            {
                yield break;
            }

            CadRef first = null;

            while (first == null)
            {
                yield return Asking(
                    work,
                    CadPrompt.ForEntity(CadTexts.Get("cmd.geometric-constraints.select-first-spline-curve"))
                );

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                if (!PickedRef(c, work, false, out CadRef picked))
                {
                    continue;
                }

                if (work.Shapes[picked.Handle].Kind != CadShapeKind.Spline)
                {
                    c.Write(CadTexts.Get("cmd.geometric-constraints.invalid-selection-for-smooth-select-a"));
                    continue;
                }

                first = picked;
            }

            CadRef second = null;

            while (second == null)
            {
                yield return Asking(
                    work,
                    CadPrompt.ForEntity(CadTexts.Get("cmd.geometric-constraints.select-second-curve"))
                );

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                if (!PickedRef(c, work, false, out CadRef picked))
                {
                    continue;
                }

                if (!IsSmoothCurve(work, picked) || picked.SameObject(first))
                {
                    c.Write(CadTexts.Get("cmd.geometric-constraints.invalid-selection-for-smooth-select-a-2"));
                    continue;
                }

                second = picked;
            }

            // Join the nearest pair of endpoints between the two curves.
            CadRef bestA = first.Of(CadPart.End);
            CadRef bestB = second.Of(CadPart.Start);
            double bestDist = double.MaxValue;

            foreach (CadPart pa in new[] { CadPart.Start, CadPart.End })
            {
                GeoPoint2? pA = CadConstraintShapes.PointOf(work.Shapes[first.Handle], first.Of(pa));

                if (!pA.HasValue)
                {
                    continue;
                }

                foreach (CadPart pb in new[] { CadPart.Start, CadPart.End })
                {
                    GeoPoint2? pB = CadConstraintShapes.PointOf(work.Shapes[second.Handle], second.Of(pb));

                    if (!pB.HasValue)
                    {
                        continue;
                    }

                    double d = (pA.Value - pB.Value).Length;

                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestA = first.Of(pa);
                        bestB = second.Of(pb);
                    }
                }
            }

            // When smoothing a spline to a rigid curve (arc, line or polyline), keep the rigid curve anchored so the spline adapts.
            string anchorOverride = work.Shapes[second.Handle].Kind != CadShapeKind.Spline ? second.Handle : null;
            ApplyGeometric(
                c,
                work,
                new CadGeoConstraint(CadGeoKind.Smooth, new[] { bestA, bestB }),
                anchorOverride: anchorOverride
            );
        }

        private static IEnumerable<CadPrompt> GcCollinear(CadCommandContext c) =>
            Multi(
                c,
                CadGeoKind.Collinear,
                "Collinear", // not translated: the keyword of the constraint
                IsAxis,
                CadTexts.Get("cmd.geometric-constraints.select-a-line-segment-polyline-segment")
            );

        private static IEnumerable<CadPrompt> GcEqual(CadCommandContext c)
        {
            CadConstraints.Work work = ConstraintWork(c, geometric: true);

            if (work == null)
            {
                yield break;
            }

            foreach (
                CadPrompt p in MultiOn(
                    c,
                    work,
                    null,
                    "Equal", // not translated: the keyword of the constraint
                    (w, r) => IsLine(w, r) || IsRound(w, r),
                    CadTexts.Get("cmd.geometric-constraints.select-a-line-circle-or-arc")
                )
            )
            {
                yield return p;
            }
        }

        private static IEnumerable<CadPrompt> Multi(
            CadCommandContext c,
            CadGeoKind kind,
            string name,
            Func<CadConstraints.Work, CadRef, bool> fits,
            string rule
        )
        {
            CadConstraints.Work work = ConstraintWork(c, geometric: true);

            if (work == null)
            {
                yield break;
            }

            foreach (CadPrompt p in MultiOn(c, work, kind, name, fits, rule))
            {
                yield return p;
            }
        }

        /// <summary>
        /// Collinear and Equal: a first object and a second, or with Multiple a first and then as many others as are picked
        /// until Enter, each made as the first.
        /// </summary>
        private static IEnumerable<CadPrompt> MultiOn(
            CadCommandContext c,
            CadConstraints.Work work,
            CadGeoKind? kind,
            string name,
            Func<CadConstraints.Work, CadRef, bool> fits,
            string rule
        )
        {
            bool multiple = false;
            CadRef first = null;

            while (first == null)
            {
                yield return Asking(
                    work,
                    CadPrompt.ForEntity(
                        CadTexts.Get("cmd.geometric-constraints.select-first-object"),
                        multiple ? null : new[] { "Multiple" }
                    )
                );

                if (c.Input.Is("Multiple"))
                {
                    multiple = true;
                    continue;
                }

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                if (!PickedRef(c, work, false, out CadRef picked, arcs: true))
                {
                    continue;
                }

                if (!fits(work, picked))
                {
                    c.Write(CadTexts.Format("cmd.geometric-constraints.invalid-selection-for", name, rule));
                    continue;
                }

                first = picked;
            }

            bool anyLengthEqual = false;
            string multiPrompt =
                kind == CadGeoKind.Collinear
                    ? CadTexts.Get("cmd.geometric-constraints.select-object-to-make-collinear-to")
                    : CadTexts.Get("cmd.geometric-constraints.select-object-to-make-equal-to");

            while (true)
            {
                yield return Asking(
                    work,
                    CadPrompt.ForEntity(
                        multiple ? multiPrompt : CadTexts.Get("cmd.geometric-constraints.select-second-object")
                    )
                );

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    if (multiple && anyLengthEqual)
                    {
                        c.Write(CadTexts.Get("cmd.geometric-constraints.length-of-objects-made-equal"));
                    }

                    yield break;
                }

                if (!PickedRef(c, work, false, out CadRef second, arcs: true))
                {
                    continue;
                }

                if (!fits(work, second) || first.SameObject(second))
                {
                    c.Write(
                        first.SameObject(second)
                            ? CadTexts.Format("cmd.geometric-constraints.invalid-selection-for-select-a-second", name)
                            : CadTexts.Format("cmd.geometric-constraints.invalid-selection-for", name, rule)
                    );
                    continue;
                }

                CadGeoKind made = kind ?? (IsRound(work, first) ? CadGeoKind.EqualRadius : CadGeoKind.EqualLength);

                if ((made == CadGeoKind.EqualRadius) != IsRound(work, second) && kind == null)
                {
                    c.Write(CadTexts.Format("cmd.geometric-constraints.invalid-selection-for-select-an-object", name));
                    continue;
                }

                if (
                    ApplyGeometric(c, work, new CadGeoConstraint(made, new[] { first, second }))
                    && made == CadGeoKind.EqualLength
                )
                {
                    anyLengthEqual = true;
                }

                if (!multiple)
                {
                    yield break;
                }

                // The work is read again: the objects moved.
                work = ConstraintWork(c, beginCommand: false, geometric: true);

                if (work == null || !work.Take(first.Handle))
                {
                    if (anyLengthEqual)
                    {
                        c.Write(CadTexts.Get("cmd.geometric-constraints.length-of-objects-made-equal"));
                    }

                    yield break;
                }
            }
        }

        private static IEnumerable<CadPrompt> GcFix(CadCommandContext c)
        {
            CadConstraints.Work work = ConstraintWork(c, geometric: true);

            if (work == null)
            {
                yield break;
            }

            yield return Asking(
                work,
                CadPrompt.ForEntity(
                    CadTexts.Get("cmd.geometric-constraints.select-point-2"),
                    new[] { "Object" },
                    "Object"
                )
            );

            if (c.Input.IsNone || c.Input.Is("Object"))
            {
                while (true)
                {
                    yield return Asking(work, CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-object")));

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (!PickedRef(c, work, false, out CadRef whole, arcs: true))
                    {
                        continue;
                    }

                    // Fixing an object holds its underlying infinite curve (line for a line/polyline segment, centre and
                    // radius for a circle or arc) as one constraint and one undo step, matching AutoCAD 2021.
                    ApplyGeometric(
                        c,
                        work,
                        new CadGeoConstraint(CadGeoKind.Fix, new[] { whole }),
                        allowPartialRank: true
                    );
                    yield break;
                }
            }

            if (c.Input.Kind == CadInputKind.Selection && PickedRef(c, work, true, out CadRef point))
            {
                point = NameVertex(work, point);
                ApplyGeometric(c, work, new CadGeoConstraint(CadGeoKind.Fix, new[] { point }), allowPartialRank: true);
            }
        }

        private static IEnumerable<CadPrompt> GcLevel(CadCommandContext c, bool horizontal)
        {
            CadConstraints.Work work = ConstraintWork(c, geometric: true);

            if (work == null)
            {
                yield break;
            }

            string name = horizontal ? "Horizontal" : "Vertical";
            CadGeoKind kind = horizontal ? CadGeoKind.Horizontal : CadGeoKind.Vertical;

            while (true)
            {
                yield return Asking(
                    work,
                    CadPrompt.ForEntity(
                        CadTexts.Get("cmd.geometric-constraints.select-an-object"),
                        new[] { "2Points" },
                        "2Points"
                    )
                );

                if (c.Input.Kind == CadInputKind.Selection)
                {
                    if (!PickedRef(c, work, false, out CadRef line, out CadPart pickedEnd))
                    {
                        continue;
                    }

                    if (!IsAxis(work, line))
                    {
                        c.Write(CadTexts.Format("cmd.geometric-constraints.invalid-selection-for-select-a-line", name));
                        continue;
                    }

                    Dictionary<string, HashSet<int>> pivots = PivotMap(
                        work,
                        new KeyValuePair<CadRef, CadPart>(line, pickedEnd)
                    );
                    ApplyGeometric(c, work, new CadGeoConstraint(kind, new[] { line }), pivotVars: pivots);
                    yield break;
                }

                break;
            }

            if (!c.Input.IsNone && !c.Input.Is("2Points"))
            {
                yield break;
            }

            CadRef first = null;

            while (first == null)
            {
                yield return Asking(
                    work,
                    CadPrompt.ForEntity(CadTexts.Get("cmd.geometric-constraints.select-first-point"))
                );

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                PickedRef(c, work, true, out first);
            }

            while (true)
            {
                yield return Asking(
                    work,
                    CadPrompt.ForEntity(CadTexts.Get("cmd.geometric-constraints.select-second-point"))
                );

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                if (PickedRef(c, work, true, out CadRef second))
                {
                    if (first.Equals(second))
                    {
                        c.Write(
                            CadTexts.Format("cmd.geometric-constraints.invalid-selection-for-select-a-second-2", name)
                        );
                        continue;
                    }

                    ApplyGeometric(c, work, new CadGeoConstraint(kind, new[] { first, second }));
                    yield break;
                }
            }
        }

        private static IEnumerable<CadPrompt> GcSymmetric(CadCommandContext c)
        {
            CadConstraints.Work work = ConstraintWork(c, geometric: true);

            if (work == null)
            {
                yield break;
            }

            yield return Asking(
                work,
                CadPrompt.ForEntity(
                    CadTexts.Get("cmd.geometric-constraints.select-first-object"),
                    new[] { "2Points" },
                    "2Points"
                )
            );

            CadRef first = null;
            CadRef second = null;

            if (c.Input.Kind == CadInputKind.Selection)
            {
                if (!PickedRef(c, work, false, out first))
                {
                    yield break;
                }

                while (second == null)
                {
                    yield return Asking(
                        work,
                        CadPrompt.ForEntity(CadTexts.Get("cmd.geometric-constraints.select-second-object"))
                    );

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (PickedRef(c, work, false, out CadRef picked))
                    {
                        if (picked.SameObject(first) || (IsLine(work, first) != IsLine(work, picked)))
                        {
                            c.Write(CadTexts.Get("cmd.geometric-constraints.invalid-selection-for-symmetric-select-a"));
                            continue;
                        }

                        second = picked;
                    }
                }
            }
            else if (c.Input.IsNone || c.Input.Is("2Points"))
            {
                while (first == null)
                {
                    yield return Asking(
                        work,
                        CadPrompt.ForEntity(CadTexts.Get("cmd.geometric-constraints.select-first-point"))
                    );

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    PickedRef(c, work, true, out first);
                }

                while (second == null)
                {
                    yield return Asking(
                        work,
                        CadPrompt.ForEntity(CadTexts.Get("cmd.geometric-constraints.select-second-point"))
                    );

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (PickedRef(c, work, true, out CadRef picked) && !picked.Equals(first))
                    {
                        second = picked;
                    }
                }
            }
            else
            {
                yield break;
            }

            while (true)
            {
                yield return Asking(
                    work,
                    CadPrompt.ForEntity(CadTexts.Get("cmd.geometric-constraints.select-symmetry-line"))
                );

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                if (!PickedRef(c, work, false, out CadRef axis))
                {
                    continue;
                }

                if (!IsLine(work, axis) || axis.SameObject(first) || axis.SameObject(second))
                {
                    c.Write(CadTexts.Get("cmd.geometric-constraints.invalid-selection-for-symmetric-select-a-2"));
                    continue;
                }

                ApplyGeometric(c, work, new CadGeoConstraint(CadGeoKind.Symmetric, new[] { first, second, axis }));
                yield break;
            }
        }

        private static IEnumerable<CadPrompt> GeomConstraint(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.geometric-constraints.enter-constraint-type"),
                new[]
                {
                    "Horizontal",
                    "Vertical",
                    "Perpendicular",
                    "PArallel",
                    "Tangent",
                    "SMooth",
                    "Coincident",
                    "CONcentric",
                    "COLlinear",
                    "Symmetric",
                    "Equal",
                    "Fix",
                },
                "Coincident"
            );

            string chosen = c.Input.IsNone ? "Coincident" : c.Input.Text;
            IEnumerable<CadPrompt> body;

            switch (chosen)
            {
                case "Horizontal":
                    body = GcLevel(c, true);
                    break;
                case "Vertical":
                    body = GcLevel(c, false);
                    break;
                case "Perpendicular":
                    body = GcPerpendicular(c);
                    break;
                case "PArallel":
                    body = GcParallel(c);
                    break;
                case "Tangent":
                    body = GcTangent(c);
                    break;
                case "SMooth":
                    body = GcSmooth(c);
                    break;
                case "CONcentric":
                    body = GcConcentric(c);
                    break;
                case "COLlinear":
                    body = GcCollinear(c);
                    break;
                case "Symmetric":
                    body = GcSymmetric(c);
                    break;
                case "Equal":
                    body = GcEqual(c);
                    break;
                case "Fix":
                    body = GcFix(c);
                    break;
                default:
                    body = GcCoincident(c);
                    break;
            }

            foreach (CadPrompt prompt in body)
            {
                yield return prompt;
            }
        }

        #endregion
    }
}
