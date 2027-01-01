using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Associative dimensions, as AutoCAD 2021 keeps them with DIMASSOC 2: the points a dimension command picked with an
    /// object snap tied to their objects (a DIMASSOC, <see cref="DxfDimension.SetDimAssoc"/>), and every edit of the document
    /// followed by the dimensions tied to what it changed (<see cref="Follow"/>), in the edit's own undo step.
    /// </summary>
    /// <remarks>
    /// <para>
    /// What follows is AutoCAD 2021's, read from dimensions it made and edited in its console: a line moved carries a linear
    /// dimension of its two ends with it whole; one end stretched moves that origin, the dimension line keeping its distance
    /// from the origin it lay nearer to, or from the other where that would bring it nearer the other; a circle scaled about
    /// its center draws its radius out along the same direction, the words where they stood, grown from their end on the
    /// leader's side; an arc length dimension keeps its arc as far out; the object erased unties the dimension, which keeps its
    /// points ("Dimension disassociated."). A dimension moved or reshaped on its own, its tied points no longer on their
    /// objects, is untied too, as AutoCAD unties one moved without its line. The arrow of a tied leader goes with its object
    /// (<see cref="FollowLeader"/>), and EXPLODE ties the dimensions and leaders of a block again (<see cref="TieExploded"/>).
    /// </para>
    /// <para>
    /// The points followed are the ends, middles, centers, quadrants and nearest points of lines, arcs, circles and the
    /// segments of light polylines, POINTs, where two lines, arcs, circles or segments cross, and the feet of perpendiculars
    /// to them and the points of tangency of arcs, circles and arcs of polylines (<see cref="DrawnAt"/>). A point tied to
    /// another kind of object stays where it is.
    /// </para>
    /// </remarks>
    internal static partial class CadDimAssociation
    {
        /// <summary>Whether a dimension is fully, partially or not associative.</summary>
        internal enum AssociativityState
        {
            None,
            Partial,
            Full,
        }

        /// <summary>
        /// Classifies how completely a dimension is associated with its objects, matching AutoCAD 2021's LIST
        /// (<c>yes</c>, <c>partial</c>, <c>no</c>) and DIMREASSOCIATE <c>[Disassociated]</c>.
        /// </summary>
        internal static AssociativityState StateOf(DxfDimension dimension)
        {
            DxfDimAssoc assoc = dimension?.DimAssoc;

            if (assoc == null || assoc.PointReferences.Count == 0)
            {
                return AssociativityState.None;
            }

            int mask = 0;

            foreach (DxfOsnapPointRef reference in assoc.PointReferences)
            {
                if (reference.PointIndex >= 0 && reference.PointIndex < 31)
                {
                    mask |= 1 << reference.PointIndex;
                }
            }

            if (mask == 0)
            {
                return AssociativityState.None;
            }

            int required = RequiredMask(dimension);
            return required != 0 && (mask & required) == required
                ? AssociativityState.Full
                : AssociativityState.Partial;
        }

        /// <summary>Whether a dimension has any associated point references (Properties Misc "Associative").</summary>
        internal static bool IsAssociative(DxfDimension dimension) => StateOf(dimension) != AssociativityState.None;

        /// <summary>Whether every required defining point of a dimension is associated.</summary>
        internal static bool IsFullyAssociative(DxfDimension dimension) =>
            StateOf(dimension) == AssociativityState.Full;

        /// <summary>Releases any <see cref="DxfDimAssoc"/> and its persistent reactors before erasing a dimension.</summary>
        internal static void ReleaseBeforeErase(DxfEntity entity)
        {
            if (entity is DxfDimension dimension && dimension.DimAssoc != null)
            {
                ReleaseAssoc(dimension);
            }
        }

        /// <summary>Required point-index bitmask (group 90) for a dimension kind to be fully associative.</summary>
        private static int RequiredMask(DxfDimension dimension)
        {
            switch (dimension)
            {
                case DxfRotatedDimension _:
                case DxfAlignedDimension _:
                    return 3;
                case DxfLineAngularDimension2 _:
                    return 15;
                case DxfPoint3AngularDimension _:
                case DxfArcDimension _:
                    return 7;
                case DxfRadialDimension _:
                case DxfDiametricDimension _:
                case DxfRadialDimensionLarge _:
                case DxfOrdinateDimension _:
                    return 2;
                default:
                    return 0;
            }
        }

        /// <summary>
        /// The reference an object snap gives for a point of a dimension: its object and where on it the point lies; null for a
        /// snap of no object, of a kind not tied, or of an object not followed. A perpendicular or a tangent is tied where the
        /// point it was drawn from is given (<paramref name="from"/>), with the reference of that point
        /// (<paramref name="fromTied"/>, or one of no object), as AutoCAD 2021 writes them. An end where several objects meet
        /// is tied to the one drawn last (<see cref="NewestEndingAt"/>).
        /// </summary>
        internal static DxfOsnapPointRef FromSnap(
            CadDocument document,
            int pointIndex,
            CadSnapResult snap,
            GeoPoint2? from = null,
            DxfOsnapPointRef fromTied = null
        )
        {
            if (snap == null || snap.Handle == null)
            {
                return null;
            }

            if (snap.ViewportHandle != null)
            {
                return FromViewportSnap(document, pointIndex, snap);
            }

            DxfEntity entity = document.FindEntity(snap.Handle);
            GeoPoint3 at = new GeoPoint3(snap.Point.X, snap.Point.Y, 0.0);
            double least = Tolerance.Default.EqualPoint;

            if (snap.Kind == CadSnapKind.Endpoint)
            {
                entity = NewestEndingAt(document, entity, snap.Point);
            }

            if (snap.Kind == CadSnapKind.Intersection)
            {
                return Crossing(document, pointIndex, entity, at) ?? NestedCrossing(document, pointIndex, entity, at);
            }

            if (snap.Kind == CadSnapKind.ApparentIntersection)
            {
                return ApparentCrossing(document, pointIndex, entity, snap.SecondHandle, snap.SecondHandleFirst, at);
            }

            if (snap.Kind == CadSnapKind.Insertion)
            {
                GeoPoint3? insertion = InsertionPointOf(entity);
                return insertion.HasValue
                    ? new DxfOsnapPointRef(
                        pointIndex,
                        DxfOsnapType.Insertion,
                        entity.Handle,
                        0,
                        0.0,
                        insertion.Value,
                        null
                    )
                    : null;
            }

            if (entity is DxfPolyline3d path)
            {
                return OnPolyline3d(pointIndex, snap, path, from, fromTied);
            }

            if (entity is DxfBlockReference insert && snap.Kind != CadSnapKind.Insertion)
            {
                return FromBlock(document, pointIndex, snap, insert, from, fromTied);
            }

            return OnEntity(pointIndex, snap, entity, from, fromTied);
        }

        /// <summary>The reference a snap gives on a line, an arc, a circle, a light polyline or a point, as <see cref="FromSnap"/>.</summary>
        private static DxfOsnapPointRef OnEntity(
            int pointIndex,
            CadSnapResult snap,
            DxfEntity entity,
            GeoPoint2? from,
            DxfOsnapPointRef fromTied
        )
        {
            GeoPoint3 at = new GeoPoint3(snap.Point.X, snap.Point.Y, 0.0);

            if (snap.Kind == CadSnapKind.Perpendicular || snap.Kind == CadSnapKind.Tangent)
            {
                return Drawn(pointIndex, snap.Kind == CadSnapKind.Tangent, entity, at, from, fromTied);
            }

            switch (entity)
            {
                case DxfLine line:
                    switch (snap.Kind)
                    {
                        case CadSnapKind.Endpoint:
                            bool start = Distance(snap.Point, line.StartPoint) <= Distance(snap.Point, line.EndPoint);
                            return new DxfOsnapPointRef(
                                pointIndex,
                                start ? DxfOsnapType.StartPoint : DxfOsnapType.Endpoint,
                                HandleOf(line),
                                0,
                                start ? 0.0 : 1.0,
                                start ? line.StartPoint : line.EndPoint,
                                null
                            );
                        case CadSnapKind.Midpoint:
                            return new DxfOsnapPointRef(
                                pointIndex,
                                DxfOsnapType.Midpoint,
                                HandleOf(line),
                                0,
                                0.5,
                                at,
                                null
                            );
                        case CadSnapKind.Nearest:
                            return new DxfOsnapPointRef(
                                pointIndex,
                                DxfOsnapType.Nearest,
                                HandleOf(line),
                                0,
                                Along(line, snap.Point),
                                at,
                                null
                            );
                        default:
                            return null;
                    }

                case DxfArc arc:
                    switch (snap.Kind)
                    {
                        case CadSnapKind.Endpoint:
                            bool start = Distance(snap.Point, arc.StartPoint) <= Distance(snap.Point, arc.EndPoint);
                            return new DxfOsnapPointRef(
                                pointIndex,
                                start ? DxfOsnapType.StartPoint : DxfOsnapType.Endpoint,
                                HandleOf(arc),
                                0,
                                start ? arc.StartAngle : arc.EndAngle,
                                start ? arc.StartPoint : arc.EndPoint,
                                null
                            );
                        case CadSnapKind.Midpoint:
                            return new DxfOsnapPointRef(
                                pointIndex,
                                DxfOsnapType.Midpoint,
                                HandleOf(arc),
                                0,
                                (arc.StartParam + arc.EndParam) / 2.0,
                                at,
                                null
                            );
                        default:
                            return Round(pointIndex, snap, arc, arc.Center, at);
                    }

                case DxfCircle circle:
                    return Round(pointIndex, snap, circle, circle.Center, at);
                case DxfPolyline polyline:
                    return OnPolyline(pointIndex, snap, polyline, at);
                case DxfDBPoint node when snap.Kind == CadSnapKind.Node:
                    return new DxfOsnapPointRef(
                        pointIndex,
                        DxfOsnapType.Node,
                        HandleOf(node),
                        0,
                        0.0,
                        node.Position,
                        null
                    );
                default:
                    return null;
            }
        }

        /// <summary>
        /// The reference of a point of a dimension on a layout snapped through a viewport to an object of model space, as AutoCAD
        /// 2021 ties it (trans-spatial association): the reference the same snap gives in model space, with the viewport. A
        /// perpendicular or a tangent is drawn from a point of the sheet and is not tied so; null for it and for a viewport
        /// the drawing has not.
        /// </summary>
        private static DxfOsnapPointRef FromViewportSnap(CadDocument document, int pointIndex, CadSnapResult snap)
        {
            if (
                snap.Kind == CadSnapKind.Perpendicular
                || snap.Kind == CadSnapKind.Tangent
                || !(document.FindEntity(snap.ViewportHandle) is DxfViewport viewport)
            )
            {
                return null;
            }

            var inModel = new CadSnapResult(snap.Kind, snap.ModelPoint, snap.Handle)
            {
                SecondHandle = snap.SecondHandle,
                SecondHandleFirst = snap.SecondHandleFirst,
            };
            return FromSnap(document, pointIndex, inModel)?.WithViewport(viewport.Handle);
        }

        /// <summary>
        /// Of the lines, arcs and light polylines that end at a point (a polyline at any of its vertices), the one made last, as
        /// AutoCAD 2021 ties an end snapped where several objects meet: the end (0, 0) of a line to (100, 0) and of a line drawn
        /// after it up to (0, 100) is tied to the second, though the cursor stood on the first; of three lines from one point, to
        /// the third. The entity snapped where no later one ends there.
        /// </summary>
        private static DxfEntity NewestEndingAt(CadDocument document, DxfEntity entity, GeoPoint2 point)
        {
            CadSpace space = entity == null ? null : document.FindSpace(entity.Handle);

            if (space == null)
            {
                return entity;
            }

            double least = Tolerance.Default.EqualPoint;
            DxfEntity newest = entity;

            foreach (string handle in document.GetPickIndex(space).Pick(point.X, point.Y, least))
            {
                DxfEntity found = document.FindEntity(handle);

                if (found != null && Newer(newest.Handle, found.Handle) && EndsAt(found, point, least))
                {
                    newest = found;
                }
            }

            return newest;
        }

        /// <summary>Whether a line or an arc has an end at a point, or a light polyline a vertex there.</summary>
        private static bool EndsAt(DxfEntity entity, GeoPoint2 point, double least)
        {
            switch (entity)
            {
                case DxfLine line:
                    return Distance(point, line.StartPoint) <= least || Distance(point, line.EndPoint) <= least;
                case DxfArc arc:
                    return Distance(point, arc.StartPoint) <= least || Distance(point, arc.EndPoint) <= least;
                case DxfPolyline polyline:
                    for (int i = 0; i < polyline.NumberOfVertices; i++)
                    {
                        if (Distance(point, polyline.GetPointAtParameter(i)) <= least)
                        {
                            return true;
                        }
                    }

                    return false;
                default:
                    return false;
            }
        }

        /// <summary>
        /// The intersection reference at <paramref name="point"/> for <paramref name="entity"/> where another curve meets it,
        /// as QDIM's <c>seTtings -&gt; Intersection</c> priority ties corner points; null when no second curve meets there.
        /// </summary>
        internal static DxfOsnapPointRef IntersectionAt(
            CadDocument document,
            int pointIndex,
            DxfEntity entity,
            GeoPoint2 point
        ) => Crossing(document, pointIndex, entity, new GeoPoint3(point.X, point.Y, 0.0));

        /// <summary>
        /// The reference of a point snapped where two objects cross: the line, arc, circle or light polyline drawn later first
        /// (group 331), the other second (332), each polyline with its segment (groups 91 and 92), its parameter on the first,
        /// as AutoCAD 2021 wrote a DIMLINEAR snapped to the crossing of two lines, and of a line drawn after a polyline across
        /// the polyline's third segment (331 the line, 332 the polyline and 92 = 3); null where no second line, arc, circle or
        /// segment passes through the point.
        /// </summary>
        private static DxfOsnapPointRef Crossing(CadDocument document, int pointIndex, DxfEntity entity, GeoPoint3 at)
        {
            CadSpace space = entity == null ? null : document.FindSpace(entity.Handle);
            var p = new GeoPoint2(at.X, at.Y);
            int marker = MarkerAt(entity, p);

            if (space == null || !PieceOf(entity, marker, out _))
            {
                return null;
            }

            double least = Tolerance.Default.EqualPoint;
            DxfEntity other = null;
            int otherMarker = 0;

            foreach (string handle in document.GetPickIndex(space).Pick(at.X, at.Y, least))
            {
                DxfEntity found = document.FindEntity(handle);
                int foundMarker = MarkerAt(found, p);

                if (
                    !ReferenceEquals(found, entity)
                    && PieceOf(found, foundMarker, out Piece piece)
                    && Distance(ClosestOn(piece, p), at) <= least
                    && (other == null || Newer(other.Handle, found.Handle))
                )
                {
                    other = found;
                    otherMarker = foundMarker;
                }
            }

            if (other == null)
            {
                return null;
            }

            bool swap = Newer(entity.Handle, other.Handle);
            DxfEntity first = swap ? other : entity;
            DxfEntity second = swap ? entity : other;
            int firstMarker = swap ? otherMarker : marker;
            PieceOf(first, firstMarker, out Piece on);
            return new DxfOsnapPointRef(
                pointIndex,
                DxfOsnapType.Intersection,
                first.Handle,
                2,
                firstMarker,
                ParameterOn(on, p),
                at,
                second.Handle,
                2,
                swap ? marker : otherMarker,
                null,
                null
            );
        }

        /// <summary>
        /// The reference of a point snapped with Apparent Intersection (group 72 = 11): the first entity in 331, the second
        /// in 332, each polyline with the segment whose line or circle runs through the crossing, and its parameter on the
        /// first (as AutoCAD 2021 wrote 1.5 for (0,0)-(40,0) meeting (60,20)-(60,60) at (60,0)).
        /// </summary>
        private static DxfOsnapPointRef ApparentCrossing(
            CadDocument document,
            int pointIndex,
            DxfEntity entity,
            string secondHandle,
            bool secondHandleFirst,
            GeoPoint3 at
        )
        {
            if (entity == null)
            {
                return null;
            }

            DxfEntity other = secondHandle != null ? document.FindEntity(secondHandle) : null;

            if (secondHandleFirst && other != null && !ReferenceEquals(other, entity))
            {
                DxfEntity swap = entity;
                entity = other;
                other = swap;
            }

            var p = new GeoPoint2(at.X, at.Y);
            int marker = ExtendedMarkerAt(entity, p);

            if (!PieceOf(entity, marker, out Piece firstPiece))
            {
                return null;
            }

            int otherMarker = 0;

            if (other != null && !ReferenceEquals(other, entity))
            {
                otherMarker = ExtendedMarkerAt(other, p);

                if (!PieceOf(other, otherMarker, out _))
                {
                    other = null;
                }
            }
            else
            {
                other = null;
            }

            if (other == null)
            {
                CadSpace space = document.FindSpace(entity.Handle);

                if (space == null)
                {
                    return null;
                }

                double least = Tolerance.Default.EqualPoint;

                foreach (string handle in document.GetPickIndex(space).Pick(at.X, at.Y, least))
                {
                    DxfEntity found = document.FindEntity(handle);
                    int foundMarker = ExtendedMarkerAt(found, p);

                    if (
                        !ReferenceEquals(found, entity)
                        && PieceOf(found, foundMarker, out Piece piece)
                        && Distance(ClosestOn(piece, p, !piece.IsRound), at) <= least
                        && (other == null || Newer(other.Handle, found.Handle))
                    )
                    {
                        other = found;
                        otherMarker = foundMarker;
                    }
                }
            }

            if (other == null)
            {
                return null;
            }

            return new DxfOsnapPointRef(
                pointIndex,
                DxfOsnapType.ApparentIntersection,
                entity.Handle,
                2,
                marker,
                ParameterOn(firstPiece, p),
                at,
                other.Handle,
                2,
                otherMarker,
                null,
                null
            );
        }

        /// <summary>
        /// The segment of a light polyline whose segment (or its extended line / full circle) passes through
        /// <paramref name="point"/>, 1 for the first; prefers a segment containing the point, then the one whose stretch
        /// lies nearest the point (ties broken by lowest segment index).
        /// </summary>
        private static int ExtendedMarkerAt(DxfEntity entity, GeoPoint2 point)
        {
            int onSegment = MarkerAt(entity, point);

            if (onSegment != 0 || !(entity is DxfPolyline polyline))
            {
                return onSegment;
            }

            int count = polyline.NumberOfVertices;
            int segments = polyline.Closed ? count : count - 1;
            double least = Tolerance.Default.EqualPoint;
            int best = 0;
            double nearest = double.MaxValue;

            for (int i = 1; i <= segments; i++)
            {
                if (!PieceOf(polyline, i, out Piece piece))
                {
                    continue;
                }

                double offExtended = piece.IsRound
                    ? Math.Abs((point - piece.Center).Length - piece.Radius)
                    : (ClosestOn(piece, point, true) - point).Length;

                if (offExtended > least)
                {
                    continue;
                }

                double d = (ClosestOn(piece, point) - point).Length;

                if (d < nearest - least)
                {
                    nearest = d;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>
        /// The insertion point of a TEXT, ATTDEF, ATTRIB, MTEXT or INSERT, matching AutoCAD 2021's <c>_INS</c> snap and
        /// <c>DisplayBuilder</c> (using <see cref="DxfDBText.DisplayRead.At"/> for justified single-line text).
        /// </summary>
        private static GeoPoint3? InsertionPointOf(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfDBText text:
                {
                    DxfDBText.DisplayRead read = text.ReadForDisplay();
                    return
                        read.HorizontalMode == DxfTextHorizontalMode.TextAlign
                        || read.HorizontalMode == DxfTextHorizontalMode.TextFit
                        ? text.Position
                        : read.At;
                }
                case DxfMText mtext:
                    return mtext.Location;
                case DxfBlockReference reference:
                    return reference.Position;
                default:
                    return null;
            }
        }

        /// <summary>
        /// The reference of a point snapped perpendicular to a line, an arc, a circle or a segment of a light polyline, or tangent
        /// to an arc, a circle or an arc of a polyline, from another point: its parameter on the object (along a line or a
        /// segment, run on as far as needed, as AutoCAD 2021 wrote 2.25 for a foot past the end; the angle on an arc or a
        /// circle), its segment (for a foot past the end of a segment, the segment whose line runs on through it,
        /// <see cref="RunOnSegment"/>), and the reference of the point drawn from; null with no point drawn from, or for
        /// another object.
        /// </summary>
        private static DxfOsnapPointRef Drawn(
            int pointIndex,
            bool tangent,
            DxfEntity entity,
            GeoPoint3 at,
            GeoPoint2? from,
            DxfOsnapPointRef fromTied
        )
        {
            var p = new GeoPoint2(at.X, at.Y);
            int marker = MarkerAt(entity, p);

            if (marker == 0 && !tangent && from.HasValue && entity is DxfPolyline polyline)
            {
                marker = RunOnSegment(polyline, from.Value, p);
            }

            if (!from.HasValue || !PieceOf(entity, marker, out Piece piece) || (tangent && !piece.IsRound))
            {
                return null;
            }

            var reference = new DxfOsnapPointRef(
                pointIndex,
                tangent ? DxfOsnapType.Tangent : DxfOsnapType.Perpendicular,
                HandleOf(entity),
                marker,
                ParameterOn(piece, p),
                at,
                null
            );
            return fromTied != null
                ? reference.WithLastPoint(fromTied)
                : reference.WithLastPoint(new GeoPoint3(from.Value.X, from.Value.Y, 0.0));
        }

        /// <summary>
        /// Where a point snapped perpendicular or tangent is now, as AutoCAD 2021 finds it. Where the point it was drawn from is
        /// tied to an object still there, drawn again from that point: the foot on the line or the segment run on, or on the
        /// arc or the circle; of the two points of tangency, the one nearer the dimension's point. A tangent of a circle of 25
        /// about (200, 0) from (300, 100), the circle moved 10 down, goes to (184.593, 9.688). Else a tangent is drawn again
        /// from the point it was drawn from, where it kept one, and a perpendicular stays at its parameter on the object; a
        /// perpendicular on a line or a segment whose parameter runs past either end is the foot from the origin of the world
        /// instead, as AutoCAD 2021 moved a DIMLINEAR whose first point was drawn from (20, 320) square to the line (100, -20) to
        /// (100, 60), at parameter 4.25: the line moved 20 to the right, the point went to (120, 0). Where no object changed
        /// (<paramref name="unchanged"/>), as when the dimension is tied or edited alone, such a point is where its parameter
        /// puts it, where it was snapped.
        /// </summary>
        private static GeoPoint3? DrawnAt(
            CadDocument document,
            DxfDimension dimension,
            DxfOsnapPointRef reference,
            DxfEntity entity,
            bool unchanged
        )
        {
            if (
                !PieceOf(entity, reference.GsMarker, out Piece piece)
                || (reference.OsnapType == DxfOsnapType.Tangent && !piece.IsRound)
            )
            {
                return null;
            }

            DxfOsnapPointRef last = reference.LastPointReference;
            DxfEntity lastObject = last?.ObjectHandle == null ? null : Target(document, last, null, out _);
            GeoPoint3? from =
                lastObject == null ? null
                : last.OsnapType == DxfOsnapType.Intersection || last.OsnapType == DxfOsnapType.ApparentIntersection
                    ? Locate(document, dimension, last, lastObject, unchanged)
                : Evaluate(last, lastObject);
            GeoPoint3 near = PointOf(dimension, reference.PointIndex) ?? reference.Point;
            GeoPoint2 at;

            if (
                !from.HasValue
                && reference.OsnapType == DxfOsnapType.Tangent
                && last != null
                && last.ObjectHandle == null
            )
            {
                from = last.Point;
            }

            if (from.HasValue)
            {
                if (
                    !DrawnFrom(
                        piece,
                        reference.OsnapType == DxfOsnapType.Tangent,
                        new GeoPoint2(from.Value.X, from.Value.Y),
                        new GeoPoint2(near.X, near.Y),
                        out at
                    )
                )
                {
                    return null;
                }
            }
            else if (!unchanged && !piece.IsRound && (reference.NearParameter < 0.0 || reference.NearParameter > 1.0))
            {
                at = ClosestOn(piece, GeoPoint2.Origin, true);
            }
            else
            {
                at = PointOn(piece, reference.NearParameter);
            }

            return new GeoPoint3(at.X, at.Y, near.Z);
        }

        /// <summary>
        /// The foot of the perpendicular from a point to a piece (its line run on, or its whole circle) or its point of tangency,
        /// of two the one nearer <paramref name="near"/>; false where there is none.
        /// </summary>
        private static bool DrawnFrom(Piece piece, bool tangent, GeoPoint2 from, GeoPoint2 near, out GeoPoint2 at)
        {
            at = default;

            if (!piece.IsRound)
            {
                if ((piece.B - piece.A).Length <= 0.0)
                {
                    return false;
                }

                at = ClosestOn(piece, from, true);
                return true;
            }

            GeoVector2 outward = from - piece.Center;
            double far = outward.Length;

            if (far <= 0.0 || (tangent && far <= piece.Radius))
            {
                return false;
            }

            GeoVector2 unit = outward / far;
            double turn = tangent ? Math.Acos(piece.Radius / far) : 0.0;
            bool found = false;

            foreach (double angle in tangent ? new[] { turn, -turn } : new[] { 0.0, Math.PI })
            {
                var way = new GeoVector2(
                    unit.X * Math.Cos(angle) - unit.Y * Math.Sin(angle),
                    unit.X * Math.Sin(angle) + unit.Y * Math.Cos(angle)
                );
                GeoPoint2 candidate = piece.Center + way * piece.Radius;

                if (!found || (candidate - near).Length < (at - near).Length)
                {
                    at = candidate;
                    found = true;
                }
            }

            return true;
        }

        /// <summary>
        /// A line, an arc or a circle a point of a dimension is tied to, or the segment of a light polyline its marker names
        /// (1 for the first): a line from <see cref="A"/> to <see cref="B"/>, else a round about <see cref="Center"/> from the
        /// angle <see cref="Start"/> counter-clockwise by <see cref="Sweep"/>.
        /// </summary>
        private struct Piece
        {
            internal bool IsRound;
            internal GeoPoint2 A;
            internal GeoPoint2 B;
            internal GeoPoint2 Center;
            internal double Radius;
            internal double Start;
            internal double Sweep;

            // An arc of a polyline counts its angles on from Start, as AutoCAD 2021 wrote 7.85398 for the end of a half circle
            // from -90 degrees; an arc or a circle counts them from 0 to 2 pi.
            internal bool Unwrapped;
        }

        /// <summary>The piece of an entity a reference names: a line, an arc, a circle, or the segment of a light polyline of the marker; false for any other.</summary>
        private static bool PieceOf(DxfEntity entity, int marker, out Piece piece)
        {
            piece = default;

            switch (entity)
            {
                case DxfLine line:
                    piece.A = new GeoPoint2(line.StartPoint.X, line.StartPoint.Y);
                    piece.B = new GeoPoint2(line.EndPoint.X, line.EndPoint.Y);
                    return true;
                case DxfArc arc:
                    piece.IsRound = true;
                    piece.Center = new GeoPoint2(arc.Center.X, arc.Center.Y);
                    piece.Radius = arc.Radius;
                    GeoPoint3 startPt = arc.Normal.Z < 0.0 ? arc.EndPoint : arc.StartPoint;
                    piece.Start = Normal(AngleOf(new GeoPoint2(startPt.X, startPt.Y), piece.Center));
                    piece.Sweep = Normal(arc.EndAngle - arc.StartAngle);
                    return true;
                case DxfCircle circle:
                    piece.IsRound = true;
                    piece.Center = new GeoPoint2(circle.Center.X, circle.Center.Y);
                    piece.Radius = circle.Radius;
                    piece.Sweep = 2.0 * Math.PI;
                    return true;
                case DxfPolyline polyline:
                    int count = polyline.NumberOfVertices;
                    int i = marker - 1;

                    if (i < 0 || i >= (polyline.Closed ? count : count - 1))
                    {
                        return false;
                    }

                    piece = SegmentPiece(
                        polyline.GetPoint3dAt(i),
                        polyline.GetPoint3dAt((i + 1) % count),
                        polyline.Normal.Z < 0.0 ? -polyline.GetBulgeAt(i) : polyline.GetBulgeAt(i)
                    );
                    return true;
                case DxfPolyline2d heavy:
                    return HeavySegment(heavy, marker, out piece, out _);
                default:
                    return false;
            }
        }

        /// <summary>The segment from one point to another of a bulge, as a piece.</summary>
        private static Piece SegmentPiece(GeoPoint3 from, GeoPoint3 to, double bulge)
        {
            Piece piece = default;
            var a = new GeoPoint2(from.X, from.Y);
            var b = new GeoPoint2(to.X, to.Y);
            piece.A = a;
            piece.B = b;

            if (Math.Abs(bulge) <= 1E-12 || (b - a).Length <= 1E-12)
            {
                return piece;
            }

            double sweep = 4.0 * Math.Atan(bulge);
            GeoVector2 chord = b - a;
            var left = new GeoVector2(-chord.Y, chord.X) / chord.Length;
            piece.IsRound = true;
            piece.Unwrapped = true;
            piece.Center = a + chord / 2.0 + left * (chord.Length / 2.0 / Math.Tan(sweep / 2.0));
            piece.Radius = (a - piece.Center).Length;
            piece.Start = Normal(AngleOf(sweep > 0.0 ? a : b, piece.Center));
            piece.Sweep = Math.Abs(sweep);
            return piece;
        }

        /// <summary>
        /// The segment a vertex of a POLYLINE starts, as AutoCAD 2021 reads a tie that names the vertex (those it makes on a
        /// POLYLINE drawn as one): a polyline whose segment <paramref name="marker"/> it is, the ones before it of no length, so
        /// that it is measured as the reference measures. Null where the vertex is gone, starts none, or is one of a spline's
        /// frame but the first, which stands on the start of the curve and keeps its ties.
        /// </summary>
        private static DxfPolyline VertexSegment(DxfPolyline2d heavy, string vertex, int marker)
        {
            List<DxfVertex2d> vertices = heavy.ToList();
            int at = vertices.FindIndex(v => DxfDatabase.SameHandle(v.Handle, vertex));

            bool Framed(DxfVertex2d v) => v.VertexType == DxfVertex2dType.SplineControlVertex;

            bool spline = heavy.PolyType != DxfPoly2dType.SimplePoly && heavy.PolyType != DxfPoly2dType.FitCurvePoly;

            if (at < 0 || (spline && at > 0 && Framed(vertices[at])))
            {
                return null;
            }

            // The next vertex drawn: a spline's curve closes onto its first point, past its frame.
            int next = at + 1;

            if (next >= vertices.Count || (spline && at > 0 && Framed(vertices[next])))
            {
                next = heavy.Closed ? (spline ? vertices.FindIndex(v => !Framed(v)) : 0) : -1;
            }

            if (next < 0)
            {
                return null;
            }

            GeoPoint3 from = heavy.VertexPosition(vertices[at]);
            GeoPoint3 to = heavy.VertexPosition(vertices[next]);
            var segment = new DxfPolyline { Elevation = from.Z };

            int before = Math.Max(1, marker) - 1;

            for (int i = 0; i < before; i++)
            {
                segment.AddVertexAt(i, new GeoPoint2(from.X, from.Y), 0.0, 0.0, 0.0);
            }

            double bulge = heavy.Normal.Z < 0.0 ? -vertices[at].Bulge : vertices[at].Bulge;
            segment.AddVertexAt(before, new GeoPoint2(from.X, from.Y), bulge, 0.0, 0.0);
            segment.AddVertexAt(before + 1, new GeoPoint2(to.X, to.Y), 0.0, 0.0, 0.0);
            return segment;
        }

        /// <summary>
        /// Segment <paramref name="marker"/> of a POLYLINE, counted from 1 through all its vertices, as AutoCAD 2021 counts
        /// them for the ties PEDIT leaves on the POLYLINE it made of a light one: fitted with a spline, the frame's first vertex
        /// stands before the curve's, so that the tie of the corner k of the light polyline is on the curve's point k - 1. None
        /// of a curve-fitted one, whose ties AutoCAD numbers by a rule not found: its points stay.
        /// </summary>
        private static bool HeavySegment(DxfPolyline2d heavy, int marker, out Piece piece, out double elevation)
        {
            List<DxfVertex2d> vertices = heavy.ToList();
            int i = marker - 1;
            piece = default;
            elevation = 0.0;

            if (
                heavy.PolyType == DxfPoly2dType.FitCurvePoly
                || i < 0
                || i >= (heavy.Closed ? vertices.Count : vertices.Count - 1)
            )
            {
                return false;
            }

            GeoPoint3 from = heavy.VertexPosition(vertices[i]);
            elevation = from.Z;
            piece = SegmentPiece(
                from,
                heavy.VertexPosition(vertices[(i + 1) % vertices.Count]),
                heavy.Normal.Z < 0.0 ? -vertices[i].Bulge : vertices[i].Bulge
            );
            return true;
        }

        /// <summary>The segment of a light polyline a point lies on, 1 for the first, the first of two that meet there; 0 for any other entity or a point on none.</summary>
        private static int MarkerAt(DxfEntity entity, GeoPoint2 point)
        {
            if (!(entity is DxfPolyline polyline))
            {
                return 0;
            }

            int count = polyline.NumberOfVertices;
            int segments = polyline.Closed ? count : count - 1;
            int best = 0;
            double nearest = double.MaxValue;

            for (int i = 1; i <= segments; i++)
            {
                if (PieceOf(polyline, i, out Piece piece))
                {
                    double d = (ClosestOn(piece, point) - point).Length;

                    if (d < nearest - Tolerance.Default.EqualPoint)
                    {
                        nearest = d;
                        best = i;
                    }
                }
            }

            return nearest <= Tolerance.Default.EqualPoint ? best : 0;
        }

        /// <summary>
        /// The straight segment of a light polyline whose line, run on past its ends, has the foot of the perpendicular from a
        /// point at the point given, 1 for the first; of two, the one whose own stretch lies nearer the foot, then the first.
        /// AutoCAD 2021 tied a foot (150, -400) drawn from (150, -450) square to the first segment of (0, -400)-(100, -400)-...
        /// to marker 1 at parameter 1.5. Nought where no segment has the foot there.
        /// </summary>
        private static int RunOnSegment(DxfPolyline polyline, GeoPoint2 from, GeoPoint2 foot)
        {
            int count = polyline.NumberOfVertices;
            int segments = polyline.Closed ? count : count - 1;
            double least = Tolerance.Default.EqualPoint;
            int best = 0;
            double nearest = double.MaxValue;

            for (int i = 1; i <= segments; i++)
            {
                if (
                    !PieceOf(polyline, i, out Piece piece)
                    || piece.IsRound
                    || (piece.B - piece.A).Length <= least
                    || (ClosestOn(piece, from, true) - foot).Length > least
                )
                {
                    continue;
                }

                double d = (ClosestOn(piece, foot) - foot).Length;

                if (d < nearest - least)
                {
                    nearest = d;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>The parameter of a point on a piece: the share of the way along a line, run on; the angle about a round.</summary>
        private static double ParameterOn(Piece piece, GeoPoint2 point)
        {
            if (!piece.IsRound)
            {
                GeoVector2 way = piece.B - piece.A;
                double squared = way.X * way.X + way.Y * way.Y;
                return squared <= 0.0 ? 0.0 : ((point.X - piece.A.X) * way.X + (point.Y - piece.A.Y) * way.Y) / squared;
            }

            double angle = Normal(AngleOf(point, piece.Center));

            if (!piece.Unwrapped)
            {
                return angle;
            }

            // Counted on from the start, a point past the end taken back below the start where it lies nearer that.
            angle = angle < piece.Start ? angle + 2.0 * Math.PI : angle;
            double past = angle - piece.Start - piece.Sweep;
            return past > 0.0 && past > piece.Start + 2.0 * Math.PI - angle ? angle - 2.0 * Math.PI : angle;
        }

        /// <summary>The point of a parameter on a piece (<see cref="ParameterOn"/>).</summary>
        private static GeoPoint2 PointOn(Piece piece, double parameter) =>
            piece.IsRound
                ? new GeoPoint2(
                    piece.Center.X + piece.Radius * Math.Cos(parameter),
                    piece.Center.Y + piece.Radius * Math.Sin(parameter)
                )
                : piece.A + (piece.B - piece.A) * parameter;

        /// <summary>The point of a piece nearest a point: on the line between its ends or run on, on the arc's stretch or anywhere on its circle.</summary>
        private static GeoPoint2 ClosestOn(Piece piece, GeoPoint2 point, bool runOn = false)
        {
            if (!piece.IsRound)
            {
                double t = ParameterOn(piece, point);
                return PointOn(piece, runOn ? t : Math.Max(0.0, Math.Min(1.0, t)));
            }

            double angle = (point - piece.Center).Length > 0.0 ? Normal(AngleOf(point, piece.Center)) : piece.Start;

            if (!runOn && Normal(angle - piece.Start) > piece.Sweep)
            {
                GeoPoint2 s = PointOn(piece, piece.Start);
                GeoPoint2 e = PointOn(piece, piece.Start + piece.Sweep);
                return (s - point).Length <= (e - point).Length ? s : e;
            }

            return PointOn(piece, angle);
        }

        private static double AngleOf(GeoPoint2 point, GeoPoint2 center) =>
            Math.Atan2(point.Y - center.Y, point.X - center.X);

        /// <summary>An angle brought to 0 to 2 pi.</summary>
        private static double Normal(double angle)
        {
            angle %= 2.0 * Math.PI;
            return angle < 0.0 ? angle + 2.0 * Math.PI : angle;
        }

        /// <summary>Whether the second handle is of an object made after the first's, by the number the handles are.</summary>
        private static bool Newer(string first, string second) =>
            second.Length != first.Length
                ? second.Length > first.Length
                : string.CompareOrdinal(second.ToUpperInvariant(), first.ToUpperInvariant()) > 0;

        /// <summary>
        /// A reference given another point of a dimension: the same object and place, and the same point drawn from, numbered as
        /// the point it ties now; null for null.
        /// </summary>
        internal static DxfOsnapPointRef Renumbered(DxfOsnapPointRef reference, int pointIndex) =>
            reference == null
                ? null
                : WithLast(
                    Copy(
                        reference,
                        pointIndex,
                        reference.ObjectHandle,
                        reference.Point,
                        reference.IntersectionObjectHandle
                    ),
                    reference.LastPointReference,
                    null
                );

        /// <summary>The reference without the point its perpendicular or tangent was drawn from, as AutoCAD 2021 ties the feature of an ordinate; null for null.</summary>
        internal static DxfOsnapPointRef WithoutLastPoint(DxfOsnapPointRef reference) =>
            reference == null
                ? null
                : Copy(
                    reference,
                    reference.PointIndex,
                    reference.ObjectHandle,
                    reference.Point,
                    reference.IntersectionObjectHandle
                );

        /// <summary>A copy of a reference without its last point, numbered, tied to the objects and at the point given; its snap, segments, parameter, viewport and xref handles kept.</summary>
        private static DxfOsnapPointRef Copy(
            DxfOsnapPointRef reference,
            int pointIndex,
            string handle,
            GeoPoint3 point,
            string otherHandle
        ) =>
            new DxfOsnapPointRef(
                pointIndex,
                reference.OsnapType,
                handle,
                reference.SubentType,
                reference.GsMarker,
                reference.NearParameter,
                point,
                otherHandle,
                reference.IntersectionSubentType,
                reference.IntersectionGsMarker,
                null,
                reference.ViewportHandle,
                reference.XrefHandles,
                reference.IntersectionXrefHandles,
                reference.PathHandles,
                reference.IntersectionPathHandles
            );

        /// <summary>
        /// A reference given the point its perpendicular or tangent was drawn from, as another had it: that point's reference,
        /// its object put for the one named in <paramref name="objects"/> where it is there, or a point of no object where it
        /// was of none or its object is not there; the reference as it is where it had none.
        /// </summary>
        private static DxfOsnapPointRef WithLast(
            DxfOsnapPointRef reference,
            DxfOsnapPointRef last,
            IReadOnlyDictionary<string, DxfEntity> objects
        )
        {
            if (last == null)
            {
                return reference;
            }

            if (last.ObjectHandle == null)
            {
                return reference.WithLastPoint(last.Point);
            }

            if (objects == null)
            {
                return reference.WithLastPoint(last);
            }

            DxfOsnapPointRef onto = Onto(last, last.PointIndex, last.Point, objects);
            return reference.WithLastPoint(onto ?? last.WithLastPoint(last.Point).LastPointReference);
        }

        /// <summary>
        /// A reference, without its last point, tied to the copies of its objects: of the objects of the space, and for one
        /// into a block of the INSERT it goes through. Null where one of them is not among <paramref name="copies"/>.
        /// </summary>
        private static DxfOsnapPointRef Onto(
            DxfOsnapPointRef reference,
            int pointIndex,
            GeoPoint3 point,
            IReadOnlyDictionary<string, DxfEntity> copies
        )
        {
            string handle = reference.ObjectHandle;
            string other = reference.IntersectionObjectHandle;
            IReadOnlyList<string> path = reference.PathHandles;
            IReadOnlyList<string> otherPath = reference.IntersectionPathHandles;

            if (handle == null || !copies.TryGetValue(TopOf(reference), out DxfEntity to))
            {
                return null;
            }

            if (path.Count > 0)
            {
                path = new[] { to.Handle }.Concat(path.Skip(1)).ToArray();

                // A vertex of a 3D polyline is copied with it; an object of a block stays the definition's.
                handle = copies.TryGetValue(handle, out DxfEntity vertex) ? vertex.Handle : handle;
            }
            else
            {
                handle = to.Handle;
            }

            if (other != null)
            {
                if (!copies.TryGetValue(SecondTopOf(reference), out DxfEntity second))
                {
                    return null;
                }

                if (otherPath.Count > 0)
                {
                    otherPath = new[] { second.Handle }.Concat(otherPath.Skip(1)).ToArray();
                }
                else
                {
                    other = second.Handle;
                }
            }

            return new DxfOsnapPointRef(
                pointIndex,
                reference.OsnapType,
                handle,
                reference.SubentType,
                reference.GsMarker,
                reference.NearParameter,
                point,
                other,
                reference.IntersectionSubentType,
                reference.IntersectionGsMarker,
                null,
                reference.ViewportHandle,
                reference.XrefHandles,
                reference.IntersectionXrefHandles,
                path,
                otherPath
            );
        }

        /// <summary>
        /// The reference of the point of a dimension that stands at a place, numbered as another point, as DIMCONTINUE and
        /// DIMBASELINE tie the first origin of the next dimension to what the origin it starts from was tied to; null where no
        /// tied point of the dimension stands there.
        /// </summary>
        internal static DxfOsnapPointRef TiedAt(DxfDimension dimension, GeoPoint2 at, int pointIndex)
        {
            DxfDimAssoc assoc = dimension?.DimAssoc;

            if (assoc == null)
            {
                return null;
            }

            foreach (DxfOsnapPointRef reference in assoc.PointReferences)
            {
                GeoPoint3? own = PointOf(dimension, reference.PointIndex);

                if (own.HasValue && Distance(at, own.Value) <= Tolerance.Default.EqualPoint)
                {
                    return Renumbered(reference, pointIndex);
                }
            }

            return null;
        }

        /// <summary>
        /// The reference of a vertex of a light polyline, as AutoCAD 2021's QDIM writes it: the start of the segment from it
        /// (its marker the segment, 1 for the first), the end of the last segment for the last vertex of an open one.
        /// </summary>
        internal static DxfOsnapPointRef VertexOf(DxfPolyline polyline, int vertex)
        {
            int segments = polyline.Closed ? polyline.NumberOfVertices : polyline.NumberOfVertices - 1;
            GeoPoint3 point = polyline.GetPointAtParameter(vertex);
            return vertex < segments
                ? new DxfOsnapPointRef(0, DxfOsnapType.StartPoint, polyline.Handle, vertex + 1, 0.0, point, null)
                : new DxfOsnapPointRef(0, DxfOsnapType.Endpoint, polyline.Handle, vertex, 1.0, point, null);
        }

        /// <summary>
        /// The references of two lines selected for DIMANGULAR: the start and the end of the dimension's first line (the line
        /// selected second, as AutoCAD 2021 writes it), then of its second, the four points of the dimension, as AutoCAD 2021
        /// ties each to its line. Where a line is the side of a polyline DIM took (<paramref name="firstOf"/>, <paramref name="secondOf"/>)
        /// the reference names the polyline and the side's marker (1 for the first side), as AutoCAD 2021 writes them.
        /// </summary>
        internal static DxfOsnapPointRef[] TwoLines(
            DxfLine first,
            DxfLine second,
            DxfPolyline firstOf = null,
            int firstMarker = 0,
            DxfPolyline secondOf = null,
            int secondMarker = 0
        )
        {
            string firstHandle = HandleOf((DxfEntity)firstOf ?? first);
            string secondHandle = HandleOf((DxfEntity)secondOf ?? second);
            return new[]
            {
                new DxfOsnapPointRef(0, DxfOsnapType.StartPoint, firstHandle, firstMarker, 0.0, first.StartPoint, null),
                new DxfOsnapPointRef(1, DxfOsnapType.Endpoint, firstHandle, firstMarker, 1.0, first.EndPoint, null),
                new DxfOsnapPointRef(
                    2,
                    DxfOsnapType.StartPoint,
                    secondHandle,
                    secondMarker,
                    0.0,
                    second.StartPoint,
                    null
                ),
                new DxfOsnapPointRef(3, DxfOsnapType.Endpoint, secondHandle, secondMarker, 1.0, second.EndPoint, null),
            };
        }

        /// <summary>The references of a line selected for DIMLINEAR or DIMALIGNED: its start and its end, as AutoCAD 2021 writes them.</summary>
        internal static DxfOsnapPointRef[] LineEnds(DxfLine line) =>
            new[]
            {
                new DxfOsnapPointRef(0, DxfOsnapType.StartPoint, HandleOf(line), 0, 0.0, line.StartPoint, null),
                new DxfOsnapPointRef(1, DxfOsnapType.Endpoint, HandleOf(line), 0, 1.0, line.EndPoint, null),
            };

        /// <summary>
        /// The references of a straight side of a light polyline (<paramref name="marker"/>, 1 for the first side) selected for
        /// DIMLINEAR, DIMALIGNED or DIM: its start and its end, as AutoCAD 2021 writes them for a line, each naming the polyline
        /// and the marker of the side.
        /// </summary>
        internal static DxfOsnapPointRef[] SideEnds(DxfPolyline polyline, DxfLine side, int marker) =>
            new[]
            {
                new DxfOsnapPointRef(
                    0,
                    DxfOsnapType.StartPoint,
                    HandleOf(polyline),
                    marker,
                    0.0,
                    side.StartPoint,
                    null
                ),
                new DxfOsnapPointRef(1, DxfOsnapType.Endpoint, HandleOf(polyline), marker, 1.0, side.EndPoint, null),
            };

        /// <summary>The reference of an arc or a circle selected for DIMRADIUS or DIMDIAMETER: its center, the second point, as AutoCAD 2021 writes it.</summary>
        internal static DxfOsnapPointRef[] CenterOf(DxfEntity curve) =>
            new[]
            {
                new DxfOsnapPointRef(
                    1,
                    DxfOsnapType.Center,
                    HandleOf(curve),
                    0,
                    0.0,
                    curve is DxfArc arc ? arc.Center : ((DxfCircle)curve).Center,
                    null
                ),
            };

        /// <summary>The references of an arc selected for DIMANGULAR: its start, its end and its center, as AutoCAD 2021 writes them.</summary>
        internal static DxfOsnapPointRef[] ArcEnds(DxfArc arc) =>
            new[]
            {
                new DxfOsnapPointRef(
                    0,
                    DxfOsnapType.StartPoint,
                    HandleOf(arc),
                    0,
                    arc.StartAngle,
                    arc.StartPoint,
                    null
                ),
                new DxfOsnapPointRef(1, DxfOsnapType.Endpoint, HandleOf(arc), 0, arc.EndAngle, arc.EndPoint, null),
                new DxfOsnapPointRef(2, DxfOsnapType.Center, HandleOf(arc), 0, 0.0, arc.Center, null),
            };

        /// <summary>
        /// The arc segment of a light polyline that DIMARC measures: the segment nearest the point picked (the first arc segment
        /// where none was), given as its centre, radius, the angle it starts at running counter-clockwise, its sweep and its
        /// marker (1 for the first segment). False where that segment is straight or the polyline has no arc segment.
        /// </summary>
        internal static bool ArcSegmentAt(
            DxfPolyline polyline,
            GeoPoint2? picked,
            out GeoPoint2 center,
            out double radius,
            out double start,
            out double sweep,
            out int marker
        )
        {
            center = default;
            radius = 0.0;
            start = 0.0;
            sweep = 0.0;
            marker = 0;
            int segments = polyline.Closed ? polyline.NumberOfVertices : polyline.NumberOfVertices - 1;
            double nearest = double.MaxValue;

            for (int i = 1; i <= segments; i++)
            {
                if (!PieceOf(polyline, i, out Piece piece))
                {
                    continue;
                }

                if (!picked.HasValue)
                {
                    if (!piece.IsRound)
                    {
                        continue;
                    }

                    marker = i;
                    break;
                }

                double d = (ClosestOn(piece, picked.Value) - picked.Value).Length;

                if (d < nearest - Tolerance.Default.EqualPoint)
                {
                    nearest = d;
                    marker = i;
                }
            }

            if (marker == 0 || !PieceOf(polyline, marker, out Piece found) || !found.IsRound)
            {
                return false;
            }

            center = found.Center;
            radius = found.Radius;
            start = found.Start;
            sweep = found.Sweep;
            return radius > Tolerance.Default.EqualPoint;
        }

        /// <summary>
        /// The start and end points and osnap types of a light polyline's arc segment (<paramref name="marker"/>, 1 for the
        /// first), ordered counter-clockwise along the arc: StartPoint/Endpoint for a counter-clockwise bulge, and
        /// Endpoint/StartPoint for a clockwise bulge.
        /// </summary>
        private static void PolylineArcEndTypes(
            DxfPolyline polyline,
            int marker,
            out GeoPoint3 startPoint,
            out GeoPoint3 endPoint,
            out DxfOsnapType startType,
            out DxfOsnapType endType
        )
        {
            double bulge = polyline.GetBulgeAt(marker - 1);
            bool counter = (polyline.Normal.Z < 0.0 ? -bulge : bulge) > 0.0;
            GeoPoint3 first = polyline.GetPointAtParameter(marker - 1.0);
            GeoPoint3 last = polyline.GetPointAtParameter((double)marker);
            startPoint = counter ? first : last;
            endPoint = counter ? last : first;
            startType = counter ? DxfOsnapType.StartPoint : DxfOsnapType.Endpoint;
            endType = counter ? DxfOsnapType.Endpoint : DxfOsnapType.StartPoint;
        }

        /// <summary>
        /// The references of an arc segment of a light polyline (<paramref name="marker"/>, 1 for the first) selected for
        /// DIMLINEAR or DIMALIGNED: StartPoint at the arc's start angle and Endpoint at start + sweep for a counter-clockwise
        /// bulge, or Endpoint at start and StartPoint at start + sweep for a clockwise bulge, as AutoCAD 2021 writes them.
        /// </summary>
        internal static DxfOsnapPointRef[] PolylineArcEnds(DxfPolyline polyline, int marker)
        {
            if (!PieceOf(polyline, marker, out Piece piece) || !piece.IsRound)
            {
                return new DxfOsnapPointRef[2];
            }

            PolylineArcEndTypes(
                polyline,
                marker,
                out GeoPoint3 startPoint,
                out GeoPoint3 endPoint,
                out DxfOsnapType startType,
                out DxfOsnapType endType
            );
            return new[]
            {
                new DxfOsnapPointRef(0, startType, HandleOf(polyline), marker, piece.Start, startPoint, null),
                new DxfOsnapPointRef(1, endType, HandleOf(polyline), marker, piece.Start + piece.Sweep, endPoint, null),
            };
        }

        /// <summary>
        /// The reference of the arc segment of a light polyline (<paramref name="marker"/>, 1 for the first segment) selected for
        /// DIMRADIUS or DIMDIAMETER through DIM: its center, the second point, as a Center of the marker whose parameter is the
        /// angle the arc starts at running counter-clockwise, as AutoCAD 2021 writes it (4.71239 for the half circle that starts at
        /// -90 degrees). A reference of null where that segment is straight.
        /// </summary>
        internal static DxfOsnapPointRef[] PolylineArcCenter(DxfPolyline polyline, int marker)
        {
            if (!PieceOf(polyline, marker, out Piece piece) || !piece.IsRound)
            {
                return new DxfOsnapPointRef[1];
            }

            double z = polyline.GetPointAtParameter(marker - 1.0).Z;
            return new[]
            {
                new DxfOsnapPointRef(
                    1,
                    DxfOsnapType.Center,
                    HandleOf(polyline),
                    marker,
                    piece.Start,
                    new GeoPoint3(piece.Center.X, piece.Center.Y, z),
                    null
                ),
            };
        }

        /// <summary>
        /// The references of an arc segment of a light polyline (<paramref name="marker"/>, 1 for the first segment) selected for
        /// DIMANGULAR through DIM: its start and end as <see cref="PolylineArcEnds"/> gives them, then its center as an arc's
        /// third reference.
        /// </summary>
        internal static DxfOsnapPointRef[] PolylineArcAngleEnds(DxfPolyline polyline, int marker)
        {
            DxfOsnapPointRef[] ends = PolylineArcEnds(polyline, marker);
            return new[] { ends[0], ends[1], Renumbered(PolylineArcCenter(polyline, marker)[0], 2) };
        }

        /// <summary>
        /// The references of an arc length dimension of an arc, or of the arc segment of a polyline (<paramref name="marker"/>,
        /// 1 for its first segment, 0 for an arc), as AutoCAD 2021 writes them: the ends of the length measured as the start and
        /// end of the arc (a polyline's by the way its path runs: the segment's start vertex where it turns counter-clockwise, its
        /// end vertex where it turns clockwise), the parameters counted on from the arc's start, the end past a turn where it
        /// crosses 0: 5.235988 and 8.028514 for the arc from 300 to 100 degrees. A partial length's are nearest points of the arc
        /// at their angles counted so, 0.349066 and 1.745329 for one from 20 to 100 degrees. Then the arc's centre, at the
        /// parameter of the arc's start. When <paramref name="dimension"/> is null (such as in DIMREASSOCIATE), the whole arc's
        /// start (0), end (1), and centre (2) references are returned directly.
        /// </summary>
        internal static DxfOsnapPointRef[] ArcLengthEnds(
            DxfEntity source,
            int marker,
            GeoPoint2 center,
            double start,
            double sweep,
            DxfArcDimension dimension = null
        )
        {
            GeoPoint3 startPoint;
            GeoPoint3 endPoint;
            GeoPoint3 centerPoint;
            DxfOsnapType startType = DxfOsnapType.StartPoint;
            DxfOsnapType endType = DxfOsnapType.Endpoint;

            if (source is DxfArc arc)
            {
                startPoint = arc.StartPoint;
                endPoint = arc.EndPoint;
                centerPoint = arc.Center;
            }
            else
            {
                var polyline = (DxfPolyline)source;
                PolylineArcEndTypes(polyline, marker, out startPoint, out endPoint, out startType, out endType);
                centerPoint = new GeoPoint3(center.X, center.Y, startPoint.Z);
            }

            var references = new DxfOsnapPointRef[3];

            if (dimension == null)
            {
                references[0] = new DxfOsnapPointRef(0, startType, HandleOf(source), marker, start, startPoint, null);
                references[1] = new DxfOsnapPointRef(
                    1,
                    endType,
                    HandleOf(source),
                    marker,
                    start + sweep,
                    endPoint,
                    null
                );
            }
            else
            {
                double least = Tolerance.Default.EqualPoint;
                GeoPoint3[] ends = { dimension.XLine1Point, dimension.XLine2Point };

                for (int i = 0; i < 2; i++)
                {
                    GeoPoint3 end = ends[i];
                    var at = new GeoPoint2(end.X, end.Y);
                    references[i] =
                        !dimension.IsPartial && Distance(at, startPoint) <= least
                            ? new DxfOsnapPointRef(i, startType, HandleOf(source), marker, start, startPoint, null)
                        : !dimension.IsPartial && Distance(at, endPoint) <= least
                            ? new DxfOsnapPointRef(i, endType, HandleOf(source), marker, start + sweep, endPoint, null)
                        : new DxfOsnapPointRef(
                            i,
                            DxfOsnapType.Nearest,
                            HandleOf(source),
                            marker,
                            start + Normal(AngleOf(at, center) - start),
                            end,
                            null
                        );
                }
            }

            references[2] = new DxfOsnapPointRef(
                2,
                DxfOsnapType.Center,
                HandleOf(source),
                marker,
                start,
                centerPoint,
                null
            );
            return references;
        }

        /// <summary>
        /// The references of a circle selected for DIMANGULAR, as AutoCAD 2021 writes them: the point picked on it as its
        /// nearest point at that angle, its center as the vertex, and the second point as a nearest point of the object it was
        /// snapped to, which AutoCAD 2021 wrote so: on a line or a straight segment of a polyline at the parameter of the point
        /// on the circle, run on (-0.9197 along (260, 40)-(300, 40) for the end (300, 40) seen from a circle of 25 about
        /// (200, 0)); on another arc or circle, an arc of a polyline (its segment the marker) or a POINT, at nought, as AutoCAD
        /// 2021 tied the end (780, -1500) of a polyline's second segment, a half circle about (780, -1530), at marker 2 and
        /// parameter 0; on the circle itself at the angle of the point; with no object snapped, or another, on the circle at its
        /// angle.
        /// </summary>
        internal static DxfOsnapPointRef[] CircleAngle(
            CadDocument document,
            DxfCircle circle,
            GeoPoint2 first,
            GeoPoint2 second,
            CadSnapResult secondSnap
        )
        {
            var center = new GeoPoint2(circle.Center.X, circle.Center.Y);
            DxfEntity snapped =
                secondSnap?.Handle == null || secondSnap.ViewportHandle != null || secondSnap.Kind == CadSnapKind.None
                    ? null
                    : document.FindEntity(secondSnap.Handle);
            var at = new GeoPoint3(second.X, second.Y, circle.Center.Z);
            DxfOsnapPointRef end = null;

            switch (snapped)
            {
                case DxfLine line:
                    end = new DxfOsnapPointRef(
                        1,
                        DxfOsnapType.Nearest,
                        HandleOf(line),
                        0,
                        Along(line, second),
                        at,
                        null
                    );
                    break;
                case DxfPolyline polyline:
                    int marker = MarkerAt(polyline, secondSnap.Point);

                    if (PieceOf(polyline, marker, out Piece piece))
                    {
                        end = new DxfOsnapPointRef(
                            1,
                            DxfOsnapType.Nearest,
                            HandleOf(polyline),
                            marker,
                            piece.IsRound ? 0.0 : ParameterOn(piece, second),
                            at,
                            null
                        );
                    }

                    break;
                case DxfArc _:
                case DxfCircle other when !ReferenceEquals(other, circle):
                case DxfDBPoint _:
                    end = new DxfOsnapPointRef(1, DxfOsnapType.Nearest, HandleOf(snapped), 0, 0.0, at, null);
                    break;
            }

            return new[]
            {
                new DxfOsnapPointRef(
                    0,
                    DxfOsnapType.Nearest,
                    HandleOf(circle),
                    0,
                    Normal(AngleOf(first, center)),
                    new GeoPoint3(first.X, first.Y, circle.Center.Z),
                    null
                ),
                end
                    ?? new DxfOsnapPointRef(
                        1,
                        DxfOsnapType.Nearest,
                        HandleOf(circle),
                        0,
                        Normal(AngleOf(second, center)),
                        at,
                        null
                    ),
                new DxfOsnapPointRef(2, DxfOsnapType.Center, HandleOf(circle), 0, 0.0, circle.Center, null),
            };
        }

        /// <summary>
        /// Ties a dimension just made to the objects its points were snapped to, as part of the command's step, where the
        /// drawing's DIMASSOC is 2 and a point was snapped to an object followed; nothing otherwise.
        /// </summary>
        internal static void Tie(CadCommandContext c, string handle, IEnumerable<DxfOsnapPointRef> references)
        {
            var list = new List<DxfOsnapPointRef>();

            foreach (DxfOsnapPointRef reference in references)
            {
                if (reference != null)
                {
                    list.Add(reference);
                }
            }

            // A drawing of R12 has no dictionary to hold what ties a dimension to its objects.
            if (handle == null || list.Count == 0 || c.Database.DimAssoc != 2 || !c.Database.File.Supports(1012))
            {
                return;
            }

            // Points snapped through a viewport are tied, to the same one, or not at all.
            DxfViewport through = null;

            if (list.Exists(r => r.ViewportHandle != null))
            {
                through = ThroughOne(c.Document, c.Document.FindEntity(handle), list);

                if (through == null)
                {
                    return;
                }
            }

            c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Associative", "No", "Yes") },
                s =>
                {
                    var dimension = (DxfDimension)s.Document.FindEntity(handle);
                    SetAssoc(dimension, list);

                    if (through != null && ScaleThrough(dimension, through))
                    {
                        CadCommands.Redraw(dimension);
                    }
                }
            );
        }

        /// <summary>Wraps every non-null reference in <paramref name="references"/> with <paramref name="viewport"/> when non-null.</summary>
        internal static DxfOsnapPointRef[] WithViewport(DxfOsnapPointRef[] references, DxfViewport viewport)
        {
            if (viewport == null || references == null)
            {
                return references;
            }

            var wrapped = new DxfOsnapPointRef[references.Length];

            for (int i = 0; i < references.Length; i++)
            {
                wrapped[i] = references[i]?.WithViewport(viewport.Handle);
            }

            return wrapped;
        }

        /// <summary>
        /// Point 0 reference of a trans-spatial ordinate dimension: tied to the viewport itself (<c>72=0, 331=vp, 73=0</c>)
        /// so the ordinate origin tracks the model UCS origin shown through that viewport, as AutoCAD 2021 writes it.
        /// </summary>
        internal static DxfOsnapPointRef OrdinateOrigin(DxfViewport viewport) =>
            new DxfOsnapPointRef(
                0,
                DxfOsnapType.None,
                viewport.Handle,
                0,
                0,
                0.0,
                GeoPoint3.Origin,
                null,
                0,
                0,
                null,
                null
            );

        /// <summary>The model UCS origin of a viewport mapped to paper space.</summary>
        internal static GeoPoint3 ModelUcsOriginOnSheet(DxfViewport viewport) =>
            OnSheet(viewport, viewport.UcsPerViewport ? viewport.Ucs.Origin : GeoPoint3.Origin);

        /// <summary>The paper-to-model scale ratio of a viewport (<c>Height / ViewHeight</c>), or 1 when not trans-spatial.</summary>
        internal static double ViewportScale(DxfViewport viewport) =>
            viewport != null && viewport.Height > 0.0 && viewport.ViewHeight > 0.0
                ? viewport.Height / viewport.ViewHeight
                : 1.0;

        /// <summary>The trans-spatial linear scale factor (<c>-ViewHeight / Height</c>) for a viewport, or null when invalid.</summary>
        internal static double? TransSpaceDimlfac(DxfViewport viewport) =>
            viewport != null && viewport.Height > 0.0 && viewport.ViewHeight > 0.0
                ? -viewport.ViewHeight / viewport.Height
                : (double?)null;

        /// <summary>
        /// The viewport the references of a dimension on a layout were all snapped through, as AutoCAD 2021 ties one
        /// (trans-spatial association); null where a reference was not snapped through one, or through another (AutoCAD leaves
        /// a dimension with a point of the sheet and a point through a viewport tied to nothing, and measures it on the sheet).
        /// </summary>
        private static DxfViewport ThroughOne(
            CadDocument document,
            DxfEntity dimension,
            IReadOnlyList<DxfOsnapPointRef> references
        )
        {
            if (!(dimension is DxfDimension))
            {
                return null;
            }

            string handle = null;

            foreach (DxfOsnapPointRef reference in references)
            {
                if (reference.ViewportHandle != null)
                {
                    handle = reference.ViewportHandle;
                    break;
                }
            }

            if (handle == null)
            {
                return null;
            }

            foreach (DxfOsnapPointRef reference in references)
            {
                if (
                    dimension is DxfOrdinateDimension
                    && reference.PointIndex == 0
                    && reference.OsnapType == DxfOsnapType.None
                    && reference.ViewportHandle == null
                )
                {
                    if (!string.Equals(reference.ObjectHandle, handle, StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }

                    continue;
                }

                if (
                    reference.ViewportHandle == null
                    || !string.Equals(reference.ViewportHandle, handle, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return null;
                }
            }

            return document.FindEntity(handle) as DxfViewport;
        }

        /// <summary>
        /// Gives a dimension tied through a viewport the size of the model as AutoCAD 2021 does: its DIMLFAC the negative of the
        /// viewport's scale over one (-2 for a viewport at 1:2, which a dimension of 50 on the sheet shows as 100), kept in the
        /// extended data AutoCAD names ACAD_DIMASSOC_OVERRIDDEN_DIMLFAC (0, none of the user's), ACAD_DIMASSOC_CALC_DIMLFAC and
        /// ACAD_DIMASSOC_DIMLFAC. Angular dimensions do not scale with DIMLFAC. False where the dimension already has that
        /// scale and extended data; its picture is not drawn again.
        /// </summary>
        private static bool ScaleThrough(DxfDimension dimension, DxfViewport viewport)
        {
            if (dimension is DxfPoint3AngularDimension || dimension is DxfLineAngularDimension2)
            {
                return false;
            }

            double? computed = TransSpaceDimlfac(viewport);

            if (!computed.HasValue)
            {
                return false;
            }

            double factor = computed.Value;
            bool sameFactor = Math.Abs(dimension.Dimlfac - factor) <= Math.Abs(factor) * Tolerance.Default.EqualVector;
            IReadOnlyList<DxfTypedValue> existing = dimension.GetXDataForApplication("ACAD_DIMASSOC_DIMLFAC");
            bool sameXData =
                existing != null
                && existing.Count >= 2
                && double.TryParse(
                    existing[1].Value,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out double stored
                )
                && Math.Abs(stored - factor) <= Math.Abs(factor) * Tolerance.Default.EqualVector;

            if (sameFactor && sameXData)
            {
                return false;
            }

            string text = factor.ToString("R", CultureInfo.InvariantCulture);
            dimension.Dimlfac = factor;
            dimension.XData = new[]
            {
                new DxfTypedValue(1001, "ACAD_DIMASSOC_OVERRIDDEN_DIMLFAC"),
                new DxfTypedValue(1040, "0"),
                new DxfTypedValue(1001, "ACAD_DIMASSOC_CALC_DIMLFAC"),
                new DxfTypedValue(1040, text),
                new DxfTypedValue(1001, "ACAD_DIMASSOC_DIMLFAC"),
                new DxfTypedValue(1040, text),
            };
            return !sameFactor;
        }

        /// <summary>
        /// Runs <paramref name="change"/> (such as <c>-DIMSTYLE Apply</c>, <c>DIMUPDATE</c> or <c>DIMOVERRIDE Clear</c>) and,
        /// when <paramref name="dimension"/> is a trans-spatial associative dimension, updates its viewport
        /// <see cref="DxfDimension.Dimlfac"/> (<see cref="ScaleThrough"/>) and re-places it against the viewport's current
        /// scale and view, as AutoCAD 2021 does (matching <c>DIMREGEN</c> for that dimension).
        /// </summary>
        internal static void RefreshTransSpace(CadDocument document, DxfDimension dimension, Action change)
        {
            double? oldDimlfac =
                dimension?.DimAssoc?.IsTransSpace == true && dimension.Dimlfac < 0.0
                    ? dimension.Dimlfac
                    : (double?)null;
            change();

            if (dimension?.DimAssoc?.IsTransSpace == true)
            {
                FollowOne(
                    document,
                    dimension,
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                    previousDimlfac: oldDimlfac
                );
            }
        }

        /// <summary>
        /// Follows an edit: each associative dimension tied to an entity the edit changed or erased has its points moved to where
        /// the references now say and its picture drawn again, or is untied where its objects are gone or it was moved off them
        /// itself. Returns the records of the dimensions changed so, for the edit's step; none where no dimension is tied.
        /// </summary>
        internal static List<CadEditRecord> Follow(
            CadDocument document,
            IReadOnlyList<CadEditRecord> planned,
            IReadOnlyList<CadEditRecord> made,
            List<string> notices = null
        )
        {
            var followed = new List<CadEditRecord>();
            var edited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> mirrored = null;
            var dimensions = new SortedSet<string>(StringComparer.Ordinal);

            foreach (IReadOnlyList<CadEditRecord> records in new[] { planned, made })
            {
                foreach (CadEditRecord record in records)
                {
                    if (record.Handle == null)
                    {
                        continue;
                    }

                    switch (record.Kind)
                    {
                        case CadEditRecordKind.Transformed:
                        case CadEditRecordKind.Reshaped:
                        case CadEditRecordKind.PropertyChanged:
                            // DIMREGEN's own records name the dimensions it moves itself.
                            if (record.Property == RegenerateProperty)
                            {
                                continue;
                            }

                            break;
                        case CadEditRecordKind.Erased:
                            break;
                        default:
                            continue;
                    }

                    DxfEntity entity = document.FindKept(record.Handle);

                    if (entity == null)
                    {
                        continue;
                    }

                    // Property edits on a dimension itself (color, layer, dimstyle, overrides) never move its tied
                    // origins and must not trigger follow or disassociate a trans-spatial dimension before DIMREGEN.
                    if (
                        record.Kind == CadEditRecordKind.PropertyChanged
                        && (entity is DxfDimension || entity is DxfLeader)
                    )
                    {
                        continue;
                    }

                    if (record.Kind != CadEditRecordKind.Erased)
                    {
                        if (
                            record.Kind == CadEditRecordKind.Transformed
                            && string.Equals(record.Property, "Mirror", StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            (mirrored ?? (mirrored = new HashSet<string>(StringComparer.OrdinalIgnoreCase))).Add(
                                record.Handle
                            );
                        }

                        edited.Add(record.Handle);
                    }

                    // A dimension tied through a viewport follows the view of the viewport only at DIMREGEN, as AutoCAD 2021's
                    // does: the viewport zoomed or panned changes nothing until then; erased, it unties the dimension.
                    if (record.Kind != CadEditRecordKind.Erased && entity is DxfViewport)
                    {
                        continue;
                    }

                    dimensions.UnionWith(Tied(document, entity));
                }
            }

            // A block redefined or edited changes what every INSERT of it draws, and what dimensions tied into them measure.
            foreach (DxfBlockReference insert in InsertsOfRedefined(document, planned, made))
            {
                edited.Add(insert.Handle);
                dimensions.UnionWith(Tied(document, insert));
            }

            var shares = new CadPictureShares(document.Database);
            var cache = new NestedCache();

            foreach (string handle in dimensions)
            {
                if (document.FindEntity(handle) is DxfLeader leader)
                {
                    string did = FollowLeader(document, leader, edited, mirrored, notices, cache);

                    if (did != null)
                    {
                        followed.Add(
                            new CadEditRecord(
                                did == "Untied" ? CadEditRecordKind.PropertyChanged : CadEditRecordKind.Reshaped,
                                leader.Handle,
                                "Associative",
                                null,
                                did
                            )
                            {
                                Space = document.FindSpace(handle)?.Name,
                            }
                        );
                    }

                    continue;
                }

                if (!(document.FindEntity(handle) is DxfDimension dimension) || dimension.DimAssoc == null)
                {
                    continue;
                }

                string space = document.FindSpace(handle)?.Name;
                string said = FollowOne(document, dimension, edited, notices, mirrored, shares: shares, cache: cache);

                if (said != null)
                {
                    followed.Add(
                        new CadEditRecord(
                            said == "Untied" ? CadEditRecordKind.PropertyChanged : CadEditRecordKind.Reshaped,
                            dimension.Handle,
                            "Associative",
                            null,
                            said
                        )
                        {
                            Space = space,
                        }
                    );
                }
            }

            return followed;
        }

        /// <summary>
        /// Follows the object a leader is tied to, as AutoCAD 2021 does: the object moved, stretched or scaled takes the
        /// leader's arrow with it, its other vertices left where they stand; the object erased unties the leader, and so does
        /// the leader moved alone, or turned about its tail, where one turned about its arrow or moved with its object stays
        /// tied. A line from (0, 0) moved down by 10 takes an arrow at (0, 0) to (0, -10). "Moved", "Untied" or null.
        /// </summary>
        /// <remarks>The point the DIMASSOC keeps is left as it is, as AutoCAD leaves it: the object says where it is.</remarks>
        private static string FollowLeader(
            CadDocument document,
            DxfLeader leader,
            ISet<string> edited,
            ISet<string> mirrored,
            List<string> notices,
            NestedCache cache
        )
        {
            DxfDimAssoc assoc = DxfDimension.AssocOf(leader);

            if (assoc == null || assoc.PointReferences.Count == 0)
            {
                return null;
            }

            DxfOsnapPointRef reference = SwapMirroredArcEnd(
                document,
                assoc.PointReferences[0],
                mirrored,
                out bool swapped
            );
            bool itselfEdited = edited.Contains(leader.Handle);
            bool objectsEdited = TopsOf(reference)
                .Any(top => LiveEntity(document, top) == null || edited.Contains(top));

            if (!itselfEdited && !objectsEdited)
            {
                return null;
            }

            DxfEntity entity = Target(document, reference, cache, out bool unknown);
            DxfEntity other = null;
            bool otherUnknown = false;

            if (reference.IntersectionObjectHandle != null)
            {
                other = Target(document, reference, cache, out otherUnknown, true);
            }

            DxfViewport viewport =
                reference.ViewportHandle == null ? null : LiveEntity(document, reference.ViewportHandle) as DxfViewport;

            if (
                (entity == null && !unknown)
                || (reference.IntersectionObjectHandle != null && other == null && !otherUnknown)
                || (reference.ViewportHandle != null && viewport == null)
            )
            {
                DxfDimension.Release(leader, assoc);
                notices?.Add(DisassociatedNotice(1, 0));
                return "Untied";
            }

            GeoPoint3 arrow = leader.FirstVertex;
            GeoPoint3? point = LeaderPoint(reference, entity, other, arrow, viewport);

            // Where it cannot be told where the object is now, the point the tie keeps says whether the leader left it.
            GeoPoint3 target = point ?? (objectsEdited ? arrow : reference.Point);

            if (Distance(target, arrow) <= Tolerance.Default.EqualPoint)
            {
                if (swapped)
                {
                    DxfDimension.Tie(leader, new List<DxfOsnapPointRef> { reference });
                }

                return null;
            }

            if (itselfEdited && !objectsEdited)
            {
                DxfDimension.Release(leader, assoc);
                notices?.Add(DisassociatedNotice(1, 0));
                return "Untied";
            }

            if (swapped)
            {
                DxfDimension.Tie(leader, new List<DxfOsnapPointRef> { reference });
            }

            CadAnnotativeLeaders.MoveArrow(leader, target);
            return "Moved";
        }

        /// <summary>
        /// Where a leader's tied point is now: where its two objects cross, the crossing nearest the arrow, or the point on its
        /// object as <see cref="Evaluate"/> finds it; null where it cannot be told.
        /// </summary>
        private static GeoPoint3? LeaderPoint(
            DxfOsnapPointRef reference,
            DxfEntity entity,
            DxfEntity other,
            GeoPoint3 arrow,
            DxfViewport viewport
        )
        {
            if (
                entity == null
                || Lost(reference, entity)
                || reference.OsnapType == DxfOsnapType.Perpendicular
                || reference.OsnapType == DxfOsnapType.Tangent
            )
            {
                return null;
            }

            GeoPoint3? found = null;

            if (
                reference.OsnapType != DxfOsnapType.Intersection
                && reference.OsnapType != DxfOsnapType.ApparentIntersection
            )
            {
                found = Evaluate(reference, entity);
            }
            else if (
                viewport == null
                && PieceOf(entity, reference.GsMarker, out Piece a)
                && PieceOf(other, reference.IntersectionGsMarker, out Piece b)
            )
            {
                foreach (GeoPoint2 crossing in Crossings(a, b))
                {
                    var candidate = new GeoPoint3(crossing.X, crossing.Y, arrow.Z);

                    if (!found.HasValue || Distance(candidate, arrow) < Distance(found.Value, arrow))
                    {
                        found = candidate;
                    }
                }
            }

            return found.HasValue && viewport != null ? OnSheet(viewport, found.Value) : found;
        }

        /// <summary>
        /// Ties the dimensions and leaders an EXPLODE or an INSERT with * brought into a space, as AutoCAD 2021 ties them: a
        /// reference to an object of the block goes to the piece made of it, one to an object of the space stays; a dimension
        /// keeps the points that lie on their objects, and a leader's arrow is brought back to its object. Returns AutoCAD's
        /// notice for each dimension that lost a point.
        /// </summary>
        /// <param name="s">The edit, the pieces appended and the reference erased.</param>
        /// <param name="pairs">Each object of one exploded reference's block with the piece made of it.</param>
        internal static List<string> TieExploded(
            CadEditScope s,
            IReadOnlyList<KeyValuePair<DxfEntity, DxfEntity>> pairs
        )
        {
            var notices = new List<string>();

            // Most blocks hold no tie; the objects of one built in code may have no handle to go by.
            if (!pairs.Any(p => (p.Key is DxfDimension || p.Key is DxfLeader) && DxfDimension.AssocOf(p.Key) != null))
            {
                return notices;
            }

            var definitions = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);
            var pieces = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<DxfEntity, DxfEntity> pair in pairs.Where(p => p.Key.Handle != null))
            {
                definitions[pair.Key.Handle] = pair.Key;
                pieces[pair.Key.Handle] = pair.Value;
            }

            // The objects outside the block the references name stand for themselves.
            var copies = new Dictionary<string, DxfEntity>(pieces, StringComparer.OrdinalIgnoreCase);
            var tied = new List<KeyValuePair<DxfDimAssoc, DxfEntity>>();

            foreach (KeyValuePair<DxfEntity, DxfEntity> pair in pairs)
            {
                DxfDimAssoc assoc =
                    pair.Key is DxfDimension || pair.Key is DxfLeader ? DxfDimension.AssocOf(pair.Key) : null;

                if (assoc == null || assoc.PointReferences.Count == 0)
                {
                    continue;
                }

                tied.Add(new KeyValuePair<DxfDimAssoc, DxfEntity>(assoc, pair.Value));

                foreach (string top in assoc.PointReferences.SelectMany(TopsOf))
                {
                    if (!copies.ContainsKey(top) && s.Document.FindEntity(top) is DxfEntity live && !live.IsErased)
                    {
                        copies[top] = live;
                    }
                }
            }

            // Once for all: a second call would give back the points dropped below.
            TieCopies(copies, handle => definitions.TryGetValue(handle, out DxfEntity found) ? found : null);

            foreach (KeyValuePair<DxfDimAssoc, DxfEntity> one in tied)
            {
                if (one.Value is DxfLeader leader)
                {
                    // TieCopies has tied it; its arrow is brought back to its object.
                    DxfOsnapPointRef onto = DxfDimension.AssocOf(leader)?.PointReferences.FirstOrDefault();

                    if (
                        onto != null
                        && LiveEntity(s.Document, onto.ObjectHandle) is DxfEntity of
                        && Evaluate(onto, of) is GeoPoint3 at
                    )
                    {
                        CadAnnotativeLeaders.MoveArrow(leader, at);
                    }
                }
                else if (one.Value is DxfDimension dimension)
                {
                    if (dimension.DimAssoc != null)
                    {
                        FollowOne(
                            s.Document,
                            dimension,
                            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { dimension.Handle }
                        );
                    }

                    int left = dimension.DimAssoc?.PointReferences.Count ?? 0;

                    if (DisassociatedNotice(one.Key.PointReferences.Count - left, left) is string notice)
                    {
                        notices.Add(notice);
                    }
                }
            }

            return notices;
        }

        /// <summary>The handles of the dimensions and leaders whose DIMASSOC is among the reactors of an object.</summary>
        internal static IEnumerable<string> Tied(CadDocument document, DxfEntity entity)
        {
            foreach (string reactor in entity.GetPersistentReactorIds())
            {
                if (
                    document.Database.TryGetObject(reactor, out DxfDBObject found)
                    && found is DxfDimAssoc assoc
                    && assoc.DimensionHandle != null
                )
                {
                    yield return assoc.DimensionHandle.ToUpperInvariant();
                }
            }
        }

        /// <summary>
        /// The INSERTs that draw a block the records say was redefined or edited: its own, those of the *U blocks of a dynamic
        /// block, and those of every block that holds one of them.
        /// </summary>
        private static IEnumerable<DxfBlockReference> InsertsOfRedefined(
            CadDocument document,
            IReadOnlyList<CadEditRecord> planned,
            IReadOnlyList<CadEditRecord> made
        )
        {
            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CadEditRecord record in planned.Concat(made))
            {
                if (
                    record.Kind == CadEditRecordKind.TableChanged
                    && (
                        record.RedefinesBlock
                        || record.Property == "Redefine block"
                        || record.Property == "Reference edit"
                        || record.Property == "Update anonymous blocks"
                    )
                )
                {
                    string name = record.NewValue ?? record.OldValue;

                    if (name != null)
                    {
                        names.Add(name);
                    }
                }
            }

            foreach (string name in names)
            {
                if (!document.Database.BlockTable.Has(name))
                {
                    continue;
                }

                DxfBlockTableRecord block = document.Database.BlockTable[name];
                IEnumerable<DxfBlockTableRecord> blocks = new[] { block };

                if (block.IsDynamicBlock)
                {
                    blocks = blocks.Concat(block.GetAnonymousBlocks());
                }

                foreach (DxfBlockTableRecord drawn in blocks)
                {
                    foreach (DxfBlockReference insert in drawn.GetBlockReferences(false))
                    {
                        yield return insert;
                    }
                }
            }
        }

        /// <summary>The property of the records DIMREGEN plans for the dimensions it moves itself, which <see cref="Follow"/> leaves alone.</summary>
        internal const string RegenerateProperty = "DimRegen";

        /// <summary>
        /// The handles of the dimensions tied through a viewport to the objects of model space (trans-spatial association), in
        /// the order of the spaces and of the dimensions in them: the ones DIMREGEN brings to where the viewports show their
        /// objects now.
        /// </summary>
        internal static List<string> TiedThroughViewports(CadDocument document)
        {
            var handles = new List<string>();

            foreach (CadSpace space in document.Spaces)
            {
                if (space.IsModel)
                {
                    continue;
                }

                foreach (DxfEntity entity in space.Block)
                {
                    if (
                        entity is DxfDimension dimension
                        && !dimension.IsErased
                        && dimension.DimAssoc?.IsTransSpace == true
                    )
                    {
                        handles.Add(dimension.Handle);
                    }
                }
            }

            return handles;
        }

        /// <summary>
        /// Brings a dimension tied through a viewport to where the viewport shows its objects now, as DIMREGEN does after the
        /// viewport was zoomed or panned: its points where the references say, its line at the distance it kept on the sheet,
        /// its size the model's at the viewport's scale. A reference whose object or viewport is gone is dropped, the dimension
        /// untied where none is left.
        /// </summary>
        internal static void Regenerate(CadDocument document, string handle)
        {
            if (document.FindEntity(handle) is DxfDimension dimension && dimension.DimAssoc != null)
            {
                FollowOne(document, dimension, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            }
        }

        /// <summary>
        /// Ties the copies of associative dimensions to the copies of their objects made by the same command, as AutoCAD 2021's
        /// COPY of a line and its dimension ties the new dimension to the new line. A reference to an object not copied with it
        /// is left out; a copy whose objects were none of them copied is tied to nothing, as before.
        /// </summary>
        /// <param name="s">The edit.</param>
        /// <param name="copies">Each copy by the handle of its original.</param>
        internal static void TieCopies(CadEditScope s, IReadOnlyDictionary<string, DxfEntity> copies) =>
            TieCopies(copies, s.Document.FindEntity);

        /// <summary>
        /// As <see cref="TieCopies(CadEditScope, IReadOnlyDictionary{string, DxfEntity})"/>, for originals that stand in a
        /// block definition, which the drawing's index of handles does not hold.
        /// </summary>
        /// <param name="copies">Each copy by the handle of its original.</param>
        /// <param name="originalOf">The original of a handle.</param>
        internal static void TieCopies(
            IReadOnlyDictionary<string, DxfEntity> copies,
            Func<string, DxfEntity> originalOf
        )
        {
            var originals = new List<string>(copies.Keys);
            originals.Sort(StringComparer.Ordinal);
            copies = WithVertices(copies, originalOf);

            foreach (string original in originals)
            {
                if (originalOf(original) is DxfLeader leader)
                {
                    TieLeaderCopy(leader, copies[original] as DxfLeader, copies);
                    continue;
                }

                if (
                    !(originalOf(original) is DxfDimension dimension)
                    || dimension.DimAssoc == null
                    || !(copies[original] is DxfDimension copy)
                )
                {
                    continue;
                }

                var references = new List<DxfOsnapPointRef>();

                foreach (DxfOsnapPointRef reference in dimension.DimAssoc.PointReferences)
                {
                    DxfOsnapPointRef onto = Onto(
                        reference,
                        reference.PointIndex,
                        PointOf(copy, reference.PointIndex) ?? reference.Point,
                        copies
                    );

                    if (onto != null)
                    {
                        references.Add(WithLast(onto, reference.LastPointReference, copies));
                    }
                }

                if (references.Count > 0)
                {
                    SetAssoc(copy, references);
                }
            }
        }

        /// <summary>
        /// Ties the copy of a tied leader to the copy of its object, as AutoCAD 2021's COPY, MIRROR, ROTATE with Copy and ARRAY
        /// do; a leader copied without its object is tied to nothing.
        /// </summary>
        private static void TieLeaderCopy(
            DxfLeader original,
            DxfLeader copy,
            IReadOnlyDictionary<string, DxfEntity> copies
        )
        {
            DxfDimAssoc assoc = DxfDimension.AssocOf(original);

            if (assoc == null || assoc.PointReferences.Count == 0 || copy == null)
            {
                return;
            }

            DxfOsnapPointRef reference = assoc.PointReferences[0];
            DxfOsnapPointRef onto = Onto(reference, reference.PointIndex, copy.FirstVertex, copies);

            if (onto != null)
            {
                DxfDimension.Tie(
                    copy,
                    new List<DxfOsnapPointRef> { WithLast(onto, reference.LastPointReference, copies) }
                );
            }
            else if (DxfDimension.AssocOf(copy) is DxfDimAssoc kept)
            {
                DxfDimension.Release(copy, kept);
            }
        }

        /// <summary>
        /// Captures the world points of every associative dimension's <see cref="DxfOsnapType.StartPoint"/> and
        /// <see cref="DxfOsnapType.Endpoint"/> reference tied to <paramref name="entity"/> before BREAK or TRIM splits it into two
        /// pieces or cuts a lightweight polyline, so <see cref="TransferBreakEnds"/> can re-tie any
        /// endpoint that moved.
        /// </summary>
        internal static Dictionary<string, Dictionary<int, GeoPoint3>> CaptureBreakEnds(
            CadDocument document,
            DxfEntity entity
        )
        {
            if (entity == null || string.IsNullOrEmpty(entity.Handle))
            {
                return null;
            }

            Dictionary<string, Dictionary<int, GeoPoint3>> captured = null;

            foreach (string reactor in entity.GetPersistentReactorIds())
            {
                if (
                    !document.Database.TryGetObject(reactor, out DxfDBObject found)
                    || !(found is DxfDimAssoc assoc)
                    || assoc.DimensionHandle == null
                    || !(document.FindEntity(assoc.DimensionHandle) is DxfDimension dimension)
                    || dimension.DimAssoc == null
                )
                {
                    continue;
                }

                foreach (DxfOsnapPointRef reference in dimension.DimAssoc.PointReferences)
                {
                    if (
                        !string.Equals(reference.ObjectHandle, entity.Handle, StringComparison.OrdinalIgnoreCase)
                        || (
                            reference.OsnapType != DxfOsnapType.StartPoint
                            && reference.OsnapType != DxfOsnapType.Endpoint
                            && !(entity is DxfPolyline && IsOfSegment(reference.OsnapType))
                        )
                    )
                    {
                        continue;
                    }

                    GeoPoint3? at = Evaluate(reference, entity);

                    if (!at.HasValue)
                    {
                        continue;
                    }

                    captured = captured ?? new Dictionary<string, Dictionary<int, GeoPoint3>>(StringComparer.Ordinal);

                    if (!captured.TryGetValue(dimension.Handle, out Dictionary<int, GeoPoint3> points))
                    {
                        points = new Dictionary<int, GeoPoint3>();
                        captured[dimension.Handle] = points;
                    }

                    points[reference.PointIndex] = at.Value;
                }
            }

            return captured;
        }

        /// <summary>
        /// After BREAK keeps the first piece on <paramref name="keptFirst"/> and appends <paramref name="added"/>, transfers
        /// any endpoint reference captured by <see cref="CaptureBreakEnds"/> whose point left <paramref name="keptFirst"/>
        /// onto the new piece that now holds that endpoint (matching AutoCAD 2021). A tie of a lightweight polyline, which TRIM
        /// hands here too, goes to the segment of the pieces that now has the same end at its point; where none has, the point
        /// was cut away, and the tie keeps its segment number on the first piece, the last segment for a number past it, so
        /// that the point moves to the cut: the corner (40, 0) of a polyline broken from (20, 0) to (40, 15) goes to (20, 0).
        /// A tie of a segment's middle or centre stays on the first piece and is let go where its segment number is past the
        /// piece's end: of a polyline broken inside its first segment the middles of the others are tied no more.
        /// </summary>
        internal static void TransferBreakEnds(
            CadDocument document,
            DxfEntity keptFirst,
            IReadOnlyList<DxfCurve> added,
            Dictionary<string, Dictionary<int, GeoPoint3>> captured
        )
        {
            if (keptFirst == null || added == null || captured == null || captured.Count == 0)
            {
                return;
            }

            double least = Tolerance.Default.EqualPoint;
            var handles = new List<string>(captured.Keys);
            handles.Sort(StringComparer.Ordinal);

            foreach (string dimHandle in handles)
            {
                if (!(document.FindEntity(dimHandle) is DxfDimension dimension) || dimension.DimAssoc == null)
                {
                    continue;
                }

                Dictionary<int, GeoPoint3> oldPoints = captured[dimHandle];
                IReadOnlyList<DxfOsnapPointRef> existing = dimension.DimAssoc.PointReferences;
                var updated = new List<DxfOsnapPointRef>(existing.Count);
                bool changed = false;

                foreach (DxfOsnapPointRef reference in existing)
                {
                    if (
                        oldPoints.TryGetValue(reference.PointIndex, out GeoPoint3 oldPt)
                        && string.Equals(reference.ObjectHandle, keptFirst.Handle, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        GeoPoint3? onFirst = Evaluate(reference, keptFirst);

                        if (!onFirst.HasValue || Distance(onFirst.Value, oldPt) > least)
                        {
                            if (keptFirst is DxfPolyline cut && IsOfSegment(reference.OsnapType))
                            {
                                DxfOsnapPointRef held = CutPolylineSegment(cut, reference, oldPt, least);
                                changed |= held != reference;

                                if (held != null)
                                {
                                    updated.Add(held);
                                }

                                continue;
                            }

                            DxfOsnapPointRef moved = keptFirst is DxfPolyline polyline
                                ? CutPolylineEnd(polyline, added, reference, oldPt, least)
                                : FindBrokenEndOn(added, reference, oldPt, least);

                            if (moved != null)
                            {
                                updated.Add(moved);
                                changed = true;
                                continue;
                            }
                        }
                    }

                    updated.Add(reference);
                }

                if (changed && updated.Count == 0)
                {
                    ReleaseAssoc(dimension);
                }
                else if (changed)
                {
                    SetAssoc(dimension, updated);
                }
            }
        }

        private static GeoPoint2 MiddleOf(Piece piece)
        {
            if (!piece.IsRound)
            {
                return piece.A + (piece.B - piece.A) / 2.0;
            }

            double angle = piece.Start + piece.Sweep / 2.0;
            return piece.Center + new GeoVector2(Math.Cos(angle), Math.Sin(angle)) * piece.Radius;
        }

        private static bool IsOfSegment(DxfOsnapType snap) =>
            snap == DxfOsnapType.Midpoint || snap == DxfOsnapType.Center;

        // The tie of a segment's middle or centre that BREAK or TRIM moved, as AutoCAD 2021 keeps it, on the first piece alone:
        // none where its segment number is past the piece's end; else the segment that has that middle or centre now; else the
        // segment of the same number.
        private static DxfOsnapPointRef CutPolylineSegment(
            DxfPolyline first,
            DxfOsnapPointRef tie,
            GeoPoint3 oldPt,
            double least
        )
        {
            int segments = first.Closed ? first.NumberOfVertices : first.NumberOfVertices - 1;

            if (tie.GsMarker > segments)
            {
                return null;
            }

            var was = new GeoPoint2(oldPt.X, oldPt.Y);

            for (int segment = 1; segment <= segments; segment++)
            {
                if (
                    PieceOf(first, segment, out Piece piece)
                    && (piece.IsRound || tie.OsnapType == DxfOsnapType.Midpoint)
                    && ((tie.OsnapType == DxfOsnapType.Center ? piece.Center : MiddleOf(piece)) - was).Length <= least
                )
                {
                    return AtSegment(tie, first.Handle, segment, oldPt);
                }
            }

            return tie;
        }

        // The tie of a lightweight polyline's segment end that BREAK or TRIM moved: see TransferBreakEnds. Null where the tie
        // stays as it is.
        private static DxfOsnapPointRef CutPolylineEnd(
            DxfPolyline first,
            IReadOnlyList<DxfCurve> added,
            DxfOsnapPointRef tie,
            GeoPoint3 oldPt,
            double least
        )
        {
            int end = tie.OsnapType == DxfOsnapType.StartPoint ? 0 : 1;

            foreach (DxfCurve piece in new DxfCurve[] { first }.Concat(added))
            {
                if (!(piece is DxfPolyline polyline))
                {
                    continue;
                }

                int count = polyline.Closed ? polyline.NumberOfVertices : polyline.NumberOfVertices - 1;

                for (int segment = 1; segment <= count; segment++)
                {
                    GeoPoint3 at = polyline.GetPoint3dAt((segment - 1 + end) % polyline.NumberOfVertices);

                    if (Distance(at, oldPt) <= least)
                    {
                        return AtSegment(tie, polyline.Handle, segment, at);
                    }
                }
            }

            int segments = first.Closed ? first.NumberOfVertices : first.NumberOfVertices - 1;
            return segments > 0 && tie.GsMarker > segments
                ? AtSegment(
                    tie,
                    first.Handle,
                    segments,
                    first.GetPoint3dAt((segments - 1 + end) % first.NumberOfVertices)
                )
                : null;
        }

        // A tie moved to a segment of an object, its snap, viewport and last point kept.
        private static DxfOsnapPointRef AtSegment(DxfOsnapPointRef tie, string handle, int segment, GeoPoint3 at) =>
            WithLast(
                new DxfOsnapPointRef(
                    tie.PointIndex,
                    tie.OsnapType,
                    handle,
                    tie.SubentType,
                    segment,
                    tie.NearParameter,
                    at,
                    tie.IntersectionObjectHandle,
                    tie.IntersectionSubentType,
                    tie.IntersectionGsMarker,
                    null,
                    tie.ViewportHandle,
                    tie.XrefHandles,
                    tie.IntersectionXrefHandles,
                    tie.PathHandles,
                    tie.IntersectionPathHandles
                ),
                tie.LastPointReference,
                null
            );

        /// <summary>Finds an endpoint on one of the pieces appended by BREAK that matches <paramref name="oldPt"/>, preserving viewport and last-point links.</summary>
        private static DxfOsnapPointRef FindBrokenEndOn(
            IReadOnlyList<DxfCurve> added,
            DxfOsnapPointRef original,
            GeoPoint3 oldPt,
            double least
        )
        {
            var pt2 = new GeoPoint2(oldPt.X, oldPt.Y);

            foreach (DxfCurve piece in added)
            {
                DxfOsnapPointRef replacement = null;

                switch (piece)
                {
                    case DxfLine line:
                        if (Distance(oldPt, line.StartPoint) <= least)
                        {
                            replacement = new DxfOsnapPointRef(
                                original.PointIndex,
                                DxfOsnapType.StartPoint,
                                HandleOf(line),
                                0,
                                0.0,
                                line.StartPoint,
                                null
                            );
                        }
                        else if (Distance(oldPt, line.EndPoint) <= least)
                        {
                            replacement = new DxfOsnapPointRef(
                                original.PointIndex,
                                DxfOsnapType.Endpoint,
                                HandleOf(line),
                                0,
                                1.0,
                                line.EndPoint,
                                null
                            );
                        }

                        break;
                    case DxfArc arc:
                        if (Distance(oldPt, arc.StartPoint) <= least)
                        {
                            replacement = new DxfOsnapPointRef(
                                original.PointIndex,
                                DxfOsnapType.StartPoint,
                                HandleOf(arc),
                                0,
                                arc.StartAngle,
                                arc.StartPoint,
                                null
                            );
                        }
                        else if (Distance(oldPt, arc.EndPoint) <= least)
                        {
                            replacement = new DxfOsnapPointRef(
                                original.PointIndex,
                                DxfOsnapType.Endpoint,
                                HandleOf(arc),
                                0,
                                arc.EndAngle,
                                arc.EndPoint,
                                null
                            );
                        }

                        break;
                    case DxfPolyline polyline:
                        replacement = OnPolyline(
                            original.PointIndex,
                            new CadSnapResult(CadSnapKind.Endpoint, pt2, polyline.Handle),
                            polyline,
                            oldPt
                        );
                        break;
                }

                if (replacement != null)
                {
                    if (original.ViewportHandle != null)
                    {
                        replacement = replacement.WithViewport(original.ViewportHandle);
                    }

                    if (original.LastPointReference != null)
                    {
                        replacement = WithLast(replacement, original.LastPointReference, null);
                    }

                    return replacement;
                }
            }

            return null;
        }

        /// <summary>Ties a dimension to references given anew, as DIMREASSOCIATE does, and moves its points to where they say.</summary>
        internal static void Reassociate(
            CadDocument document,
            DxfDimension dimension,
            IReadOnlyList<DxfOsnapPointRef> references
        )
        {
            SetAssoc(dimension, references);
            var cache = new NestedCache();
            var points = new Dictionary<int, GeoPoint3>();
            var objects = new Dictionary<int, DxfEntity>();

            foreach (DxfOsnapPointRef reference in references)
            {
                DxfEntity entity = Target(document, reference, cache, out _);
                GeoPoint3? point =
                    entity == null ? null : Locate(document, dimension, reference, entity, true, null, cache);

                if (point.HasValue)
                {
                    points[reference.PointIndex] = point.Value;
                    objects[reference.PointIndex] = entity;
                }
            }

            Place(document, dimension, points, objects);
        }

        /// <summary>
        /// Unties each dimension from the objects that go to another space without it, or stay when it goes, as AutoCAD 2021's
        /// CHSPACE does: a line taken to the paper without the dimension of its length leaves the dimension in model space
        /// tied to nothing. Called before the objects move; returns AutoCAD's notice of each.
        /// </summary>
        /// <param name="s">The edit.</param>
        /// <param name="moving">The entities about to be moved, all to one space.</param>
        internal static List<string> UntieParted(CadEditScope s, IReadOnlyList<DxfEntity> moving)
        {
            var handles = new HashSet<string>(moving.Select(e => e.Handle), StringComparer.OrdinalIgnoreCase);
            var dimensions = new SortedSet<string>(StringComparer.Ordinal);

            foreach (DxfEntity entity in moving)
            {
                if (entity is DxfDimension)
                {
                    dimensions.Add(entity.Handle.ToUpperInvariant());
                }

                dimensions.UnionWith(Tied(s.Document, entity));
            }

            var notices = new List<string>();

            foreach (string handle in dimensions)
            {
                if (!(s.Document.FindEntity(handle) is DxfDimension dimension) || dimension.DimAssoc == null)
                {
                    continue;
                }

                // Where each is after the move: the space it is in now, unless it is one of those that go.
                string After(string of) => handles.Contains(of) ? "" : s.Document.FindSpace(of)?.Name;

                IReadOnlyList<DxfOsnapPointRef> references = dimension.DimAssoc.PointReferences;
                string at = After(dimension.Handle);
                var kept = references.Where(r => TopsOf(r).All(top => After(top) == at)).ToList();
                string notice = DisassociatedNotice(references.Count - kept.Count, kept.Count);

                if (notice == null)
                {
                    continue;
                }

                SetAssoc(dimension, kept);
                s.Record(
                    new CadEditRecord(
                        CadEditRecordKind.PropertyChanged,
                        dimension.Handle,
                        "Associative",
                        null,
                        "Untied"
                    )
                );
                notices.Add(notice);
            }

            return notices;
        }

        /// <summary>
        /// The AutoCAD 2021 command-line notice when one or more associative ties are dropped from a dimension:
        /// <c>"Dimension disassociated."</c> when no ties remain, <c>"Dimension extension disassociated."</c> when one tie
        /// drops while others remain, or <c>"&lt;N&gt; dimension extensions disassociated."</c> when several drop while others
        /// remain; null when nothing was dropped.
        /// </summary>
        internal static string DisassociatedNotice(int dropped, int remaining) =>
            dropped <= 0 ? null
            : remaining == 0 ? CadTexts.Get("cmd.dim-association.dimension-disassociated")
            : dropped == 1 ? CadTexts.Get("cmd.dim-association.dimension-extension-disassociated")
            : CadTexts.Plural("cmd.dim-association.dimension-extensions-disassociated", dropped);

        /// <summary>
        /// Follows one dimension: "Moved" where its points moved, "Untied" where it was untied, null where nothing changed. A
        /// reference AutoCAD cannot place again (<see cref="Lost"/>) is dropped once an object of the dimension changed, and the
        /// second point of an angle of a circle (<see cref="CircleAngle"/>) is placed again only then: AutoCAD 2021 writes it
        /// where it does not stand, and ties it so without moving it.
        /// </summary>
        private static string FollowOne(
            CadDocument document,
            DxfDimension dimension,
            ISet<string> edited,
            List<string> notices = null,
            ISet<string> mirrored = null,
            double? previousDimlfac = null,
            CadPictureShares shares = null,
            NestedCache cache = null
        )
        {
            IReadOnlyList<DxfOsnapPointRef> references = dimension.DimAssoc.PointReferences;
            bool itselfEdited = edited.Contains(dimension.Handle);
            bool objectsEdited = false;

            foreach (DxfOsnapPointRef reference in references)
            {
                // An object in a block changes with the INSERT in the space it is reached through.
                foreach (string top in TopsOf(reference))
                {
                    objectsEdited |= LiveEntity(document, top) == null || edited.Contains(top);
                }
            }

            cache = cache ?? new NestedCache();
            bool circleAngle = IsCircleAngle(dimension);
            var kept = new List<DxfOsnapPointRef>();
            var points = new Dictionary<int, GeoPoint3>();
            var objects = new Dictionary<int, DxfEntity>();

            DxfViewport through = null;
            bool refsChanged = false;

            foreach (DxfOsnapPointRef rawReference in references)
            {
                DxfOsnapPointRef reference = SwapMirroredArcEnd(document, rawReference, mirrored, out bool swapped);
                refsChanged |= swapped;
                DxfEntity entity = Target(document, reference, cache, out bool unknown);
                DxfViewport viewport =
                    reference.ViewportHandle == null
                        ? null
                        : LiveEntity(document, reference.ViewportHandle) as DxfViewport;
                DxfOsnapPointRef last = reference.LastPointReference;
                bool otherUnknown = false;
                bool lastUnknown = false;
                bool gone =
                    (entity == null && !unknown)
                    || (
                        reference.IntersectionObjectHandle != null
                        && Target(document, reference, cache, out otherUnknown, true) == null
                        && !otherUnknown
                    )
                    || (
                        last?.ObjectHandle != null
                        && Target(document, last, cache, out lastUnknown) == null
                        && !lastUnknown
                    )
                    || (
                        last?.IntersectionObjectHandle != null
                        && Target(document, last, cache, out lastUnknown, true) == null
                        && !lastUnknown
                    );

                // The viewport, second intersection object, or last-point object erased unties the point, as the object erased does.
                if (
                    gone
                    || (reference.ViewportHandle != null && viewport == null)
                    || (objectsEdited && entity != null && Lost(reference, entity))
                )
                {
                    continue;
                }

                kept.Add(reference);

                // Where it cannot be told now where the object is, the tie is kept and the point stays.
                if (
                    entity == null
                    || (!objectsEdited && (Lost(reference, entity) || (circleAngle && reference.PointIndex == 1)))
                )
                {
                    continue;
                }

                // Point 0 of a trans-spatial ordinate dimension tracks the viewport's model UCS origin on paper.
                if (
                    dimension is DxfOrdinateDimension
                    && reference.PointIndex == 0
                    && reference.OsnapType == DxfOsnapType.None
                    && viewport == null
                    && entity is DxfViewport originViewport
                )
                {
                    points[0] = ModelUcsOriginOnSheet(originViewport);
                    objects[0] = originViewport;
                    through = originViewport ?? through;
                    continue;
                }

                // A foot of a perpendicular or a point of tangency is drawn from a point of the sheet: not followed through a viewport.
                if (
                    viewport != null
                    && (
                        reference.OsnapType == DxfOsnapType.Perpendicular || reference.OsnapType == DxfOsnapType.Tangent
                    )
                )
                {
                    continue;
                }

                GeoPoint3? point = Locate(document, dimension, reference, entity, !objectsEdited, viewport, cache);

                if (point.HasValue)
                {
                    points[reference.PointIndex] = viewport == null ? point.Value : OnSheet(viewport, point.Value);
                    objects[reference.PointIndex] = entity;
                    through = viewport ?? through;
                }
            }

            if (itselfEdited && kept.Count > 0)
            {
                double least = Tolerance.Default.EqualPoint;
                var stayed = new List<DxfOsnapPointRef>(kept.Count);

                foreach (DxfOsnapPointRef reference in kept)
                {
                    if (
                        points.TryGetValue(reference.PointIndex, out GeoPoint3 target)
                        && PointOf(dimension, reference.PointIndex) is GeoPoint3 own
                        && Distance(target, own) > least
                    )
                    {
                        points.Remove(reference.PointIndex);
                        objects.Remove(reference.PointIndex);
                        continue;
                    }

                    stayed.Add(reference);
                }

                // A circle-angle dimension moved whole off its circle drops its unplaced second point with the rest.
                if (circleAngle && stayed.Count == 1 && stayed[0].PointIndex == 1 && !points.ContainsKey(1))
                {
                    stayed.Clear();
                }

                kept = stayed;
            }

            int dropped = references.Count - kept.Count;

            if (kept.Count == 0)
            {
                ReleaseAssoc(dimension);

                if (dropped > 0)
                {
                    notices?.Add(DisassociatedNotice(dropped, 0));
                }

                return "Untied";
            }

            bool untied = false;

            if (dropped > 0 || refsChanged)
            {
                SetAssoc(dimension, kept);

                if (dropped > 0)
                {
                    notices?.Add(DisassociatedNotice(dropped, kept.Count));
                    untied = true;
                }
            }

            // A dimension tied through a viewport shows the size of the model at the scale the viewport has now.
            double oldDimlfac = previousDimlfac ?? dimension.Dimlfac;
            bool scaled = through != null && ScaleThrough(dimension, through);
            bool placed = Place(document, dimension, points, objects, through, oldDimlfac, shares);

            if (scaled && !placed)
            {
                CadCommands.Redraw(dimension);
            }

            return placed || scaled ? "Moved"
                : untied ? "Untied"
                : null;
        }

        /// <summary>
        /// Looks up a live entity by handle, falling back to the database object table so entities appended inside the
        /// current edit scope (such as the second piece created by BREAK) are visible before the handle index refreshes.
        /// </summary>
        private static DxfEntity LiveEntity(CadDocument document, string handle) =>
            document.FindEntity(handle)
            ?? (
                !string.IsNullOrEmpty(handle)
                && document.Database.TryGetObject(handle, out DxfDBObject found)
                && found is DxfEntity entity
                && !entity.IsErased
                    ? entity
                    : null
            );

        /// <summary>The place on the sheet where a viewport shows a point of model space, in the plane of the sheet.</summary>
        private static GeoPoint3 OnSheet(DxfViewport viewport, GeoPoint3 model)
        {
            GeoPoint2 on = CadViewports.ToPaper(viewport, new GeoPoint2(model.X, model.Y));
            return new GeoPoint3(on.X, on.Y, 0.0);
        }

        /// <summary>
        /// Where a reference's point of a dimension is now: where its two objects cross for an intersection, the lines run on as
        /// far as needed and the crossing nearest the dimension's point taken where there are two (AutoCAD 2021 moved a
        /// DIMLINEAR tied to the crossing of two lines with the crossing when one of them moved); a perpendicular or a tangent
        /// drawn again (<see cref="DrawnAt"/>, where no object changed as <paramref name="unchanged"/> says); else as
        /// <see cref="Evaluate"/>.
        /// </summary>
        private static GeoPoint3? Locate(
            CadDocument document,
            DxfDimension dimension,
            DxfOsnapPointRef reference,
            DxfEntity entity,
            bool unchanged,
            DxfViewport viewport = null,
            NestedCache cache = null
        )
        {
            if (reference.OsnapType == DxfOsnapType.Perpendicular || reference.OsnapType == DxfOsnapType.Tangent)
            {
                return DrawnAt(document, dimension, reference, entity, unchanged);
            }

            if (
                reference.OsnapType != DxfOsnapType.Intersection
                && reference.OsnapType != DxfOsnapType.ApparentIntersection
            )
            {
                return Evaluate(reference, entity);
            }

            DxfEntity other = Target(document, reference, cache, out _, true);

            if (
                !PieceOf(entity, reference.GsMarker, out Piece a)
                || !PieceOf(other, reference.IntersectionGsMarker, out Piece b)
            )
            {
                return null;
            }

            GeoPoint3 near = PointOf(dimension, reference.PointIndex) ?? reference.Point;

            // Through a viewport the point of the dimension is on the sheet: the crossing nearest where it shows is the one taken.
            if (viewport != null && PointOf(dimension, reference.PointIndex).HasValue)
            {
                GeoPoint2 shown = CadViewports.ToModel(viewport, new GeoPoint2(near.X, near.Y));
                near = new GeoPoint3(shown.X, shown.Y, 0.0);
            }

            GeoPoint3? best = null;

            foreach (GeoPoint2 point in Crossings(a, b))
            {
                var candidate = new GeoPoint3(point.X, point.Y, near.Z);

                if (!best.HasValue || Distance(candidate, near) < Distance(best.Value, near))
                {
                    best = candidate;
                }
            }

            return best;
        }

        /// <summary>Where two lines (run on), arcs or circles (whole) cross in the plane of the drawing.</summary>
        private static List<GeoPoint2> Crossings(Piece a, Piece b)
        {
            var found = new List<GeoPoint2>();

            if (!a.IsRound && b.IsRound)
            {
                Piece swap = a;
                a = b;
                b = swap;
            }

            if (!b.IsRound)
            {
                GeoPoint2 p = b.A;
                GeoVector2 d = b.B - b.A;

                if (!a.IsRound)
                {
                    GeoPoint2 q = a.A;
                    GeoVector2 e = a.B - a.A;
                    double cross = d.X * e.Y - d.Y * e.X;

                    if (Math.Abs(cross) > 1E-12 * d.Length * e.Length)
                    {
                        double t = ((q.X - p.X) * e.Y - (q.Y - p.Y) * e.X) / cross;
                        found.Add(p + d * t);
                    }

                    return found;
                }

                GeoPoint2 c = a.Center;
                double r = a.Radius;
                double dd = d.X * d.X + d.Y * d.Y;

                if (dd <= 0.0)
                {
                    return found;
                }

                double s = ((c.X - p.X) * d.X + (c.Y - p.Y) * d.Y) / dd;
                GeoPoint2 foot = p + d * s;
                double h = r * r - ((c - foot).X * (c - foot).X + (c - foot).Y * (c - foot).Y);

                if (h >= 0.0)
                {
                    GeoVector2 step = d * (Math.Sqrt(h) / Math.Sqrt(dd));
                    found.Add(foot - step);
                    found.Add(foot + step);
                }

                return found;
            }

            GeoPoint2 c1 = a.Center;
            GeoPoint2 c2 = b.Center;
            double r1 = a.Radius;
            double r2 = b.Radius;
            GeoVector2 between = c2 - c1;
            double far = between.Length;

            if (far <= 0.0 || far > r1 + r2 || far < Math.Abs(r1 - r2))
            {
                return found;
            }

            double along = (r1 * r1 - r2 * r2 + far * far) / (2.0 * far);
            double up = Math.Sqrt(Math.Max(0.0, r1 * r1 - along * along));
            GeoVector2 unit = between / far;
            GeoPoint2 mid = c1 + unit * along;
            found.Add(mid + new GeoVector2(-unit.Y, unit.X) * up);
            found.Add(mid - new GeoVector2(-unit.Y, unit.X) * up);
            return found;
        }

        /// <summary>
        /// Where a reference's point is now on its object: the end, middle, center, quadrant or nearest point of a line, an arc,
        /// a circle or a segment of a light polyline, a POINT's place; null where the object or the snap is not followed.
        /// </summary>
        internal static GeoPoint3? Evaluate(DxfOsnapPointRef reference, DxfEntity entity)
        {
            try
            {
                if (reference.OsnapType == DxfOsnapType.Insertion)
                {
                    return InsertionPointOf(entity);
                }

                switch (entity)
                {
                    case DxfLine line:
                        switch (reference.OsnapType)
                        {
                            case DxfOsnapType.StartPoint:
                                return line.StartPoint;
                            case DxfOsnapType.Endpoint:
                                return line.EndPoint;
                            case DxfOsnapType.Midpoint:
                                return Lerp(line.StartPoint, line.EndPoint, 0.5);
                            case DxfOsnapType.Nearest:
                                return Lerp(line.StartPoint, line.EndPoint, reference.NearParameter);
                            default:
                                return null;
                        }

                    case DxfArc arc:
                        switch (reference.OsnapType)
                        {
                            case DxfOsnapType.StartPoint:
                                return arc.StartPoint;
                            case DxfOsnapType.Endpoint:
                                return arc.EndPoint;
                            case DxfOsnapType.Midpoint:
                                return arc.GetPointAtParameter((arc.StartParam + arc.EndParam) / 2.0);
                            case DxfOsnapType.Center:
                                return arc.Center;
                            case DxfOsnapType.Quadrant:
                            case DxfOsnapType.Nearest:
                                return OnRound(arc.Center, arc.Radius, reference.NearParameter);
                            default:
                                return null;
                        }

                    case DxfCircle circle:
                        switch (reference.OsnapType)
                        {
                            case DxfOsnapType.Center:
                                return circle.Center;
                            case DxfOsnapType.Quadrant:
                            case DxfOsnapType.Nearest:
                                return OnRound(circle.Center, circle.Radius, reference.NearParameter);
                            default:
                                return null;
                        }

                    case DxfPolyline polyline:
                        int segment = reference.GsMarker - 1;
                        int segments = polyline.Closed ? polyline.NumberOfVertices : polyline.NumberOfVertices - 1;

                        if (segment < 0 || segment >= segments)
                        {
                            return null;
                        }

                        switch (reference.OsnapType)
                        {
                            case DxfOsnapType.StartPoint:
                                return polyline.GetPointAtParameter(segment);
                            case DxfOsnapType.Endpoint:
                                return polyline.GetPointAtParameter(segment + 1.0);
                            case DxfOsnapType.Midpoint:
                                return polyline.GetPointAtParameter(segment + 0.5);
                        }

                        // A center, a quadrant or a nearest point of a segment: on its line at the share of the way, on its arc at
                        // the angle, as AutoCAD 2021 writes them.
                        if (
                            !PieceOf(polyline, reference.GsMarker, out Piece piece)
                            || (reference.OsnapType != DxfOsnapType.Nearest && !piece.IsRound)
                            || (
                                reference.OsnapType != DxfOsnapType.Nearest
                                && reference.OsnapType != DxfOsnapType.Center
                                && reference.OsnapType != DxfOsnapType.Quadrant
                            )
                        )
                        {
                            return null;
                        }

                        GeoPoint2 on =
                            reference.OsnapType == DxfOsnapType.Center
                                ? piece.Center
                                : PointOn(piece, reference.NearParameter);
                        return new GeoPoint3(on.X, on.Y, polyline.GetPointAtParameter(segment).Z);

                    case DxfPolyline2d heavy:
                        if (!HeavySegment(heavy, reference.GsMarker, out Piece run, out double height))
                        {
                            return null;
                        }

                        switch (reference.OsnapType)
                        {
                            case DxfOsnapType.StartPoint:
                                return new GeoPoint3(run.A.X, run.A.Y, height);
                            case DxfOsnapType.Endpoint:
                                return new GeoPoint3(run.B.X, run.B.Y, height);
                            case DxfOsnapType.Midpoint:
                                GeoPoint2 half = PointOn(run, 0.5);
                                return new GeoPoint3(half.X, half.Y, height);
                            default:
                                return null;
                        }

                    case DxfDBPoint node when reference.OsnapType == DxfOsnapType.Node:
                        return node.Position;
                    default:
                        return null;
                }
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                GeometryHelperLog.Debug(
                    "CadDimAssociation: the point " + reference + " cannot be found on its object: " + exception.Message
                );
                return null;
            }
        }

        /// <summary>The point of a dimension a reference ties, as <see cref="DxfOsnapPointRef.PointIndex"/> numbers them; null for one it has not.</summary>
        private static GeoPoint3? PointOf(DxfDimension dimension, int index)
        {
            switch (dimension)
            {
                case DxfRotatedDimension rotated:
                    return index == 0 ? rotated.XLine1Point
                        : index == 1 ? rotated.XLine2Point
                        : (GeoPoint3?)null;
                case DxfAlignedDimension aligned:
                    return index == 0 ? aligned.XLine1Point
                        : index == 1 ? aligned.XLine2Point
                        : (GeoPoint3?)null;
                case DxfRadialDimension radial:
                    return index == 1 ? radial.Center : (GeoPoint3?)null;
                case DxfRadialDimensionLarge jogged:
                    return index == 1 ? jogged.Center : (GeoPoint3?)null;
                case DxfDiametricDimension diametric:
                    return index == 1 ? Lerp(diametric.ChordPoint, diametric.FarChordPoint, 0.5) : (GeoPoint3?)null;
                case DxfPoint3AngularDimension angular:
                    return index == 0 ? angular.XLine1Point
                        : index == 1 ? angular.XLine2Point
                        : index == 2 ? angular.CenterPoint
                        : (GeoPoint3?)null;
                case DxfLineAngularDimension2 two:
                    return index == 0 ? two.XLine1Start
                        : index == 1 ? two.XLine1End
                        : index == 2 ? two.XLine2Start
                        : index == 3 ? two.XLine2End
                        : (GeoPoint3?)null;
                case DxfOrdinateDimension ordinate:
                    return index == 0 ? ordinate.Origin
                        : index == 1 ? ordinate.DefiningPoint
                        : (GeoPoint3?)null;
                case DxfArcDimension arcLength:
                    return index == 0 ? arcLength.XLine1Point
                        : index == 1 ? arcLength.XLine2Point
                        : index == 2 ? arcLength.CenterPoint
                        : (GeoPoint3?)null;
                default:
                    return null;
            }
        }

        /// <summary>
        /// Moves a dimension's points to where its references say and draws it again: moved whole where every point it is made
        /// of moved by one step; else each tied point set, a linear one's dimension line keeping its distance from the origin it
        /// lay nearer to (or from the other, where that would bring it nearer the other), an aligned one's its distance from the
        /// line measured, a radius drawn out along its direction, an arc length dimension's arc as far out. False where nothing
        /// moved.
        /// </summary>
        private static bool Place(
            CadDocument document,
            DxfDimension dimension,
            Dictionary<int, GeoPoint3> points,
            Dictionary<int, DxfEntity> objects,
            DxfViewport through = null,
            double? previousDimlfac = null,
            CadPictureShares shares = null
        )
        {
            double least = Tolerance.Default.EqualPoint;
            var moves = new Dictionary<int, GeoVector3>();
            bool moved = false;

            foreach (KeyValuePair<int, GeoPoint3> pair in points)
            {
                GeoPoint3? own = PointOf(dimension, pair.Key);

                if (own.HasValue)
                {
                    GeoVector3 step = pair.Value - own.Value;
                    moves[pair.Key] = step;
                    moved |= step.Length > least;
                }
            }

            double? radius = null;
            double? oldRadius = null;
            double paperScale = ViewportScale(through);

            if (
                (
                    dimension is DxfRadialDimension
                    || dimension is DxfDiametricDimension
                    || dimension is DxfRadialDimensionLarge
                ) && objects.TryGetValue(1, out DxfEntity round)
            )
            {
                radius =
                    round is DxfCircle circle ? circle.Radius * paperScale
                    : round is DxfArc arc ? arc.Radius * paperScale
                    : (double?)null;
                oldRadius =
                    dimension is DxfRadialDimension r ? Distance(r.ChordPoint, r.Center)
                    : dimension is DxfRadialDimensionLarge j ? Distance(j.ChordPoint, j.Center)
                    : Distance(
                        ((DxfDiametricDimension)dimension).ChordPoint,
                        ((DxfDiametricDimension)dimension).FarChordPoint
                    ) / 2.0;

                // A radius or diameter dimension whose chord points meet at the centre (measured 0) has no outward
                // direction to fit back to the rim: AutoCAD 2021 keeps it tied and reading 0, moving it whole with the
                // circle's centre (on MOVE and on SCALE alike).
                if (oldRadius.Value <= least)
                {
                    radius = null;
                }

                moved |= radius.HasValue && Math.Abs(radius.Value - oldRadius.Value) > least;
            }

            if (!moved)
            {
                return false;
            }

            CadCommands.OwnPicture(document.Database, dimension, shares: shares);

            if (MovedWhole(dimension, moves, radius, oldRadius, least, out GeoVector3 shift))
            {
                // The library moves the picture with the dimension only where its flag 32 says the block is its own; one the
                // presenter drew is moved here, its words where they stood on it.
                GeoTransform3 move = GeoTransform3.Translation(shift);
                GeoPoint3? before = Corner(dimension.DimBlock);
                GeoPoint3 placedBefore = dimension.DimBlockPosition;
                dimension.TransformBy(move);
                GeoPoint3? after = Corner(dimension.DimBlock);

                if (
                    before.HasValue
                    && after.HasValue
                    && Distance(before.Value, after.Value) <= least
                    && Distance(placedBefore, dimension.DimBlockPosition) <= least
                )
                {
                    foreach (DxfEntity entity in dimension.DimBlock)
                    {
                        if (!entity.IsErased)
                        {
                            entity.TransformBy(move);
                        }
                    }
                }

                return true;
            }

            switch (dimension)
            {
                case DxfRotatedDimension rotated:
                {
                    GeoPoint3 p1 = points.TryGetValue(0, out GeoPoint3 a) ? a : rotated.XLine1Point;
                    GeoPoint3 p2 = points.TryGetValue(1, out GeoPoint3 b) ? b : rotated.XLine2Point;
                    var across = new GeoVector3(-Math.Sin(rotated.Rotation), Math.Cos(rotated.Rotation), 0.0);
                    double line = Dot(rotated.DimLinePoint, across);
                    double first = line - Dot(rotated.XLine1Point, across);
                    double second = line - Dot(rotated.XLine2Point, across);
                    // The origin the line lies nearer to; of two as near on either side of it, the one it lies across from
                    // (AutoCAD 2021's vertical one of (0, -4000) and (40, -3940) at x = 20 kept 20 from the second, its line going
                    // to x = -15 when the first went to (5, -4000)); else the first.
                    bool nearFirst =
                        Math.Abs(first) < Math.Abs(second) - least
                        || (!(Math.Abs(second) < Math.Abs(first) - least) && !(first < 0.0 && second > 0.0));
                    double keep = nearFirst ? first : second;
                    double far = Dot(nearFirst ? p2 : p1, across);
                    double now = Dot(nearFirst ? p1 : p2, across) + keep;

                    // Where that brings the line nearer the other origin than it was to the one it lay nearest, it goes as far
                    // from the other one instead, the same way: AutoCAD 2021 put the line of origins (100, 123) and (50, 77), at
                    // y = -60, to y = -137 when the first went to (120, 0), and that of (0, 0) and (60, 40), at y = 20, to y = 60
                    // when the first went to (0, 5).
                    if (Math.Abs(now - far) < Math.Abs(keep) - least)
                    {
                        now = far + keep;
                    }

                    // Words put by hand go with the line, as far off it as before. Between its ends they keep their share of the
                    // way from its middle, past an end their distance from that end. AutoCAD 2021: words 12.079 from the middle
                    // of a line 41.11 long stand 8.834 from it when the line measured is turned alone and leaves 30.06 to
                    // measure; words 1.965 past a line of 4 stay 1.965 past it at 3.46.
                    var along = new GeoVector3(across.Y, -across.X, 0.0);
                    bool placed = !rotated.UsingDefaultTextPosition && rotated.Annotative != DxfAnnotativeStates.True;
                    double length = Dot(rotated.XLine2Point, along) - Dot(rotated.XLine1Point, along);
                    double middle = Dot(rotated.XLine1Point, along) + length / 2.0;
                    GeoPoint3 words = rotated.TextPosition;
                    double off = Dot(words, along) - middle;
                    double height = Dot(words, across) - line;

                    rotated.XLine1Point = p1;
                    rotated.XLine2Point = p2;
                    rotated.DimLinePoint = p2 + across * (now - Dot(p2, across));

                    if (placed)
                    {
                        double taken = Dot(p2, along) - Dot(p1, along);
                        double past = Math.Abs(off) - Math.Abs(length) / 2.0;
                        double from =
                            past > least ? Math.Sign(off) * (Math.Abs(taken) / 2.0 + past)
                            : Math.Abs(length) > least ? off * Math.Abs(taken / length)
                            : off;
                        GeoPoint3 carried =
                            words
                            + along * (Dot(p1, along) + taken / 2.0 + from - Dot(words, along))
                            + across * (now + height - Dot(words, across));

                        if ((carried - words).Length > least)
                        {
                            rotated.TextPosition = carried;
                            CadCommands.SettleTurnedWords(new List<DxfDimension> { rotated }, mirrored: false);
                        }
                    }

                    break;
                }

                case DxfAlignedDimension aligned:
                {
                    GeoPoint3 p1 = points.TryGetValue(0, out GeoPoint3 a) ? a : aligned.XLine1Point;
                    GeoPoint3 p2 = points.TryGetValue(1, out GeoPoint3 b) ? b : aligned.XLine2Point;
                    GeoVector3 was = aligned.XLine2Point - aligned.XLine1Point;
                    GeoVector3 way = p2 - p1;

                    // Points brought together, as BREAK cutting both away does, leave no direction to stand off: AutoCAD 2021
                    // puts the line point on them, and it stays on the second point when they part again.
                    var oldAcross =
                        was.Length <= least ? default : new GeoVector3(-was.Y / was.Length, was.X / was.Length, 0.0);
                    var across =
                        way.Length <= least ? default : new GeoVector3(-way.Y / way.Length, way.X / way.Length, 0.0);
                    double offset = Dot(aligned.DimLinePoint, oldAcross) - Dot(aligned.XLine1Point, oldAcross);
                    aligned.XLine1Point = p1;
                    aligned.XLine2Point = p2;
                    aligned.DimLinePoint = p2 + across * offset;
                    break;
                }

                case DxfRadialDimension radial when radius.HasValue:
                {
                    GeoPoint3 center = points[1];
                    GeoVector3 outward = Unit(radial.ChordPoint - radial.Center);
                    GeoPoint3 chord = radial.ChordPoint;
                    radial.Center = center;
                    radial.ChordPoint = center + outward * radius.Value;
                    double beforeWord =
                        through != null && previousDimlfac.HasValue && previousDimlfac.Value < 0.0
                            ? oldRadius.Value * Math.Abs(previousDimlfac.Value) * paperScale
                            : oldRadius.Value;
                    KeepWords(radial, chord, beforeWord, radius.Value);
                    break;
                }

                case DxfDiametricDimension diametric when radius.HasValue:
                {
                    GeoPoint3 center = points[1];
                    GeoVector3 outward = Unit(diametric.ChordPoint - diametric.FarChordPoint);
                    GeoPoint3 chord = diametric.ChordPoint;
                    diametric.ChordPoint = center + outward * radius.Value;
                    diametric.FarChordPoint = center - outward * radius.Value;
                    double beforeWord =
                        through != null && previousDimlfac.HasValue && previousDimlfac.Value < 0.0
                            ? 2.0 * oldRadius.Value * Math.Abs(previousDimlfac.Value) * paperScale
                            : 2.0 * oldRadius.Value;
                    KeepWords(diametric, chord, beforeWord, 2.0 * radius.Value);
                    break;
                }

                case DxfRadialDimensionLarge jogged when radius.HasValue:
                {
                    GeoPoint3 center = points[1];
                    GeoVector3 delta = center - jogged.Center;
                    GeoVector3 outward = Unit(jogged.ChordPoint - jogged.Center);
                    GeoPoint3 oldChord = jogged.ChordPoint;
                    GeoPoint3 newChord = center + outward * radius.Value;
                    jogged.Center = center;
                    jogged.OverrideCenter = jogged.OverrideCenter + delta;
                    jogged.JogPoint = jogged.JogPoint + delta;
                    jogged.ChordPoint = newChord;
                    jogged.TextPosition = jogged.TextPosition + (newChord - oldChord);
                    break;
                }

                case DxfPoint3AngularDimension angular:
                {
                    GeoPoint3 start = points.TryGetValue(0, out GeoPoint3 a) ? a : angular.XLine1Point;
                    GeoPoint3 end = points.TryGetValue(1, out GeoPoint3 b) ? b : angular.XLine2Point;
                    GeoPoint3 vertex = points.TryGetValue(2, out GeoPoint3 v) ? v : angular.CenterPoint;
                    angular.ArcPoint = ArcKept(
                        angular.CenterPoint,
                        angular.XLine1Point,
                        angular.XLine2Point,
                        angular.ArcPoint,
                        vertex,
                        start,
                        end,
                        IsReversedArcEnds(angular, objects)
                    );
                    angular.XLine1Point = start;
                    angular.XLine2Point = end;
                    angular.CenterPoint = vertex;
                    break;
                }
                case DxfArcDimension arcLength:
                {
                    // AutoCAD 2021 leaves the ends of a leader (16, 17) and the angles (40, 41) as they were.
                    GeoPoint3 start = points.TryGetValue(0, out GeoPoint3 a) ? a : arcLength.XLine1Point;
                    GeoPoint3 end = points.TryGetValue(1, out GeoPoint3 b) ? b : arcLength.XLine2Point;
                    GeoPoint3 center = points.TryGetValue(2, out GeoPoint3 v) ? v : arcLength.CenterPoint;
                    bool reversed = !arcLength.IsPartial && IsReversedArcEnds(arcLength, objects);
                    GeoPoint3 arcFirst = reversed ? end : start;
                    GeoPoint3 arcSecond = reversed ? start : end;
                    arcLength.ArcPoint = CadCommands.ArcLengthPointAt(arcLength, center, arcFirst, arcSecond, false);
                    arcLength.XLine1Point = start;
                    arcLength.XLine2Point = end;
                    arcLength.CenterPoint = center;

                    // Where the words stand nearer the first end than the middle (outside past it, or by the first ray) the arc
                    // point goes two thirds of the way along (a third where they stand in the middle or toward the second end),
                    // as AutoCAD 2021 puts it again with the arc scaled.
                    if (CadCommands.ArcLengthWordsFirst(arcLength))
                    {
                        arcLength.ArcPoint = CadCommands.ArcLengthPointAt(arcLength, center, arcFirst, arcSecond, true);
                    }

                    break;
                }

                case DxfLineAngularDimension2 two:
                    if (!TwoLinesMoved(two, points))
                    {
                        return false;
                    }

                    break;
                case DxfOrdinateDimension ordinate when points.ContainsKey(0) || moves.ContainsKey(1):
                {
                    if (points.TryGetValue(0, out GeoPoint3 newOrigin))
                    {
                        ordinate.Origin = newOrigin;
                    }

                    if (moves.TryGetValue(1, out GeoVector3 step))
                    {
                        // AutoCAD 2021 moved the leader's end of an ordinate of X with its point along X alone, of Y along Y alone.
                        double turn = -ordinate.HorizontalRotation;
                        var axis = ordinate.UsingXAxis
                            ? new GeoVector3(Math.Cos(turn), Math.Sin(turn), 0.0)
                            : new GeoVector3(-Math.Sin(turn), Math.Cos(turn), 0.0);
                        ordinate.DefiningPoint = points[1];
                        ordinate.LeaderEndPoint = ordinate.LeaderEndPoint + axis * Dot(step, axis);
                    }

                    break;
                }
                default:
                    return false;
            }

            if (!CadCommands.Redraw(dimension))
            {
                GeometryHelperLog.Debug(
                    "CadDimAssociation: the dimension "
                        + dimension.Handle
                        + " followed its objects but its picture could not be drawn again."
                );
            }

            return true;
        }

        /// <summary>Whether every point a dimension is made of moved by one step (and a radius kept its size), so that it moves whole.</summary>
        private static bool MovedWhole(
            DxfDimension dimension,
            Dictionary<int, GeoVector3> moves,
            double? radius,
            double? oldRadius,
            double least,
            out GeoVector3 shift
        )
        {
            if (dimension is DxfOrdinateDimension)
            {
                shift = default;
                return false;
            }

            int[] whole =
                dimension is DxfPoint3AngularDimension || dimension is DxfArcDimension ? new[] { 0, 1, 2 }
                : dimension is DxfLineAngularDimension2 ? new[] { 0, 1, 2, 3 }
                : dimension is DxfRadialDimension
                || dimension is DxfDiametricDimension
                || dimension is DxfRadialDimensionLarge
                    ? new[] { 1 }
                : new[] { 0, 1 };
            shift = default;

            if (radius.HasValue && Math.Abs(radius.Value - oldRadius.Value) > least)
            {
                return false;
            }

            for (int i = 0; i < whole.Length; i++)
            {
                if (!moves.TryGetValue(whole[i], out GeoVector3 step))
                {
                    return false;
                }

                if (i == 0)
                {
                    shift = step;
                }
                else if ((step - shift).Length > least)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// The reference of a point snapped on a light polyline, its segment the marker (1 for the first), as AutoCAD 2021 writes
        /// them: an end of a segment (the start of the first, else the end of the segment that ends there), its middle, a
        /// nearest point and a quadrant at their parameter, the center of an arc at the angle it starts at. The parameter on a
        /// line is the share of the way along it, on an arc the angle counted on from where it starts: of a polyline from
        /// (0, 200) to (100, 200) and round a half circle to (100, 300), the end of the half circle is of marker 2 and parameter
        /// 7.85398 and its center of parameter 4.71239. Null for another snap.
        /// </summary>
        private static DxfOsnapPointRef OnPolyline(
            int pointIndex,
            CadSnapResult snap,
            DxfPolyline polyline,
            GeoPoint3 at
        )
        {
            double least = Tolerance.Default.EqualPoint;
            int count = polyline.NumberOfVertices;
            int segments = polyline.Closed ? count : count - 1;
            var p = new GeoPoint2(at.X, at.Y);

            switch (snap.Kind)
            {
                case CadSnapKind.Endpoint:
                case CadSnapKind.Midpoint:
                    for (int i = 0; i < segments; i++)
                    {
                        double[] places =
                            snap.Kind == CadSnapKind.Midpoint ? new[] { 0.5 }
                            : i == 0 ? new[] { 0.0, 1.0 }
                            : new[] { 1.0 };

                        foreach (double t in places)
                        {
                            // GetPointAtParameter reads the whole polyline each time: asked only of a middle that matches.
                            if (
                                snap.Kind == CadSnapKind.Midpoint
                                && !(
                                    PieceOf(polyline, i + 1, out Piece middle)
                                    && (MiddleOf(middle) - new GeoPoint2(snap.Point.X, snap.Point.Y)).Length <= least
                                )
                            )
                            {
                                continue;
                            }

                            GeoPoint3 point =
                                snap.Kind == CadSnapKind.Midpoint
                                    ? polyline.GetPointAtParameter(i + t)
                                    : polyline.GetPoint3dAt((i + (int)t) % count);

                            if (Distance(snap.Point, point) <= least && PieceOf(polyline, i + 1, out Piece piece))
                            {
                                DxfOsnapType type =
                                    snap.Kind == CadSnapKind.Midpoint ? DxfOsnapType.Midpoint
                                    : t == 0.0 ? DxfOsnapType.StartPoint
                                    : DxfOsnapType.Endpoint;
                                double parameter = piece.IsRound
                                    ? ParameterOn(piece, new GeoPoint2(point.X, point.Y))
                                    : t;
                                return new DxfOsnapPointRef(
                                    pointIndex,
                                    type,
                                    HandleOf(polyline),
                                    i + 1,
                                    parameter,
                                    point,
                                    null
                                );
                            }
                        }
                    }

                    return null;
                case CadSnapKind.Center:
                    for (int i = 1; i <= segments; i++)
                    {
                        if (
                            PieceOf(polyline, i, out Piece piece)
                            && piece.IsRound
                            && (piece.Center - p).Length <= least
                        )
                        {
                            return new DxfOsnapPointRef(
                                pointIndex,
                                DxfOsnapType.Center,
                                polyline.Handle,
                                i,
                                piece.Start,
                                new GeoPoint3(piece.Center.X, piece.Center.Y, at.Z),
                                null
                            );
                        }
                    }

                    return null;
                case CadSnapKind.Nearest:
                case CadSnapKind.Quadrant:
                {
                    int marker = MarkerAt(polyline, p);

                    if (
                        !PieceOf(polyline, marker, out Piece piece)
                        || (snap.Kind == CadSnapKind.Quadrant && !piece.IsRound)
                    )
                    {
                        return null;
                    }

                    return new DxfOsnapPointRef(
                        pointIndex,
                        snap.Kind == CadSnapKind.Quadrant ? DxfOsnapType.Quadrant : DxfOsnapType.Nearest,
                        HandleOf(polyline),
                        marker,
                        ParameterOn(piece, p),
                        at,
                        null
                    );
                }

                default:
                    return null;
            }
        }

        /// <summary>The reference of a quadrant of a circle at a point, as DIMLINEAR and DIMALIGNED of a selected circle tie it.</summary>
        internal static DxfOsnapPointRef QuadrantOf(DxfCircle circle, int pointIndex, GeoPoint2 point) =>
            OnEntity(pointIndex, new CadSnapResult(CadSnapKind.Quadrant, point, HandleOf(circle)), circle, null, null);

        private static DxfOsnapPointRef Round(
            int pointIndex,
            CadSnapResult snap,
            DxfEntity curve,
            GeoPoint3 center,
            GeoPoint3 at
        )
        {
            double angle = Math.Atan2(snap.Point.Y - center.Y, snap.Point.X - center.X);
            angle = angle < 0.0 ? angle + 2.0 * Math.PI : angle;

            switch (snap.Kind)
            {
                case CadSnapKind.Center:
                    return new DxfOsnapPointRef(pointIndex, DxfOsnapType.Center, HandleOf(curve), 0, 0.0, center, null);
                case CadSnapKind.Quadrant:
                    return new DxfOsnapPointRef(pointIndex, DxfOsnapType.Quadrant, HandleOf(curve), 0, angle, at, null);
                case CadSnapKind.Nearest:
                    return new DxfOsnapPointRef(pointIndex, DxfOsnapType.Nearest, HandleOf(curve), 0, angle, at, null);
                default:
                    return null;
            }
        }

        /// <summary>The least corner of the box of the first entity of a dimension's block that has one, to see whether the block moved.</summary>
        private static GeoPoint3? Corner(DxfBlockTableRecord block)
        {
            if (block == null)
            {
                return null;
            }

            foreach (DxfEntity entity in block)
            {
                try
                {
                    GeoAabb3 box = entity.GeometricExtents;

                    if (!entity.IsErased && !box.IsEmpty)
                    {
                        return box.Min;
                    }
                }
                catch (InvalidOperationException) { }
            }

            return null;
        }

        /// <summary>
        /// Moves the points of an angle of two lines to where its references say, its arc kept as far from the vertex and at the
        /// same share of the angle from the first line, as AutoCAD 2021 kept it: a quarter of the way round from the first line
        /// stays a quarter of the way round when the second line turns. False where the lines no longer meet or the angle is
        /// one no longer.
        /// </summary>
        private static bool TwoLinesMoved(DxfLineAngularDimension2 two, Dictionary<int, GeoPoint3> points)
        {
            GeoPoint3[] was = { two.XLine1Start, two.XLine1End, two.XLine2Start, two.XLine2End };
            var now = new GeoPoint3[4];

            for (int i = 0; i < 4; i++)
            {
                now[i] = points.TryGetValue(i, out GeoPoint3 point) ? point : was[i];
            }

            if (!Vertex(was, out GeoPoint2 v0) || !Vertex(now, out GeoPoint2 v1))
            {
                return false;
            }

            GeoVector2 d1 = Way(was[0], was[1]);
            GeoVector2 d2 = Way(was[2], was[3]);
            GeoVector2 arc = new GeoVector2(two.ArcPoint.X - v0.X, two.ArcPoint.Y - v0.Y);
            double cross = d1.X * d2.Y - d1.Y * d2.X;

            // The rays of the angle the arc lies in: each line's direction or its reverse, as the arc point is made of them.
            double a = (arc.X * d2.Y - arc.Y * d2.X) / cross;
            double b = (d1.X * arc.Y - d1.Y * arc.X) / cross;
            double s1 = a < 0.0 ? -1.0 : 1.0;
            double s2 = b < 0.0 ? -1.0 : 1.0;
            double share = Between(d1 * s1, arc) / Between(d1 * s1, d2 * s2);
            GeoVector2 r1 = Way(now[0], now[1]) * s1;
            GeoVector2 r2 = Way(now[2], now[3]) * s2;
            double turn = Between(r1, r2) * share * (r1.X * r2.Y - r1.Y * r2.X < 0.0 ? -1.0 : 1.0);
            double from = Math.Atan2(r1.Y, r1.X) + turn;
            double radius = arc.Length;

            two.XLine1Start = now[0];
            two.XLine1End = now[1];
            two.XLine2Start = now[2];
            two.XLine2End = now[3];
            two.ArcPoint = new GeoPoint3(
                v1.X + radius * Math.Cos(from),
                v1.Y + radius * Math.Sin(from),
                two.ArcPoint.Z
            );
            return true;
        }

        /// <summary>
        /// Keeps the words of a radius or a diameter where they stand while its circle grows or shrinks, as AutoCAD 2021 keeps
        /// them: their end on the side of the leader (the end nearer the point the line ran to on the rim before, given) stays,
        /// and words grown or shrunk by a letter grow or shrink away from it. AutoCAD 2021 kept group 11 (560.799, 320) of a
        /// radius of a circle of 40 about (500, 300) scaled by 1.5, "R60.0000" as wide as "R40.0000", and moved that of a radius
        /// of 9, its words outside to the right of the rim, from 20.7295 to 20.7994 when "R9.0000" became "R13.5000", half the
        /// width of the digit gained; words inside to the left of the rim moved left as much.
        /// </summary>
        private static void KeepWords(DxfDimension dimension, GeoPoint3 chord, double before, double after)
        {
            GeoPoint3 words = dimension.TextPosition;
            dimension.UsingDefaultTextPosition = false;
            double grown =
                CadCommands.RoundWordsWidth(dimension, after) - CadCommands.RoundWordsWidth(dimension, before);

            if (Math.Abs(grown) <= Tolerance.Default.EqualPoint * 1E-3)
            {
                dimension.TextPosition = words;
                return;
            }

            double turn = 0.0;

            foreach (DxfEntity entity in dimension.DimBlock ?? (IEnumerable<DxfEntity>)Array.Empty<DxfEntity>())
            {
                if (entity is DxfMText text && !text.IsErased)
                {
                    turn = text.Rotation;
                    break;
                }
            }

            // The way the words read, turned to run from their end on the leader's side to their middle.
            var way = new GeoVector3(Math.Cos(turn), Math.Sin(turn), 0.0);
            double toward = (chord.X - words.X) * way.X + (chord.Y - words.Y) * way.Y;
            way = toward > 0.0 ? way * -1.0 : way;
            dimension.TextPosition = words + way * (grown / 2.0);
        }

        /// <summary>
        /// When a <see cref="DxfArc"/> is mirrored in place (keeping normal +Z and swapping its start and end angles), swaps
        /// <see cref="DxfOsnapType.StartPoint"/> and <see cref="DxfOsnapType.Endpoint"/> on references targeting that arc so
        /// each tied point follows its mirrored geometric end (matching AutoCAD 2021).
        /// </summary>
        private static DxfOsnapPointRef SwapMirroredArcEnd(
            CadDocument document,
            DxfOsnapPointRef reference,
            ISet<string> mirrored,
            out bool changed
        )
        {
            changed = false;

            if (mirrored == null || reference == null)
            {
                return reference;
            }

            DxfOsnapType type = reference.OsnapType;

            if (
                reference.ObjectHandle != null
                && mirrored.Contains(TopOf(reference))
                && Target(document, reference, null, out _) is DxfArc
                && (type == DxfOsnapType.StartPoint || type == DxfOsnapType.Endpoint)
            )
            {
                type = type == DxfOsnapType.StartPoint ? DxfOsnapType.Endpoint : DxfOsnapType.StartPoint;
                changed = true;
            }

            DxfOsnapPointRef last = reference.LastPointReference;

            if (last != null)
            {
                last = SwapMirroredArcEnd(document, last, mirrored, out bool lastChanged);
                changed |= lastChanged;
            }

            if (!changed)
            {
                return reference;
            }

            return new DxfOsnapPointRef(
                reference.PointIndex,
                type,
                reference.ObjectHandle,
                reference.SubentType,
                reference.GsMarker,
                reference.NearParameter,
                reference.Point,
                reference.IntersectionObjectHandle,
                reference.IntersectionSubentType,
                reference.IntersectionGsMarker,
                last,
                reference.ViewportHandle,
                reference.XrefHandles,
                reference.IntersectionXrefHandles,
                reference.PathHandles,
                reference.IntersectionPathHandles
            );
        }

        /// <summary>
        /// Whether a dimension's point 0 is tied to an arc's <see cref="DxfOsnapType.Endpoint"/> and point 1 to the same arc's
        /// <see cref="DxfOsnapType.StartPoint"/> (as after MIRROR swaps the arc's start and end).
        /// </summary>
        private static bool IsReversedArcEnds(DxfDimension dimension, Dictionary<int, DxfEntity> objects)
        {
            if (
                dimension.DimAssoc == null
                || !objects.TryGetValue(0, out DxfEntity first)
                || !(first is DxfArc)
                || !objects.TryGetValue(1, out DxfEntity second)
                || !ReferenceEquals(first, second)
            )
            {
                return false;
            }

            DxfOsnapPointRef r0 = null;
            DxfOsnapPointRef r1 = null;

            foreach (DxfOsnapPointRef r in dimension.DimAssoc.PointReferences)
            {
                if (r.PointIndex == 0)
                {
                    r0 = r;
                }
                else if (r.PointIndex == 1)
                {
                    r1 = r;
                }
            }

            return r0?.OsnapType == DxfOsnapType.Endpoint && r1?.OsnapType == DxfOsnapType.StartPoint;
        }

        /// <summary>
        /// Where the arc of an angle of three points goes when its points move, as AutoCAD 2021 puts it: as far from the vertex,
        /// in the angle between the legs where it measured less than half a turn and outside it where it measured more, at the
        /// same share of the angle (a third, as AutoCAD makes it) counted round from the leg it starts at. AutoCAD 2021 moved the
        /// arc of the angle of a circle of 25 about (200, 0) from (225, 0) round to (222.36, 11.18), drawn the long way 100 out,
        /// to (151.573, 77.492) when the circle moved 10 down: a third of 226.55 degrees on from the second leg; and an arc of
        /// 18 degrees from the second leg to the first stayed inside, now from the first, when the second leg crossed the first.
        /// An arc on a leg, or of an angle that measured nothing, takes a third of the angle it measures now.
        /// </summary>
        private static GeoPoint3 ArcKept(
            GeoPoint3 vertex,
            GeoPoint3 first,
            GeoPoint3 second,
            GeoPoint3 arc,
            GeoPoint3 newVertex,
            GeoPoint3 newFirst,
            GeoPoint3 newSecond,
            bool reversedArc = false
        )
        {
            double a1 = Math.Atan2(first.Y - vertex.Y, first.X - vertex.X);
            double a2 = Math.Atan2(second.Y - vertex.Y, second.X - vertex.X);
            double at = Math.Atan2(arc.Y - vertex.Y, arc.X - vertex.X);
            double turn = CadGrips.Sweep(a1, a2);
            bool fromFirst = CadGrips.Sweep(a1, at) <= turn;
            double sweep = fromFirst ? turn : 2.0 * Math.PI - turn;
            double least = Tolerance.Default.EqualAngleRad;
            double share = sweep > least ? Normal(at - (fromFirst ? a1 : a2)) / sweep : 0.0;

            if (share * sweep <= least || (1.0 - share) * sweep <= least)
            {
                share = 1.0 / 3.0;
            }

            double b1 = Math.Atan2(newFirst.Y - newVertex.Y, newFirst.X - newVertex.X);
            double b2 = Math.Atan2(newSecond.Y - newVertex.Y, newSecond.X - newVertex.X);
            double newTurn = CadGrips.Sweep(b1, b2);
            bool fromNewFirst =
                reversedArc && Math.Abs(newTurn - Math.PI) <= least ? false : newTurn < Math.PI == sweep < Math.PI;
            double angle = fromNewFirst ? b1 + share * newTurn : b2 + share * (2.0 * Math.PI - newTurn);
            double radius = Distance(arc, vertex);
            return new GeoPoint3(newVertex.X + radius * Math.Cos(angle), newVertex.Y + radius * Math.Sin(angle), arc.Z);
        }

        /// <summary>Where the lines of the four points of an angle of two lines meet, run on; false where they are parallel or a line has no length.</summary>
        private static bool Vertex(GeoPoint3[] points, out GeoPoint2 vertex)
        {
            vertex = default;
            GeoVector2 d1 = new GeoVector2(points[1].X - points[0].X, points[1].Y - points[0].Y);
            GeoVector2 d2 = new GeoVector2(points[3].X - points[2].X, points[3].Y - points[2].Y);
            double cross = d1.X * d2.Y - d1.Y * d2.X;

            if (d1.Length <= 0.0 || d2.Length <= 0.0 || Math.Abs(cross) <= 1E-12 * d1.Length * d2.Length)
            {
                return false;
            }

            double t = ((points[2].X - points[0].X) * d2.Y - (points[2].Y - points[0].Y) * d2.X) / cross;
            vertex = new GeoPoint2(points[0].X + d1.X * t, points[0].Y + d1.Y * t);
            return true;
        }

        private static GeoVector2 Way(GeoPoint3 from, GeoPoint3 to)
        {
            var way = new GeoVector2(to.X - from.X, to.Y - from.Y);
            return way.Length > 0.0 ? way / way.Length : new GeoVector2(1.0, 0.0);
        }

        /// <summary>The angle between two directions, 0 to pi.</summary>
        private static double Between(GeoVector2 a, GeoVector2 b) =>
            Math.Abs(Math.Atan2(a.X * b.Y - a.Y * b.X, a.X * b.X + a.Y * b.Y));

        private static double Dot(GeoVector3 a, GeoVector3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        private static GeoPoint3 OnRound(GeoPoint3 center, double radius, double angle) =>
            new GeoPoint3(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle), center.Z);

        private static double Along(DxfLine line, GeoPoint2 point)
        {
            GeoVector3 way = line.EndPoint - line.StartPoint;
            double squared = way.X * way.X + way.Y * way.Y;
            return squared <= 0.0
                ? 0.0
                : ((point.X - line.StartPoint.X) * way.X + (point.Y - line.StartPoint.Y) * way.Y) / squared;
        }

        /// <summary>
        /// Whether a reference is one AutoCAD 2021 cannot place again, and drops when its dimension follows an edit, the point
        /// staying where it is: a nearest point past the ends of a line or a straight segment of a polyline, or of a POINT, as it
        /// ties the second point of an angle of a circle (-0.9197 along (260, 40)-(300, 40)).
        /// </summary>
        private static bool Lost(DxfOsnapPointRef reference, DxfEntity entity)
        {
            if (reference.OsnapType != DxfOsnapType.Nearest)
            {
                return false;
            }

            switch (entity)
            {
                case DxfLine line:
                    return !Within(reference.NearParameter, (line.EndPoint - line.StartPoint).Length);
                case DxfPolyline polyline:
                    return PieceOf(polyline, reference.GsMarker, out Piece piece)
                        && !piece.IsRound
                        && !Within(reference.NearParameter, (piece.B - piece.A).Length);
                case DxfDBPoint _:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Whether a dimension is the angle of a circle as <see cref="CircleAngle"/> ties it: an angle of three points whose
        /// first point is a nearest point of a circle and whose vertex is that circle's center.
        /// </summary>
        private static bool IsCircleAngle(DxfDimension dimension)
        {
            if (!(dimension is DxfPoint3AngularDimension))
            {
                return false;
            }

            DxfOsnapPointRef first = null;
            DxfOsnapPointRef vertex = null;

            foreach (DxfOsnapPointRef reference in dimension.DimAssoc.PointReferences)
            {
                first = reference.PointIndex == 0 ? reference : first;
                vertex = reference.PointIndex == 2 ? reference : vertex;
            }

            return first != null
                && vertex != null
                && first.OsnapType == DxfOsnapType.Nearest
                && vertex.OsnapType == DxfOsnapType.Center
                && string.Equals(first.ObjectHandle, vertex.ObjectHandle, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Whether a parameter along a line of a length lies between its ends, to the point tolerance.</summary>
        private static bool Within(double parameter, double length)
        {
            double slack = length > 0.0 ? Tolerance.Default.EqualPoint / length : 0.0;
            return parameter >= -slack && parameter <= 1.0 + slack;
        }

        private static GeoPoint3 Lerp(GeoPoint3 a, GeoPoint3 b, double t) =>
            new GeoPoint3(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

        private static double Distance(GeoPoint2 a, GeoPoint3 b) =>
            Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        private static double Distance(GeoPoint3 a, GeoPoint3 b) => (a - b).Length;

        private static double Dot(GeoPoint3 point, GeoVector3 way) =>
            point.X * way.X + point.Y * way.Y + point.Z * way.Z;

        private static GeoVector3 Unit(GeoVector3 vector) =>
            vector.Length > 0.0 ? vector / vector.Length : new GeoVector3(1.0, 0.0, 0.0);
    }
}
