using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Dimensions tied to the vertices of a 3D polyline, as AutoCAD 2021 ties them (measured in its console): a reference names
    /// the polyline and the vertex a segment starts at (two groups 331), and the point is on that segment at the reference's
    /// parameter, 0 at the vertex and 1 at the next one. A dimension of the first segment of a 3D polyline from (0, 0, 0) to
    /// (100, 0, 10) names the first vertex twice, at parameters 0 and 1; a moved vertex takes it along.
    /// </summary>
    internal static partial class CadDimAssociation
    {
        /// <summary>The segments of a 3D polyline, each with the vertex it starts at; none of a spline-fitted one.</summary>
        private static IEnumerable<(DxfPolylineVertex3d Start, GeoPoint3 A, GeoPoint3 B)> SegmentsOf(DxfPolyline3d path)
        {
            if (path.PolyType != DxfPoly3dType.SimplePoly)
            {
                yield break;
            }

            List<DxfPolylineVertex3d> vertices = path.ToList();
            int count = path.Closed ? vertices.Count : vertices.Count - 1;

            for (int i = 0; i < count; i++)
            {
                yield return (vertices[i], vertices[i].Position, vertices[(i + 1) % vertices.Count].Position);
            }
        }

        /// <summary>The segment a vertex of a 3D polyline starts, as a line; null where the vertex is gone or starts none.</summary>
        private static DxfLine SegmentFrom(DxfPolyline3d path, string vertex)
        {
            foreach ((DxfPolylineVertex3d start, GeoPoint3 a, GeoPoint3 b) in SegmentsOf(path))
            {
                if (DxfDatabase.SameHandle(start.Handle, vertex))
                {
                    return new DxfLine(a, b);
                }
            }

            return null;
        }

        /// <summary>The segment of a 3D polyline nearest a point in plan, the first of two as near; false where it has none.</summary>
        internal static bool TrySegmentAt(
            DxfPolyline3d path,
            GeoPoint2 at,
            out DxfPolylineVertex3d start,
            out DxfLine segment
        )
        {
            start = null;
            segment = null;
            double nearest = double.MaxValue;

            foreach ((DxfPolylineVertex3d vertex, GeoPoint3 a, GeoPoint3 b) in SegmentsOf(path))
            {
                double far = FromSegment(at, a, b, out _);

                if (far < nearest - Tolerance.Default.EqualPoint)
                {
                    nearest = far;
                    start = vertex;
                    segment = new DxfLine(a, b);
                }
            }

            return segment != null;
        }

        /// <summary>The two references of a dimension of a whole segment of a 3D polyline, its start and its end.</summary>
        internal static DxfOsnapPointRef[] SegmentEnds(
            DxfPolyline3d path,
            DxfPolylineVertex3d start,
            DxfLine segment
        ) =>
            new[]
            {
                OnVertex(0, DxfOsnapType.StartPoint, path, start, 0.0, segment.StartPoint),
                OnVertex(1, DxfOsnapType.Endpoint, path, start, 1.0, segment.EndPoint),
            };

        /// <summary>
        /// The reference a snap gives on a 3D polyline: an end or a middle of the first segment that has it, or the nearest
        /// point, the foot of a perpendicular on a segment; null for another snap.
        /// </summary>
        private static DxfOsnapPointRef OnPolyline3d(
            int pointIndex,
            CadSnapResult snap,
            DxfPolyline3d path,
            GeoPoint2? from,
            DxfOsnapPointRef fromTied
        )
        {
            double least = Tolerance.Default.EqualPoint;

            foreach ((DxfPolylineVertex3d vertex, GeoPoint3 a, GeoPoint3 b) in SegmentsOf(path))
            {
                double far = FromSegment(snap.Point, a, b, out double along);

                if (far > least)
                {
                    continue;
                }

                var on = new GeoPoint3(a.X + (b.X - a.X) * along, a.Y + (b.Y - a.Y) * along, a.Z + (b.Z - a.Z) * along);
                double length = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

                switch (snap.Kind)
                {
                    case CadSnapKind.Endpoint when along * length <= least:
                        return OnVertex(pointIndex, DxfOsnapType.StartPoint, path, vertex, 0.0, a);
                    case CadSnapKind.Endpoint when (1.0 - along) * length <= least:
                        return OnVertex(pointIndex, DxfOsnapType.Endpoint, path, vertex, 1.0, b);
                    case CadSnapKind.Midpoint when Math.Abs(along - 0.5) * length <= least:
                        return OnVertex(pointIndex, DxfOsnapType.Midpoint, path, vertex, 0.5, on);
                    case CadSnapKind.Nearest:
                        return OnVertex(pointIndex, DxfOsnapType.Nearest, path, vertex, along, on);
                    case CadSnapKind.Perpendicular when from.HasValue:
                        DxfOsnapPointRef foot = OnVertex(
                            pointIndex,
                            DxfOsnapType.Perpendicular,
                            path,
                            vertex,
                            along,
                            on
                        );
                        return fromTied != null
                            ? foot.WithLastPoint(fromTied)
                            : foot.WithLastPoint(new GeoPoint3(from.Value.X, from.Value.Y, 0.0));
                }
            }

            return null;
        }

        /// <summary>A reference to the segment a vertex of a 3D polyline starts.</summary>
        private static DxfOsnapPointRef OnVertex(
            int pointIndex,
            DxfOsnapType type,
            DxfPolyline3d path,
            DxfPolylineVertex3d vertex,
            double parameter,
            GeoPoint3 point
        ) =>
            new DxfOsnapPointRef(
                pointIndex,
                type,
                vertex.Handle,
                2,
                0,
                parameter,
                point,
                null,
                2,
                0,
                null,
                null,
                pathHandles: new[] { path.Handle }
            );

        /// <summary>How far in plan a point is from a segment, and the share of the way along it of its nearest point.</summary>
        private static double FromSegment(GeoPoint2 at, GeoPoint3 a, GeoPoint3 b, out double along)
        {
            double dx = b.X - a.X,
                dy = b.Y - a.Y,
                squared = dx * dx + dy * dy;
            along =
                squared <= 0.0 ? 0.0 : Math.Max(0.0, Math.Min(1.0, ((at.X - a.X) * dx + (at.Y - a.Y) * dy) / squared));
            double x = a.X + dx * along - at.X,
                y = a.Y + dy * along - at.Y;
            return Math.Sqrt(x * x + y * y);
        }

        /// <summary>
        /// The copies with each vertex of a copied 3D polyline beside them, paired by its place along the polyline, so that a
        /// tie to a vertex goes to the copy's.
        /// </summary>
        private static IReadOnlyDictionary<string, DxfEntity> WithVertices(
            IReadOnlyDictionary<string, DxfEntity> copies,
            Func<string, DxfEntity> originalOf
        )
        {
            Dictionary<string, DxfEntity> all = null;

            foreach (string handle in copies.Keys.OrderBy(h => h, StringComparer.Ordinal))
            {
                if (!(copies[handle] is DxfPolyline3d copy) || !(originalOf(handle) is DxfPolyline3d original))
                {
                    continue;
                }

                List<DxfPolylineVertex3d> from = original.ToList();
                List<DxfPolylineVertex3d> to = copy.ToList();

                for (int i = 0; i < from.Count && i < to.Count; i++)
                {
                    if (from[i].Handle != null)
                    {
                        all = all ?? copies.ToDictionary(e => e.Key, e => e.Value, StringComparer.OrdinalIgnoreCase);
                        all[from[i].Handle] = to[i];
                    }
                }
            }

            return all ?? copies;
        }
    }
}
