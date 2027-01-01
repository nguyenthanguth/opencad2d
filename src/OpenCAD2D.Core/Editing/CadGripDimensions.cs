using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The dimensional input fields of AutoCAD 2021 that DYNDIGRIP names, one bit each, in the order they cycle: Tab goes from
    /// one to the next, segment by segment. A grip stretch shows those its object has, as many as DYNDIVIS lets show.
    /// </summary>
    [Flags]
    internal enum CadGripDimensionKind
    {
        /// <summary>No field.</summary>
        None = 0,

        /// <summary>The length the segment has with the grip where the cursor is.</summary>
        Resulting = 1,

        /// <summary>The length the segment has with the grip where the cursor is, less the length it has now.</summary>
        LengthChange = 2,

        /// <summary>The angle the segment has with the grip where the cursor is.</summary>
        AbsoluteAngle = 4,

        /// <summary>The angle the segment has with the grip where the cursor is, less the angle it has now.</summary>
        AngleChange = 8,

        /// <summary>The radius of the arc or the circle with the grip where the cursor is.</summary>
        ArcRadius = 16,
    }

    /// <summary>One field of the dimensional input of a grip stretch: what it measures and of which segment.</summary>
    internal sealed class CadGripDimensionField
    {
        internal CadGripDimensionField(CadGripDimensionKind kind, int segment, string name)
        {
            Kind = kind;
            Segment = segment;
            Name = name;
        }

        /// <summary>Gets what the field measures.</summary>
        internal CadGripDimensionKind Kind { get; }

        /// <summary>Gets the segment it measures: 0 for the one before a polyline vertex and for a line, 1 for the one after it.</summary>
        internal int Segment { get; }

        /// <summary>Gets the words that name the field, "Length", "Length change (after)", "Radius".</summary>
        internal string Name { get; }

        /// <summary>Gets whether the field is an angle (absolute or change), whose value is in radians; the others are lengths in drawing units.</summary>
        internal bool IsAngle => Kind == CadGripDimensionKind.AbsoluteAngle || Kind == CadGripDimensionKind.AngleChange;
    }

    /// <summary>
    /// What the dimensional input of AutoCAD 2021 shows while one grip is stretched (DYNDIGRIP, DYNDIVIS), worked out from the
    /// object and the point the grip is taken to: a line's end, a vertex of a polyline, an end of an arc, a quadrant of a circle.
    /// A line of 100 from (0, 0) to (100, 0) with its end taken to (150, 0) has the resulting length 150, the length change 50,
    /// the absolute angle 0 and the angle change 0; taken to (100, 100) it has 141.42, 41.42, 45 degrees and 45 degrees.
    /// </summary>
    /// <remarks>
    /// A line and each segment next to a polyline vertex are one piece: the end kept, the grip, and the arc-length factor of its
    /// bulge (1 for a straight one). The angle is that of the segment as it runs from its start to its end. Typed numbers hold
    /// the point as AutoCAD's locked fields do (<see cref="TryHold"/>).
    /// </remarks>
    internal sealed class CadGripDimensions
    {
        private enum Shape
        {
            Pieces,
            Arc,
            Circle,
        }

        /// <summary>A segment with one end stretched and the other kept.</summary>
        private sealed class Piece
        {
            internal GeoPoint2 Kept;

            // Whether the grip is the start of the segment, so that it runs from the grip to the kept end.
            internal bool Reversed;

            // The arc length over the chord: 1 for a straight segment, (a / 2) / sin(a / 2) for an arc of the angle a.
            internal double Factor;

            internal double Length0;

            internal double Angle0;

            internal double LengthAt(GeoPoint2 grip) => Factor * (grip - Kept).Length;

            internal double AngleAt(GeoPoint2 grip)
            {
                GeoVector2 way = Reversed ? Kept - grip : grip - Kept;
                return Math.Atan2(way.Y, way.X);
            }
        }

        /// <summary>Where a held point may lie: on a circle, or on a ray from a point.</summary>
        private readonly struct Locus
        {
            private Locus(bool isRay, GeoPoint2 origin, double radius, GeoVector2 way)
            {
                IsRay = isRay;
                Origin = origin;
                Radius = radius;
                Way = way;
            }

            internal bool IsRay { get; }

            internal GeoPoint2 Origin { get; }

            internal double Radius { get; }

            internal GeoVector2 Way { get; }

            internal static Locus Circle(GeoPoint2 centre, double radius) =>
                new Locus(false, centre, radius, default(GeoVector2));

            internal static Locus Ray(GeoPoint2 origin, double angle) =>
                new Locus(true, origin, 0.0, new GeoVector2(Math.Cos(angle), Math.Sin(angle)));
        }

        private readonly Shape _shape;
        private bool _isLine;
        private readonly List<Piece> _pieces = new List<Piece>();
        private readonly List<CadGripDimensionField> _fields = new List<CadGripDimensionField>();
        private readonly GeoPoint2 _grip;

        // An arc: the end kept, the middle, the circle it is on now and its angles, in the plane the arc is drawn in.
        private readonly int _gripIndex;
        private readonly bool _below;
        private readonly GeoPoint2 _kept;
        private readonly GeoPoint2 _middle;
        private readonly GeoPoint2 _centre;
        private readonly double _radius0;
        private readonly double _startAngle;
        private readonly double _endAngle;
        private readonly double _arcLength0;
        private readonly GeoPoint2[] _arcGrips = new GeoPoint2[3];

        private CadGripDimensions(Shape shape, GeoPoint2 grip, int gripIndex, bool below, DxfEntity entity)
        {
            _shape = shape;
            _grip = grip;
            _gripIndex = gripIndex;
            _below = below;

            if (shape == Shape.Circle)
            {
                var circle = (DxfCircle)entity;
                _centre = new GeoPoint2(circle.Center.X, circle.Center.Y);
                _radius0 = circle.Radius;
            }
            else if (shape == Shape.Arc)
            {
                var arc = (DxfArc)entity;
                IReadOnlyList<CadGrip> grips = CadGrips.Of(entity);

                for (int i = 0; i < 3; i++)
                {
                    _arcGrips[i] = grips[i].Point;
                }

                _kept = _arcGrips[gripIndex == 0 ? 1 : 0];
                _middle = _arcGrips[2];
                _centre = Own(new GeoPoint2(arc.Center.X, arc.Center.Y), below);
                _radius0 = arc.Radius;
                _startAngle = arc.StartAngle;
                _endAngle = arc.EndAngle;
                _arcLength0 = arc.Radius * CadGrips.Sweep(arc.StartAngle, arc.EndAngle);
            }
        }

        /// <summary>Gets the fields the object has with the bits of DYNDIGRIP given, in the order Tab cycles them.</summary>
        internal IReadOnlyList<CadGripDimensionField> Fields => _fields;

        /// <summary>
        /// Gets the index in <see cref="Fields"/> of the field a number typed goes into first, as AutoCAD 2021 starts: the
        /// change in length of a line, else the first field.
        /// </summary>
        internal int StartField =>
            _isLine ? Math.Max(0, _fields.FindIndex(f => f.Kind == CadGripDimensionKind.LengthChange)) : 0;

        /// <summary>
        /// The dimensions of a grip stretched: a line's end, a vertex of a polyline (light or 2D, of straight and arc segments),
        /// an end of an arc, a quadrant of a circle.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handle">The handle of the entity.</param>
        /// <param name="gripIndex">The index of the grip as <see cref="CadGrips.Of"/> gives it.</param>
        /// <param name="enabled">DYNDIGRIP: the sum of <see cref="CadGripDimensionKind"/> bits to show.</param>
        /// <returns>The dimensions; null where the entity or the grip has none (a segment's middle, a centre, a viewport, a locked layer) or no bit of <paramref name="enabled"/> applies to it.</returns>
        internal static CadGripDimensions For(CadDocument document, string handle, int gripIndex, int enabled)
        {
            DxfEntity entity = document?.FindEntity(handle);

            if (entity == null || (enabled & 31) == 0 || CadCommands.RevCloudHasFewGrips(document, entity))
            {
                return null;
            }

            IReadOnlyList<CadGrip> shown = CadGrips.ShownAt(document, entity, 0.0);
            CadGrip grip = CadGrips.FindByIndex(shown, gripIndex);

            if (grip == null)
            {
                return null;
            }

            CadGripDimensions made = null;

            switch (entity)
            {
                case DxfLine line when grip.Kind == CadGripKind.End && gripIndex >= 0 && gripIndex <= 1:
                {
                    GeoPoint3 kept = gripIndex == 0 ? line.EndPoint : line.StartPoint;
                    made = new CadGripDimensions(Shape.Pieces, grip.Point, gripIndex, false, entity);
                    made._isLine = true;
                    made.AddPiece(new GeoPoint2(kept.X, kept.Y), gripIndex == 0, 0.0);
                    break;
                }

                case DxfPolyline light when grip.Kind == CadGripKind.Vertex:
                    made = VertexOf(grip, light.NumberOfVertices, light.Closed, i => shown[i].Point, light.GetBulgeAt);
                    break;
                case DxfPolyline2d heavy
                    when grip.Kind == CadGripKind.Vertex && heavy.PolyType == DxfPoly2dType.SimplePoly:
                {
                    var vertices = heavy.ToList();
                    made = VertexOf(grip, vertices.Count, heavy.Closed, i => shown[i].Point, i => vertices[i].Bulge);
                    break;
                }

                case DxfArc arc when grip.Kind == CadGripKind.End && gripIndex >= 0 && gripIndex <= 1:
                    made = new CadGripDimensions(Shape.Arc, grip.Point, gripIndex, arc.Normal.Z < 0.0, entity);
                    break;
                case DxfCircle _ when grip.Kind == CadGripKind.Quadrant:
                    made = new CadGripDimensions(Shape.Circle, grip.Point, gripIndex, false, entity);
                    break;
            }

            return made?.Build(enabled);
        }

        /// <summary>The dimensions of a polyline vertex: the segment before it and the one after it, where it has them.</summary>
        private static CadGripDimensions VertexOf(
            CadGrip grip,
            int n,
            bool closed,
            Func<int, GeoPoint2> vertex,
            Func<int, double> bulge
        )
        {
            int i = grip.Index;

            if (i < 0 || i >= n || n < 2)
            {
                return null;
            }

            var made = new CadGripDimensions(Shape.Pieces, grip.Point, i, false, null);

            if (i > 0 || closed)
            {
                int before = (i + n - 1) % n;
                made.AddPiece(vertex(before), false, bulge(before));
            }

            if (i < n - 1 || closed)
            {
                int after = (i + 1) % n;
                made.AddPiece(vertex(after), true, bulge(i));
            }

            return made;
        }

        private void AddPiece(GeoPoint2 kept, bool reversed, double bulge)
        {
            double angle = 4.0 * Math.Atan(Math.Abs(bulge));
            var piece = new Piece
            {
                Kept = kept,
                Reversed = reversed,
                Factor = angle > 1E-9 ? angle / 2.0 / Math.Sin(angle / 2.0) : 1.0,
            };
            piece.Length0 = piece.LengthAt(_grip);
            piece.Angle0 = piece.AngleAt(_grip);
            _pieces.Add(piece);
        }

        /// <summary>
        /// Makes the fields the shape has for the bits given, in the order AutoCAD 2021's Tab takes them: a segment's length,
        /// angle (a line's alone: a polyline vertex has none), change in angle and change in length, then the next segment's;
        /// a circle's radius and its change.
        /// </summary>
        private CadGripDimensions Build(int enabled)
        {
            if (_shape == Shape.Pieces)
            {
                if (_pieces.Count == 0)
                {
                    return null;
                }

                for (int s = 0; s < _pieces.Count; s++)
                {
                    string of =
                        _pieces.Count == 1 ? string.Empty
                        : s == 0 ? " (before)"
                        : " (after)";
                    AddField(enabled, CadGripDimensionKind.Resulting, "Length" + of, s);

                    if (_isLine)
                    {
                        AddField(enabled, CadGripDimensionKind.AbsoluteAngle, "Angle", s);
                    }

                    AddField(
                        enabled,
                        CadGripDimensionKind.AngleChange,
                        CadTexts.Format("cmd.grip-dimensions.angle-change", of),
                        s
                    );
                    AddField(
                        enabled,
                        CadGripDimensionKind.LengthChange,
                        CadTexts.Format("cmd.grip-dimensions.length-change", of),
                        s
                    );
                }
            }
            else if (_shape == Shape.Arc)
            {
                AddField(
                    enabled,
                    CadGripDimensionKind.LengthChange,
                    CadTexts.Get("cmd.grip-dimensions.length-change-2"),
                    0
                );
                AddField(enabled, CadGripDimensionKind.ArcRadius, "Radius", 0);
            }
            else
            {
                AddField(enabled, CadGripDimensionKind.ArcRadius, "Radius", 0);
                AddField(
                    enabled,
                    CadGripDimensionKind.LengthChange,
                    CadTexts.Get("cmd.grip-dimensions.radius-change"),
                    0
                );
            }

            return _fields.Count == 0 ? null : this;
        }

        private void AddField(int enabled, CadGripDimensionKind kind, string name, int segment)
        {
            if ((enabled & (int)kind) != 0)
            {
                _fields.Add(new CadGripDimensionField(kind, segment, name));
            }
        }

        /// <summary>
        /// Whether a number held in one field leaves none for the other, so that holding both would show a field locked whose
        /// number nothing uses: a length and the change in length of the same segment are one dimension, so are an angle and the
        /// change in angle, a circle's radius and its change, and an arc's length change and its radius each name the end's
        /// place alone.
        /// </summary>
        /// <param name="field">The index of a field in <see cref="Fields"/>.</param>
        /// <param name="other">The index of another field.</param>
        /// <returns>True where <paramref name="field"/> and <paramref name="other"/> are different fields that hold the same thing.</returns>
        internal bool Overrides(int field, int other)
        {
            if (field == other)
            {
                return false;
            }

            return _shape == Shape.Arc || SameDimension(field, other);
        }

        /// <summary>
        /// Whether two fields measure one dimension, so that a number held in one shows the other locked as well, as AutoCAD
        /// 2021 shows both: the length and the change in length of a segment, its angle and the change in angle, a circle's
        /// radius and its change.
        /// </summary>
        internal bool SameDimension(int field, int other)
        {
            CadGripDimensionField a = _fields[field];
            CadGripDimensionField b = _fields[other];
            return field != other
                && (
                    _shape == Shape.Circle
                    || (_shape == Shape.Pieces && a.Segment == b.Segment && a.IsAngle == b.IsAngle)
                );
        }

        /// <summary>
        /// The change in length that a number held for a segment's length means: the number of a change as it is, of a length
        /// less the length the segment has now; null where <paramref name="field"/> is no change in length of a segment or
        /// <paramref name="other"/> measures another dimension.
        /// </summary>
        /// <param name="field">The index of a change in length in <see cref="Fields"/>.</param>
        /// <param name="other">The index of the field holding the number, <paramref name="field"/> itself among them.</param>
        /// <param name="value">The number it holds.</param>
        internal double? ChangeHeldBy(int field, int other, double value)
        {
            if (
                _shape != Shape.Pieces
                || _fields[field].Kind != CadGripDimensionKind.LengthChange
                || (field != other && !SameDimension(field, other))
            )
            {
                return null;
            }

            return _fields[other].Kind == CadGripDimensionKind.Resulting
                ? value - _pieces[_fields[other].Segment].Length0
                : value;
        }

        /// <summary>
        /// The value of a field with the grip at a point: a length in drawing units, an angle in radians counter-clockwise from
        /// the world's X axis (the segment as it runs from its start to its end) or its change, from minus pi to pi.
        /// </summary>
        /// <param name="field">The index of the field in <see cref="Fields"/>.</param>
        /// <param name="point">Where the grip is taken to, in world coordinates.</param>
        /// <returns>The value; null where the shape the grip would make has none (an arc through three points in a line).</returns>
        internal double? ValueAt(int field, GeoPoint2 point)
        {
            CadGripDimensionField of = _fields[field];

            if (_shape == Shape.Circle)
            {
                return (point - _centre).Length - (of.Kind == CadGripDimensionKind.LengthChange ? _radius0 : 0.0);
            }

            if (_shape == Shape.Arc)
            {
                if (!ArcAt(point, out double radius, out double length))
                {
                    return null;
                }

                return of.Kind == CadGripDimensionKind.ArcRadius ? radius : length - _arcLength0;
            }

            Piece piece = _pieces[of.Segment];

            switch (of.Kind)
            {
                case CadGripDimensionKind.Resulting:
                    return piece.LengthAt(point);
                case CadGripDimensionKind.LengthChange:
                    return piece.LengthAt(point) - piece.Length0;
                case CadGripDimensionKind.AbsoluteAngle:
                    return piece.AngleAt(point);
                default:
                    return Wrap(piece.AngleAt(point) - piece.Angle0);
            }
        }

        /// <summary>The radius and the arc length of the arc through the end kept, the middle and the grip taken to a point.</summary>
        private bool ArcAt(GeoPoint2 point, out double radius, out double length)
        {
            GeoPoint2 start = _gripIndex == 0 ? point : _arcGrips[0];
            GeoPoint2 end = _gripIndex == 1 ? point : _arcGrips[1];
            length = 0.0;

            if (
                !CadGrips.ArcThrough(
                    Own(start, _below),
                    Own(_middle, _below),
                    Own(end, _below),
                    out _,
                    out radius,
                    out double from,
                    out double till
                )
            )
            {
                return false;
            }

            length = radius * CadGrips.Sweep(from, till);
            return true;
        }

        /// <summary>Whether the numbers typed give a circle the radius nought, by its radius or its change.</summary>
        /// <param name="typed">A number for each field of <see cref="Fields"/>, or null for a field with none.</param>
        internal bool IsNoRadius(IReadOnlyList<double?> typed)
        {
            if (_shape != Shape.Circle)
            {
                return false;
            }

            double? held = Typed(typed, CadGripDimensionKind.ArcRadius, 0)
                ?? _radius0 + Typed(typed, CadGripDimensionKind.LengthChange, 0);
            return held.HasValue && Math.Abs(held.Value) <= Tolerance.Default.EqualPoint;
        }

        /// <summary>The refusal for a length or a radius that is nought or below, in AutoCAD's words.</summary>
        internal static readonly string NotPositive = CadTexts.Get("cmd.common.value-positive-nonzero");

        /// <summary>The refusal for numbers that name no point, as AutoCAD writes for an input it cannot take.</summary>
        internal static readonly string Invalid = CadTexts.Get("cmd.common.invalid-mark");

        /// <summary>
        /// The point the numbers typed or locked hold the grip to, as AutoCAD's locked fields do: a length holds the end
        /// that length from the end kept towards the cursor, an angle the segment at that angle at the cursor's distance, a
        /// length and an angle together the point they name, two lengths of the two segments of a vertex the point of both
        /// nearest the cursor; a radius typed holds the circle to it, about its centre; an arc's radius the arc through its
        /// kept end and its middle with that radius, an arc's length change the end round the arc as it is.
        /// </summary>
        /// <param name="cursor">The cursor, in world coordinates.</param>
        /// <param name="typed">A number for each field of <see cref="Fields"/>, in the units <see cref="ValueAt"/> gives, or null for a field with none.</param>
        /// <param name="point">The point held; the cursor where no number is given.</param>
        /// <param name="refusal">Why the numbers name no point: <see cref="NotPositive"/> for a length or a radius of nought or below, else <see cref="Invalid"/>; null where they do.</param>
        /// <returns>False where numbers are given that name no point (a circle of radius 0, a line of length -50, an arc radius too small to pass through its kept end and its middle, two lengths whose circles do not meet).</returns>
        internal bool TryHold(GeoPoint2 cursor, IReadOnlyList<double?> typed, out GeoPoint2 point, out string refusal)
        {
            point = cursor;
            refusal = null;
            Tolerance tolerance = Tolerance.Default;

            foreach (double? number in typed)
            {
                if (number.HasValue && !Guard.IsFinite(number.Value))
                {
                    refusal = Invalid;
                    return false;
                }
            }

            if (_shape == Shape.Circle)
            {
                double? held = Typed(typed, CadGripDimensionKind.ArcRadius, 0);

                if (!held.HasValue && Typed(typed, CadGripDimensionKind.LengthChange, 0) is double more)
                {
                    held = _radius0 + more;
                }

                if (!held.HasValue)
                {
                    return true;
                }

                if (!(held.Value > tolerance.EqualPoint))
                {
                    refusal = NotPositive;
                    return false;
                }

                point = OnCircle(_centre, held.Value, cursor);
                return true;
            }

            if (_shape == Shape.Arc)
            {
                return TryHoldArc(cursor, typed, tolerance, out point, out refusal);
            }

            var loci = new List<Locus>();

            for (int s = 0; s < _pieces.Count; s++)
            {
                Piece piece = _pieces[s];
                double? length = Typed(typed, CadGripDimensionKind.Resulting, s);

                if (!length.HasValue && Typed(typed, CadGripDimensionKind.LengthChange, s) is double change)
                {
                    length = piece.Length0 + change;
                }

                if (length.HasValue)
                {
                    if (!(length.Value / piece.Factor > tolerance.EqualPoint))
                    {
                        refusal = NotPositive;
                        return false;
                    }

                    loci.Add(Locus.Circle(piece.Kept, length.Value / piece.Factor));
                }

                double? angle = Typed(typed, CadGripDimensionKind.AbsoluteAngle, s);

                if (!angle.HasValue && Typed(typed, CadGripDimensionKind.AngleChange, s) is double turn)
                {
                    angle = piece.Angle0 + turn;
                }

                if (angle.HasValue)
                {
                    loci.Add(Locus.Ray(piece.Kept, piece.Reversed ? angle.Value + Math.PI : angle.Value));
                }
            }

            if (!Resolve(cursor, loci, tolerance, out point))
            {
                refusal = Invalid;
                return false;
            }

            return true;
        }

        private double? Typed(IReadOnlyList<double?> typed, CadGripDimensionKind kind, int segment)
        {
            for (int i = 0; i < _fields.Count; i++)
            {
                if (_fields[i].Kind == kind && _fields[i].Segment == segment)
                {
                    return typed[i];
                }
            }

            return null;
        }

        private bool TryHoldArc(
            GeoPoint2 cursor,
            IReadOnlyList<double?> typed,
            Tolerance tolerance,
            out GeoPoint2 point,
            out string refusal
        )
        {
            point = cursor;
            refusal = null;
            double? change = Typed(typed, CadGripDimensionKind.LengthChange, 0);
            double? radius = Typed(typed, CadGripDimensionKind.ArcRadius, 0);

            if (change.HasValue)
            {
                // The end goes round the arc as it is, so that the middle stays between the ends: a sweep over half the present one.
                double sweep0 = CadGrips.Sweep(_startAngle, _endAngle);
                double sweep = (_arcLength0 + change.Value) / _radius0;

                if (!(sweep > sweep0 / 2.0 && sweep < 2.0 * Math.PI))
                {
                    refusal = sweep > 0.0 ? Invalid : NotPositive;
                    return false;
                }

                double angle = _gripIndex == 1 ? _startAngle + sweep : _endAngle - sweep;
                point = Own(
                    new GeoPoint2(_centre.X + _radius0 * Math.Cos(angle), _centre.Y + _radius0 * Math.Sin(angle)),
                    _below
                );
                return true;
            }

            if (!radius.HasValue)
            {
                return true;
            }

            if (!(radius.Value > tolerance.EqualPoint))
            {
                refusal = NotPositive;
                return false;
            }

            // The circles of that radius through the end kept and the middle are about the two points where circles of that
            // radius about the end kept and the middle meet: the one the cursor is nearer to holds it.
            if (!((_middle - _kept).Length > tolerance.EqualPoint))
            {
                refusal = Invalid;
                return false;
            }

            GeoPoint2[] centres = new GeoCircle2(_kept, radius.Value).GetIntersections(
                new GeoCircle2(_middle, radius.Value),
                tolerance
            );

            if (centres.Length == 0)
            {
                refusal = Invalid;
                return false;
            }

            GeoPoint2 held = centres[0];
            double off = double.MaxValue;

            foreach (GeoPoint2 centre in centres)
            {
                double away = Math.Abs((cursor - centre).Length - radius.Value);

                if (away < off)
                {
                    off = away;
                    held = centre;
                }
            }

            point = OnCircle(held, radius.Value, cursor);
            return true;
        }

        /// <summary>The point of a circle in the way of a point from its centre; the way the grip has now where the point is the centre.</summary>
        private GeoPoint2 OnCircle(GeoPoint2 centre, double radius, GeoPoint2 towards)
        {
            GeoVector2 way = towards - centre;

            if (!(way.Length > Tolerance.Default.EqualPoint))
            {
                way = _grip - centre;
            }

            double length = way.Length;
            return length > 0.0
                ? centre + new GeoVector2(way.X * radius / length, way.Y * radius / length)
                : centre + new GeoVector2(radius, 0.0);
        }

        /// <summary>The point the loci hold: the cursor with none, the nearest point of the one, the point of the first two nearest the cursor.</summary>
        /// <returns>False where the first two meet nowhere.</returns>
        private bool Resolve(GeoPoint2 cursor, List<Locus> loci, Tolerance tolerance, out GeoPoint2 point)
        {
            point = cursor;

            if (loci.Count == 0)
            {
                return true;
            }

            if (loci.Count >= 2)
            {
                GeoPoint2[] found = Intersect(loci[0], loci[1], tolerance);
                double nearest = double.MaxValue;

                foreach (GeoPoint2 candidate in found)
                {
                    double away = (candidate - cursor).Length;

                    if (candidate.IsValid && away < nearest)
                    {
                        nearest = away;
                        point = candidate;
                    }
                }

                return nearest < double.MaxValue;
            }

            Locus one = loci[0];
            point = one.IsRay
                ? one.Origin + one.Way * (cursor - one.Origin).Length
                : OnCircle(one.Origin, one.Radius, cursor);
            return true;
        }

        /// <summary>Where two loci meet, by the library's circle and ray intersections; a ray is the half line from its origin.</summary>
        private static GeoPoint2[] Intersect(Locus a, Locus b, Tolerance tolerance)
        {
            if (a.IsRay && b.IsRay)
            {
                return new GeoRay2(a.Origin, a.Way).TryIntersectWith(
                    new GeoRay2(b.Origin, b.Way),
                    out GeoPoint2 crossing,
                    tolerance
                )
                    ? new[] { crossing }
                    : Array.Empty<GeoPoint2>();
            }

            if (!a.IsRay && !b.IsRay)
            {
                return new GeoCircle2(a.Origin, a.Radius).GetIntersections(
                    new GeoCircle2(b.Origin, b.Radius),
                    tolerance
                );
            }

            Locus circle = a.IsRay ? b : a;
            Locus ray = a.IsRay ? a : b;
            return new GeoRay2(ray.Origin, ray.Way).GetIntersections(
                new GeoCircle2(circle.Origin, circle.Radius),
                tolerance
            );
        }

        /// <summary>An angle brought into the range minus pi (not included) to pi.</summary>
        internal static double Wrap(double angle)
        {
            angle -= Math.Floor((angle + Math.PI) / (2.0 * Math.PI)) * 2.0 * Math.PI;
            return angle <= -Math.PI + 1E-12 ? Math.PI : angle;
        }

        /// <summary>A point of the plane an entity seen from below is drawn in (x against the world's), or back: the same map both ways.</summary>
        private static GeoPoint2 Own(GeoPoint2 point, bool below) => below ? new GeoPoint2(-point.X, point.Y) : point;
    }
}
