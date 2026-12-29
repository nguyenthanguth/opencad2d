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
        /// <remarks>
        /// Of a spline-fitted one the vertex is one of the frame's, as AutoCAD 2021 reads it: the first stands before the curve,
        /// on its start, and so keeps its ties; the others stand after the curve and start none of it, so that an open polyline
        /// loses their ties and a closed one takes them to the start of the curve.
        /// </remarks>
        private static DxfLine SegmentFrom(DxfPolyline3d path, string vertex)
        {
            if (path.PolyType != DxfPoly3dType.SimplePoly)
            {
                List<DxfPolylineVertex3d> all = path.ToList();
                int at = all.FindIndex(v => DxfDatabase.SameHandle(v.Handle, vertex));

                if (at < 0 || all.Count < 2 || (at > 0 && !path.Closed))
                {
                    return null;
                }

                GeoPoint3 start = all[at == 0 ? 0 : 1].Position;
                return new DxfLine(start, all[1].Position);
            }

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
            DxfOsnapPointRef fromTied,
            DxfPolyline3d named = null,
            IReadOnlyList<string> above = null
        )
        {
            double least = Tolerance.Default.EqualPoint;
            List<DxfPolylineVertex3d> names = named?.ToList();
            int index = -1;
            DxfPolyline3d owner = named ?? path;

            foreach ((DxfPolylineVertex3d drawn, GeoPoint3 a, GeoPoint3 b) in SegmentsOf(path))
            {
                // Of a polyline of a block the copy drawn is measured and the block's own vertex named.
                index++;
                DxfPolylineVertex3d vertex = names == null ? drawn : names[index];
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
                        return OnVertex(pointIndex, DxfOsnapType.StartPoint, owner, vertex, 0.0, a, above);
                    case CadSnapKind.Endpoint when (1.0 - along) * length <= least:
                        return OnVertex(pointIndex, DxfOsnapType.Endpoint, owner, vertex, 1.0, b, above);
                    case CadSnapKind.Midpoint when Math.Abs(along - 0.5) * length <= least:
                        return OnVertex(pointIndex, DxfOsnapType.Midpoint, owner, vertex, 0.5, on, above);
                    case CadSnapKind.Nearest:
                        return OnVertex(pointIndex, DxfOsnapType.Nearest, owner, vertex, along, on, above);
                    case CadSnapKind.Perpendicular when from.HasValue:
                        DxfOsnapPointRef foot = OnVertex(
                            pointIndex,
                            DxfOsnapType.Perpendicular,
                            owner,
                            vertex,
                            along,
                            on,
                            above
                        );
                        return fromTied != null
                            ? foot.WithLastPoint(fromTied)
                            : foot.WithLastPoint(new GeoPoint3(from.Value.X, from.Value.Y, 0.0));
                }
            }

            return null;
        }

        /// <summary>
        /// Ties the copies of dimensions to the copies of the 3D polylines copied with them into another block or drawing, by
        /// their vertices, as AutoCAD 2021's BLOCK and WBLOCK keep such ties. A set with no 3D polyline is left as copied.
        /// </summary>
        /// <param name="originals">The objects copied.</param>
        /// <param name="copies">Their copies, in the same order; a list of another length leaves every copy as it is.</param>
        internal static void TieVertexCopies(IReadOnlyList<DxfEntity> originals, IReadOnlyList<DxfEntity> copies)
        {
            if (
                originals.Count != copies.Count
                || !originals.Any(e => e is DxfDimension dimension && dimension.DimAssoc != null)
                || !originals.Any(e => e is DxfPolyline3d || e is DxfPolyline2d)
            )
            {
                return;
            }

            var named = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);
            var map = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < originals.Count; i++)
            {
                if (
                    originals[i].Handle != null
                    && (originals[i] is DxfPolyline3d || originals[i] is DxfPolyline2d || originals[i] is DxfDimension)
                )
                {
                    named[originals[i].Handle] = originals[i];
                    map[originals[i].Handle] = copies[i];
                }
            }

            TieCopies(map, handle => named.TryGetValue(handle, out DxfEntity found) ? found : null);
        }

        /// <summary>One reference of a dimension on a 3D polyline that BREAK is about to cut: its point, and the segment it named.</summary>
        internal sealed class BrokenTie
        {
            internal string Dimension;
            internal int Index;
            internal GeoPoint3 Point;
            internal GeoPoint3 From;
            internal GeoPoint3 To;
            internal bool AtStart;
            internal bool AtEnd;

            /// <summary>The reference as it was, of a tie that goes to another object.</summary>
            internal DxfOsnapPointRef Reference;
        }

        /// <summary>The ties of the dimensions of a space to a 3D polyline, before BREAK cuts it.</summary>
        internal static List<BrokenTie> CaptureBreakTies(DxfBlockTableRecord space, DxfPolyline3d path)
        {
            var ties = new List<BrokenTie>();
            List<DxfPolylineVertex3d> vertices = path.ToList();

            // A tie makes a reactor of what it names: with none there is nothing to look for in the space.
            if (!path.GetPersistentReactorIds().Any() && !vertices.Any(v => v.GetPersistentReactorIds().Any()))
            {
                return ties;
            }

            foreach (DxfDimension dimension in space.OfType<DxfDimension>())
            {
                if (dimension.IsErased || dimension.DimAssoc == null)
                {
                    continue;
                }

                IReadOnlyList<DxfOsnapPointRef> references = dimension.DimAssoc.PointReferences;

                for (int i = 0; i < references.Count; i++)
                {
                    DxfOsnapPointRef reference = references[i];

                    if (
                        reference.PathHandles.Count != 1
                        || !DxfDatabase.SameHandle(reference.PathHandles[0], path.Handle)
                        || !(SegmentFrom(path, reference.ObjectHandle) is DxfLine segment)
                    )
                    {
                        continue;
                    }

                    double share = reference.NearParameter;
                    GeoPoint3 a = segment.StartPoint,
                        b = segment.EndPoint;
                    var point = new GeoPoint3(
                        a.X + (b.X - a.X) * share,
                        a.Y + (b.Y - a.Y) * share,
                        a.Z + (b.Z - a.Z) * share
                    );
                    ties.Add(
                        new BrokenTie
                        {
                            Dimension = dimension.Handle,
                            Index = i,
                            Point = point,
                            From = a,
                            To = b,
                            AtStart = !path.Closed && Same(point, vertices[0].Position),
                            AtEnd = !path.Closed && Same(point, vertices[vertices.Count - 1].Position),
                        }
                    );
                }
            }

            return ties;
        }

        /// <summary>
        /// Ties the dimensions to the pieces BREAK left of a 3D polyline, as AutoCAD 2021 does: a point still on a vertex to the
        /// segment ending there, else to the one starting there; an end of the whole polyline that was cut off goes to the break
        /// point; a vertex cut out leaves its point tied no more. A point inside a segment keeps its tie where the segment is whole.
        /// </summary>
        internal static void TieBreakPieces(
            CadDocument document,
            IReadOnlyList<DxfPolyline3d> pieces,
            IReadOnlyList<BrokenTie> ties
        )
        {
            var segments = new List<(DxfPolyline3d Path, DxfPolylineVertex3d Start, GeoPoint3 A, GeoPoint3 B)>();

            foreach (DxfPolyline3d piece in pieces)
            {
                segments.AddRange(SegmentsOf(piece).Select(s => (piece, s.Start, s.A, s.B)));
            }

            foreach (IGrouping<string, BrokenTie> one in ties.GroupBy(t => t.Dimension))
            {
                if (!(document.FindEntity(one.Key) is DxfDimension dimension) || segments.Count == 0)
                {
                    continue;
                }

                // Taken before the object went: the references stand as they were, in the order they were counted in.
                var references = new List<DxfOsnapPointRef>(
                    dimension.DimAssoc?.PointReferences ?? Array.Empty<DxfOsnapPointRef>()
                );
                var made = new List<DxfOsnapPointRef>();

                for (int i = 0; i < references.Count; i++)
                {
                    BrokenTie tie = one.FirstOrDefault(t => t.Index == i);

                    if (tie == null)
                    {
                        made.Add(references[i]);
                        continue;
                    }

                    DxfOsnapPointRef reference = references[i];
                    double share = reference.NearParameter;
                    double least = Tolerance.Default.EqualPoint;
                    int found = -1;

                    if (share <= 1e-9 || share >= 1.0 - 1e-9)
                    {
                        found = segments.FindIndex(s => Same(s.B, tie.Point));
                        share = 1.0;

                        if (found < 0)
                        {
                            found = segments.FindIndex(s => Same(s.A, tie.Point));
                            share = 0.0;
                        }

                        if (found < 0 && (tie.AtStart || tie.AtEnd))
                        {
                            found = tie.AtStart ? 0 : segments.Count - 1;
                            share = tie.AtStart ? 0.0 : 1.0;
                        }
                    }
                    else
                    {
                        found = segments.FindIndex(s => Same(s.A, tie.From) && Same(s.B, tie.To));
                    }

                    if (found < 0)
                    {
                        continue;
                    }

                    var at = segments[found];
                    var point = new GeoPoint3(
                        at.A.X + (at.B.X - at.A.X) * share,
                        at.A.Y + (at.B.Y - at.A.Y) * share,
                        at.A.Z + (at.B.Z - at.A.Z) * share
                    );
                    DxfOsnapPointRef onto = OnVertex(
                        reference.PointIndex,
                        reference.OsnapType == DxfOsnapType.StartPoint && share >= 1.0 - 1e-9 ? DxfOsnapType.Endpoint
                            : reference.OsnapType == DxfOsnapType.Endpoint && share <= 1e-9 ? DxfOsnapType.StartPoint
                            : reference.OsnapType,
                        at.Path,
                        at.Start,
                        share,
                        point
                    );
                    made.Add(
                        reference.LastPointReference != null ? WithLast(onto, reference.LastPointReference, null) : onto
                    );
                }

                SetAssoc(dimension, made);
                FollowOne(document, dimension, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            }
        }

        private static bool Same(GeoPoint3 a, GeoPoint3 b) => Distance(a, b) <= Tolerance.Default.EqualPoint;

        /// <summary>
        /// The ties of the dimensions of a space to a POLYLINE drawn as one, before BREAK, TRIM or JOIN gives it other
        /// vertices: each with the point its dimension holds and the segment its vertex starts.
        /// </summary>
        internal static List<BrokenTie> CaptureHeavyTies(DxfBlockTableRecord space, DxfPolyline2d heavy)
        {
            var ties = new List<BrokenTie>();

            // A splined or fitted one is left as it was: AutoCAD 2021 numbers its vertices by another rule.
            // A tie makes a reactor of what it names: with none there is nothing to look for in the space.
            if (
                heavy.PolyType != DxfPoly2dType.SimplePoly
                || (!heavy.GetPersistentReactorIds().Any() && !heavy.Any(v => v.GetPersistentReactorIds().Any()))
            )
            {
                return ties;
            }

            foreach (DxfDimension dimension in space.OfType<DxfDimension>())
            {
                if (dimension.IsErased || dimension.DimAssoc == null)
                {
                    continue;
                }

                IReadOnlyList<DxfOsnapPointRef> references = dimension.DimAssoc.PointReferences;

                for (int i = 0; i < references.Count; i++)
                {
                    DxfOsnapPointRef reference = references[i];

                    if (
                        reference.PathHandles.Count != 1
                        || !DxfDatabase.SameHandle(reference.PathHandles[0], heavy.Handle)
                        || PointOf(dimension, reference.PointIndex) is not GeoPoint3 point
                        || !(VertexSegment(heavy, reference.ObjectHandle, reference.GsMarker) is DxfPolyline segment)
                    )
                    {
                        continue;
                    }

                    ties.Add(
                        new BrokenTie
                        {
                            Dimension = dimension.Handle,
                            Index = i,
                            Point = point,
                            From = segment.GetPoint3dAt(segment.NumberOfVertices - 2),
                            To = segment.GetPoint3dAt(segment.NumberOfVertices - 1),
                            Reference = reference,
                        }
                    );
                }
            }

            return ties;
        }

        // The segments drawn of some POLYLINEs, each with the vertex that starts it and the number written beside it.
        private static List<(DxfPolyline2d Path, string Vertex, int Marker, GeoPoint3 A, GeoPoint3 B)> HeavySegments(
            IReadOnlyList<DxfPolyline2d> pieces
        )
        {
            var segments = new List<(DxfPolyline2d Path, string Vertex, int Marker, GeoPoint3 A, GeoPoint3 B)>();

            foreach (DxfPolyline2d piece in pieces)
            {
                int marker = 0;

                foreach (DxfVertex2d vertex in piece)
                {
                    marker++;

                    if (VertexSegment(piece, vertex.Handle, 1) is DxfPolyline segment)
                    {
                        segments.Add((piece, vertex.Handle, marker, segment.GetPoint3dAt(0), segment.GetPoint3dAt(1)));
                    }
                }
            }

            return segments;
        }

        /// <summary>
        /// The ties of the dimensions of a space to lines, arcs and light polylines, before a polyline takes them: each with its
        /// point and the ends of the segment it named. Objects with no reactor are not looked for, so nothing is walked where
        /// none is tied.
        /// </summary>
        internal static List<BrokenTie> CaptureTakenTies(DxfBlockTableRecord space, IEnumerable<DxfEntity> taken)
        {
            var ties = new List<BrokenTie>();
            var tied = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfEntity entity in taken)
            {
                if (
                    (entity is DxfLine || entity is DxfArc || entity is DxfPolyline)
                    && entity.GetPersistentReactorIds().Any()
                )
                {
                    tied[entity.Handle] = entity;
                }
            }

            if (tied.Count == 0)
            {
                return ties;
            }

            foreach (DxfDimension dimension in space.OfType<DxfDimension>())
            {
                if (dimension.IsErased || dimension.DimAssoc == null)
                {
                    continue;
                }

                foreach (DxfOsnapPointRef reference in dimension.DimAssoc.PointReferences)
                {
                    if (
                        reference.ObjectHandle == null
                        || reference.ViewportHandle != null
                        || !tied.TryGetValue(reference.ObjectHandle, out DxfEntity entity)
                        || PointOf(dimension, reference.PointIndex) is not GeoPoint3 point
                    )
                    {
                        continue;
                    }

                    GeoPoint3 from = point,
                        to = point;

                    if (entity is DxfPolyline light)
                    {
                        int count = light.NumberOfVertices;

                        if (reference.GsMarker >= 1 && reference.GsMarker <= count)
                        {
                            from = light.GetPoint3dAt(reference.GsMarker - 1);
                            to = light.GetPoint3dAt(reference.GsMarker % count);
                        }
                    }
                    else
                    {
                        var curve = (DxfCurve)entity;
                        (from, to) = (curve.StartPoint, curve.EndPoint);
                    }

                    ties.Add(
                        new BrokenTie
                        {
                            Dimension = dimension.Handle,
                            Index = reference.PointIndex,
                            Point = point,
                            From = from,
                            To = to,
                            Reference = reference,
                        }
                    );
                }
            }

            return ties;
        }

        /// <summary>
        /// Of the ties read from a polyline before it was changed (<see cref="CaptureTakenTies"/>), those that now name another
        /// place than their point, to be made again by <see cref="TieTaken"/>: of a polyline through (10,0), (20,0), (20,10) that
        /// takes the line from (0,0) to (10,0) at its start, the tie of (20,0), the end of its first segment, which is its second
        /// segment now. AutoCAD 2021 does so for PEDIT Join, not for JOIN.
        /// </summary>
        internal static IEnumerable<BrokenTie> Displaced(IReadOnlyList<BrokenTie> ties, DxfEntity changed) =>
            ties.Where(t => Evaluate(t.Reference, changed) is not GeoPoint3 now || !Same(now, t.Point));

        // A tie of the polyline's own segment, pushed along by lines taken at its start: AutoCAD 2021 leaves it on that segment
        // and at that end of it, the start of the second segment staying a start. Null for a tie of an object taken.
        private static DxfOsnapPointRef KeptOnSegment(BrokenTie tie, DxfPolyline polyline)
        {
            DxfOsnapPointRef own = tie.Reference;

            if (!string.Equals(own.ObjectHandle, polyline.Handle, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            int count = polyline.Closed ? polyline.NumberOfVertices : polyline.NumberOfVertices - 1;

            for (int segment = 1; segment <= count; segment++)
            {
                if (
                    Same(polyline.GetPoint3dAt(segment - 1), tie.From)
                    && Same(polyline.GetPoint3dAt(segment % polyline.NumberOfVertices), tie.To)
                )
                {
                    return AtSegment(own, polyline.Handle, segment, tie.Point);
                }
            }

            return null;
        }

        /// <summary>
        /// Ties to a polyline what was tied to the objects it took (<see cref="CaptureTakenTies"/>), the points left where they
        /// are: of a polyline through (0,0), (10,0), (10,10) that takes the line from (10,10) to (20,10), the point of a
        /// dimension at (20,10) is tied to the end of the polyline's third segment. A point the polyline has no place for is
        /// tied no more.
        /// </summary>
        internal static void TieTaken(CadDocument document, DxfCurve seed, IReadOnlyList<BrokenTie> ties)
        {
            if (ties.Count == 0)
            {
                return;
            }

            var segments = seed is DxfPolyline2d heavy ? HeavySegments(new[] { heavy }) : null;

            foreach (IGrouping<string, BrokenTie> one in ties.GroupBy(t => t.Dimension))
            {
                if (!(document.FindEntity(one.Key) is DxfDimension dimension))
                {
                    continue;
                }

                var references = new List<DxfOsnapPointRef>(
                    dimension.DimAssoc?.PointReferences ?? Array.Empty<DxfOsnapPointRef>()
                );

                foreach (BrokenTie tie in one)
                {
                    DxfOsnapPointRef reference = tie.Reference;
                    DxfOsnapPointRef onto = null;

                    if (seed is DxfPolyline light && KeptOnSegment(tie, light) is DxfOsnapPointRef kept)
                    {
                        onto = kept;
                    }
                    else if (seed is DxfPolyline other)
                    {
                        CadSnapKind? kind =
                            reference.OsnapType == DxfOsnapType.StartPoint ? CadSnapKind.Endpoint
                            : reference.OsnapType == DxfOsnapType.Endpoint ? CadSnapKind.Endpoint
                            : reference.OsnapType == DxfOsnapType.Midpoint ? CadSnapKind.Midpoint
                            : reference.OsnapType == DxfOsnapType.Center ? CadSnapKind.Center
                            : reference.OsnapType == DxfOsnapType.Nearest ? CadSnapKind.Nearest
                            : reference.OsnapType == DxfOsnapType.Quadrant ? CadSnapKind.Quadrant
                            : (CadSnapKind?)null;

                        if (kind != null)
                        {
                            var at = new GeoPoint2(tie.Point.X, tie.Point.Y);
                            onto = OnPolyline(
                                reference.PointIndex,
                                new CadSnapResult(kind.Value, at, other.Handle),
                                other,
                                tie.Point
                            );
                        }
                    }
                    else if (segments != null)
                    {
                        int found = segments.FindIndex(s => Same(s.A, tie.From) && Same(s.B, tie.To));

                        if (found < 0)
                        {
                            found = segments.FindIndex(s => Same(s.A, tie.To) && Same(s.B, tie.From));
                        }

                        if (found >= 0)
                        {
                            var at = segments[found];
                            DxfOsnapType type = reference.OsnapType;
                            double share = reference.NearParameter;

                            // A vertex's reference says how far along its segment the point is, and which of its ends: a line
                            // drawn (30,0) to (0,0) and taken as the segment (0,0) to (30,0) has its start at that one's end.
                            // What the line's own reference says (nought, or an angle of an arc) is not that.
                            if (type != DxfOsnapType.Center && type != DxfOsnapType.Quadrant)
                            {
                                FromSegment(new GeoPoint2(tie.Point.X, tie.Point.Y), at.A, at.B, out share);

                                if (type == DxfOsnapType.StartPoint || type == DxfOsnapType.Endpoint)
                                {
                                    type = share < 0.5 ? DxfOsnapType.StartPoint : DxfOsnapType.Endpoint;
                                    share = share < 0.5 ? 0.0 : 1.0;
                                }
                            }

                            onto = OnVertex(
                                reference.PointIndex,
                                type,
                                at.Path.Handle,
                                at.Vertex,
                                at.Marker,
                                share,
                                tie.Point
                            );
                        }
                    }

                    references.RemoveAll(r => r.PointIndex == reference.PointIndex);

                    if (onto != null)
                    {
                        references.Add(
                            reference.LastPointReference != null
                                ? WithLast(onto, reference.LastPointReference, null)
                                : onto
                        );
                    }
                }

                SetAssoc(dimension, references.OrderBy(r => r.PointIndex).ToList());
            }
        }

        /// <summary>
        /// Ties the dimensions to the POLYLINEs drawn as one that BREAK, TRIM or JOIN left, as AutoCAD 2021 does: a point
        /// stays tied where the segment it named is whole, and a point on one end of a segment that was cut where that end is
        /// left, on whichever piece has it; else it is tied no more. The points are left where they are. Of a polyline through
        /// (0,0), (20,30), (50,10), ...: broken at the point (35,20), both (20,30) and (50,10) stay tied, the second to the
        /// piece that starts at (35,20); broken from (35,20) to (50,10), the point at (50,10) on the second segment is tied no
        /// more, though the second piece starts there.
        /// </summary>
        internal static void TieHeavyPieces(
            CadDocument document,
            IReadOnlyList<DxfPolyline2d> pieces,
            IReadOnlyList<BrokenTie> ties
        )
        {
            var segments = HeavySegments(pieces);

            foreach (IGrouping<string, BrokenTie> one in ties.GroupBy(t => t.Dimension))
            {
                if (!(document.FindEntity(one.Key) is DxfDimension dimension))
                {
                    continue;
                }

                var references = new List<DxfOsnapPointRef>(
                    dimension.DimAssoc?.PointReferences ?? Array.Empty<DxfOsnapPointRef>()
                );
                var made = new List<DxfOsnapPointRef>();

                for (int i = 0; i < references.Count; i++)
                {
                    BrokenTie tie = one.FirstOrDefault(t => t.Index == i);
                    DxfOsnapPointRef reference = references[i];

                    if (tie == null)
                    {
                        made.Add(reference);
                        continue;
                    }

                    double share = reference.NearParameter;
                    int found = segments.FindIndex(s => Same(s.A, tie.From) && Same(s.B, tie.To));

                    if (found < 0)
                    {
                        found = segments.FindIndex(s => Same(s.A, tie.To) && Same(s.B, tie.From));
                        share = found < 0 ? share : 1.0 - share;
                    }

                    if (found < 0 && Same(tie.Point, tie.To))
                    {
                        found = segments.FindIndex(s => Same(s.B, tie.Point));
                    }

                    if (found < 0 && Same(tie.Point, tie.From))
                    {
                        found = segments.FindIndex(s => Same(s.A, tie.Point));
                    }

                    if (found < 0)
                    {
                        continue;
                    }

                    var at = segments[found];
                    DxfOsnapPointRef onto = OnVertex(
                        reference.PointIndex,
                        reference.OsnapType,
                        at.Path.Handle,
                        at.Vertex,
                        at.Marker,
                        share,
                        tie.Point
                    );
                    made.Add(
                        reference.LastPointReference != null ? WithLast(onto, reference.LastPointReference, null) : onto
                    );
                }

                SetAssoc(dimension, made);
            }
        }

        /// <summary>
        /// Ties the dimensions again to a POLYLINE drawn as one after JOIN or PEDIT Join gave it what it took: AutoCAD 2021
        /// keeps the ties through lines and arcs joined on, and drops every one where another polyline was taken.
        /// </summary>
        internal static void TieHeavyJoined(
            CadDocument document,
            DxfPolyline2d seed,
            IReadOnlyList<BrokenTie> ties,
            IEnumerable<DxfEntity> taken
        )
        {
            if (ties.Count == 0)
            {
                return;
            }

            bool polyline = taken.Any(e => e is DxfPolyline || e is DxfPolyline2d);
            TieHeavyPieces(document, polyline ? Array.Empty<DxfPolyline2d>() : new[] { seed }, ties);
        }

        /// <summary>A reference to the segment a vertex of a 3D polyline starts.</summary>
        private static DxfOsnapPointRef OnVertex(
            int pointIndex,
            DxfOsnapType type,
            DxfPolyline3d path,
            DxfPolylineVertex3d vertex,
            double parameter,
            GeoPoint3 point,
            IReadOnlyList<string> above = null
        ) => OnVertex(pointIndex, type, path.Handle, vertex.Handle, 0, parameter, point, above);

        /// <summary>
        /// A reference that names a polyline and one of its vertices, two groups 331: a 3D polyline's carries no segment
        /// number, a 2D polyline's the number AutoCAD 2021 writes beside the vertex.
        /// </summary>
        internal static DxfOsnapPointRef OnVertex(
            int pointIndex,
            DxfOsnapType type,
            string path,
            string vertex,
            int marker,
            double parameter,
            GeoPoint3 point,
            IReadOnlyList<string> above = null
        ) =>
            new DxfOsnapPointRef(
                pointIndex,
                type,
                vertex,
                2,
                marker,
                parameter,
                point,
                null,
                2,
                0,
                null,
                null,
                pathHandles: above == null ? new[] { path } : above.Concat(new[] { path }).ToArray()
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

        /// <summary>The vertices of a 3D polyline or a POLYLINE, none of any other object.</summary>
        private static List<DxfEntity> VerticesOf(DxfEntity entity) =>
            entity is DxfPolyline3d path ? path.Cast<DxfEntity>().ToList()
            : entity is DxfPolyline2d heavy ? heavy.Cast<DxfEntity>().ToList()
            : new List<DxfEntity>();

        /// <summary>
        /// The copies with each vertex of a copied 3D polyline or POLYLINE beside them, paired by its place along the polyline, so that a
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
                List<DxfEntity> from = VerticesOf(originalOf(handle));
                List<DxfEntity> to = VerticesOf(copies[handle]);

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
