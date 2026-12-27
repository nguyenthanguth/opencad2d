using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    public static partial class CadBoundaryFinder
    {
        /// <summary>
        /// The most two open objects selected may stand apart in height where they meet and still be joined: AutoCAD 2021 joins
        /// ends 5E-7 apart and not ends 1.5E-6 apart (accoreconsole, <c>-HATCH</c> Select objects, 2026-12-27).
        /// </summary>
        private const double MaxStep = 1E-6;

        /// <summary>
        /// The object as its plan where the reader of boundaries takes none of it as it stands, as AutoCAD 2021's Select objects
        /// takes it: a circle 30 round tilted 30 degrees is the ellipse 30 by 25.98 it looks like from above, a polyline with
        /// arcs in a tilted plane the lines and elliptic arcs, a 3D polyline that climbs its points on the floor. False where
        /// the object is read as it is, which is every object that was read before. <paramref name="flat"/> is null, and
        /// <paramref name="parts"/> too, for one seen edge on; a polyline gives its parts, each with the line or arc it is the
        /// plan of, whose heights its ends keep.
        /// </summary>
        private static bool TryPlan(
            DxfEntity entity,
            Tolerance tolerance,
            out DxfEntity flat,
            out List<(DxfEntity Flat, DxfEntity Source)> parts,
            out bool closed
        )
        {
            flat = null;
            parts = null;
            closed = false;
            double floor = tolerance.EqualPoint;

            switch (entity)
            {
                case DxfLine line:
                    GeoPoint3 start = line.StartPoint;
                    GeoPoint3 end = line.EndPoint;

                    if (!Climbs(end.Z - start.Z, end.X - start.X, end.Y - start.Y, floor))
                    {
                        return false;
                    }

                    var lowered = (DxfLine)line.Clone();
                    lowered.StartPoint = new GeoPoint3(start.X, start.Y, 0.0);
                    lowered.EndPoint = new GeoPoint3(end.X, end.Y, 0.0);
                    flat = lowered;
                    return true;
                case DxfCircle circle when Tilts(circle.Normal):
                    CadFlatten.OcsAxes(circle.Normal, out GeoVector3 u, out GeoVector3 v);
                    flat = PlanEllipse(circle.Center, u * circle.Radius, v * circle.Radius, 0.0, 2.0 * Math.PI, floor);
                    return true;
                case DxfArc arc when Tilts(arc.Normal) && !DisplayBuilder.IsUnswept(arc):
                    CadFlatten.OcsAxes(arc.Normal, out GeoVector3 au, out GeoVector3 av);
                    double sweep = CadGrips.Sweep(arc.StartAngle, arc.EndAngle);
                    flat = PlanEllipse(arc.Center, au * arc.Radius, av * arc.Radius, arc.StartAngle, sweep, floor);
                    return true;
                // The reader takes an ellipse on the Z axis to the bit alone: one a hair off it, as AutoCAD 2021 writes some
                // (0.9999999999999998), is laid on it here.
                case DxfEllipse ellipse
                    when Math.Abs(ellipse.Normal.X) > 0.0
                        || Math.Abs(ellipse.Normal.Y) > 0.0
                        || Math.Abs(Math.Abs(ellipse.Normal.Z) - 1.0) > 0.0:
                    GeoVector3 across =
                        ellipse.Normal.Normalize().CrossProduct(ellipse.MajorAxis) * ellipse.RadiusRatio;
                    double swept = ellipse.Closed ? 2.0 * Math.PI : ellipse.EndParam - ellipse.StartParam;

                    while (swept <= 0.0)
                    {
                        swept += 2.0 * Math.PI;
                    }

                    flat = PlanEllipse(ellipse.Center, ellipse.MajorAxis, across, ellipse.StartParam, swept, floor);
                    return true;
                case DxfSpline spline when !TryLevel(spline, floor, out _):
                    GeoSpline3 curve = spline.ToGeoSpline3();

                    // One on no plane, or along one line, is projected as it is read; one on the floor is read as it is.
                    if (curve.ControlPoints.All(p => Math.Abs(p.Z) <= floor) || IsProjected(curve.ControlPoints, floor))
                    {
                        return false;
                    }

                    PlanOf(curve, out GeoSpline3 onFloor);
                    var copy = (DxfSpline)spline.Clone();
                    copy.SetNurbsData(
                        onFloor.Degree,
                        onFloor.IsRational,
                        spline.Closed,
                        spline.IsPeriodic,
                        onFloor.ControlPoints,
                        onFloor.Knots,
                        onFloor.IsRational ? onFloor.Weights : null
                    );
                    flat = copy;
                    return true;
                case DxfPolyline3d space when space.PolyType == DxfPoly3dType.SimplePoly:
                    List<DxfPolylineVertex3d> vertices = space.Cast<DxfPolylineVertex3d>().ToList();

                    if (
                        vertices.Count == 0
                        || vertices.All(p => Math.Abs(p.Position.Z - vertices[0].Position.Z) <= floor)
                    )
                    {
                        return false;
                    }

                    closed = space.Closed;
                    parts = new List<(DxfEntity, DxfEntity)>();
                    int sides = closed ? vertices.Count : vertices.Count - 1;

                    for (int i = 0; i < sides; i++)
                    {
                        var side = new DxfLine(vertices[i].Position, vertices[(i + 1) % vertices.Count].Position);
                        AddPlanLine(parts, side, floor);
                    }

                    return true;
                case DxfPolyline polyline when Tilts(polyline.Normal):
                    closed = polyline.Closed;
                    parts = PlanParts(polyline, floor);
                    return true;
                case DxfPolyline2d old when Tilts(old.Normal):
                    closed = old.Closed;
                    parts = PlanParts(old, floor);
                    return true;
                default:
                    return false;
            }

            bool Tilts(GeoVector3 normal) => !normal.IsParallelTo(GeoVector3.ZAxis, tolerance);
        }

        // The plan of a line, with the line itself; none for one seen as a point.
        private static void AddPlanLine(List<(DxfEntity Flat, DxfEntity Source)> parts, DxfLine side, double floor)
        {
            var from = new GeoPoint3(side.StartPoint.X, side.StartPoint.Y, 0.0);
            var to = new GeoPoint3(side.EndPoint.X, side.EndPoint.Y, 0.0);

            if (from.DistanceTo(to) > floor)
            {
                parts.Add((new DxfLine(from, to), side));
            }
        }

        // The plan of each line and arc of a polyline in a tilted plane, in its order; the ones seen as a point left out.
        private static List<(DxfEntity Flat, DxfEntity Source)> PlanParts(DxfEntity polyline, double floor)
        {
            var parts = new List<(DxfEntity, DxfEntity)>();

            foreach (DxfEntity part in polyline.Explode())
            {
                if (part is DxfLine side)
                {
                    AddPlanLine(parts, side, floor);
                }
                else if (part is DxfArc arc)
                {
                    CadFlatten.OcsAxes(arc.Normal, out GeoVector3 u, out GeoVector3 v);
                    DxfEntity seen = PlanEllipse(
                        arc.Center,
                        u * arc.Radius,
                        v * arc.Radius,
                        arc.StartAngle,
                        CadGrips.Sweep(arc.StartAngle, arc.EndAngle),
                        floor
                    );

                    if (seen != null)
                    {
                        parts.Add((seen, arc));
                    }
                }
            }

            return parts;
        }

        /// <summary>
        /// The plan of the curve centre + u cos t + v sin t for t from <paramref name="from"/> through <paramref name="sweep"/>:
        /// the ellipse on the floor, on the normal of the drawing, its parameters counted from its major axis; null where it is
        /// seen edge on.
        /// </summary>
        private static DxfEllipse PlanEllipse(
            GeoPoint3 centre,
            GeoVector3 u,
            GeoVector3 v,
            double from,
            double sweep,
            double floor
        )
        {
            double uu = u.X * u.X + u.Y * u.Y;
            double vv = v.X * v.X + v.Y * v.Y;
            double uv = u.X * v.X + u.Y * v.Y;
            double turn = 0.5 * Math.Atan2(2.0 * uv, uu - vv);
            double cos = Math.Cos(turn);
            double sin = Math.Sin(turn);
            var major = new GeoVector3(u.X * cos + v.X * sin, u.Y * cos + v.Y * sin, 0.0);
            var minor = new GeoVector3(v.X * cos - u.X * sin, v.Y * cos - u.Y * sin, 0.0);

            if (!(minor.Length > floor))
            {
                return null;
            }

            // Seen from below the curve runs clockwise: its parameters are counted the other way, from its other end.
            double start = major.X * minor.Y - major.Y * minor.X > 0.0 ? from - turn : turn - from - sweep;
            bool whole = sweep >= 2.0 * Math.PI - 1E-9;
            start = whole ? 0.0 : start - 2.0 * Math.PI * Math.Floor(start / (2.0 * Math.PI));
            double end = whole ? 2.0 * Math.PI : start + sweep;

            if (end > 2.0 * Math.PI)
            {
                end -= 2.0 * Math.PI;
            }

            var seen = new DxfEllipse(
                new GeoPoint3(centre.X, centre.Y, 0.0),
                GeoVector3.ZAxis,
                major,
                Math.Min(1.0, minor.Length / major.Length),
                0.0,
                2.0 * Math.PI
            );

            // Parameters, not the angles the constructor takes.
            if (!whole)
            {
                seen.StartParam = start;
                seen.EndParam = end;
            }

            return seen;
        }

        /// <summary>
        /// The ends put at one height, so that the plan alone joins the pieces, as AutoCAD 2021 joins them for a pattern: all
        /// but those that meet, one through another, nothing but 3D polylines. Four level 3D polylines of one side round a
        /// square at heights 0, 5, 9 and 2 close nothing; with a line for the fourth they do.
        /// </summary>
        private static void Level(List<OpenPiece> pieces, double tol)
        {
            int[] from = EndNodes(pieces, tol, out int[] to, out int nodes);
            var root = Enumerable.Range(0, nodes).ToArray();

            int Root(int node)
            {
                while (root[node] != node)
                {
                    node = root[node] = root[root[node]];
                }

                return node;
            }

            for (int i = 0; i < pieces.Count; i++)
            {
                root[Root(from[i])] = Root(to[i]);
            }

            var mixed = new bool[nodes];

            for (int i = 0; i < pieces.Count; i++)
            {
                mixed[Root(from[i])] |= pieces[i].Chains;
            }

            for (int i = 0; i < pieces.Count; i++)
            {
                if (mixed[Root(from[i])])
                {
                    pieces[i].StartZ = 0.0;
                    pieces[i].EndZ = 0.0;
                }
            }
        }

        // The heights an open piece had at its two ends, in the piece's own order, before it was laid on the floor.
        private static OpenPiece WithHeights(OpenPiece piece, DxfEntity entity, bool chains)
        {
            if (piece != null && entity is DxfCurve curve)
            {
                GeoPoint3 a = curve.StartPoint;
                GeoPoint3 b = curve.EndPoint;
                bool turned =
                    piece.Start.DistanceTo(new GeoPoint2(a.X, a.Y)) > piece.Start.DistanceTo(new GeoPoint2(b.X, b.Y));
                piece.StartZ = turned ? b.Z : a.Z;
                piece.EndZ = turned ? a.Z : b.Z;
                piece.Chains = chains;
            }

            return piece;
        }

        /// <summary>
        /// The heights the ends of the open pieces are joined by for a solid or gradient fill: AutoCAD 2021 then joins ends that meet in plan only where they meet
        /// in height too, within <see cref="MaxStep"/>, unless the objects were selected head to tail all round, each starting
        /// in plan where the one before it ends, the first after the last, with no 3D polyline among them: then their heights do
        /// not count. Four lines at heights 0, 5, 9 and 2 selected round a square close it; selected the other way round they do
        /// not. Heights are given back scaled so that the point tolerance stands for <see cref="MaxStep"/>. False where every
        /// height is one, and the plan alone joins them.
        /// </summary>
        private static bool JoinHeights(List<OpenPiece> pieces, double tol, GeoPoint3[] starts, GeoPoint3[] ends)
        {
            int count = pieces.Count;
            double low = Math.Min(pieces.Min(p => p.StartZ), pieces.Min(p => p.EndZ));
            double high = Math.Max(pieces.Max(p => p.StartZ), pieces.Max(p => p.EndZ));
            bool round = true;

            for (int i = 0; round && high - low > MaxStep && i < count; i++)
            {
                OpenPiece next = pieces[(i + 1) % count];
                round = pieces[i].Chains && pieces[i].End.DistanceTo(next.Start) <= tol;
            }

            bool stepped = !round;
            double scale = stepped ? tol / MaxStep : 0.0;

            for (int i = 0; i < count; i++)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                starts[i] = new GeoPoint3(pieces[i].Start.X, pieces[i].Start.Y, (pieces[i].StartZ - low) * scale);
                ends[i] = new GeoPoint3(pieces[i].End.X, pieces[i].End.Y, (pieces[i].EndZ - low) * scale);
            }

            return stepped;
        }

        // The node each piece starts at, and ends at, by the plan alone; nodes is above every node's number.
        private static int[] EndNodes(List<OpenPiece> pieces, double tol, out int[] to, out int nodes)
        {
            int count = pieces.Count;
            var starts = new GeoPoint3[count];
            var ends = new GeoPoint3[count];

            for (int i = 0; i < count; i++)
            {
                starts[i] = new GeoPoint3(pieces[i].Start.X, pieces[i].Start.Y, 0.0);
                ends[i] = new GeoPoint3(pieces[i].End.X, pieces[i].End.Y, 0.0);
            }

            nodes = Math.Max(ClusterEndpoints(starts, ends, tol, out int[] from, out to), 2 * count);
            return from;
        }

        // Which pieces have an end that meets another piece's in plan: one left over for a step in height is among them.
        private static bool[] MetInPlan(List<OpenPiece> pieces, double tol)
        {
            int count = pieces.Count;
            int[] from = EndNodes(pieces, tol, out int[] to, out int nodes);
            var others = new int[nodes];

            for (int i = 0; i < count; i++)
            {
                others[from[i]]++;

                if (to[i] != from[i])
                {
                    others[to[i]]++;
                }
            }

            return Enumerable.Range(0, count).Select(i => others[from[i]] > 1 || others[to[i]] > 1).ToArray();
        }
    }
}
