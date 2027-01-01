using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>What dragging a grip does.</summary>
    public enum CadGripKind
    {
        /// <summary>An end of a line or an arc: moves that end. An end of an elliptical arc: takes that end to the angle of the point. A grip along an xline or a ray: turns it about its base point.</summary>
        End,

        /// <summary>The middle of a line: moves the whole line. The middle of an arc: bends the arc through the point.</summary>
        Middle,

        /// <summary>The centre of a circle, an arc or an ellipse, the base point of an xline, the start of a ray: moves it.</summary>
        Center,

        /// <summary>A quadrant of a circle: changes its radius. The end of an axis of an ellipse: sets that axis to the distance and way of the point.</summary>
        Quadrant,

        /// <summary>A vertex of a polyline, a corner of a 2D solid or of a wipeout, a vertex of a leader or of a leader line of a multileader, its landing: moves the vertex.</summary>
        Vertex,

        /// <summary>The middle of a polyline segment: moves a straight segment, bends an arc segment through the point.</summary>
        SegmentMiddle,

        /// <summary>The insertion point of a text, an MTEXT or a block reference, a point: moves it. The words or the block of a multileader: move them with the landings.</summary>
        Insertion,

        /// <summary>
        /// A corner of a viewport's frame: resizes the frame, the corner across from it kept, the scale and the centre of the view
        /// kept. A corner of an OLE frame: scales the frame about the corner across from it (see <see cref="CadGrips.Of"/>). A corner of an MTEXT's box: takes its two edges of the box to the point, the width and the height of the MTEXT
        /// those of the box then; drawn a triangle along the MTEXT at the top right, down it at the bottom left and into the
        /// corner at the bottom right, a square at the top left.
        /// </summary>
        Corner,

        /// <summary>A point a dimension measures from (an extension line's origin, a chord point, a line point or the vertex of an angle, an ordinate's feature or leader end): moves that point.</summary>
        DefinitionPoint,

        /// <summary>An end of a dimension's line, or the arc of an angular one: moves the line, or the arc, through the point.</summary>
        DimensionLine,

        /// <summary>The words of a dimension: moves them, as DIMTEDIT does.</summary>
        Text,

        /// <summary>A custom grip of a dynamic block's point, polar or XY parameter, a square in the dynamic grip colour: dragged, sets its values.</summary>
        CustomPoint,

        /// <summary>A custom grip of a dynamic block's linear parameter, an arrow: dragged along the parameter, sets its distance.</summary>
        CustomLinear,

        /// <summary>A custom grip of a dynamic block's rotation parameter, a circle: dragged round its base point, sets its angle.</summary>
        CustomRotation,

        /// <summary>A custom grip of a dynamic block's flip parameter, a bent arrow across its line: clicked, flips the block.</summary>
        CustomFlip,

        /// <summary>A custom grip of a dynamic block's visibility or lookup parameter, a triangle pointing down: clicked, lists the values.</summary>
        CustomList,

        /// <summary>The jog of a jogged radius dimension: moves the jog, kept half way between the radius and its parallel through the centre drawn.</summary>
        Jog,

        /// <summary>
        /// A column grip of a table, on its top edge at a line between two columns: moves the line, the column left of it
        /// growing and the one right of it giving it back, the table's width kept; with Ctrl the left column alone changes and
        /// the table's width follows.
        /// </summary>
        TableColumn,

        /// <summary>The top right grip of a table, a triangle pointing along it: stretches every column in proportion to the new width.</summary>
        TableWidth,

        /// <summary>The bottom left grip of a table, a triangle pointing down: stretches every row in proportion to the new height.</summary>
        TableHeight,

        /// <summary>The bottom right grip of a table, a triangle pointing into its corner: stretches the columns and the rows alike.</summary>
        TableSize,

        /// <summary>The table breaking grip under the middle of a table's bottom edge: drawn as AutoCAD's, not offered; dragged, it does nothing.</summary>
        TableBreak,

        /// <summary>
        /// The column width grip of an MTEXT in columns, a triangle at the top right of its first column pointing along it:
        /// sets the width of every column, as AutoCAD 2021's. Dynamic columns keep their gutter; static ones keep their total
        /// width, the gutter giving or taking the rest: two static columns 120 wide with a gutter of 20 dragged 30 narrower are
        /// 90 wide with a gutter of 80.
        /// </summary>
        MTextColumnWidth,

        /// <summary>
        /// The height grip of an MTEXT in columns of one height, a triangle under its location pointing down: sets the height
        /// of the columns, at least the text height.
        /// </summary>
        MTextHeight,

        /// <summary>
        /// The corner grip of an MTEXT in columns of one height, a triangle at the bottom right of its last column pointing into
        /// the corner: sets the height of the columns and, as the grip of the last column does, the gutter of static columns, or
        /// the width of dynamic ones.
        /// </summary>
        MTextSize,

        /// <summary>
        /// The grip of the last column of an MTEXT in two columns or more, a triangle at its top right pointing along it: sets
        /// the gutter, the columns keeping their width, as AutoCAD 2021's: two static columns 120 wide with a gutter of 20
        /// dragged 50 wider have a gutter of 70.
        /// </summary>
        MTextGutter,

        /// <summary>
        /// The height grip of one column of an MTEXT in dynamic columns of their own heights, a triangle under the middle of the
        /// column pointing down: sets that column's height, at least the text height.
        /// </summary>
        MTextColumnHeight,

        /// <summary>
        /// A corner of the clip boundary of a block reference or an external reference (XCLIP), or a vertex of its polygon:
        /// moves that corner of a rectangle (the two sides it is on, the opposite corner kept) or that vertex alone.
        /// </summary>
        ClipVertex,

        /// <summary>
        /// The arrow at the middle of the first side of a clip boundary, pointing across it to what the clip hides: clicked,
        /// turns the clip inside out (<see cref="CadGrips.ClickClipFlip"/>); not dragged.
        /// </summary>
        ClipFlip,

        /// <summary>The text width grip of a multileader's MText content, a triangle pointing along the text: dragged, sets its wrapping width.</summary>
        MLeaderTextWidth,

        /// <summary>The downward triangle beside a spline's first point: switches between fit points and control vertices.</summary>
        SplineMethod,

        /// <summary>The top left corner of a later piece of a broken table: moves that piece, or the whole table.</summary>
        TablePiece,

        /// <summary>The middle of the bottom of a later piece of a broken table with manual heights: sets its break height.</summary>
        TablePieceHeight,
    }

    /// <summary>One grip of an entity: where it is drawn and what dragging it does.</summary>
    public sealed class CadGrip
    {
        internal CadGrip(int index, CadGripKind kind, GeoPoint2 point)
            : this(index, kind, point, null) { }

        internal CadGrip(int index, CadGripKind kind, GeoPoint2 point, DxfDynamicBlockGrip custom)
        {
            Index = index;
            Kind = kind;
            Point = point;
            Custom = custom;
            Direction =
                custom == null ? new GeoVector2(0.0, 0.0) : new GeoVector2(custom.Direction.X, custom.Direction.Y);
        }

        internal CadGrip(int index, CadGripKind kind, GeoPoint2 point, GeoVector2 direction)
            : this(index, kind, point, direction, CadGripRole.None, -1) { }

        internal CadGrip(
            int index,
            CadGripKind kind,
            GeoPoint2 point,
            GeoVector2 direction,
            CadGripRole role,
            int subIndex
        )
            : this(index, kind, point, null)
        {
            Direction = direction;
            Role = role;
            SubIndex = subIndex;
        }

        // What a tool's GripOverrule keeps of a grip it gave; null for the app's own.
        internal CadToolGrip Tool { get; set; }

        /// <summary>Internal target role for block sub-grips, array grips and secondary text grips.</summary>
        internal CadGripRole Role { get; }

        /// <summary>Internal index of an attribute within its block reference's <see cref="DxfBlockReference.AttributeCollection"/>; -1 when unused.</summary>
        internal int SubIndex { get; } = -1;

        /// <summary>
        /// Gets the custom grip of a dynamic block's parameter the grip stands for, what it drives and where its parameter
        /// measures from; null for a grip of any other kind.
        /// </summary>
        public DxfDynamicBlockGrip Custom { get; }

        /// <summary>
        /// Gets the way a custom grip's arrow points, in the plan: along a linear parameter, across a flip parameter's line; the
        /// way a table's stretch or breaking grip points, along the table, down it, or both; the way an MTEXT's triangle grip
        /// points, along it, down it, or into a corner (the two at once); the way the bar of a polyline's segment middle lies,
        /// a unit vector along the chord (also the tangent at the middle of an arc segment); nought for a grip of no arrow.
        /// </summary>
        public GeoVector2 Direction { get; }

        /// <summary>Gets its place in the entity's list of grips, which <see cref="CadGrips.Drag"/> takes.</summary>
        public int Index { get; }

        /// <summary>Gets what dragging it does.</summary>
        public CadGripKind Kind { get; }

        /// <summary>Gets where it is drawn, in drawing units.</summary>
        public GeoPoint2 Point { get; }

        /// <inheritdoc/>
        public override string ToString() => Kind + " " + Index + " " + Point;
    }

    /// <summary>
    /// The grips of each kind of entity and what dragging each does, as AutoCAD's: a line's two ends and middle, a circle's
    /// centre and four quadrants, an arc's ends, middle and centre, a polyline's vertices and the middles of its segments, a
    /// text's and a block reference's insertion point, a hatch's grip at the middle of the box its loops fill and those of its boundary where it follows no objects, an MTEXT's
    /// location and the corners of its box or the grips of its columns, a viewport's four corners
    /// and middle, and a dimension's as AutoCAD 2021 gives them (see <see cref="Of"/>), its picture drawn anew after each drag.
    /// An ellipse's centre and axis ends, a point, an xline, a ray, a 2D solid, a leader, a multileader and a wipeout have them
    /// too (see <see cref="Of"/>). Entities of other kinds have none.
    /// </summary>
    public static partial class CadGrips
    {
        /// <summary>
        /// Gets the grips of an entity. A dimension's, as AutoCAD 2021's: a linear or aligned one's two extension line origins,
        /// the two ends of its dimension line, then its words; a radius's chord point and its words, a diameter's two chord
        /// points and its words; a three-point angle's vertex, its two line points, its arc and its words, an angle between two
        /// lines the two ends of each line, its arc and its words; an ordinate's feature and its leader's end. A dimension
        /// drawn in no plan, or with no picture of its own, has none. An MTEXT's, as AutoCAD 2021's: the four corners of its box
        /// (its defined width by its defined height, or with none the height of its lines) from the top left, the top right, the
        /// bottom left to the bottom right, the corner its location is at the grip of its insertion; its location first, a fifth
        /// grip, where it is at no corner (held at a middle); the top right, bottom left and bottom right corners carry the way
        /// their triangles point (<see cref="CadGrip.Direction"/>). In columns, as AutoCAD 2021's: its location, the first
        /// column's width at its top right, then for columns of one height the corner of the last column and the height under
        /// the location, for dynamic columns of their own heights a height grip under the middle of each column, and last, in two
        /// columns or more, the gutter grip at the last column's top right; two static columns 120 wide with a gutter of 20 and
        /// a height of 100, held at the top left, have them at (0, 0), (120, 0), (260, -100), (0, -100) and (260, 0). Held at
        /// the right or the bottom they stand at the other side, pointing the other way. Its location alone for an MTEXT of no
        /// width or out of the plan. A TOLERANCE's, as AutoCAD 2021 shows it: its insertion point alone. A table's, as AutoCAD 2021's: its move grip at the top left, a column grip at each line between columns on
        /// its top edge, its width, height and size stretch grips at the top right, bottom left and bottom right, and the table
        /// breaking grip under the middle of its bottom edge, which is not offered. A block reference's, after its insertion
        /// point and its dynamic block's grips, where it is clipped by XCLIP, as AutoCAD 2021's: an arrow at the middle of the
        /// boundary's first side (<see cref="CadGripKind.ClipFlip"/>, its <see cref="CadGrip.Direction"/> across the side to
        /// what the clip hides) and a grip at each corner of a rectangle, from its lower left counter-clockwise, or each vertex
        /// of a polygon (<see cref="CadGripKind.ClipVertex"/>); a block 100 by 100 clipped to the rectangle (20, 20) to (60, 70)
        /// has grips at (40, 20), the arrow, then (20, 20), (60, 20), (60, 70) and (20, 70).
        /// An OLE frame's, as AutoCAD 2021 gives them: a grip at each corner, from the lower left, the upper left and the
        /// upper right to the lower right (<see cref="CadGripKind.Corner"/>); a frame 40 by 20 with its lower left corner at
        /// (10, 20) has them at (10, 20), (10, 40), (50, 40) and (50, 20). A frame of no size has none.
        /// A multiline's, as AutoCAD 2021's: one at each vertex of the line it is drawn on, (0, 0), (100, 0) and (100, 100) for one through those points.
        /// A 2D POLYLINE of straight and arc segments has a light polyline's grips (a vertex grip on each vertex, then a segment
        /// middle grip on each segment); one fitted with a curve or a spline has a vertex grip on each vertex of its frame alone
        /// (four for a frame of four, whatever the curve has added), as AutoCAD 2021's GetGripPoints gives them, and dragging one
        /// fits the curve or the spline again. A spline's, as AutoCAD 2021's: a vertex grip on each
        /// fit point, or on each control point where it has no fit data; a cubic through (0, 0), (30, 40), (60, 0) and (90, 40)
        /// has grips at those four points. A hatch's, one at the middle of the box its loops fill (<see cref="CadGripKind.Center"/>):
        /// a rectangle 100 by 60 has it at (50, 30); where the hatch follows no objects (is not associative) then those of its
        /// boundary, as AutoCAD 2021's GetGripPoints gives them: for each loop a vertex grip and one in the middle of the segment
        /// that leaves it (<see cref="CadGripKind.Vertex"/> and <see cref="CadGripKind.Middle"/>), or the east, west, north and
        /// south of a loop that is one circle (<see cref="CadGripKind.Quadrant"/>); a rectangle 100 by 60 has eight, from
        /// (0, 0), (50, 0), (100, 0), (100, 30) to (0, 30), after the one at (50, 30).
        /// An ellipse's, as AutoCAD 2021 shows them: its centre, then the ends of its major axis, its minor axis, the major axis
        /// opposite and the minor axis opposite (<see cref="CadGripKind.Center"/>, then <see cref="CadGripKind.Quadrant"/>), and
        /// for an elliptical arc its start and its end last (<see cref="CadGripKind.End"/>); the ellipse about (100, 0) with a
        /// major radius of 100 along x and a minor radius of 50 has (100, 0), (200, 0), (100, 50), (0, 0) and (100, -50). A
        /// point has one grip at its place. An xline has its base point and one grip each side of it along the line, 100 from it,
        /// a ray its start and one grip along it (<see cref="CadGripKind.End"/>): the line has no end to put them at, so they stand
        /// 60 pixels from the base point as the canvas shows the line (100 drawing units where no view is known). A 2D solid has one at each corner, in the order of its corners (three for a triangle), a leader one at
        /// each vertex, and a wipeout one at each corner of its polygon, the first not repeated; a helix has one at its start and
        /// one at its end, as STRETCH takes it. A leader, a multileader, a
        /// wipeout, an ellipse or a solid not in the plan has none. A multileader has, for each
        /// leader in turn, a vertex grip on the own vertices of each of its lines (the arrowhead first), one where the leader
        /// lands, an end grip at the far end of its landing where one is drawn, and last, at the words' location or the block's
        /// position, an insertion grip: a leader of one line from (0, 0) to a landing at (30, 20) has four.
        /// </summary>
        /// <param name="entity">The entity.</param>
        /// <returns>The grips in the order of their indices; empty for an entity with none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the entity is null.</exception>
        public static IReadOnlyList<CadGrip> Of(DxfEntity entity) => OfAt(entity, 0.0);

        // Moves points of a helix as STRETCH does; false where that leaves no helix (both radii nought).
        private static bool CanStretch(DxfHelix helix, IReadOnlyList<int> points, GeoVector3 by)
        {
            try
            {
                helix.MoveStretchPointsAt(points, by);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        /// <summary>
        /// The grips of an entity as <see cref="Of"/> gives them, those of an xline or a ray standing as far from its
        /// base point as the view shows them: <see cref="DirectionGripPixels"/> pixels, where a pixel is
        /// <paramref name="unitsPerPixel"/> drawing units; 100 where it is not above nought (no view is known).
        /// </summary>
        internal static IReadOnlyList<CadGrip> OfAt(
            DxfEntity entity,
            double unitsPerPixel,
            CadDocument document = null,
            int gripSize = 5
        )
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            double reach = DirectionReach(unitsPerPixel);
            var grips = new List<CadGrip>();

            void Add(CadGripKind kind, double x, double y) =>
                grips.Add(new CadGrip(grips.Count, kind, new GeoPoint2(x, y)));

            // A point of an arc's or a polyline's own plane, put in the world.
            void AddOwn(CadGripKind kind, GeoPoint2 own, bool below) =>
                grips.Add(new CadGrip(grips.Count, kind, Own(own, below)));

            switch (entity)
            {
                case DxfLine line:
                    Add(CadGripKind.End, line.StartPoint.X, line.StartPoint.Y);
                    Add(CadGripKind.End, line.EndPoint.X, line.EndPoint.Y);
                    Add(
                        CadGripKind.Middle,
                        (line.StartPoint.X + line.EndPoint.X) / 2.0,
                        (line.StartPoint.Y + line.EndPoint.Y) / 2.0
                    );
                    break;
                case DxfCircle circle when IsPlan(circle.Normal):
                    Add(CadGripKind.Center, circle.Center.X, circle.Center.Y);
                    Add(CadGripKind.Quadrant, circle.Center.X + circle.Radius, circle.Center.Y);
                    Add(CadGripKind.Quadrant, circle.Center.X, circle.Center.Y + circle.Radius);
                    Add(CadGripKind.Quadrant, circle.Center.X - circle.Radius, circle.Center.Y);
                    Add(CadGripKind.Quadrant, circle.Center.X, circle.Center.Y - circle.Radius);
                    break;
                case DxfArc arc when IsPlan(arc.Normal):
                {
                    bool below = arc.Normal.Z < 0.0;
                    GeoPoint2 c = Own(new GeoPoint2(arc.Center.X, arc.Center.Y), below);
                    double middle = arc.StartAngle + Sweep(arc.StartAngle, arc.EndAngle) / 2.0;
                    AddOwn(
                        CadGripKind.End,
                        new GeoPoint2(
                            c.X + arc.Radius * Math.Cos(arc.StartAngle),
                            c.Y + arc.Radius * Math.Sin(arc.StartAngle)
                        ),
                        below
                    );
                    AddOwn(
                        CadGripKind.End,
                        new GeoPoint2(
                            c.X + arc.Radius * Math.Cos(arc.EndAngle),
                            c.Y + arc.Radius * Math.Sin(arc.EndAngle)
                        ),
                        below
                    );
                    AddOwn(
                        CadGripKind.Middle,
                        new GeoPoint2(c.X + arc.Radius * Math.Cos(middle), c.Y + arc.Radius * Math.Sin(middle)),
                        below
                    );
                    Add(CadGripKind.Center, arc.Center.X, arc.Center.Y);
                    break;
                }

                case DxfPolyline polyline when IsPlan(polyline.Normal):
                    PolylineGrips(
                        grips,
                        polyline.NumberOfVertices,
                        polyline.Closed,
                        polyline.Normal.Z < 0.0,
                        polyline.GetPoint2dAt,
                        polyline.GetBulgeAt
                    );
                    break;
                case DxfPolyline2d heavy when heavy.PolyType == DxfPoly2dType.SimplePoly && IsPlan(heavy.Normal):
                {
                    // A POLYLINE of straight and arc segments has the grips of a light one, as AutoCAD 2021 gives them (probed).
                    List<DxfVertex2d> vertices = heavy.ToList();
                    PolylineGrips(
                        grips,
                        vertices.Count,
                        heavy.Closed,
                        heavy.Normal.Z < 0.0,
                        i => new GeoPoint2(vertices[i].Position.X, vertices[i].Position.Y),
                        i => vertices[i].Bulge
                    );
                    break;
                }

                case DxfPolyline2d fitted when IsPlan(fitted.Normal):
                    // Fitted with a curve or a spline: the vertices of its frame, which the fitting did not make.
                    foreach (DxfVertex2d vertex in FrameOf(fitted))
                    {
                        AddOwn(CadGripKind.Vertex, At(vertex), fitted.Normal.Z < 0.0);
                    }

                    break;
                case DxfPolyline3d poly3d:
                    foreach (DxfPolylineVertex3d vertex in FrameOf(poly3d))
                    {
                        Add(CadGripKind.Vertex, vertex.Position.X, vertex.Position.Y);
                    }

                    break;
                case DxfHelix helix:
                    // Its two ends, the points STRETCH takes it by.
                    foreach (GeoPoint3 point in CadHelix.Ends(helix))
                    {
                        Add(CadGripKind.End, point.X, point.Y);
                    }

                    break;
                case DxfSpline spline:
                    SplineGrips(spline, unitsPerPixel, gripSize, (kind, at, way) =>
                        grips.Add(new CadGrip(grips.Count, kind, at, way))
                    );
                    break;
                case DxfHatch hatch when IsPlan(hatch.Normal):
                {
                    // The grip at the middle of the box its loops fill, as AutoCAD 2021's GetGripPoints gives the hatch its own, then
                    // the grips of its boundary where it follows no objects (see HatchBoundaryGrips).
                    GeoPoint2? centre = HatchCentre(hatch);

                    if (centre.HasValue)
                    {
                        Add(CadGripKind.Center, centre.Value.X, centre.Value.Y);
                        HatchBoundaryGrips(hatch, (kind, at, way) =>
                            grips.Add(new CadGrip(grips.Count, kind, at, way))
                        );
                    }

                    break;
                }

                case DxfDBText text:
                    TextGrips(text, (at, second) =>
                        grips.Add(
                            new CadGrip(
                                grips.Count,
                                CadGripKind.Insertion,
                                at,
                                default(GeoVector2),
                                second ? CadGripRole.TextSecondPoint : CadGripRole.None,
                                -1
                            )
                        )
                    );
                    break;

                case DxfMText mtext:
                    MTextGrips(mtext, (kind, at, way) => grips.Add(new CadGrip(grips.Count, kind, at, way)));
                    break;
                case DxfTolerance tolerance:
                    Add(CadGripKind.Insertion, tolerance.Location.X, tolerance.Location.Y);
                    break;
                case DxfBlockReference insert:
                    // The custom grips of a dynamic block first, the insertion point last, as AutoCAD 2021's GetGripPoints gives
                    // them: a rectangle of an XY parameter at (1 000, 500) gives (1 100, 550), (1 000, 550), (1 100, 500) and
                    // (1 000, 500).
                    foreach (DxfDynamicBlockGrip custom in CadDynamicBlocks.GripsOf(insert))
                    {
                        grips.Add(
                            new CadGrip(
                                grips.Count,
                                CadDynamicBlocks.KindOf(custom),
                                new GeoPoint2(custom.Position.X, custom.Position.Y),
                                custom
                            )
                        );
                    }

                    // AutoCAD 2021 leaves the insertion grip out where a custom grip stands on it: a point parameter at the
                    // block's origin or the base grip of a polar parameter at it gave one grip there, not two (plugin GhDy3a).
                    CadAssocArray assocArray = TryReadAssociativeArrayForGrips(
                        insert,
                        out List<CadArrayItem> assocItems
                    );
                    GeoPoint3 insertion =
                        assocArray != null && assocArray.Kind == CadArrayKind.Polar
                            ? insert.BlockTransform.Transform(assocArray.Origin)
                            : insert.Position;

                    if (
                        !grips.Exists(g =>
                            g.Custom != null && g.Custom.Position.IsEqualTo(insertion, Tolerance.Default)
                        )
                    )
                    {
                        Add(CadGripKind.Insertion, insertion.X, insertion.Y);
                    }

                    // A clipped reference's boundary: the arrow and a grip at each corner, as AutoCAD 2021 gives them.
                    ClipGrips(insert, (kind, at, way) => grips.Add(new CadGrip(grips.Count, kind, at, way)));

                    // Associative array parameter grips (rectangular, polar and path arrays).
                    if (assocArray != null)
                    {
                        AssociativeArrayGrips(insert, assocArray, assocItems, grips);
                    }

                    // Visible, position-unlocked attributes carry their own grips even when GRIPBLOCK = 0.
                    BlockAttributeGrips(insert, grips);
                    break;
                case DxfDimension dimension:
                    DimensionGrips(dimension, (kind, at) => Add(kind, at.X, at.Y));
                    break;
                case DxfTable table when IsPlan(table.Normal):
                    TableGrips(table, (kind, at, way) => grips.Add(new CadGrip(grips.Count, kind, at, way)));
                    break;
                case DxfOle2Frame frame:
                    OleGrips(frame, Add);
                    break;
                case DxfUnknownEntity body when CadSolids.Is(body) || body.DxfName == "REGION":
                {
                    // The points AutoCAD 2021's GetGripPoints gives, seen in plan: any of them drags the whole object.
                    var shown = new List<GeoPoint3>();

                    foreach (GeoPoint3 point in CadSolids.PointsOf(body))
                    {
                        if (
                            !shown.Exists(p =>
                                new GeoPoint2(p.X, p.Y).IsEqualTo(new GeoPoint2(point.X, point.Y), Tolerance.Default)
                            )
                        )
                        {
                            shown.Add(point);
                            Add(CadGripKind.Insertion, point.X, point.Y);
                        }
                    }

                    break;
                }

                case DxfUnknownEntity mline when CadMlineEdit.IsMline(mline) && IsPlan(mline.MlineNormal()):
                    // A grip at each vertex of the line the multiline is drawn on, as AutoCAD 2021's GetGripPoints gives them.
                    foreach (GeoPoint3 vertex in new DxfMlineBuilder(mline).Points)
                    {
                        Add(CadGripKind.Vertex, vertex.X, vertex.Y);
                    }

                    break;
                case DxfEllipse ellipse when IsPlan(ellipse.Normal):
                    EllipseGrips(ellipse, Add);
                    break;
                case DxfDBPoint point:
                    Add(CadGripKind.Insertion, point.Position.X, point.Position.Y);
                    break;
                case DxfXline xline:
                    InfiniteGrips(xline.BasePoint, xline.UnitDir, true, reach, Add);
                    break;
                case DxfRay ray:
                    InfiniteGrips(ray.BasePoint, ray.UnitDir, false, reach, Add);
                    break;
                case DxfSolid solid when IsPlan(solid.Normal):
                    for (short i = 0; i < SolidCorners(solid); i++)
                    {
                        GeoPoint3 corner = solid.GetPointAt(i);
                        Add(CadGripKind.Vertex, corner.X, corner.Y);
                    }

                    break;
                case DxfPolygonMesh _:
                case DxfPolyFaceMesh _:
                    foreach (GeoPoint3 point in MeshPoints(entity))
                    {
                        Add(CadGripKind.Vertex, point.X, point.Y);
                    }

                    break;
                case DxfFace face:
                    for (short i = 0; i < FaceCorners(face); i++)
                    {
                        GeoPoint3 corner = face.GetVertexAt(i);
                        Add(CadGripKind.Vertex, corner.X, corner.Y);
                    }

                    break;
                case DxfLeader leader when IsPlan(leader.Normal):
                    LeaderGrips(CadAnnotativeLeaders.Shown(leader), Add);
                    break;
                case DxfWipeout wipeout
                    when IsPlan(wipeout.PixelToModelTransform.Transform(new GeoVector3(0.0, 0.0, 1.0))):
                    WipeoutGrips(wipeout, Add);
                    break;
                case DxfRasterImage image
                    when IsPlan(image.PixelToModelTransform.Transform(new GeoVector3(0.0, 0.0, 1.0))):
                    RasterImageGrips(image, (kind, at, way) => grips.Add(new CadGrip(grips.Count, kind, at, way)));
                    break;
                case DxfPdfUnderlay underlay when IsPlan(underlay.Normal):
                    PdfUnderlayGrips(document, underlay, (kind, at, way) =>
                        grips.Add(new CadGrip(grips.Count, kind, at, way))
                    );
                    break;
                case DxfMLeader mleader when IsPlan(mleader.Normal):
                    MLeaderGrips(mleader, (kind, at, way) => grips.Add(new CadGrip(grips.Count, kind, at, way)));
                    break;
                case DxfViewport viewport when !(viewport.On && viewport.Number == 1):
                {
                    // The four corners from the lower left round counter-clockwise, then the middle; the viewport of the sheet has none.
                    // One clipped by an entity has the middle alone, as AutoCAD 2021 gives it: its corners are the entity's own grips.
                    GeoPoint3 c = viewport.CenterPoint;

                    if (viewport.NonRectClipEntity != null)
                    {
                        Add(CadGripKind.Center, c.X, c.Y);
                        break;
                    }

                    double w = viewport.Width / 2.0;
                    double h = viewport.Height / 2.0;
                    Add(CadGripKind.Corner, c.X - w, c.Y - h);
                    Add(CadGripKind.Corner, c.X + w, c.Y - h);
                    Add(CadGripKind.Corner, c.X + w, c.Y + h);
                    Add(CadGripKind.Corner, c.X - w, c.Y + h);
                    Add(CadGripKind.Center, c.X, c.Y);
                    break;
                }
            }

            return grips;
        }

        /// <summary>
        /// The grips of a polyline of either kind: a vertex grip on each vertex, then a segment middle grip on each segment, one
        /// less than the vertices, and the closing one where it is closed on more than two.
        /// </summary>
        private static void PolylineGrips(
            List<CadGrip> grips,
            int n,
            bool closed,
            bool below,
            Func<int, GeoPoint2> point,
            Func<int, double> bulge
        )
        {
            for (int i = 0; i < n; i++)
            {
                grips.Add(new CadGrip(grips.Count, CadGripKind.Vertex, Own(point(i), below)));
            }

            int segments = closed && n > 1 ? n : n - 1;

            for (int i = 0; i < segments; i++)
            {
                GeoPoint2 from = point(i);
                GeoPoint2 to = point((i + 1) % n);

                // The way the grip's bar lies: along the chord, which is also the tangent at an arc's middle.
                GeoVector2 chord = to - from;
                double length = chord.Length;
                var along = length > 0.0 ? new GeoVector2(chord.X / length, chord.Y / length) : default;

                grips.Add(
                    new CadGrip(
                        grips.Count,
                        CadGripKind.SegmentMiddle,
                        Own(SegmentMiddle(from, to, bulge(i)), below),
                        below ? new GeoVector2(-along.X, along.Y) : along
                    )
                );
            }
        }

        /// <summary>
        /// Drags a grip of an entity to a point, as AutoCAD's stretch mode does: one undo step through
        /// <see cref="CadDocument.ApplyEdit"/>. An arc dragged by an end or its middle is the arc through the three points then
        /// (the moved one and the two kept); a quadrant makes a circle's radius the distance to the point. A dimension's grip
        /// rewrites its points of definition and its picture is drawn anew: an extension line's origin moved keeps the
        /// dimension line where it is (an aligned one's at the same distance from what it measures); an end of the dimension
        /// line moves the line through the point, words the user placed going with it; the words go where DIMTEDIT puts them,
        /// the dimension line with them where DIMTMOVE is 0; a radius's or a diameter's chord point goes round its circle
        /// towards the point, words the user placed turning with it. A corner of an MTEXT's box takes its two edges to the point,
        /// as AutoCAD 2021's does: the width of the MTEXT is the box's then and its words wrap anew, its defined height the box's
        /// (at least its text height; left as it is in a file before R2007, which holds none), and its location stays at the
        /// point of the box its attachment names: the top right corner of a box 60 wide dragged 5 right and 3 down makes it 65
        /// wide and moves a location at the top left 3 down. A grip of an MTEXT in columns changes the columns as AutoCAD 2021's
        /// MoveGripPointsAt does, the step taken the way the grip points, the location kept (see the kinds from
        /// <see cref="CadGripKind.MTextColumnWidth"/> on): two static columns 120 wide with a gutter of 20 have, dragged 50 out,
        /// columns 130 wide and no gutter by the first column's grip (the total kept), a gutter of 70 by the last column's;
        /// widths and heights stop at the text height, a gutter at nought. A corner of a clip boundary
        /// (<see cref="CadGripKind.ClipVertex"/>) takes the two sides of a rectangle it is on, the opposite corner kept, or a
        /// polygon's vertex alone, the clip kept inside out where it is: the corner (1020, 520) of the rectangle (1020, 520) to
        /// (1080, 570) dragged to (1010, 510) leaves (1010, 510) to (1080, 570); a boundary of no area is refused. A corner of an
        /// OLE frame scales the frame about the corner across from it, as AutoCAD 2021 does: each side by the distance of the
        /// point from that corner over the distance of the grip, the frame staying on its side of the corner however far the
        /// point goes past it, so that no frame turns over; with Lock aspect on, both sides by the larger of the two factors.
        /// The corner (50, 40) of a frame 40 by 20 from (10, 20) dragged to (60, 45) makes it 50 by 25, and dragged to (50, 50),
        /// 60 by 30; a frame of no width or height, or a point on the line of the corner across from it, is refused.
        /// A vertex of a multiline moves as AutoCAD 2021's MoveVertexAt moves it (<see cref="DxfMlineBuilder.MoveVertexAt"/>): a segment that
        /// keeps its way keeps its cuts, one that turns is whole again. A grip of a revision cloud with few grips (see
        /// <see cref="Shown"/>) changes the shape the cloud goes round and draws the cloud again along it,
        /// in place, as AutoCAD 2021's MoveGripPointsAt does: the arcs a tenth longer than the mean chord of the cloud was
        /// (a cloud of 20 arcs 10 long round a rectangle 60 by 40, its top middle grip dragged up by 5, is 19 vertices 11
        /// apart), a cloud too small for two arcs refused.
        /// A grip of an ellipse's axis end sets that axis's length to the distance of the point from the centre, its way and the
        /// other axis kept (an axis stretched past the other takes its place as the major axis): the grip at (200, 0) of the
        /// ellipse about (100, 0) with radii 100 and 50, dragged to (250, 0), makes the major radius 150; the end of an
        /// elliptical arc takes the angle of the point. A grip along an xline or a ray
        /// turns it about its base point to run through the point, refused at the base point. A corner of a 2D solid, a vertex of
        /// a leader and a corner of a wipeout move to the point (a wipeout of a rectangular boundary then has a polygon of four
        /// corners). A vertex of a multileader's line moves, and the landing with the lines' ends, the content and the other
        /// landings following as <see cref="DxfMLeader.SetVertex"/> moves them; the far end of a landing and the words move the
        /// content and the landings by the way the grip goes (<see cref="DxfMoveType.MoveContentAndDoglegPoints"/>).
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handle">The handle of the entity.</param>
        /// <param name="gripIndex">The <see cref="CadGrip.Index"/> of a grip from <see cref="Shown"/> (which may be non-contiguous when GRIPS is 1).</param>
        /// <param name="to">The point it is dragged to, in drawing units.</param>
        /// <returns>What came of it: refused for an entity on a locked layer, a grip it has not, or a shape that cannot be (an
        /// arc through three points in a line, a circle of no radius, a chord point dragged to its centre); failed, the
        /// drawing as it was, for a dimension that would measure nothing.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult Drag(CadDocument document, string handle, int gripIndex, GeoPoint2 to) =>
            DragAt(document, handle, gripIndex, to, 0.0);

        /// <summary>Drags a grip as <see cref="Drag"/> does, reading view-dependent grips (XLINE/RAY) at <paramref name="unitsPerPixel"/>.</summary>
        internal static CadEditResult DragAt(
            CadDocument document,
            string handle,
            int gripIndex,
            GeoPoint2 to,
            double unitsPerPixel
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (!to.IsValid)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-point-is-not-valid"));
            }

            DxfEntity entity = document.FindEntity(handle);

            if (entity == null)
            {
                return CadEditResult.Refuse(CadTexts.Format("error.grips.the-drawing-has-no-entity", handle));
            }

            if (CadLayerEditor.IsLocked(document.Database, entity.Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            IReadOnlyList<CadGrip> grips = ShownAt(document, entity, unitsPerPixel);
            CadGrip grip = FindByIndex(grips, gripIndex);

            if (grip == null)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.grips.the-has-no-grip", CadDocument.KindName(entity), gripIndex)
                );
            }

            if (grip.Tool != null)
            {
                return DragTool(document, handle, new[] { grip }, to - grip.Point);
            }

            if (CadMlineEdit.IsMline(entity))
            {
                return DragMline(document, (DxfUnknownEntity)entity, handle, gripIndex, grip.Point, to);
            }

            if (entity is DxfDimension)
            {
                return DragDimension(document, handle, gripIndex, grip.Point, to);
            }

            if (grip.Custom != null)
            {
                return CadDynamicBlocks.Drag(document, handle, grip, to);
            }

            if (grip.Kind == CadGripKind.ClipFlip)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-arrow-of-a-clip-boundary"));
            }

            if (grip.Kind == CadGripKind.SplineMethod)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-spline-method-grip-switches-between"));
            }

            if (grip.Kind == CadGripKind.ClipVertex && entity is DxfBlockReference clippedInsert)
            {
                return DragClipVertex(
                    document,
                    clippedInsert,
                    handle,
                    "Grip " + gripIndex, // not translated: the name of an edit, read by programs
                    CadCommands.Values(grip.Point.X, grip.Point.Y),
                    CadCommands.Values(to.X, to.Y),
                    gripIndex - grips.First(g => g.Kind == CadGripKind.ClipVertex).Index,
                    to
                );
            }

            if (entity is DxfBlockReference blockRef)
            {
                if (grip.Role == CadGripRole.BlockAttribute || grip.Role == CadGripRole.BlockAttributeSecondPoint)
                {
                    return DragBlockAttribute(
                        document,
                        blockRef,
                        handle,
                        grip,
                        to,
                        "Grip " + gripIndex, // not translated: the name of an edit, read by programs
                        CadCommands.Values(grip.Point.X, grip.Point.Y),
                        CadCommands.Values(to.X, to.Y)
                    );
                }

                if (grip.Role == CadGripRole.BlockSubEntity)
                {
                    GeoVector2 subMoved = to - grip.Point;
                    return Move(
                        document,
                        handle,
                        "Grip " + gripIndex, // not translated: the name of an edit, read by programs
                        new GeoVector3(subMoved.X, subMoved.Y, 0.0),
                        CadCommands.Values(subMoved.X, subMoved.Y)
                    );
                }

                if (grip.Role >= CadGripRole.ArrayColumnCount)
                {
                    return DragArrayGrip(
                        document,
                        blockRef,
                        handle,
                        grip,
                        to,
                        "Grip " + gripIndex, // not translated: the name of an edit, read by programs
                        CadCommands.Values(grip.Point.X, grip.Point.Y),
                        CadCommands.Values(to.X, to.Y)
                    );
                }
            }

            if (entity is DxfTable && grip.Kind != CadGripKind.Insertion)
            {
                if (
                    grip.Kind == CadGripKind.TableBreak
                    || grip.Kind == CadGripKind.TablePiece
                    || grip.Kind == CadGripKind.TablePieceHeight
                )
                {
                    // The piece: how many later pieces have their place grips at or before this one.
                    int piece = grips.Count(g => g.Kind == CadGripKind.TablePiece && g.Index <= grip.Index);
                    return CadTableEditor.DragBreak(document, handle, grip.Kind, piece, to);
                }

                CadTableDrag drag = CadTableDrag.FromGrip(document, handle, gripIndex);

                if (drag == null)
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.grips.the-table-has-no-such-grip"));
                }

                drag.Update(to, false);
                return drag.Commit();
            }

            GeoVector2 moved = to - grip.Point;
            var shift = new GeoVector3(moved.X, moved.Y, 0.0);
            string property = "Grip " + gripIndex; // not translated: the name of an edit, read by programs
            string was = CadCommands.Values(grip.Point.X, grip.Point.Y);
            string went = CadCommands.Values(to.X, to.Y);

            if (CadCommands.RevCloudHasFewGrips(document, entity))
            {
                return DragRevCloud(document, handle, gripIndex, to, property, was, went);
            }

            if (entity is DxfDBText dbText && IsAlignedOrFit(dbText))
            {
                bool isSecond = grip.Role == CadGripRole.TextSecondPoint;
                GeoPoint3 other = isSecond ? dbText.Position : dbText.AlignmentPoint;

                if (!((to - new GeoPoint2(other.X, other.Y)).Length > Tolerance.Default.EqualPoint))
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.grips.aligned-or-fitted-text-needs-two"));
                }

                GeoPoint2 from = grip.Point;
                return Reshape(document, handle, property, was, went, () =>
                    TryApplyTextDrag((DxfDBText)document.FindEntity(handle), isSecond, from, to, out _)
                );
            }

            if (entity is DxfRasterImage raster && !(raster is DxfWipeout))
            {
                return DragRasterImage(document, raster, handle, grip, gripIndex, to, property, was, went);
            }

            if (entity is DxfPdfUnderlay pdfUnderlay)
            {
                return DragPdfUnderlay(document, pdfUnderlay, handle, grip, gripIndex, to, property, was, went);
            }

            if (entity is DxfPolyline3d poly3dEntity)
            {
                return DragPolyline3d(document, poly3dEntity, handle, gripIndex, to, property, was, went);
            }

            if (entity is DxfPolygonMesh || entity is DxfPolyFaceMesh)
            {
                return DragMesh(document, entity, handle, gripIndex, to, property, was, went);
            }

            if (entity is DxfFace faceEntity)
            {
                return DragFace(document, faceEntity, handle, gripIndex, to, property, was, went);
            }

            CadEditResult shaped = DragShape(document, entity, handle, gripIndex, to, property, was, went);

            if (shaped != null)
            {
                return shaped;
            }

            switch (grip.Kind)
            {
                case CadGripKind.Center when entity is DxfViewport viewport:
                {
                    if (viewport.NonRectClipEntity is DxfEntity clip)
                    {
                        if (CadLayerEditor.IsLocked(document.Database, clip.Layer))
                        {
                            return CadEditResult.Refuse(
                                CadTexts.Format("error.grips.the-clip-boundary-is-on-a", clip.Handle)
                            );
                        }

                        var planned = new[]
                        {
                            new CadEditRecord(CadEditRecordKind.Reshaped, handle, property, was, went),
                            new CadEditRecord(CadEditRecordKind.Transformed, clip.Handle, "Position", null, went),
                        };
                        return document.ApplyEdit("GRIP", planned, s =>
                        {
                            var v = (DxfViewport)document.FindEntity(handle);

                            // A clipped viewport follows its boundary: the boundary moves, and the frame is fitted to it again.
                            if (v.NonRectClipEntity is DxfEntity boundary)
                            {
                                boundary.TransformBy(GeoTransform3.Translation(shift));

                                // The frame goes with its boundary and the view's centre stays, as a MOVE leaves it.
                                GeoPoint3 centre = v.CenterPoint;
                                v.FitToClip(new GeoPoint3(centre.X + shift.X, centre.Y + shift.Y, centre.Z));
                            }
                        });
                    }

                    return Reshape(document, handle, property, was, went, () =>
                    {
                        var v = (DxfViewport)document.FindEntity(handle);
                        v.CenterPoint = new GeoPoint3(to.X, to.Y, v.CenterPoint.Z);
                        return true;
                    });
                }
                case CadGripKind.Corner when entity is DxfOle2Frame:
                    return ResizeOle(document, handle, property, was, went, grips, gripIndex, to);
                case CadGripKind.Corner when entity is DxfMText:
                    return ResizeMText(
                        document,
                        (DxfMText)entity,
                        handle,
                        property,
                        was,
                        went,
                        gripIndex - (grips.Count - 4),
                        to
                    );
                case CadGripKind.MTextColumnWidth:
                case CadGripKind.MTextHeight:
                case CadGripKind.MTextSize:
                case CadGripKind.MTextGutter:
                case CadGripKind.MTextColumnHeight:
                    return DragMTextColumns(
                        document,
                        (DxfMText)entity,
                        handle,
                        property,
                        was,
                        went,
                        grips,
                        gripIndex,
                        to
                    );
                case CadGripKind.Corner:
                    return Resize(
                        document,
                        (DxfViewport)entity,
                        handle,
                        property,
                        was,
                        went,
                        grips[(gripIndex + 2) % 4].Point,
                        to
                    );
                case CadGripKind.Center:
                case CadGripKind.Insertion:
                    return Move(document, handle, property, shift, CadCommands.Values(shift.X, shift.Y));
                case CadGripKind.Middle when entity is DxfLine:
                    return Move(document, handle, property, shift, CadCommands.Values(shift.X, shift.Y));
            }

            switch (entity)
            {
                case DxfPolyline2d heavy:
                    return DragPolyline2d(document, heavy, handle, grip, gripIndex, to, property, was, went);
                case DxfHatch hatch:
                    return DragHatchBoundary(document, hatch, handle, gripIndex, grip, to, property, was, went);
                case DxfHelix helix:
                {
                    var one = new[] { gripIndex };
                    var by = new GeoVector3(to.X - grip.Point.X, to.Y - grip.Point.Y, 0.0);

                    if (!CanStretch((DxfHelix)helix.Clone(), one, by))
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.the-helix-cannot-be-stretched-there"));
                    }

                    return Reshape(document, handle, property, was, went, () =>
                        CanStretch((DxfHelix)document.FindEntity(handle), one, by)
                    );
                }
                case DxfSpline spline:
                    if (!SplineStretchAt(spline.Clone(), gripIndex, to))
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.the-spline-cannot-be-stretched-there"));
                    }

                    return Reshape(document, handle, property, was, went, () =>
                        SplineStretchAt(document.FindEntity(handle), gripIndex, to)
                    );
                case DxfLine _:
                    return Reshape(document, handle, property, was, went, () =>
                        document.FindEntity(handle) is DxfLine l && Set(l, gripIndex == 0, to)
                    );
                case DxfCircle circle:
                {
                    double radius = (to - new GeoPoint2(circle.Center.X, circle.Center.Y)).Length;

                    if (!(radius > Tolerance.Default.EqualPoint) || !Guard.IsFinite(radius))
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.a-circle-needs-a-radius-above"));
                    }

                    return Reshape(document, handle, property, was, went, () =>
                    {
                        ((DxfCircle)document.FindEntity(handle)).Radius = radius;
                        return true;
                    });
                }

                case DxfArc arc:
                {
                    // Worked in the arc's own plane, where its angles run counter-clockwise, and put back in the world.
                    bool below = arc.Normal.Z < 0.0;
                    GeoPoint2 p1 = Own(gripIndex == 0 ? to : grips[0].Point, below);
                    GeoPoint2 p2 = Own(gripIndex == 2 ? to : grips[2].Point, below);
                    GeoPoint2 p3 = Own(gripIndex == 1 ? to : grips[1].Point, below);

                    if (
                        !ArcThrough(
                            p1,
                            p2,
                            p3,
                            out GeoPoint2 center,
                            out double radius,
                            out double from,
                            out double till
                        )
                    )
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.the-three-points-of-the-arc"));
                    }

                    return Reshape(document, handle, property, was, went, () =>
                    {
                        var a = (DxfArc)document.FindEntity(handle);
                        GeoPoint2 world = Own(center, below);
                        a.Center = new GeoPoint3(world.X, world.Y, a.Center.Z);
                        a.Radius = radius;
                        a.StartAngle = from;
                        a.EndAngle = till;
                        return true;
                    });
                }

                case DxfPolyline polyline:
                {
                    // Worked in the polyline's own plane, where its vertices and bulges are written.
                    int n = polyline.NumberOfVertices;
                    bool below = polyline.Normal.Z < 0.0;
                    GeoPoint2 own = Own(to, below);
                    GeoVector2 shifted = own - Own(grip.Point, below);

                    if (grip.Kind == CadGripKind.Vertex)
                    {
                        return Reshape(document, handle, property, was, went, () =>
                        {
                            ((DxfPolyline)document.FindEntity(handle)).SetPointAt(gripIndex, own);
                            return true;
                        });
                    }

                    int segment = gripIndex - n;
                    int next = (segment + 1) % n;
                    GeoPoint2 a = polyline.GetPoint2dAt(segment);
                    GeoPoint2 b = polyline.GetPoint2dAt(next);
                    double bulge = polyline.GetBulgeAt(segment);

                    if (Math.Abs(bulge) < 1E-12)
                    {
                        // A straight segment is moved whole, its two vertices with it, as AutoCAD's Stretch moves it.
                        return Reshape(document, handle, property, was, went, () =>
                        {
                            var p = (DxfPolyline)document.FindEntity(handle);
                            p.SetPointAt(segment, a + shifted);
                            p.SetPointAt(next, b + shifted);
                            return true;
                        });
                    }

                    if (!BulgeThrough(a, own, b, out double bent))
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.the-three-points-of-the-arc"));
                    }

                    return Reshape(document, handle, property, was, went, () =>
                    {
                        ((DxfPolyline)document.FindEntity(handle)).SetBulgeAt(segment, bent);
                        return true;
                    });
                }
            }

            return CadEditResult.Refuse(CadTexts.Get("error.grips.the-grip-cannot-be-dragged"));
        }

        /// <summary>
        /// A viewport's frame from a corner kept to a corner dragged, its scale kept and the model standing still on the sheet: the
        /// centre of its view moves by the step of the frame's centre over the scale (<see cref="DxfViewport.FitFrame"/>).
        /// </summary>
        private static CadEditResult Resize(
            CadDocument document,
            DxfViewport viewport,
            string handle,
            string property,
            string was,
            string went,
            GeoPoint2 kept,
            GeoPoint2 to
        )
        {
            double width = Math.Abs(to.X - kept.X);
            double height = Math.Abs(to.Y - kept.Y);
            double least = Tolerance.Default.EqualPoint;

            if (
                !(width > least)
                || !Guard.IsFinite(width)
                || !(height > least)
                || !Guard.IsFinite(height)
                || viewport.Height <= 0.0
            )
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.a-viewport-needs-a-frame-of"));
            }

            return Reshape(document, handle, property, was, went, () =>
            {
                ((DxfViewport)document.FindEntity(handle)).FitFrame(
                    Math.Min(kept.X, to.X),
                    Math.Min(kept.Y, to.Y),
                    Math.Max(kept.X, to.X),
                    Math.Max(kept.Y, to.Y)
                );
                return true;
            });
        }

        // Grips of a tool's GripOverrule, moved by the overrule.
        private static CadEditResult DragTool(
            CadDocument document,
            string handle,
            IReadOnlyList<CadGrip> hot,
            GeoVector2 offset
        )
        {
            GeoPoint2 from = hot[0].Point;
            var record = new CadEditRecord(
                CadEditRecordKind.Reshaped,
                handle,
                "Grip " + hot[0].Index, // not translated: the name of an edit, read by programs
                CadCommands.Values(from.X, from.Y),
                CadCommands.Values(from.X + offset.X, from.Y + offset.Y)
            );
            var by = new GeoVector3(offset.X, offset.Y, 0.0);
            return document.ApplyEdit("GRIP", new[] { record }, s =>
                CadObjectOverrules.Current?.MoveGrips(s, document.FindEntity(handle), hot, by)
            );
        }

        private static CadEditResult Move(
            CadDocument document,
            string handle,
            string property,
            GeoVector3 shift,
            string value
        )
        {
            var record = new CadEditRecord(CadEditRecordKind.Transformed, handle, property, null, value);
            return document.ApplyEdit("GRIP", new[] { record }, s =>
                document.FindEntity(handle).TransformBy(GeoTransform3.Translation(shift))
            );
        }

        private static CadEditResult Reshape(
            CadDocument document,
            string handle,
            string property,
            string was,
            string went,
            Func<bool> write
        )
        {
            var record = new CadEditRecord(CadEditRecordKind.Reshaped, handle, property, was, went);
            return document.ApplyEdit("GRIP", new[] { record }, s => write());
        }

        private static bool Set(DxfLine line, bool start, GeoPoint2 to)
        {
            if (start)
            {
                line.StartPoint = new GeoPoint3(to.X, to.Y, line.StartPoint.Z);
            }
            else
            {
                line.EndPoint = new GeoPoint3(to.X, to.Y, line.EndPoint.Z);
            }

            return true;
        }

        /// <summary>Whether a normal is the plan's, seen from above or, as AutoCAD's MIRROR leaves an arc, from below.</summary>
        private static bool IsPlan(GeoVector3 normal) =>
            Math.Abs(normal.Z) > 1E-12 && Math.Abs(normal.X) < 1E-12 && Math.Abs(normal.Y) < 1E-12;

        /// <summary>
        /// A point of the plan in the own plane of an entity seen from below (normal (0, 0, -1)), whose x runs against the
        /// world's, or back: the same map both ways. A point of an entity seen from above is its own.
        /// </summary>
        private static GeoPoint2 Own(GeoPoint2 point, bool below) => below ? new GeoPoint2(-point.X, point.Y) : point;

        private static bool IsLeftOnBaseline(DxfDBText text) =>
            text.HorizontalMode == DxfTextHorizontalMode.TextLeft && text.VerticalMode == DxfTextVerticalMode.TextBase;

        /// <summary>The counter-clockwise sweep from one angle to another, above nought and at most a whole turn.</summary>
        internal static double Sweep(double from, double to)
        {
            double sweep = to - from;
            sweep -= Math.Floor(sweep / (2.0 * Math.PI)) * 2.0 * Math.PI;
            return sweep <= 0.0 ? 2.0 * Math.PI : sweep;
        }

        /// <summary>The middle of a polyline segment: of the chord, or of the arc its bulge draws.</summary>
        internal static GeoPoint2 SegmentMiddle(GeoPoint2 a, GeoPoint2 b, double bulge)
        {
            var middle = new GeoPoint2((a.X + b.X) / 2.0, (a.Y + b.Y) / 2.0);

            if (Math.Abs(bulge) < 1E-12)
            {
                return middle;
            }

            // The arc's middle stands off the chord's by the sagitta, bulge times half the chord, to the right of a to b for a
            // bulge above nought (an arc counter-clockwise from a to b).
            GeoVector2 chord = b - a;
            double length = chord.Length;

            if (length <= 0.0)
            {
                return middle;
            }

            var right = new GeoVector2(chord.Y / length, -chord.X / length);
            return middle + right * (bulge * length / 2.0);
        }

        /// <summary>The bulge of the arc from a through q to b: the sagitta over half the chord, above nought where q is to the right of a to b.</summary>
        internal static bool BulgeThrough(GeoPoint2 a, GeoPoint2 q, GeoPoint2 b, out double bulge)
        {
            bulge = 0.0;

            if (!CircleThrough(a, q, b, out GeoPoint2 center, out double radius))
            {
                return false;
            }

            GeoVector2 chord = b - a;
            double length = chord.Length;
            var right = new GeoVector2(chord.Y / length, -chord.X / length);
            GeoVector2 toQ = q - a;
            double side = toQ.X * right.X + toQ.Y * right.Y;
            var middle = new GeoPoint2((a.X + b.X) / 2.0, (a.Y + b.Y) / 2.0);

            // The arc's middle is the point of the circle on q's side of the chord, farthest from it.
            GeoVector2 off = middle - center;
            double offRight = off.X * right.X + off.Y * right.Y;
            double sagitta = side > 0.0 ? radius - offRight : radius + offRight;
            bulge = (side > 0.0 ? 1.0 : -1.0) * sagitta / (length / 2.0);
            return true;
        }

        /// <summary>The arc from p1 through p2 to p3, as a centre, a radius and the counter-clockwise angles of its start and end.</summary>
        internal static bool ArcThrough(
            GeoPoint2 p1,
            GeoPoint2 p2,
            GeoPoint2 p3,
            out GeoPoint2 center,
            out double radius,
            out double start,
            out double end
        )
        {
            start = 0.0;
            end = 0.0;

            if (!CircleThrough(p1, p2, p3, out center, out radius))
            {
                return false;
            }

            double cross = (p2.X - p1.X) * (p3.Y - p1.Y) - (p2.Y - p1.Y) * (p3.X - p1.X);
            double a1 = Math.Atan2(p1.Y - center.Y, p1.X - center.X);
            double a3 = Math.Atan2(p3.Y - center.Y, p3.X - center.X);

            // Counter-clockwise from p1 to p3 where p2 lies to the right of the way p1 to p3, as a counter-clockwise arc bulges; else from p3 to p1.
            start = cross > 0.0 ? a1 : a3;
            end = cross > 0.0 ? a3 : a1;
            start = Normalize(start);
            end = Normalize(end);
            return true;
        }

        private static double Normalize(double angle)
        {
            angle -= Math.Floor(angle / (2.0 * Math.PI)) * 2.0 * Math.PI;
            return angle >= 2.0 * Math.PI ? 0.0 : angle;
        }

        /// <summary>The circle through three points; false where they lie in a line or two are one.</summary>
        internal static bool CircleThrough(
            GeoPoint2 a,
            GeoPoint2 b,
            GeoPoint2 c,
            out GeoPoint2 center,
            out double radius
        )
        {
            double bx = b.X - a.X;
            double by = b.Y - a.Y;
            double cx = c.X - a.X;
            double cy = c.Y - a.Y;
            double d = 2.0 * (bx * cy - by * cx);
            double scale = Math.Max((b - a).Length * (c - a).Length, 1E-300);

            if (!(Math.Abs(d) > 1E-12 * scale))
            {
                center = default;
                radius = 0.0;
                return false;
            }

            double b2 = bx * bx + by * by;
            double c2 = cx * cx + cy * cy;
            double ux = (b2 * cy - c2 * by) / d;
            double uy = (c2 * bx - b2 * cx) / d;
            center = new GeoPoint2(a.X + ux, a.Y + uy);
            radius = Math.Sqrt(ux * ux + uy * uy);
            return center.IsValid && radius > 0.0 && !double.IsInfinity(radius);
        }
    }
}
