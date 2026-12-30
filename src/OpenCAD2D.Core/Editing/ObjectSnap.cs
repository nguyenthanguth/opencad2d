using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Plugins;

namespace OpenCAD2D
{
    /// <summary>
    /// The object snaps that may be taken, with AutoCAD's OSMODE values: Endpoint 1, Midpoint 2, Center 4, Node 8, Quadrant 16,
    /// Intersection 32, Insertion 64, Perpendicular 128, Tangent 256, Nearest 512, Geometric Center 1024, Apparent
    /// Intersection 2048, Extension 4096 and Parallel 8192, so that an OSMODE of 4133 reads as Endpoint, Center,
    /// Intersection and Extension.
    /// </summary>
    [Flags]
    public enum CadSnapModes
    {
        /// <summary>None.</summary>
        None = 0,

        /// <summary>The ends of lines, arcs and polyline segments, the corners of polylines and fills, and the base point of a RAY.</summary>
        Endpoint = 1,

        /// <summary>The middle of a line, an arc or a polyline segment, and the root point of an XLINE, as AutoCAD takes it.</summary>
        Midpoint = 2,

        /// <summary>The centre of an arc or a circle.</summary>
        Center = 4,

        /// <summary>A POINT object.</summary>
        Node = 8,

        /// <summary>The points of a circle or an arc at 0, 90, 180 and 270 degrees.</summary>
        Quadrant = 16,

        /// <summary>Where two objects cross.</summary>
        Intersection = 32,

        /// <summary>
        /// The insertion point of a block, a text, an MTEXT or an attribute: taken near the point, or with the cursor anywhere on
        /// the object, as AutoCAD takes the base point of a block from any of its lines.
        /// </summary>
        Insertion = 64,

        /// <summary>
        /// The foot of the perpendicular from the base point to an object: on a line or a straight segment of a polyline run on
        /// past its ends, as AutoCAD gives it; on an arc only where the arc runs.
        /// </summary>
        Perpendicular = 128,

        /// <summary>Where a line from the base point touches a circle or an arc.</summary>
        Tangent = 256,

        /// <summary>The point of an object nearest the cursor.</summary>
        Nearest = 512,

        /// <summary>The centroid of the area a closed polyline holds, taken with the cursor on the polyline or near the centroid.</summary>
        GeometricCenter = 1024,

        /// <summary>
        /// Where two objects would cross if both ran on, lines as endless lines and arcs as whole circles: two under the cursor,
        /// or one clicked first (Extended Apparent Intersection) and one under the cursor after.
        /// </summary>
        ApparentIntersection = 2048,

        /// <summary>A point on the run of a line or an arc beyond an end the cursor rested on.</summary>
        Extension = 4096,

        /// <summary>A point on the line through the base point parallel to a line the cursor rested on.</summary>
        Parallel = 8192,

        /// <summary>
        /// The eight snaps the presenter had first, Endpoint to Nearest; <see cref="Node"/>, <see cref="GeometricCenter"/> and
        /// the snaps after them are not in it, so that a set kept as "every snap but Nearest" takes the same points as before
        /// they came.
        /// </summary>
        All = Endpoint | Midpoint | Center | Quadrant | Intersection | Perpendicular | Tangent | Nearest,
    }

    /// <summary>Which snap gave a point.</summary>
    public enum CadSnapKind
    {
        /// <summary>No snap: the cursor itself.</summary>
        None,

        /// <summary>An endpoint.</summary>
        Endpoint,

        /// <summary>A midpoint.</summary>
        Midpoint,

        /// <summary>A centre.</summary>
        Center,

        /// <summary>A quadrant.</summary>
        Quadrant,

        /// <summary>An intersection.</summary>
        Intersection,

        /// <summary>A perpendicular foot.</summary>
        Perpendicular,

        /// <summary>A tangent point.</summary>
        Tangent,

        /// <summary>The nearest point of an object.</summary>
        Nearest,

        /// <summary>A point of the snap grid.</summary>
        Grid,

        /// <summary>The cursor held level or upright from the base point (ORTHO).</summary>
        Ortho,

        /// <summary>The cursor held on a polar angle from the base point (POLAR).</summary>
        Polar,

        /// <summary>A POINT object (NODe).</summary>
        Node,

        /// <summary>The centroid of a closed polyline (GCEn).</summary>
        GeometricCenter,

        /// <summary>The insertion point of a block, a text or an attribute (INSertion).</summary>
        Insertion,

        /// <summary>A point on the run of a line or an arc beyond an acquired end (EXTension).</summary>
        Extension,

        /// <summary>Where two objects would cross if both ran on (APParent intersection).</summary>
        ApparentIntersection,

        /// <summary>A point on the line through the base point parallel to an acquired line (PARallel).</summary>
        Parallel,

        /// <summary>A point on a tracking line from an acquired point, or where two tracking lines cross (OTRACK).</summary>
        Tracking,

        /// <summary>
        /// The object under the cursor offered as the first of an apparent intersection: a click picks it, as AutoCAD's
        /// Extended Apparent Intersection does, and takes no point (<see cref="ObjectSnap.TakeFirstObject"/>).
        /// </summary>
        ExtendedApparentIntersection,

        /// <summary>A point a plugin's object snap gave; <see cref="CadSnapResult.CustomSnap"/> says which snap.</summary>
        Custom,
    }

    /// <summary>
    /// The isometric plane of an isometric snap, as AutoCAD's SNAPISOPAIR: Left 0 on the 90 and 150 degree axes, Top 1 on the
    /// 30 and 150 degree axes, Right 2 on the 30 and 90 degree axes. Ortho holds the cursor on the two axes of the plane, and
    /// the crosshair and the grid are drawn along them.
    /// </summary>
    public enum CadIsoplane
    {
        /// <summary>The left plane, on the 90 and 150 degree axes.</summary>
        Left = 0,

        /// <summary>The top plane, on the 30 and 150 degree axes.</summary>
        Top = 1,

        /// <summary>The right plane, on the 30 and 90 degree axes.</summary>
        Right = 2,
    }

    /// <summary>The point a snap gave, which snap gave it and, for an object snap, the object.</summary>
    public sealed class CadSnapResult
    {
        private static readonly IReadOnlyList<IReadOnlyList<GeoPoint2>> NoTracks = Array.Empty<
            IReadOnlyList<GeoPoint2>
        >();

        internal CadSnapResult(
            CadSnapKind kind,
            GeoPoint2 point,
            string handle,
            IReadOnlyList<IReadOnlyList<GeoPoint2>> tracks = null,
            object source = null,
            Plugins.CadCustomSnap customSnap = null
        )
        {
            Kind = kind;
            Point = point;
            Handle = handle;
            Tracks = tracks ?? NoTracks;
            Source = source;
            CustomSnap = customSnap;
        }

        /// <summary>Gets which snap gave the point; <see cref="CadSnapKind.None"/> for the cursor itself.</summary>
        public CadSnapKind Kind { get; }

        /// <summary>Gets the point, in drawing units.</summary>
        public GeoPoint2 Point { get; }

        /// <summary>
        /// Gets the handle of the object snapped to, or null for a grid, ortho, polar or no snap; for a snap on a layout through a
        /// viewport, the object of model space the viewport shows, <see cref="Point"/> being where the viewport shows the point.
        /// </summary>
        public string Handle { get; }

        /// <summary>
        /// Gets the dotted paths drawn to the point, each a chain of points in drawing units that ends at the point: from the
        /// acquired end along an extension, from the base point along a parallel, from each acquired point along its tracking
        /// line; none for any other snap. The extension of an arc runs round its circle in steps of 5 degrees at most.
        /// </summary>
        public IReadOnlyList<IReadOnlyList<GeoPoint2>> Tracks { get; }

        /// <summary>Gets the plugin's object snap that gave the point, for <see cref="CadSnapKind.Custom"/>; null for every other kind.</summary>
        public Plugins.CadCustomSnap CustomSnap { get; }

        /// <summary>The object an Extended Apparent Intersection offers, kept for <see cref="ObjectSnap.TakeFirstObject"/>.</summary>
        internal object Source { get; }

        /// <summary>
        /// The handle of the viewport a snap of the paper was taken through, with <see cref="Handle"/> the object of model space
        /// it was taken on and <see cref="ModelPoint"/> the point there, <see cref="Point"/> being the paper's; null for a snap
        /// of the space itself. A dimension tied through it is AutoCAD's trans-spatial association.
        /// </summary>
        internal string ViewportHandle { get; set; }

        /// <summary>The point of model space a snap through a viewport was taken at; of no meaning where <see cref="ViewportHandle"/> is null.</summary>
        internal GeoPoint2 ModelPoint { get; set; }

        /// <summary>Explicit world Z resolved at snap time when two skew entities meet at an apparent intersection.</summary>
        internal double? ExplicitZ { get; set; }

        /// <summary>The handle of the second entity for a two-entity snap (such as Apparent Intersection); null for single-entity snaps.</summary>
        internal string SecondHandle { get; set; }

        /// <summary>
        /// Whether <see cref="SecondHandle"/> was clicked first (running two-click Apparent Intersection) and should be
        /// stored as DXF group 331 in <c>DIMASSOC</c> while <see cref="Handle"/> names the object under the cursor.
        /// </summary>
        internal bool SecondHandleFirst { get; set; }

        /// <summary>Deferred Perpendicular/Tangent target recorded when picked at a prompt with no base point (e.g. LINE's first point).</summary>
        internal CadDeferredSnap DeferredSnap { get; set; }

        /// <summary>Resolved start point computed together with this end point when solving a two-object deferred PER/TAN pair.</summary>
        internal GeoPoint2? DeferredStart { get; set; }

        /// <summary>TAN or PER on an ellipse or a spline where the others defer: the point is measured from the last point.</summary>
        internal bool FromLastPoint { get; set; }

        /// <inheritdoc/>
        public override string ToString() => Kind + " " + Point;
    }

    /// <summary>
    /// A point acquired by resting the cursor on it, as AutoCAD acquires one: a snap point tracking lines run from (OTRACK), the
    /// end of a line or an arc whose run Extension follows, or a line Parallel runs alongside. It is drawn as a small cross, a
    /// line's as the marker of Parallel.
    /// </summary>
    public sealed class CadAcquiredPoint
    {
        internal CadAcquiredPoint(CadSnapKind kind, GeoPoint2 point, string handle)
        {
            Kind = kind;
            Point = point;
            Handle = handle;
        }

        /// <summary>Gets the snap that found it: an endpoint, a midpoint, <see cref="CadSnapKind.Extension"/> for the end of a run, <see cref="CadSnapKind.Parallel"/> for a line.</summary>
        public CadSnapKind Kind { get; }

        /// <summary>Gets the point, in drawing units: on a line acquired for Parallel, the point the cursor rested on.</summary>
        public GeoPoint2 Point { get; }

        /// <summary>Gets the handle of the object it lies on.</summary>
        public string Handle { get; }

        /// <summary>The unit direction a line's end runs on in, outward; null where the point is no end of a line.</summary>
        internal GeoVector2? Along { get; set; }

        /// <summary>The arc whose end the point is; null where it is none.</summary>
        internal DisplayArc2 Arc { get; set; }

        /// <summary>Whether the point is the end of <see cref="Arc"/> at its start angle, the run then going back against the sweep.</summary>
        internal bool AtArcStart { get; set; }

        /// <summary>The unit direction of a line acquired for Parallel; null for a point.</summary>
        internal GeoVector2? Direction { get; set; }

        /// <inheritdoc/>
        public override string ToString() => Kind + " " + Point;
    }

    /// <summary>
    /// Object snaps, ortho, polar and grid snap, as AutoCAD's: given the cursor, the size of the aperture and the point a
    /// rubber band is drawn from, the point a click takes. Snaps are worked out from the display items under the aperture,
    /// through a space's <see cref="PickIndex"/>, so an INSERT's lines and arcs are snapped to where it places them.
    /// </summary>
    /// <remarks>
    /// AutoCAD's order is kept: a snap to a point near the cursor (endpoint, midpoint, centre, node, quadrant, intersection,
    /// apparent intersection, insertion, geometric centre, the crossing of two tracking lines) wins, the nearest of them
    /// first; then a snap the object under the cursor gives wherever its point lies (perpendicular, tangent, the centre of a
    /// circle whose rim is under the cursor, the centroid of a closed polyline under it, the insertion point of a block or a
    /// text under it, the apparent intersection with an object clicked first); then a point on an extension, a parallel or a
    /// tracking line near the cursor; then the object offered as the first of an extended apparent intersection; then
    /// nearest. A POINT is a node, not an endpoint, as in AutoCAD. An XLINE and a RAY are snapped along their whole length,
    /// as lines without end: nearest, perpendicular and their crossings however far from their base points; the base point
    /// of a RAY is an endpoint and the root point of an XLINE a midpoint, as AutoCAD gives them. Where no object snap is
    /// found, the cursor is put on the grid, then held level or upright (ortho) or on a polar angle from the base point.
    /// <para>
    /// Extension, Parallel and object snap tracking work from points acquired by resting the cursor (<see cref="Acquire"/>):
    /// seven at most, the oldest let go first, each let go when the cursor rests on it again, and all of them by
    /// <see cref="ClearAcquired"/>, which the window calls once a point is taken.
    /// </para>
    /// </remarks>
    public sealed partial class ObjectSnap
    {
        // The snaps of the point being worked out: the override, else the modes while snaps are on.
        private CadSnapModes _active;

        // Reused buffer for clip boundary cut parameters in SegmentMeetsClip and ArcSpanMeetsClip.
        private readonly List<double> _clipCuts = new List<double>();

        // Active display list during Gather, used on demand for closed bulge-polyline GCE without DisplayList allocation.
        private DisplayList2 _gatherList;

        // The handle whose closed polyline was last looked for under the cursor, and its centroid if it has one: the items of
        // one object stand together, so a block of many open polylines is looked through once, not once for each of them.
        private string _bulgeHandle;
        private GeoPoint2? _bulgeCentroid;

        private IReadOnlyList<double> _additionalPolarAngles = Array.Empty<double>();

        /// <summary>Makes the snaps of AutoCAD's default: endpoint, midpoint, centre, quadrant and intersection, on.</summary>
        /// <param name="tolerance">The tolerance of the comparisons: whether lines are parallel, whether a point lies on an arc's sweep.</param>
        public ObjectSnap(Tolerance tolerance)
        {
            Tolerance = tolerance;
            Modes =
                CadSnapModes.Endpoint
                | CadSnapModes.Midpoint
                | CadSnapModes.Center
                | CadSnapModes.Quadrant
                | CadSnapModes.Intersection;
            IsOn = true;
            PolarAngle = Math.PI / 2.0;
            GridX = 10.0;
            GridY = 10.0;
        }

        /// <summary>Gets the tolerance of the comparisons.</summary>
        public Tolerance Tolerance { get; }

        /// <summary>Gets or sets the object snaps that may be taken.</summary>
        public CadSnapModes Modes { get; set; }

        /// <summary>Gets or sets whether object snaps are on (OSNAP, F3).</summary>
        public bool IsOn { get; set; }

        /// <summary>
        /// Gets or sets the object snaps of the next point alone, as AutoCAD's override typed at a point prompt (END, MID) or
        /// chosen from the Shift+right-click menu: taken in place of <see cref="Modes"/>, whether <see cref="IsOn"/> is on or
        /// off; <see cref="CadSnapModes.None"/> takes no object snap for that point (NONe). Null, as it is until set, for no
        /// override. The window clears it once the point is taken.
        /// </summary>
        public CadSnapModes? Override { get; set; }

        /// <summary>
        /// Gets or sets whether object snap tracking is on (OTRACK, F11): from each point acquired, lines run level and upright,
        /// or on every polar angle while <see cref="Polar"/> and <see cref="TracksPolarAngles"/> are on, and the cursor is held on one near it or where two cross.
        /// </summary>
        public bool Tracking { get; set; }

        /// <summary>Gets the points acquired, the oldest first; seven at most.</summary>
        public IReadOnlyList<CadAcquiredPoint> Acquired => _acquired;

        /// <summary>Gets or sets whether the cursor is held level or upright from the base point (ORTHO, F8).</summary>
        public bool Ortho { get; set; }

        /// <summary>Whether a temporary override key, Shift as AutoCAD 2021's, is held: <see cref="Ortho"/> counts turned about while it is.</summary>
        internal bool FlipsOrtho { get; set; }

        /// <summary>Gets whether ORTHO holds the cursor now: <see cref="Ortho"/>, turned about while a temporary override key is held.</summary>
        internal bool HoldsOrtho => Ortho ^ FlipsOrtho;

        /// <summary>Gets or sets whether the cursor is held on a polar angle from the base point when it comes near one (POLAR, F10).</summary>
        public bool Polar { get; set; }

        /// <summary>
        /// Gets or sets the direction an angle override typed at the prompt holds the cursor to, in radians counter-clockwise
        /// from the world's X axis, as <see cref="CadCommandSession.AngleOverride"/> gives it; null, as until set, for none.
        /// The cursor is held on the line through the base point at that angle, either side of it, over the grid, ortho and
        /// polar, and an object snap still wins, as AutoCAD 2021's help has it. With 30 degrees from the origin, the cursor at
        /// (100, 0) is held at (75, 43.3).
        /// </summary>
        public double? AngleOverride { get; set; }

        /// <summary>Gets or sets the polar increment in radians; a quarter turn until set.</summary>
        public double PolarAngle { get; set; }

        /// <summary>
        /// Gets or sets whether object snap tracking runs its lines from the points acquired on every polar angle while
        /// <see cref="Polar"/> is on, as AutoCAD's POLARMODE 2 (Track using all polar angle settings): off until set, when they
        /// run level and upright alone, as POLARMODE 0 (Track orthogonally only). With a polar angle of 45 and a point acquired
        /// at (100, 0), the cursor at (130, 30.4) is held on the line at 45 degrees only while it is on.
        /// </summary>
        public bool TracksPolarAngles { get; set; }

        /// <summary>
        /// Gets or sets whether the polar angles are counted from the last segment drawn (<see cref="LastSegment"/>), as
        /// AutoCAD's POLARMODE 1 (Relative to last segment): off until set, when they are counted from the X axis of the UCS
        /// turned by <see cref="SnapAngle"/>, as they are where no segment has been drawn. With a polar angle of 90 and the
        /// last line drawn at 30 degrees, the cursor is held at 30, 120, 210 and 300 degrees from the base point.
        /// </summary>
        public bool PolarFromLastSegment { get; set; }

        /// <summary>
        /// Gets or sets the direction of the last segment drawn, the way a line or the end of an arc ran, which the polar angles
        /// are counted from while <see cref="PolarFromLastSegment"/> is on; null, as until set, for none.
        /// </summary>
        public GeoVector2? LastSegment { get; set; }

        /// <summary>
        /// Gets or sets the additional polar angles, in radians from the X axis of the UCS, as AutoCAD's POLARADDANG while
        /// POLARMODE 4 is set: each held as it is beside the multiples of <see cref="PolarAngle"/>, but not its own multiples,
        /// and counted from the last segment too while <see cref="PolarFromLastSegment"/> is on; none until set. With a polar
        /// angle of 90 and 33 added, the cursor is held at 33 degrees from the base point, but not at 66.
        /// </summary>
        /// <exception cref="ArgumentNullException">Thrown when the value set is null.</exception>
        public IReadOnlyList<double> AdditionalPolarAngles
        {
            get => _additionalPolarAngles;
            set => _additionalPolarAngles = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>
        /// Gets or sets whether a point is acquired for tracking only while Shift is held as the cursor rests on it, as AutoCAD's
        /// POLARMODE 8; off until set, when resting on it is enough. The window's canvas honours it.
        /// </summary>
        public bool AcquiresWithShift { get; set; }

        /// <summary>Gets or sets whether the marker of a snap is drawn at its point, as AutoCAD's AUTOSNAP 1; on until set.</summary>
        public bool ShowsMarker { get; set; } = true;

        /// <summary>Gets or sets whether the name of a snap is shown by the cursor, as AutoCAD's AUTOSNAP 2 (the AutoSnap tooltip); on until set.</summary>
        public bool ShowsSnapTip { get; set; } = true;

        /// <summary>
        /// Gets or sets whether the cursor is drawn locked on a snap's point, the rubber band running to it, as AutoCAD's
        /// AUTOSNAP 4 (the magnet); on until set. Off, the rubber band follows the cursor, and a click still takes the snap.
        /// </summary>
        public bool Magnet { get; set; } = true;

        /// <summary>
        /// Gets or sets whether the tip by the cursor, "Ortho" with the distance and the angle from the base point, is shown while
        /// the cursor is held by ortho, polar or a tracking line, as AutoCAD's AUTOSNAP 32 (the tooltips of polar tracking, object snap tracking and
        /// Ortho mode); on until set.
        /// </summary>
        public bool ShowsTrackingTip { get; set; } = true;

        /// <summary>
        /// Gets or sets whether the cursor is put on the snap grid (SNAP, F9), or, while <see cref="PolarSnap"/> is on, on
        /// steps along the polar angles.
        /// </summary>
        public bool GridSnap { get; set; }

        /// <summary>
        /// Gets or sets whether SNAP steps along the polar angles in place of the grid, as AutoCAD's SNAPTYPE 1 (PolarSnap):
        /// off until set, as SNAPTYPE 0. With SNAP and POLAR on, the cursor held on a polar angle from the base point is put
        /// at a whole number of <see cref="PolarDistance"/> from it, so that with a distance of 25 a cursor 37 along the
        /// level line from (0, 0) is put at (25, 0); off a polar angle, or with POLAR off, the cursor goes free.
        /// </summary>
        public bool PolarSnap { get; set; }

        /// <summary>
        /// Gets or sets the step of <see cref="PolarSnap"/>, as AutoCAD's POLARDIST: nought, as until set, or below steps by
        /// <see cref="GridX"/>, the snap X spacing. It steps along the lines of object snap tracking from the points
        /// acquired too.
        /// </summary>
        public double PolarDistance { get; set; }

        /// <summary>Gets or sets the spacing of the snap grid along X; 10 until set.</summary>
        public double GridX { get; set; }

        /// <summary>Gets or sets the spacing of the snap grid along Y; 10 until set.</summary>
        public double GridY { get; set; }

        /// <summary>Gets or sets the point the snap grid runs through, in the coordinates of <see cref="Ucs"/>, as AutoCAD's SNAPBASE; the origin until set.</summary>
        public GeoPoint2 GridOrigin { get; set; } = GeoPoint2.Origin;

        /// <summary>
        /// Gets or sets the angle the snap grid is turned by about <see cref="GridOrigin"/>, in radians from the X axis of
        /// <see cref="Ucs"/>, as AutoCAD's SNAPANG; nought until set. Ortho holds the cursor along the turned axes and the
        /// polar angles are counted from it, as AutoCAD's are. With a snap of 10 turned by 30 degrees, the cursor at (9, 4)
        /// is put on (8.6603, 5), the point 10 along the turned X axis.
        /// </summary>
        public double SnapAngle { get; set; }

        /// <summary>
        /// Gets or sets the plane of an isometric snap, as AutoCAD's SNAPSTYL 1 with SNAPISOPAIR; null, as until set, for the
        /// rectangular snap of SNAPSTYL 0. The snap points then lie where the 30, 90 and 150 degree lines cross, twice
        /// <see cref="GridY"/> apart along each, as AutoCAD keeps half the vertical spacing in the drawing: SNAP Style
        /// Isometric 5 keeps a spacing of 8.6603 by 2.5, and the points lie 5 apart. Ortho holds the cursor on the two axes of
        /// the plane, whether the snap grid is on or not.
        /// </summary>
        public CadIsoplane? Isoplane { get; set; }

        /// <summary>
        /// Gets or sets the user coordinate system the grid, ortho and polar tracking follow, as AutoCAD's do: the grid runs
        /// along its axes, ortho holds the cursor along them, and polar angles are measured from its X axis. Object snaps give
        /// world points whatever it is. The world until set; null sets the world.
        /// </summary>
        public CadUcs Ucs
        {
            get => _ucs;
            set => _ucs = value ?? CadUcs.World;
        }

        private CadUcs _ucs = CadUcs.World;

        /// <summary>Gets the point a click at the cursor takes.</summary>
        /// <param name="index">The index of the space under the cursor.</param>
        /// <param name="cursor">The cursor, in drawing units.</param>
        /// <param name="aperture">How near a snap point or object must come, in drawing units: the aperture in pixels divided by the view's pixels per unit.</param>
        /// <param name="basePoint">The point the rubber band is drawn from, which perpendicular, tangent, ortho and polar work from; null for none.</param>
        /// <param name="drawnFrom">The point perpendicular and tangent are drawn from where there is no base point, as a dimension's first origin draws them from the last point (<see cref="CadPrompt.SnapFrom"/>); null for none.</param>
        /// <returns>The point and the snap that gave it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the index is null.</exception>
        public CadSnapResult Snap(
            PickIndex index,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint = null,
            GeoPoint2? drawnFrom = null
        )
        {
            if (index == null)
            {
                throw new ArgumentNullException(nameof(index));
            }

            _active = CustomOverride != null ? CadSnapModes.None : Override ?? (IsOn ? Modes : CadSnapModes.None);
            bool trackOnly =
                !_withoutTracking && Tracking && _acquired.Count > 0 && Override == null && CustomOverride == null;

            if ((_active != CadSnapModes.None || ActiveCustomSnaps().Count > 0 || trackOnly) && aperture > 0.0)
            {
                CadSnapResult found = ObjectSnapAt(index, cursor, aperture, basePoint, drawnFrom);

                if (found != null)
                {
                    return found;
                }
            }

            // An angle override holds the cursor on its line through the base point, over the grid, ortho and polar.
            if (AngleOverride.HasValue && basePoint.HasValue)
            {
                var along = new GeoVector2(Math.Cos(AngleOverride.Value), Math.Sin(AngleOverride.Value));
                return new CadSnapResult(
                    CadSnapKind.None,
                    basePoint.Value + along * (cursor - basePoint.Value).DotProduct(along),
                    null
                );
            }

            // The grid, ortho and polar work in the user coordinate system, the point taken back to the world's at the end.
            CadUcs ucs = _ucs;
            GeoPoint2 point = ucs.ToUcs(cursor);
            basePoint = basePoint.HasValue ? ucs.ToUcs(basePoint.Value) : basePoint;
            CadSnapKind kind = CadSnapKind.None;
            bool turned = IsTurned();

            if (GridSnap && !PolarSnap && GridX > 0.0 && GridY > 0.0)
            {
                point =
                    Isoplane.HasValue ? OnIsometricGrid(point)
                    : turned ? OnTurnedGrid(point)
                    : new GeoPoint2(
                        GridOrigin.X
                            + Math.Round((point.X - GridOrigin.X) / GridX, MidpointRounding.AwayFromZero) * GridX,
                        GridOrigin.Y
                            + Math.Round((point.Y - GridOrigin.Y) / GridY, MidpointRounding.AwayFromZero) * GridY
                    );
                kind = CadSnapKind.Grid;
            }

            if (basePoint.HasValue)
            {
                GeoPoint2 from = basePoint.Value;
                double dx = point.X - from.X;
                double dy = point.Y - from.Y;

                if (HoldsOrtho)
                {
                    point = OrthoHeld(from, point);
                    kind = CadSnapKind.Ortho;
                }
                else if (Polar && PolarAngle > 0.0 && !double.IsInfinity(PolarAngle))
                {
                    double length = Math.Sqrt(dx * dx + dy * dy);
                    double angle = Math.Atan2(dy, dx);
                    double turn = RelativeTurn() ?? (turned ? SnapAngle : 0.0);

                    if (
                        length > 0.0
                        && BestPolarRay(
                            angle,
                            length,
                            turn,
                            turned || RelativeTurn().HasValue || AdditionalPolarAngles.Count > 0,
                            out double held,
                            out double along,
                            out double off
                        )
                        && off <= aperture
                    )
                    {
                        // PolarSnap: the distance along the ray taken to a whole number of steps, as AutoCAD's SNAPTYPE 1.
                        double step = PolarDistance > 0.0 ? PolarDistance : GridX;

                        if (GridSnap && PolarSnap && step > 0.0)
                        {
                            along = Math.Round(along / step, MidpointRounding.AwayFromZero) * step;
                        }

                        point = new GeoPoint2(from.X + along * Math.Cos(held), from.Y + along * Math.Sin(held));
                        kind = CadSnapKind.Polar;
                    }
                }
            }

            return new CadSnapResult(kind, ucs.ToWorld(point), null);
        }

        /// <summary>
        /// The angle, in the UCS, the polar angles are counted from while <see cref="PolarFromLastSegment"/> is on: that of the
        /// last segment drawn; null where it is off or no segment has been drawn, when they are counted from
        /// <see cref="SnapAngle"/>.
        /// </summary>
        private double? RelativeTurn()
        {
            if (!PolarFromLastSegment || !LastSegment.HasValue)
            {
                return null;
            }

            GeoVector2 way = _ucs.ToUcs(LastSegment.Value);
            return way.Length > Tolerance.EqualVector ? Math.Atan2(way.Y, way.X) : (double?)null;
        }

        /// <summary>Whether the snap is turned by <see cref="SnapAngle"/>: off a whole turn.</summary>
        private bool IsTurned() => Guard.IsFinite(SnapAngle) && Math.IEEERemainder(SnapAngle, 2.0 * Math.PI) != 0.0;

        /// <summary>A point of the UCS on the snap grid turned by <see cref="SnapAngle"/> about <see cref="GridOrigin"/>: the nearest corner.</summary>
        private GeoPoint2 OnTurnedGrid(GeoPoint2 point)
        {
            double cos = Math.Cos(SnapAngle);
            double sin = Math.Sin(SnapAngle);
            double dx = point.X - GridOrigin.X;
            double dy = point.Y - GridOrigin.Y;
            double u = Math.Round((dx * cos + dy * sin) / GridX, MidpointRounding.AwayFromZero) * GridX;
            double v = Math.Round((dy * cos - dx * sin) / GridY, MidpointRounding.AwayFromZero) * GridY;
            return new GeoPoint2(GridOrigin.X + u * cos - v * sin, GridOrigin.Y + u * sin + v * cos);
        }

        /// <summary>
        /// A point of the UCS on the isometric snap grid: the nearest of the points where the 30, 90 and 150 degree lines,
        /// turned by <see cref="SnapAngle"/> about <see cref="GridOrigin"/>, cross, a side of twice <see cref="GridY"/> apart.
        /// The point lies in a triangle of three of them, so the nearest is a corner of the cell of the 30 and 150 degree
        /// steps it falls in; the first of the four, in the order tried, where two lie as near.
        /// </summary>
        private GeoPoint2 OnIsometricGrid(GeoPoint2 point)
        {
            double side = 2.0 * GridY;
            double half = Math.Sqrt(3.0) / 2.0;
            double cos = Math.Cos(SnapAngle);
            double sin = Math.Sin(SnapAngle);
            double dx = point.X - GridOrigin.X;
            double dy = point.Y - GridOrigin.Y;
            double x = dx * cos + dy * sin;
            double y = dy * cos - dx * sin;

            // The steps along 30 degrees (s) and 150 degrees (t): x = side * cos30 * (s - t), y = side / 2 * (s + t).
            double across = x / (side * half);
            double up = 2.0 * y / side;
            double s0 = Math.Floor((up + across) / 2.0);
            double t0 = Math.Floor((up - across) / 2.0);
            double bestX = 0.0;
            double bestY = 0.0;
            double best = double.PositiveInfinity;

            for (int k = 0; k < 4; k++)
            {
                double s = s0 + (k & 1);
                double t = t0 + (k >> 1);
                double cx = side * half * (s - t);
                double cy = side / 2.0 * (s + t);
                double far = (cx - x) * (cx - x) + (cy - y) * (cy - y);

                if (far < best)
                {
                    best = far;
                    bestX = cx;
                    bestY = cy;
                }
            }

            return new GeoPoint2(GridOrigin.X + bestX * cos - bestY * sin, GridOrigin.Y + bestX * sin + bestY * cos);
        }

        /// <summary>The point ortho holds a point of the UCS at, from a base point of it: on the nearer of the snap's two axes, as <see cref="OnOrthoAxis"/> where the snap is turned or isometric.</summary>
        private GeoPoint2 OrthoHeld(GeoPoint2 from, GeoPoint2 point) =>
            IsTurned() || Isoplane.HasValue ? OnOrthoAxis(from, point)
            : Math.Abs(point.X - from.X) >= Math.Abs(point.Y - from.Y) ? new GeoPoint2(point.X, from.Y)
            : new GeoPoint2(from.X, point.Y);

        /// <summary>
        /// The cursor held by ortho on the axis through the base point nearest its way, the point taken square onto it: the
        /// axes of the snap turned by <see cref="SnapAngle"/>, or of the isometric plane; the first where both lie as near.
        /// </summary>
        private GeoPoint2 OnOrthoAxis(GeoPoint2 from, GeoPoint2 point)
        {
            OrthoAxes(out double first, out double second);
            double dx = point.X - from.X;
            double dy = point.Y - from.Y;
            double ux = Math.Cos(SnapAngle + first);
            double uy = Math.Sin(SnapAngle + first);
            double vx = Math.Cos(SnapAngle + second);
            double vy = Math.Sin(SnapAngle + second);
            double onU = dx * ux + dy * uy;
            double onV = dx * vx + dy * vy;
            return Math.Abs(onU) >= Math.Abs(onV)
                ? new GeoPoint2(from.X + onU * ux, from.Y + onU * uy)
                : new GeoPoint2(from.X + onV * vx, from.Y + onV * vy);
        }

        /// <summary>
        /// The two axes ortho holds the cursor on, in radians from the snap's X axis: across and up for the rectangular snap,
        /// those of the isometric plane for an isometric one (90 and 150 degrees on the left, 30 and 150 on the top, 30 and 90
        /// on the right).
        /// </summary>
        private void OrthoAxes(out double first, out double second)
        {
            switch (Isoplane)
            {
                case CadIsoplane.Left:
                    first = Math.PI / 2.0;
                    second = 5.0 * Math.PI / 6.0;
                    break;
                case CadIsoplane.Top:
                    first = Math.PI / 6.0;
                    second = 5.0 * Math.PI / 6.0;
                    break;
                case CadIsoplane.Right:
                    first = Math.PI / 6.0;
                    second = Math.PI / 2.0;
                    break;
                default:
                    first = 0.0;
                    second = Math.PI / 2.0;
                    break;
            }
        }

        /// <summary>
        /// The polar ray nearest the cursor's angle from the base point, among the multiples of the increment in [0, 2*pi)
        /// counted from <paramref name="turn"/> and the additional angles (<see cref="AdditionalPolarAngles"/>): only rays
        /// ahead of the base point are considered, so non-divisors of 360 degrees never lock to negative multiples.
        /// </summary>
        private bool BestPolarRay(
            double angle,
            double length,
            double turn,
            bool includeAdded,
            out double held,
            out double along,
            out double off
        )
        {
            const double Whole = 2.0 * Math.PI;
            double bestHeld = 0.0;
            double bestAlong = 0.0;
            double bestOff = double.PositiveInfinity;
            bool found = false;

            void Consider(double ray)
            {
                double ahead = length * Math.Cos(angle - ray);
                double aside = Math.Abs(length * Math.Sin(angle - ray));

                if (ahead > 0.0 && aside < bestOff)
                {
                    bestHeld = ray;
                    bestAlong = ahead;
                    bestOff = aside;
                    found = true;
                }
            }

            double offset = (angle - turn) % Whole;

            if (offset < 0.0)
            {
                offset += Whole;
            }

            double count = Math.Max(1.0, Math.Ceiling((Whole - 1E-12) / PolarAngle));
            double k0 = Math.Floor(offset / PolarAngle);

            if (k0 >= 0.0 && k0 < count)
            {
                Consider(turn + k0 * PolarAngle);
            }

            if (k0 + 1.0 < count)
            {
                Consider(turn + (k0 + 1.0) * PolarAngle);
            }

            Consider(turn);

            if (count > 1.0 && !double.IsInfinity(count))
            {
                Consider(turn + (count - 1.0) * PolarAngle);
            }

            if (includeAdded)
            {
                foreach (double added in _additionalPolarAngles)
                {
                    Consider(turn + added);
                }
            }

            held = bestHeld;
            along = bestAlong;
            off = bestOff;
            return found;
        }

        /// <summary>
        /// The directions, in the UCS, of tracking or polar rays: the multiples of the increment counted from a turn, then each
        /// additional angle (<see cref="AdditionalPolarAngles"/>) where they are asked for.
        /// </summary>
        private List<double> Rays(int lines, double increment, double turn, bool added)
        {
            lines = Math.Max(0, lines);
            var rays = new List<double>(lines + (added ? _additionalPolarAngles.Count : 0));

            for (int k = 0; k < lines; k++)
            {
                rays.Add(turn + k * increment);
            }

            if (added)
            {
                foreach (double angle in _additionalPolarAngles)
                {
                    rays.Add(turn + angle);
                }
            }

            return rays;
        }

        /// <summary>
        /// Gets or sets whether an item whose visible geometry meets the aperture box yields its snap points however far from
        /// the cursor they lie, as AutoCAD 2021's <c>(osnap)</c> and CAL's snap functions snap to what enters the APERTURE box.
        /// False for the cursor's running snaps.
        /// </summary>
        internal bool SnapOnHit { get; set; }

        /// <summary>
        /// The layers whose objects the snaps leave out: those frozen in the viewport model space is worked in through, whose
        /// objects it does not show; null for none. Set by the window around a snap and cleared after it.
        /// </summary>
        internal ISet<string> HiddenLayers { get; set; }

        private IReadOnlyList<CadCustomSnap> _customSnaps = Array.Empty<CadCustomSnap>();

        private readonly List<CadCustomSnap> _failed = new List<CadCustomSnap>();

        /// <summary>
        /// Forgets the failures of snaps that are not in <paramref name="loaded"/>, so that nothing here holds a snap, or its
        /// finder, of a plugin unloaded; the window calls it whenever the plugins change.
        /// </summary>
        internal void KeepFailuresOf(ICollection<CadCustomSnap> loaded) =>
            _failed.RemoveAll(snap => loaded == null || !loaded.Contains(snap));

        /// <summary>Gives a snap switched off after its finder threw another try, as ticking it on again does.</summary>
        /// <returns>Whether it had failed.</returns>
        internal bool ForgetFailure(CadCustomSnap snap) => _failed.Remove(snap);

        /// <summary>
        /// The object snaps of plugins that are on, in the order they were loaded, which compete with the built-in snaps by
        /// distance while snaps are on (<see cref="IsOn"/>) and no override is set; none until set; null sets none. Set by the
        /// window.
        /// </summary>
        internal IReadOnlyList<CadCustomSnap> CustomSnaps
        {
            get => _customSnaps;
            set => _customSnaps = value ?? Array.Empty<CadCustomSnap>();
        }

        /// <summary>
        /// The snap of a plugin typed as an override for the next point, taken alone in place of every other snap, whether
        /// <see cref="IsOn"/> is on or off; null for none. Cleared by the window once the point is taken.
        /// </summary>
        internal CadCustomSnap CustomOverride { get; set; }

        /// <summary>Finds an entity by its handle, for the snaps of plugins and 3D Z checks; set by the window with the drawing's. Without it no custom snap is asked.</summary>
        internal Func<string, DxfEntity> EntityOf { get; set; }

        /// <summary>Whether hatch pattern segments are ignored by object snaps (AutoCAD's OSOPTIONS bit 1; true by default).</summary>
        internal bool IgnoreHatchObjects { get; set; } = true;

        /// <summary>
        /// Gets or sets whether INTersection takes the crossing of two objects run on, segments as endless lines and arcs as
        /// whole circles, at the same height, as AutoCAD 2021 takes a typed INT with the second object given after " and".
        /// </summary>
        internal bool ExtendedIntersections { get; set; }

        /// <summary>
        /// Gets or sets whether END takes no end of a dimension's extension line at its origin (OSOPTIONS 4), as AutoCAD 2021
        /// does: a line from 0.0625 above the point dimensioned gives that end no more, its far end, its middle and the
        /// nearest point on it still.
        /// </summary>
        internal bool IgnoreExtensionLines { get; set; }

        /// <summary>The drawing the snaps of plugins are asked about, given to their finders; may be null.</summary>
        internal CadDocument Document { get; set; }

        /// <summary>
        /// Told, with the exception, when the finder of a plugin's snap throws; the snap is then switched off for the life of
        /// this object and its finder is not asked again. The window writes the line on the command line and logs the Warn.
        /// </summary>
        internal Action<CadCustomSnap, Exception> CustomFailed { get; set; }

        // Set while the snaps of a model space seen through a viewport are worked out: the points acquired are the paper's.
        private bool _withoutTracking;

        /// <summary>
        /// The object snap alone the cursor gives, no grid, ortho, polar or tracking: the snap of model space seen through a
        /// viewport of a layout, worked out in model units. The snaps of plugins are asked as they are for the paper: the
        /// override of one alone, else those on while no built-in override is set.
        /// </summary>
        internal CadSnapResult SnapToObjects(
            PickIndex index,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint,
            GeoPoint2? drawnFrom
        )
        {
            _active = CustomOverride != null ? CadSnapModes.None : Override ?? (IsOn ? Modes : CadSnapModes.None);

            if ((_active == CadSnapModes.None && ActiveCustomSnaps().Count == 0) || !(aperture > 0.0))
            {
                return null;
            }

            _withoutTracking = true;

            try
            {
                return ObjectSnapAt(index, cursor, aperture, basePoint, drawnFrom);
            }
            finally
            {
                _withoutTracking = false;
            }
        }

        private CadSnapResult ObjectSnapAt(
            PickIndex index,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint,
            GeoPoint2? drawnFrom
        )
        {
            // The points of the plugins' snaps; none, and no work, where no snap of a plugin is on.
            List<Candidate> custom = CustomCandidates(index, cursor, aperture, basePoint ?? drawnFrom);

            if (_active == CadSnapModes.None)
            {
                var trackedOnly = new List<Candidate>();

                if (!_withoutTracking && Tracking && _acquired.Count > 0 && Override == null && CustomOverride == null)
                {
                    AddTracking(cursor, aperture, basePoint, custom, trackedOnly);
                }

                Candidate only = Best(custom) ?? Best(trackedOnly);
                return only == null ? null : ResultOf(only);
            }

            var found = new Found();
            Gather(index, cursor, aperture, basePoint ?? drawnFrom, found);
            List<Candidate> near = found.Near;

            if (CadObjectOverrules.Current is { } overrules && (Document ?? OverrulesOf) != null && EntityOf != null)
            {
                SnapAsToolsSay(overrules, index, cursor, aperture, basePoint ?? drawnFrom, found);
            }

            if (IgnoreExtensionLines && EntityOf != null)
            {
                DropExtensionLineOrigins(index, near);
                DropExtensionLineOrigins(index, found.OnObject);
            }
            var tracked = new List<Candidate>();
            var offered = new List<Candidate>();

            if (Has(CadSnapModes.ApparentIntersection) || (ExtendedIntersections && Has(CadSnapModes.Intersection)))
            {
                AddApparent(index, found.Curves, cursor, aperture, near, found.OnObject, offered);
            }

            if (!_withoutTracking)
            {
                AddTracking(cursor, aperture, basePoint, near, tracked);
            }

            near.AddRange(custom);
            Candidate best = Best(near)
                ?? Best(found.OnObject)
                ?? Best(tracked)
                ?? Best(offered)
                ?? Best(found.Nearest);
            return best == null ? null : ResultOf(best);
        }

        // The drawing whose overrules are asked, where Document is left null so that no snap of a plugin is taken.
        internal CadDocument OverrulesOf { get; set; }

        // The snaps a tool's OsnapOverrule may answer, each with the kind of point it gives. Intersections, extensions and
        // the geometric centre stay the app's: AutoCAD 2021 asks no overrule for them.
        private static readonly (CadSnapModes Mode, CadSnapKind Kind)[] AskedOfTools =
        {
            (CadSnapModes.Endpoint, CadSnapKind.Endpoint),
            (CadSnapModes.Midpoint, CadSnapKind.Midpoint),
            (CadSnapModes.Center, CadSnapKind.Center),
            (CadSnapModes.Node, CadSnapKind.Node),
            (CadSnapModes.Quadrant, CadSnapKind.Quadrant),
            (CadSnapModes.Insertion, CadSnapKind.Insertion),
            (CadSnapModes.Perpendicular, CadSnapKind.Perpendicular),
            (CadSnapModes.Tangent, CadSnapKind.Tangent),
            (CadSnapModes.Nearest, CadSnapKind.Nearest),
        };

        // For each object under the aperture that an OsnapOverrule takes, the app's points of it are replaced by the
        // overrule's: every point it gives of each snap on, however far from the cursor, as AutoCAD 2021 takes them.
        private void SnapAsToolsSay(
            CadObjectOverrules overrules,
            PickIndex index,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint,
            Found found
        )
        {
            CadDocument document = Document ?? OverrulesOf;
            var box = new DisplayBox(
                cursor.X - aperture,
                cursor.Y - aperture,
                cursor.X + aperture,
                cursor.Y + aperture
            );
            var handles = new SortedSet<string>(StringComparer.Ordinal);

            void Under(PickIndex list)
            {
                foreach (DisplayItem2 item in list.ItemsNear(box))
                {
                    if (
                        item.Handle != null
                        && !item.IsClipFrame
                        && !item.IsHiddenBy(HiddenLayers)
                        && !handles.Contains(item.Handle)
                        && (
                            item is DisplaySegments2 lines
                                ? lines.DistanceWithin(cursor.X, cursor.Y, aperture)
                                : item.DistanceTo(cursor.X, cursor.Y)
                        ) <= aperture
                    )
                    {
                        handles.Add(item.Handle);
                    }
                }
            }

            Under(index);

            // What a DrawableOverrule draws of an object can be snapped on where the object has snaps of a tool's.
            if (CadDrawOverrules.Current != null)
            {
                foreach (CadSpace space in document.Spaces)
                {
                    if (ReferenceEquals(document.GetPickIndex(space), index))
                    {
                        Under(document.GetShownIndex(space));
                        break;
                    }
                }
            }

            foreach (string handle in handles)
            {
                DxfEntity entity = EntityOf(handle);

                if (entity == null || !overrules.TakesSnaps(document, entity))
                {
                    continue;
                }

                bool Replaced(Candidate c) => c.Handle == handle && AskedOfTools.Any(a => a.Kind == c.Kind);
                found.Near.RemoveAll(Replaced);
                found.OnObject.RemoveAll(Replaced);
                found.Nearest.RemoveAll(Replaced);

                foreach ((CadSnapModes mode, CadSnapKind kind) in AskedOfTools)
                {
                    if (!Has(mode))
                    {
                        continue;
                    }

                    IReadOnlyList<GeoPoint3> points = overrules.SnapPoints(
                        document,
                        entity,
                        mode,
                        cursor,
                        basePoint,
                        () => OwnSnaps(index, handle, mode, kind, cursor, basePoint)
                    );

                    foreach (GeoPoint3 point in points)
                    {
                        var at = new GeoPoint2(point.X, point.Y);
                        (kind == CadSnapKind.Nearest ? found.Nearest : found.Near).Add(
                            new Candidate(kind, at, handle, (at - cursor).Length)
                        );
                    }
                }
            }
        }

        // The app's own points of one snap of an entity, wherever on it they are.
        private IReadOnlyList<GeoPoint3> OwnSnaps(
            PickIndex index,
            string handle,
            CadSnapModes mode,
            CadSnapKind kind,
            GeoPoint2 cursor,
            GeoPoint2? basePoint
        )
        {
            var items = new List<DisplayItem2>();

            foreach (int i in index.IndicesOf(handle))
            {
                items.Add(index.List.Items[i]);
            }

            CadSnapModes before = _active;
            _active = mode;

            try
            {
                var own = new Found();
                Gather(index, cursor, 1E15, basePoint, own, items);
                return own
                    .Near.Concat(own.OnObject)
                    .Concat(own.Nearest)
                    .Where(c => c.Kind == kind)
                    .Select(c => new GeoPoint3(c.Point.X, c.Point.Y, 0.0))
                    .Distinct()
                    .ToList();
            }
            finally
            {
                _active = before;
            }
        }

        // Takes out the END candidates at extension line origins; where the nearest end of a dimension is one, all of its ends go,
        // as AutoCAD 2021 gives no other end of the line in its place (nor, typed, an arrowhead's end far off).
        private void DropExtensionLineOrigins(PickIndex index, List<Candidate> candidates)
        {
            var atOrigin = candidates.FindAll(c =>
                c.Kind == CadSnapKind.Endpoint && IsExtensionLineOrigin(index, c.Handle, c.Point)
            );

            foreach (Candidate origin in atOrigin)
            {
                bool nearest = !candidates.Exists(c =>
                    c.Kind == CadSnapKind.Endpoint && c.Handle == origin.Handle && c.Reach < origin.Reach
                );
                candidates.RemoveAll(c =>
                    c == origin || (nearest && c.Kind == CadSnapKind.Endpoint && c.Handle == origin.Handle)
                );
            }
        }

        // Whether a point is the origin end of an extension line of a dimension: the end nearer a definition point of a
        // segment of the dimension that lies on a line through it, the point itself beyond the segment.
        private bool IsExtensionLineOrigin(PickIndex index, string handle, GeoPoint2 point)
        {
            IEnumerable<GeoPoint3> origins;

            switch (handle == null ? null : EntityOf(handle))
            {
                case DxfAlignedDimension aligned:
                    origins = new[] { aligned.XLine1Point, aligned.XLine2Point };
                    break;
                case DxfRotatedDimension rotated:
                    origins = new[] { rotated.XLine1Point, rotated.XLine2Point };
                    break;
                case DxfArcDimension arc:
                    origins = new[] { arc.XLine1Point, arc.XLine2Point };
                    break;
                case DxfPoint3AngularDimension three:
                    origins = new[] { three.XLine1Point, three.XLine2Point };
                    break;
                case DxfLineAngularDimension2 two:
                    origins = new[] { two.XLine1Start, two.XLine1End, two.XLine2Start, two.XLine2End };
                    break;
                default:
                    return false;
            }

            var segments = new List<KeyValuePair<GeoPoint2, GeoPoint2>>();

            foreach (int i in index.IndicesOf(handle))
            {
                if (index.List.Items[i] is DisplayPolyline2 line && line.Count == 2)
                {
                    segments.Add(
                        new KeyValuePair<GeoPoint2, GeoPoint2>(
                            new GeoPoint2(line.Xy[0], line.Xy[1]),
                            new GeoPoint2(line.Xy[2], line.Xy[3])
                        )
                    );
                }
                else if (index.List.Items[i] is DisplaySegments2 many)
                {
                    // Only a segment with an end at the point says anything about it.
                    double near = 10.0 * Tolerance.EqualPoint;
                    many.WalkNear(
                        new DisplayBox(point.X - near, point.Y - near, point.X + near, point.Y + near),
                        (x0, y0, x1, y1) =>
                        {
                            segments.Add(
                                new KeyValuePair<GeoPoint2, GeoPoint2>(new GeoPoint2(x0, y0), new GeoPoint2(x1, y1))
                            );
                            return true;
                        }
                    );
                }
            }

            double slack = 10.0 * Tolerance.EqualPoint;

            foreach (GeoPoint3 origin in origins)
            {
                var from = new GeoPoint2(origin.X, origin.Y);

                foreach (KeyValuePair<GeoPoint2, GeoPoint2> segment in segments)
                {
                    GeoVector2 along = segment.Value - segment.Key;
                    double length = along.Length;

                    if (length <= slack)
                    {
                        continue;
                    }

                    GeoVector2 to = from - segment.Key;
                    double across = Math.Abs(along.X * to.Y - along.Y * to.X) / length;
                    double t = (along.X * to.X + along.Y * to.Y) / length;

                    if (across > slack || (t > slack && t < length - slack))
                    {
                        continue;
                    }

                    GeoPoint2 nearer = t <= slack ? segment.Key : segment.Value;

                    if ((nearer - point).Length <= slack)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static CadSnapResult ResultOf(Candidate best) =>
            new CadSnapResult(best.Kind, best.Point, best.Handle, best.Tracks, best.Source, best.CustomSnap)
            {
                ExplicitZ = best.ExplicitZ,
                SecondHandle = best.SecondHandle,
                SecondHandleFirst = best.SecondHandleFirst,
            };

        /// <summary>
        /// The snaps of the plugins that apply to the next point: the one typed as an override alone; else, while no built-in
        /// override is set and snaps are on, those on in <see cref="CustomSnaps"/>; less any switched off after its finder threw.
        /// </summary>
        private IReadOnlyList<CadCustomSnap> ActiveCustomSnaps()
        {
            IReadOnlyList<CadCustomSnap> snaps =
                CustomOverride != null ? new[] { CustomOverride }
                : Override == null && IsOn ? _customSnaps
                : Array.Empty<CadCustomSnap>();

            if (_failed.Count == 0 || snaps.Count == 0)
            {
                return snaps;
            }

            var working = new List<CadCustomSnap>(snaps.Count);

            foreach (CadCustomSnap snap in snaps)
            {
                if (!_failed.Contains(snap))
                {
                    working.Add(snap);
                }
            }

            return working;
        }

        /// <summary>
        /// The points the plugins' snaps give for the entities under the aperture, each within the aperture of the cursor: the
        /// finder is asked once per entity per snap that applies to its type, snaps in the order given, entities in ordinal
        /// order of their handles, so that the order of the candidates, which breaks a tie, never follows a hash; the entities
        /// inside a block reference under the aperture come after it (<see cref="OffersFor"/>). A finder that throws is
        /// switched off, and <see cref="CustomFailed"/> told.
        /// </summary>
        private List<Candidate> CustomCandidates(
            PickIndex index,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint
        )
        {
            var found = new List<Candidate>();
            IReadOnlyList<CadCustomSnap> snaps = ActiveCustomSnaps();

            if (snaps.Count == 0 || EntityOf == null)
            {
                return found;
            }

            var box = new DisplayBox(
                cursor.X - aperture,
                cursor.Y - aperture,
                cursor.X + aperture,
                cursor.Y + aperture
            );
            var handles = new List<string>();

            foreach (DisplayItem2 item in index.ItemsNear(box))
            {
                if (
                    item.Handle != null
                    && !item.IsClipFrame
                    && !item.IsHiddenBy(HiddenLayers)
                    && (
                        item is DisplaySegments2 lines
                            ? lines.DistanceWithin(cursor.X, cursor.Y, aperture)
                            : item.DistanceTo(cursor.X, cursor.Y)
                    ) <= aperture
                    && !handles.Contains(item.Handle)
                )
                {
                    handles.Add(item.Handle);
                }
            }

            handles.Sort(StringComparer.Ordinal);
            List<SnapOffer> offers = OffersFor(Document?.Database, EntityOf, handles, cursor, aperture, snaps);
            int rank = 0;

            foreach (CadCustomSnap snap in snaps)
            {
                try
                {
                    AskFinder(snap, Document, offers, cursor, aperture, basePoint, (offer, point) =>
                    {
                        double reach = (point - cursor).Length;

                        if (reach <= aperture)
                        {
                            found.Add(
                                new Candidate(CadSnapKind.Custom, point, offer.Top, reach, null, null, snap, rank++)
                            );
                        }
                    });
                }
                catch (Exception exception)
                {
                    _failed.Add(snap);

                    try
                    {
                        CustomFailed?.Invoke(snap, exception);
                    }
                    catch (Exception)
                    {
                        // Telling the window is a courtesy; the snap is off either way.
                    }
                }
            }

            return found;
        }

        /// <summary>
        /// An entity a plugin's snap may be asked about: the entity itself where it lies in the space, or, for one inside a
        /// block, a copy placed where the references draw it.
        /// </summary>
        internal sealed class SnapOffer
        {
            internal SnapOffer(string top, DxfEntity entity, string handle, IReadOnlyList<string> references)
            {
                Top = top;
                Entity = entity;
                Handle = handle;
                References = references;
            }

            /// <summary>Gets the handle of the entity of the space the snap point is reported against: the outermost block reference for an entity in a block.</summary>
            internal string Top { get; }

            /// <summary>Gets the entity, or its placed copy.</summary>
            internal DxfEntity Entity { get; }

            /// <summary>Gets the handle the finder is given: the entity's own.</summary>
            internal string Handle { get; }

            /// <summary>Gets the handles of the references the entity is in, the outermost first; empty for one of the space.</summary>
            internal IReadOnlyList<string> References { get; }
        }

        /// <summary>
        /// The entities the snaps are asked about for the handles of the space under the aperture, in the order of the handles
        /// given: each entity some snap applies to, then, where it is a block reference, the entities inside its block whose
        /// box, put where the references draw it, lies within the aperture of the point, depth first in the order of each
        /// block, as <see cref="CadDocument.FindNestedPick"/> goes down: eight levels, no external reference, no array. The
        /// boxes of the block are tested before any copy is made, so a block of 2 000 lines under the cursor is copied only
        /// where the cursor is near a line.
        /// </summary>
        /// <param name="database">The drawing: an entity inside a block that is not drawn (on a frozen or switched-off layer, layer
        /// 0 being the layer of the reference it is in, or made invisible) is not offered.</param>
        /// <param name="entityOf">Finds the entity of a handle of the space.</param>
        /// <param name="handles">The handles, in ordinal order.</param>
        /// <param name="at">The point, in the world coordinates of the space.</param>
        /// <param name="aperture">The aperture, in drawing units.</param>
        /// <param name="snaps">The snaps that will be asked.</param>
        /// <returns>The offers, in order.</returns>
        internal static List<SnapOffer> OffersFor(
            DxfDatabase database,
            Func<string, DxfEntity> entityOf,
            IReadOnlyList<string> handles,
            GeoPoint2 at,
            double aperture,
            IReadOnlyList<CadCustomSnap> snaps
        )
        {
            var offers = new List<SnapOffer>();
            var none = new string[0];

            foreach (string handle in handles)
            {
                DxfEntity entity = entityOf(handle);

                if (entity == null)
                {
                    continue;
                }

                if (AppliesToAny(snaps, entity))
                {
                    offers.Add(new SnapOffer(handle, entity, handle, none));
                }

                if (entity is DxfBlockReference reference)
                {
                    var references = new List<string> { handle };
                    GoInto(
                        database,
                        reference,
                        reference.BlockTransform,
                        reference.Layer,
                        1,
                        null,
                        references,
                        handle,
                        at,
                        aperture,
                        snaps,
                        offers
                    );
                }
            }

            return offers;
        }

        /// <summary>Adds the offers of the entities inside the block of a reference, going down into the references it holds.</summary>
        private static void GoInto(
            DxfDatabase database,
            DxfBlockReference reference,
            GeoTransform3 placing,
            string carrier,
            int depth,
            CadBlockPath path,
            List<string> references,
            string top,
            GeoPoint2 at,
            double aperture,
            IReadOnlyList<CadCustomSnap> snaps,
            List<SnapOffer> offers
        )
        {
            DxfBlockTableRecord block = reference.BlockTableRecord;

            if (
                depth > 8
                || block == null
                || block.IsFromExternalReference
                || reference is DxfMInsertBlock
                // A block that holds an INSERT of itself, as a damaged file can, is gone into once.
                || !CadBlockPath.TryEnter(path, block, out CadBlockPath within)
            )
            {
                return;
            }

            foreach (DxfEntity inside in block)
            {
                if (
                    inside.IsErased
                    || inside.Handle == null
                    || inside is DxfAttributeDefinition
                    || (database != null ? !CadDocument.IsDrawn(database, inside, carrier) : !inside.Visible)
                )
                {
                    continue;
                }

                var inner = inside as DxfBlockReference;
                bool offered = AppliesToAny(snaps, inside);

                if ((!offered && inner == null) || !Reaches(inside, inner, placing, at, aperture))
                {
                    continue;
                }

                if (offered)
                {
                    DxfEntity copy;

                    try
                    {
                        copy = inside.GetTransformedCopy(placing);
                    }
                    catch (Exception exception)
                        when (exception is ArgumentException
                            || exception is InvalidOperationException
                            || exception is NotSupportedException
                        )
                    {
                        // An entity that cannot be placed is passed over, as the nested pick passes it over.
                        copy = null;
                    }

                    if (copy != null)
                    {
                        offers.Add(new SnapOffer(top, copy, inside.Handle, references.ToArray()));
                    }
                }

                if (inner != null)
                {
                    references.Add(inner.Handle);
                    GoInto(
                        database,
                        inner,
                        placing.Multiply(inner.BlockTransform),
                        CadDocument.LayerInBlock(inner, carrier),
                        depth + 1,
                        within,
                        references,
                        top,
                        at,
                        aperture,
                        snaps,
                        offers
                    );
                    references.RemoveAt(references.Count - 1);
                }
            }
        }

        /// <summary>
        /// Whether an entity of a block, put where the references draw it, may lie within the aperture of a point: its extents
        /// in the block put through the placing and boxed again, which holds the entity wherever the placing turns it, and
        /// costs no copy.
        /// </summary>
        private static bool Reaches(
            DxfEntity entity,
            DxfBlockReference reference,
            GeoTransform3 placing,
            GeoPoint2 at,
            double aperture
        )
        {
            GeoAabb3 box;

            try
            {
                box =
                    reference != null
                        ? reference.GeometryExtentsBestFit(placing)
                        : placing.Transform(CadSolids.ExtentsOf(entity));
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                return false;
            }

            return !box.IsEmpty
                && at.X >= box.Min.X - aperture
                && at.X <= box.Max.X + aperture
                && at.Y >= box.Min.Y - aperture
                && at.Y <= box.Max.Y + aperture;
        }

        private static bool AppliesToAny(IReadOnlyList<CadCustomSnap> snaps, DxfEntity entity)
        {
            foreach (CadCustomSnap snap in snaps)
            {
                if (Applies(snap, entity))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Asks a snap's finder about each offer it applies to, in the order of the offers, and gives each point to
        /// <paramref name="take"/> with the offer that gave it. A finder that throws lets the exception out: the caller decides
        /// what it means (the cursor switches the snap off, a typed point says nothing was found).
        /// </summary>
        internal static void AskFinder(
            CadCustomSnap snap,
            CadDocument document,
            List<SnapOffer> offers,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint,
            Action<SnapOffer, GeoPoint2> take,
            bool isTyped = false
        )
        {
            foreach (SnapOffer offer in offers)
            {
                if (!Applies(snap, offer.Entity))
                {
                    continue;
                }

                IEnumerable<GeoPoint2> points = snap.Finder(
                    new CadSnapRequest(
                        document,
                        offer.Entity,
                        offer.Handle,
                        cursor,
                        aperture,
                        basePoint,
                        offer.References,
                        isTyped
                    )
                );

                if (points == null)
                {
                    continue;
                }

                foreach (GeoPoint2 point in new List<GeoPoint2>(points))
                {
                    take(offer, point);
                }
            }
        }

        /// <summary>Whether a snap applies to an entity: its type is one of the snap's entity types, or a subclass of one; any entity where the snap names none.</summary>
        private static bool Applies(CadCustomSnap snap, DxfEntity entity)
        {
            if (snap.EntityTypes.Count == 0)
            {
                return true;
            }

            foreach (Type type in snap.EntityTypes)
            {
                if (type != null && type.IsInstanceOfType(entity))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The snaps of the items under the aperture: the points near the cursor, those the objects under it give, the nearest points, and the curves under it.</summary>
        private void Gather(
            PickIndex index,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint,
            Found found,
            IReadOnlyList<DisplayItem2> only = null
        )
        {
            _gatherList = index.List;
            _tiltedArcs = index.TiltedArcs;
            _bulgeHandle = null;
            var box = new DisplayBox(
                cursor.X - aperture,
                cursor.Y - aperture,
                cursor.X + aperture,
                cursor.Y + aperture
            );
            IReadOnlyList<DisplayItem2> items = only ?? index.ItemsNear(box);
            List<Candidate> near = found.Near;
            List<Candidate> onObject = found.OnObject;
            List<Candidate> nearest = found.Nearest;
            List<Curve> curves = found.Curves;

            foreach (DisplayItem2 item in items)
            {
                if (item.IsHiddenBy(HiddenLayers))
                {
                    continue;
                }

                // AutoCAD 2021 snaps to no isoline of a solid, but takes the centre of the sphere or the torus one lies on.
                if (item.IsIsoline)
                {
                    if (
                        Has(CadSnapModes.Center)
                        && item.SnapMeta?.GeometricCenter is GeoPoint2 centre
                        && ItemMeetsBox(item, cursor, aperture)
                    )
                    {
                        onObject.Add(
                            new Candidate(CadSnapKind.Center, centre, item.Handle, item.DistanceTo(cursor.X, cursor.Y))
                        );
                    }

                    continue;
                }

                // AutoCAD 2021 never snaps to the XCLIP boundary frame itself (for any XCLIPFRAME), except that INS still
                // finds the block reference's base point from the frame.
                if (!item.IsClipFrame)
                {
                    switch (item)
                    {
                        case DisplayViewport2 viewport when viewport.Clip == null && !viewport.IsFrameHidden:
                            // A viewport that is its frame gives the corners and sides of its rectangle; one clipped is bordered by
                            // the entity that clips it, which is snapped to as any other.
                            AddChain(
                                new[]
                                {
                                    viewport.Bounds.MinX,
                                    viewport.Bounds.MinY,
                                    viewport.Bounds.MaxX,
                                    viewport.Bounds.MinY,
                                    viewport.Bounds.MaxX,
                                    viewport.Bounds.MaxY,
                                    viewport.Bounds.MinX,
                                    viewport.Bounds.MaxY,
                                },
                                4,
                                true,
                                false,
                                item,
                                cursor,
                                aperture,
                                basePoint,
                                near,
                                onObject,
                                nearest,
                                curves,
                                found.Ends
                            );
                            break;
                        case DisplayPolyline2 chain:
                            AddChain(
                                chain.Xy,
                                chain.Count,
                                chain.Closed,
                                chain.IsSampled,
                                item,
                                cursor,
                                aperture,
                                basePoint,
                                near,
                                onObject,
                                nearest,
                                curves,
                                found.Ends
                            );
                            break;
                        case DisplayFill2 fill when !fill.IsHatchFill:
                            foreach (double[] ring in fill.Rings)
                            {
                                AddChain(
                                    ring,
                                    ring.Length / 2,
                                    true,
                                    false,
                                    item,
                                    cursor,
                                    aperture,
                                    basePoint,
                                    near,
                                    onObject,
                                    nearest,
                                    curves,
                                    found.Ends
                                );
                            }

                            break;
                        case DisplaySegments2 segments when !IgnoreHatchObjects:
                            AddHatchSegments(segments, cursor, aperture, basePoint, near, onObject, nearest, curves);
                            break;
                        case DisplayArc2 arc:
                            AddArc(arc, cursor, aperture, basePoint, near, onObject, nearest, curves, found.Ends);
                            break;
                        case DisplayRay2 ray:
                            AddRay(ray, cursor, aperture, basePoint, near, onObject, nearest, curves, found.Ends);
                            break;
                    }
                }

                if (Has(CadSnapModes.Insertion))
                {
                    AddInsertion(index.List, item, cursor, aperture, near, onObject, found.Offered);
                }
            }

            // With XCLIPFRAME 0 the clip frame is kept off Items in _hiddenClipFrames for picking; AutoCAD 2021 still
            // answers INS (and no other snap mode) from that hidden frame.
            if (Has(CadSnapModes.Insertion) && only == null)
            {
                DisplayList2 list = index.List;
                int hiddenFrames = list.HiddenClipFrameCount;

                for (int f = 0; f < hiddenFrames; f++)
                {
                    DisplayPolyline2 frame = list.HiddenClipFrameAt(f);

                    if (
                        string.IsNullOrEmpty(frame.Handle)
                        || (HiddenLayers != null && frame.Layer != null && HiddenLayers.Contains(frame.Layer))
                        || !frame.Bounds.Intersects(box)
                        || (frame.BlockClip != null && !frame.BlockClip.Meets(box))
                    )
                    {
                        continue;
                    }

                    AddInsertion(list, frame, cursor, aperture, near, onObject, found.Offered);
                }
            }

            if (Has(CadSnapModes.Intersection) && only == null)
            {
                AddIntersections(curves, cursor, aperture, near);
            }
        }

        /// <summary>
        /// The insertion points of the block or text an item is drawn for: near the cursor, or wherever they lie with the cursor
        /// on the item, as AutoCAD takes a block's base point from any of its lines. A reference of 47 839 items and 176 points
        /// offers each point once, and again only for an item nearer the cursor than those before it, not 8.4 million times:
        /// the choice is made on the nearest, then the kind, handle and point, which a repeat of a point can never change.
        /// </summary>
        private void AddInsertion(
            DisplayList2 list,
            DisplayItem2 item,
            GeoPoint2 cursor,
            double aperture,
            List<Candidate> near,
            List<Candidate> onObject,
            Dictionary<string, InsertionOffer> offered
        )
        {
            string handle = item.Handle;

            if (handle == null)
            {
                return;
            }

            offered.TryGetValue(handle, out InsertionOffer before);
            IReadOnlyList<GeoPoint2> points = before != null ? before.Points : list.InsertionPointsOf(handle);

            if (points.Count == 0)
            {
                return;
            }

            double reach = item.DistanceTo(cursor.X, cursor.Y);
            bool hit = SnapOnHit ? ItemMeetsBox(item, cursor, aperture) : reach <= aperture;

            // The points near the cursor do not depend on the item unless the snap is on the hit (then on the item's hit and clip).
            bool offerNear = before == null || SnapOnHit;
            bool offerOnObject = hit && (before == null || !(reach >= before.Reach));

            if (before == null)
            {
                offered.Add(handle, new InsertionOffer(points, hit ? reach : double.PositiveInfinity));
            }
            else if (offerOnObject)
            {
                before.Reach = reach;
            }

            if (!offerNear && !offerOnObject)
            {
                return;
            }

            DisplayClipRegion clip = item.BlockClip;

            foreach (GeoPoint2 point in points)
            {
                if (
                    offerNear
                    && (
                        !SnapOnHit
                        || hit
                        || (
                            Math.Abs(point.X - cursor.X) <= aperture
                            && Math.Abs(point.Y - cursor.Y) <= aperture
                            && (clip == null || InClip(clip, point.X, point.Y))
                        )
                    )
                )
                {
                    Near(near, CadSnapKind.Insertion, point, handle, cursor, aperture);
                }

                if (offerOnObject)
                {
                    onObject.Add(new Candidate(CadSnapKind.Insertion, point, handle, reach));
                }
            }
        }

        /// <summary>The insertion points of one handle and the least reach of its items on the cursor, for <see cref="AddInsertion"/>.</summary>
        private sealed class InsertionOffer
        {
            public InsertionOffer(IReadOnlyList<GeoPoint2> points, double reach)
            {
                Points = points;
                Reach = reach;
            }

            public IReadOnlyList<GeoPoint2> Points { get; }

            public double Reach { get; set; }
        }

        private bool Has(CadSnapModes mode) => (_active & mode) != 0;

        // The arcs of a tilted polyline of model space by its handle, of the index gathered from (PickIndex.TiltedArcs).
        private Func<string, int, DisplaySnapArc[]> _tiltedArcs;

        private void AddChain(
            IReadOnlyList<double> xy,
            int count,
            bool closed,
            bool sampled,
            DisplayItem2 item,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint,
            List<Candidate> near,
            List<Candidate> onObject,
            List<Candidate> nearest,
            List<Curve> curves,
            List<End> ends
        )
        {
            if (count == 0)
            {
                return;
            }

            DisplayClipRegion clip = item.BlockClip;

            if (count == 1)
            {
                var pt = new GeoPoint2(xy[0], xy[1]);

                if (
                    (clip != null && !InClip(clip, pt.X, pt.Y))
                    || (SnapOnHit && (Math.Abs(pt.X - cursor.X) > aperture || Math.Abs(pt.Y - cursor.Y) > aperture))
                )
                {
                    return;
                }

                // A chain of one point is a POINT: a node, as in AutoCAD, not an endpoint.
                if (Has(CadSnapModes.Node))
                {
                    Near(near, CadSnapKind.Node, pt, item.Handle, cursor, aperture);
                }

                return;
            }

            // The walls, symbols and words of a feature control frame give no End, Mid, Intersection or Extension: its rows do, as
            // AutoCAD 2021 gives them (a line through a frame meets the sides of its rows, no wall; a wall meets no side).
            bool inside = item.IsFrameInside;
            bool needAnalytical =
                sampled
                && (
                    Has(CadSnapModes.Endpoint)
                    || Has(CadSnapModes.Center)
                    || Has(CadSnapModes.Quadrant)
                    || Has(CadSnapModes.Midpoint)
                    || Has(CadSnapModes.Nearest)
                    || (basePoint.HasValue && (Has(CadSnapModes.Perpendicular) || Has(CadSnapModes.Tangent)))
                );
            DisplaySnapMeta meta = needAnalytical || Has(CadSnapModes.GeometricCenter) ? item.SnapMeta : null;
            DisplaySnapEllipse snapEllipse = needAnalytical ? meta?.Ellipse : null;
            DisplaySnapSpline snapSpline = needAnalytical ? meta?.Spline : null;
            bool hasAnalytical = snapEllipse != null || snapSpline != null;

            // The arcs of a chain that knows them: its other segments are straight, with their ends and middles, and a vertex
            // inside an arc is no end.
            DisplaySnapArc[] arcs = !needAnalytical
                ? null
                : meta?.Arcs
                    ?? (
                        sampled && item is DisplayPolyline2
                            ? _tiltedArcs?.Invoke(item.Handle, closed && count > 2 ? count : count - 1)
                            : null
                    );
            int arcAt = 0;

            if (!SnapOnHit && clip == null && !inside && Has(CadSnapModes.Endpoint))
            {
                for (int i = 0; i < count; i++)
                {
                    if (arcs != null)
                    {
                        while (arcAt < arcs.Length && arcs[arcAt].LastSegment < i)
                        {
                            arcAt++;
                        }

                        if (arcAt < arcs.Length && arcs[arcAt].FirstSegment < i)
                        {
                            continue;
                        }
                    }
                    else if (sampled && (closed || (i > 0 && i < count - 1)))
                    {
                        continue;
                    }

                    Near(
                        near,
                        CadSnapKind.Endpoint,
                        new GeoPoint2(xy[2 * i], xy[2 * i + 1]),
                        item.Handle,
                        cursor,
                        aperture
                    );
                }
            }

            int segments = closed && count > 2 ? count : count - 1;
            bool under = false;
            double bestSegReach = double.MaxValue;
            GeoPoint2 bestSegFoot = default;
            int bestSegIndex = -1;
            arcAt = 0;

            for (int i = 0; i < segments; i++)
            {
                var a = new GeoPoint2(xy[2 * i], xy[2 * i + 1]);
                int j = (i + 1) % count;
                var b = new GeoPoint2(xy[2 * j], xy[2 * j + 1]);

                // Whether the segment is one of the entity's own, not a piece of a curve.
                bool straight = !sampled;

                if (arcs != null)
                {
                    while (arcAt < arcs.Length && arcs[arcAt].LastSegment < i)
                    {
                        arcAt++;
                    }

                    straight = arcAt >= arcs.Length || arcs[arcAt].FirstSegment > i;
                }

                if (!SnapOnHit && clip == null && straight && !inside && Has(CadSnapModes.Midpoint))
                {
                    Near(
                        near,
                        CadSnapKind.Midpoint,
                        new GeoPoint2((a.X + b.X) / 2.0, (a.Y + b.Y) / 2.0),
                        item.Handle,
                        cursor,
                        aperture
                    );
                }

                GeoPoint2 foot = Foot(cursor, a, b, out double tFoot);
                double reach = (foot - cursor).Length;

                if (!SnapOnHit && clip == null && ends != null && !sampled && !inside)
                {
                    AddEnd(ends, a, b, item.Handle, cursor, aperture, reach);
                    AddEnd(ends, b, a, item.Handle, cursor, aperture, reach);
                }

                if (SnapOnHit)
                {
                    if (!LineVisibleInBox(clip, a, b - a, 0.0, 1.0, cursor, aperture))
                    {
                        continue;
                    }
                }
                else
                {
                    if (reach > aperture)
                    {
                        continue;
                    }

                    if (
                        clip != null
                        && !LineVisibleInAperture(clip, a, b - a, false, 0.0, 1.0, cursor, aperture, foot, tFoot)
                    )
                    {
                        continue;
                    }
                }

                // For a clipped block/PDF reference or SnapOnHit (LISP osnap / CAL), a segment whose visible part meets
                // the aperture yields its true endpoints, midpoint and extension ends, matching AutoCAD 2021.
                if ((clip != null || SnapOnHit) && !inside)
                {
                    if (Has(CadSnapModes.Endpoint))
                    {
                        if (straight || (arcs == null && !closed && i == 0))
                        {
                            Near(near, CadSnapKind.Endpoint, a, item.Handle, cursor, aperture);
                        }

                        if (straight || (arcs == null && !closed && j == count - 1))
                        {
                            Near(near, CadSnapKind.Endpoint, b, item.Handle, cursor, aperture);
                        }
                    }

                    if (straight && Has(CadSnapModes.Midpoint))
                    {
                        Near(
                            near,
                            CadSnapKind.Midpoint,
                            new GeoPoint2((a.X + b.X) / 2.0, (a.Y + b.Y) / 2.0),
                            item.Handle,
                            cursor,
                            aperture
                        );
                    }

                    if (ends != null && !sampled)
                    {
                        AddEnd(ends, a, b, item.Handle, cursor, aperture, reach);
                        AddEnd(ends, b, a, item.Handle, cursor, aperture, reach);
                    }
                }

                under = true;

                if (reach < bestSegReach)
                {
                    bestSegReach = reach;
                    bestSegFoot = foot;
                    bestSegIndex = i;
                }

                if (!inside)
                {
                    curves.Add(
                        Curve.Segment(
                            a,
                            b,
                            item.Handle,
                            reach,
                            foot,
                            sampled,
                            item,
                            i,
                            closed && count > 2 ? segments : 0
                        )
                    );
                }

                // Nor Nearest or Perpendicular: AutoCAD 2021 gives them on the sides of a frame's rows alone (probe GHTH2).
                // Nor Nearest or Perpendicular on the dot of a polyline of no length, which it gives END alone; the apex of a
                // solid, a point that is not plotted, has them.
                bool dot = sampled && !item.IsNotPlotted && (b - a).Length <= Tolerance.EqualPoint;

                if (!inside && !hasAnalytical && !dot && Has(CadSnapModes.Nearest))
                {
                    nearest.Add(new Candidate(CadSnapKind.Nearest, foot, item.Handle, reach));
                }

                if (!inside && !hasAnalytical && !dot && basePoint.HasValue && Has(CadSnapModes.Perpendicular))
                {
                    GeoPoint2 perpendicular = Foot(basePoint.Value, a, b, out double t);
                    double slack = Tolerance.EqualPoint / Math.Max((b - a).Length, Tolerance.EqualPoint);

                    // A line or a straight segment of a polyline gives the foot on its line run on past either end, as
                    // AutoCAD 2021 gives it (a parameter of 1.75 from (20, 120) to (100, -20)-(100, 60)); a curve drawn in
                    // pieces and the edge of a fill only between their ends.
                    bool past = t < -slack || t > 1.0 + slack;

                    if (!past || (item is DisplayPolyline2 && !sampled && (b - a).Length > Tolerance.EqualPoint))
                    {
                        onObject.Add(
                            new Candidate(
                                CadSnapKind.Perpendicular,
                                past ? a + (b - a) * t : perpendicular,
                                item.Handle,
                                reach
                            )
                        );
                    }
                }
            }

            if (!inside && arcs != null)
            {
                AddArcsOfChain(arcs, xy, item, under ? bestSegIndex : -1, cursor, aperture, near, onObject);
            }

            GeoPoint2? axisPoint = meta?.CurveCenter;

            // The first point of a circle drawn as an ellipse and the one half way round are across its centre.
            if (!axisPoint.HasValue && item is DisplayPolyline2 oval && oval.IsOval)
            {
                int half = count / 2;
                axisPoint = new GeoPoint2((xy[0] + xy[2 * half]) / 2.0, (xy[1] + xy[2 * half + 1]) / 2.0);
            }

            if (!inside && axisPoint is GeoPoint2 axis && Has(CadSnapModes.Center))
            {
                if ((!SnapOnHit && item.BlockClip == null) || under)
                {
                    Near(near, CadSnapKind.Center, axis, item.Handle, cursor, aperture);
                }

                if (under)
                {
                    onObject.Add(new Candidate(CadSnapKind.Center, axis, item.Handle, (axis - cursor).Length));
                }
            }

            if (!inside && snapEllipse != null)
            {
                AddEllipseSnaps(
                    snapEllipse,
                    item,
                    under,
                    bestSegReach,
                    cursor,
                    aperture,
                    basePoint,
                    near,
                    onObject,
                    nearest
                );
            }
            else if (!inside && snapSpline != null)
            {
                AddSplineSnaps(
                    snapSpline,
                    item,
                    under,
                    bestSegReach,
                    bestSegFoot,
                    bestSegIndex,
                    segments,
                    cursor,
                    aperture,
                    basePoint,
                    near,
                    onObject,
                    nearest
                );
            }

            // The centroid of a closed polyline (straight or with bulge arcs): never on a sampled curve (ellipse/spline).
            if (Has(CadSnapModes.GeometricCenter) && !inside && !sampled && item is DisplayPolyline2)
            {
                GeoPoint2? gce = meta?.GeometricCenter;

                if (!gce.HasValue && closed && count > 2 && Centroid(xy, count, out GeoPoint2 centroid))
                {
                    gce = centroid;
                }
                else if (!gce.HasValue && !closed)
                {
                    if (!string.Equals(_bulgeHandle, item.Handle, StringComparison.Ordinal))
                    {
                        _bulgeHandle = item.Handle;
                        _bulgeCentroid = TryResolveBulgeGeometricCenter(
                            item.Handle,
                            cursor,
                            aperture,
                            out GeoPoint2 bulgeGce
                        )
                            ? bulgeGce
                            : (GeoPoint2?)null;
                    }

                    gce = _bulgeCentroid;
                }

                if (gce.HasValue)
                {
                    if ((clip == null && !SnapOnHit) || under)
                    {
                        Near(near, CadSnapKind.GeometricCenter, gce.Value, item.Handle, cursor, aperture);
                    }

                    if (under)
                    {
                        onObject.Add(
                            new Candidate(
                                CadSnapKind.GeometricCenter,
                                gce.Value,
                                item.Handle,
                                (gce.Value - cursor).Length
                            )
                        );
                    }
                }
            }
        }

        // END, MID, CEN and QUA of the arcs of a chain drawn in pieces: END, MID and CEN of the arc whose piece is under the
        // cursor, as a whole arc gives them, and the quadrants of them all where the chain is under it, as AutoCAD 2021 takes
        // a polyline's.
        private void AddArcsOfChain(
            DisplaySnapArc[] arcs,
            IReadOnlyList<double> xy,
            DisplayItem2 item,
            int segment,
            GeoPoint2 cursor,
            double aperture,
            List<Candidate> near,
            List<Candidate> onObject
        )
        {
            foreach (DisplaySnapArc arc in arcs)
            {
                bool on = segment >= arc.FirstSegment && segment <= arc.LastSegment;
                bool offered = (!SnapOnHit && item.BlockClip == null) || on;

                if (offered && Has(CadSnapModes.Endpoint))
                {
                    int last = arc.LastSegment + 1;
                    var from = new GeoPoint2(xy[2 * arc.FirstSegment], xy[2 * arc.FirstSegment + 1]);
                    var to = new GeoPoint2(xy[2 * last], xy[2 * last + 1]);
                    Near(near, CadSnapKind.Endpoint, from, item.Handle, cursor, aperture);
                    Near(near, CadSnapKind.Endpoint, to, item.Handle, cursor, aperture);
                }

                if (offered && Has(CadSnapModes.Midpoint))
                {
                    Near(near, CadSnapKind.Midpoint, arc.Middle, item.Handle, cursor, aperture);
                }

                if (Has(CadSnapModes.Center))
                {
                    if ((!SnapOnHit && item.BlockClip == null) || on)
                    {
                        Near(near, CadSnapKind.Center, arc.Center, item.Handle, cursor, aperture);
                    }

                    if (on)
                    {
                        onObject.Add(
                            new Candidate(CadSnapKind.Center, arc.Center, item.Handle, (arc.Center - cursor).Length)
                        );
                    }
                }

                if (segment >= 0 && arc.Quadrants != null && Has(CadSnapModes.Quadrant))
                {
                    foreach (GeoPoint2 q in arc.Quadrants)
                    {
                        Near(near, CadSnapKind.Quadrant, q, item.Handle, cursor, aperture);
                    }
                }
            }
        }

        /// <summary>
        /// Computes the analytical area centroid of a single closed bulge polyline (including one nested inside an
        /// <see cref="DxfBlockReference"/>) on demand at GCE snap time; separate lines in a block never pair up.
        /// </summary>
        private bool TryResolveBulgeGeometricCenter(string handle, GeoPoint2 cursor, double aperture, out GeoPoint2 gce)
        {
            gce = default;

            if (EntityOf == null || string.IsNullOrEmpty(handle))
            {
                return false;
            }

            DxfEntity entity = EntityOf(handle);

            if (entity is DxfPolyline || entity is DxfPolyline2d)
            {
                return DisplaySnapMeta.TryEntityBulgeCentroid(entity, out gce);
            }

            if (entity is DxfBlockReference block)
            {
                return CadCommands.TryBlockBulgeCentroid(block, cursor, aperture, out gce);
            }

            return false;
        }

        /// <summary>Snaps to pattern lines of a non-solid HATCH when OSOPTIONS bit 1 is clear (AutoCAD 2021).</summary>
        private void AddHatchSegments(
            DisplaySegments2 segments,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint,
            List<Candidate> near,
            List<Candidate> onObject,
            List<Candidate> nearest,
            List<Curve> curves
        )
        {
            DisplayClipRegion clip = segments.BlockClip;
            double minX = cursor.X - aperture;
            double maxX = cursor.X + aperture;
            double minY = cursor.Y - aperture;
            double maxY = cursor.Y + aperture;

            // The number of a piece says nothing here: only the pieces of a sampled curve are told apart by theirs.
            int i = 0;
            segments.WalkNear(new DisplayBox(minX, minY, maxX, maxY), Add);

            bool Add(double ax, double ay, double bx, double by)
            {
                if (
                    Math.Max(ax, bx) < minX
                    || Math.Min(ax, bx) > maxX
                    || Math.Max(ay, by) < minY
                    || Math.Min(ay, by) > maxY
                )
                {
                    return true;
                }

                var a = new GeoPoint2(ax, ay);
                var b = new GeoPoint2(bx, by);
                GeoPoint2 foot = Foot(cursor, a, b, out double tFoot);
                double reach = (foot - cursor).Length;

                if (SnapOnHit)
                {
                    if (!LineVisibleInBox(clip, a, b - a, 0.0, 1.0, cursor, aperture))
                    {
                        return true;
                    }
                }
                else
                {
                    if (reach > aperture)
                    {
                        return true;
                    }

                    if (
                        clip != null
                        && !LineVisibleInAperture(clip, a, b - a, false, 0.0, 1.0, cursor, aperture, foot, tFoot)
                    )
                    {
                        return true;
                    }
                }

                if (Has(CadSnapModes.Endpoint))
                {
                    Near(near, CadSnapKind.Endpoint, a, segments.Handle, cursor, aperture);
                    Near(near, CadSnapKind.Endpoint, b, segments.Handle, cursor, aperture);
                }

                if (Has(CadSnapModes.Midpoint))
                {
                    Near(
                        near,
                        CadSnapKind.Midpoint,
                        new GeoPoint2(0.5 * (ax + bx), 0.5 * (ay + by)),
                        segments.Handle,
                        cursor,
                        aperture
                    );
                }

                curves.Add(Curve.Segment(a, b, segments.Handle, reach, foot, false, segments, i, 0));

                if (Has(CadSnapModes.Nearest))
                {
                    nearest.Add(new Candidate(CadSnapKind.Nearest, foot, segments.Handle, reach));
                }

                if (basePoint.HasValue && Has(CadSnapModes.Perpendicular))
                {
                    GeoPoint2 perpendicular = Foot(basePoint.Value, a, b, out double t);
                    double slack = Tolerance.EqualPoint / Math.Max((b - a).Length, Tolerance.EqualPoint);
                    bool past = t < -slack || t > 1.0 + slack;

                    if (!past || (b - a).Length > Tolerance.EqualPoint)
                    {
                        onObject.Add(
                            new Candidate(
                                CadSnapKind.Perpendicular,
                                past ? a + (b - a) * t : perpendicular,
                                segments.Handle,
                                reach
                            )
                        );
                    }
                }

                i++;
                return true;
            }
        }

        /// <summary>Analytical CEN, QUA, MID, PER, TAN and NEA snaps for a full ellipse or elliptical arc.</summary>
        private void AddEllipseSnaps(
            DisplaySnapEllipse ellipse,
            DisplayItem2 item,
            bool under,
            double segReach,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint,
            List<Candidate> near,
            List<Candidate> onObject,
            List<Candidate> nearest
        )
        {
            DisplayClipRegion clip = item.BlockClip;

            if (Has(CadSnapModes.Center))
            {
                if ((!SnapOnHit && clip == null) || under)
                {
                    Near(near, CadSnapKind.Center, ellipse.Center, item.Handle, cursor, aperture);
                }

                if (under)
                {
                    onObject.Add(
                        new Candidate(CadSnapKind.Center, ellipse.Center, item.Handle, (ellipse.Center - cursor).Length)
                    );
                }
            }

            if (Has(CadSnapModes.Quadrant) && ((!SnapOnHit && clip == null) || under))
            {
                foreach (GeoPoint2 q in ellipse.Quadrants())
                {
                    Near(near, CadSnapKind.Quadrant, q, item.Handle, cursor, aperture);
                }
            }

            if (!ellipse.IsClosed && Has(CadSnapModes.Midpoint) && ((!SnapOnHit && clip == null) || under))
            {
                Near(near, CadSnapKind.Midpoint, ellipse.Midpoint(), item.Handle, cursor, aperture);
            }

            if (!under)
            {
                return;
            }

            double reach = segReach;

            if (Has(CadSnapModes.Nearest))
            {
                GeoPoint2 closest = ellipse.NearestTo(cursor);
                reach = (closest - cursor).Length;
                nearest.Add(new Candidate(CadSnapKind.Nearest, closest, item.Handle, reach));
            }

            if (!basePoint.HasValue)
            {
                return;
            }

            if (Has(CadSnapModes.Perpendicular))
            {
                foreach (GeoPoint2 foot in ellipse.PerpendicularsFrom(basePoint.Value))
                {
                    onObject.Add(
                        new Candidate(
                            CadSnapKind.Perpendicular,
                            foot,
                            item.Handle,
                            reach + (foot - cursor).Length * 1E-9
                        )
                    );
                }
            }

            if (Has(CadSnapModes.Tangent))
            {
                foreach (GeoPoint2 touch in ellipse.TangentsFrom(basePoint.Value))
                {
                    onObject.Add(
                        new Candidate(CadSnapKind.Tangent, touch, item.Handle, reach + (touch - cursor).Length * 1E-9)
                    );
                }
            }
        }

        /// <summary>MID, PER, TAN and NEA snaps for a spline curve; root searches run only for active modes.</summary>
        private void AddSplineSnaps(
            DisplaySnapSpline spline,
            DisplayItem2 item,
            bool under,
            double segReach,
            GeoPoint2 segFoot,
            int segIndex,
            int segments,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint,
            List<Candidate> near,
            List<Candidate> onObject,
            List<Candidate> nearest
        )
        {
            DisplayClipRegion clip = item.BlockClip;

            if (!spline.IsClosed && Has(CadSnapModes.Midpoint) && ((!SnapOnHit && clip == null) || under))
            {
                Near(near, CadSnapKind.Midpoint, spline.Midpoint(), item.Handle, cursor, aperture);
            }

            if (!under)
            {
                return;
            }

            double reach = segReach;

            if (Has(CadSnapModes.Nearest))
            {
                GeoPoint2 closest;

                if (segIndex >= 0 && segments > 0)
                {
                    double t0 = Math.Max(0.0, (segIndex - 1.0) / segments);
                    double t1 = Math.Min(1.0, (segIndex + 2.0) / segments);
                    closest = spline.NearestNearSegment(cursor, t0, t1, segFoot, segReach);
                }
                else
                {
                    closest = spline.NearestTo(cursor);
                }

                reach = (closest - cursor).Length;
                nearest.Add(new Candidate(CadSnapKind.Nearest, closest, item.Handle, reach));
            }

            if (!basePoint.HasValue)
            {
                return;
            }

            if (Has(CadSnapModes.Perpendicular))
            {
                foreach (GeoPoint2 foot in spline.PerpendicularsFrom(basePoint.Value))
                {
                    onObject.Add(
                        new Candidate(
                            CadSnapKind.Perpendicular,
                            foot,
                            item.Handle,
                            reach + (foot - cursor).Length * 1E-9
                        )
                    );
                }
            }

            if (Has(CadSnapModes.Tangent))
            {
                foreach (GeoPoint2 touch in spline.TangentsFrom(basePoint.Value))
                {
                    onObject.Add(
                        new Candidate(CadSnapKind.Tangent, touch, item.Handle, reach + (touch - cursor).Length * 1E-9)
                    );
                }
            }
        }

        /// <summary>The centroid of the area a ring holds, worked out from its first point; false where the ring holds no area.</summary>
        private bool Centroid(IReadOnlyList<double> xy, int count, out GeoPoint2 centroid)
        {
            double x0 = xy[0];
            double y0 = xy[1];
            double twice = 0.0;
            double cx = 0.0;
            double cy = 0.0;
            double perimeter = 0.0;

            for (int i = 0; i < count; i++)
            {
                int j = (i + 1) % count;
                double ax = xy[2 * i] - x0;
                double ay = xy[2 * i + 1] - y0;
                double bx = xy[2 * j] - x0;
                double by = xy[2 * j + 1] - y0;
                double cross = ax * by - bx * ay;
                twice += cross;
                cx += (ax + bx) * cross;
                cy += (ay + by) * cross;
                perimeter += Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
            }

            // A ring whose area is no more than a strip of the point tolerance along its outline holds none: a sliver has no centroid.
            if (Math.Abs(twice) / 2.0 <= Tolerance.EqualPoint * perimeter)
            {
                centroid = default;
                return false;
            }

            centroid = new GeoPoint2(x0 + cx / (3.0 * twice), y0 + cy / (3.0 * twice));
            return true;
        }

        private void AddArc(
            DisplayArc2 arc,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint,
            List<Candidate> near,
            List<Candidate> onObject,
            List<Candidate> nearest,
            List<Curve> curves,
            List<End> ends
        )
        {
            var center = new GeoPoint2(arc.Cx, arc.Cy);
            double reach = arc.DistanceTo(cursor.X, cursor.Y);
            DisplayClipRegion clip = arc.BlockClip;

            if (SnapOnHit)
            {
                if (!ArcVisibleInBox(clip, arc, cursor, aperture, reach))
                {
                    return;
                }
            }
            else if (clip != null && (reach > aperture || !ArcVisibleInAperture(clip, arc, cursor, aperture)))
            {
                return;
            }

            if (!arc.IsCircle)
            {
                arc.PointAt(arc.Start, out double sx, out double sy);
                arc.PointAt(arc.Start + arc.Sweep, out double ex, out double ey);
                arc.PointAt(arc.Start + arc.Sweep / 2.0, out double mx, out double my);

                if (ends != null)
                {
                    AddEnd(ends, arc, true, new GeoPoint2(sx, sy), cursor, aperture, reach);
                    AddEnd(ends, arc, false, new GeoPoint2(ex, ey), cursor, aperture, reach);
                }

                if (Has(CadSnapModes.Endpoint))
                {
                    Near(near, CadSnapKind.Endpoint, new GeoPoint2(sx, sy), arc.Handle, cursor, aperture);
                    Near(near, CadSnapKind.Endpoint, new GeoPoint2(ex, ey), arc.Handle, cursor, aperture);
                }

                if (Has(CadSnapModes.Midpoint))
                {
                    Near(near, CadSnapKind.Midpoint, new GeoPoint2(mx, my), arc.Handle, cursor, aperture);
                }
            }

            if (Has(CadSnapModes.Center))
            {
                Near(near, CadSnapKind.Center, center, arc.Handle, cursor, aperture);

                if (reach <= aperture)
                {
                    onObject.Add(new Candidate(CadSnapKind.Center, center, arc.Handle, reach));
                }
            }

            if (Has(CadSnapModes.GeometricCenter) && !arc.IsCircle)
            {
                GeoPoint2? maybeGce = arc.SnapMeta?.GeometricCenter;

                if (
                    !maybeGce.HasValue
                    && TryResolveBulgeGeometricCenter(arc.Handle, cursor, aperture, out GeoPoint2 resolvedGce)
                )
                {
                    maybeGce = resolvedGce;
                }

                if (maybeGce is GeoPoint2 arcGce)
                {
                    bool onArc = SnapOnHit || reach <= aperture;

                    if ((!SnapOnHit && clip == null) || onArc)
                    {
                        Near(near, CadSnapKind.GeometricCenter, arcGce, arc.Handle, cursor, aperture);
                    }

                    if (onArc)
                    {
                        onObject.Add(
                            new Candidate(CadSnapKind.GeometricCenter, arcGce, arc.Handle, (arcGce - cursor).Length)
                        );
                    }
                }
            }

            // A circle or an arc of a reference not uniformly scaled has no QUA, NEA, PER nor TAN.
            bool bare = arc is DisplayTurnedArc2 scaled && double.IsPositiveInfinity(scaled.QuadrantAngle);

            if (!bare && Has(CadSnapModes.Quadrant))
            {
                double ucsTurn = _ucs != null ? _ucs.Angle : 0.0;

                // A turned reference's circle has its own quadrants, and a mirrored one takes the UCS's angle mirrored.
                if (arc is DisplayTurnedArc2 turned)
                {
                    ucsTurn = double.IsNaN(turned.QuadrantAngle) ? -ucsTurn : turned.QuadrantAngle;
                }

                for (int q = 0; q < 4; q++)
                {
                    double angle = ucsTurn + q * Math.PI / 2.0;
                    arc.PointAt(angle, out double qx, out double qy);

                    if (Covers(arc, angle))
                    {
                        Near(near, CadSnapKind.Quadrant, new GeoPoint2(qx, qy), arc.Handle, cursor, aperture);
                    }
                }
            }

            if (!SnapOnHit && reach > aperture)
            {
                return;
            }

            curves.Add(Curve.Arc(arc, reach));

            if (!bare && Has(CadSnapModes.Nearest))
            {
                nearest.Add(new Candidate(CadSnapKind.Nearest, NearestOnArc(arc, cursor), arc.Handle, reach));
            }

            if (bare || !basePoint.HasValue)
            {
                return;
            }

            GeoVector2 fromCenter = basePoint.Value - center;
            double d = fromCenter.Length;

            if (Has(CadSnapModes.Perpendicular))
            {
                // From the centre every radius is square: AutoCAD 2021 takes the point at 0 or at 180 degrees.
                double angle = d > Tolerance.EqualPoint ? Math.Atan2(fromCenter.Y, fromCenter.X) : 0.0;
                double taken = double.MaxValue;

                // Both points where the line through the centre meets the rim are perpendicular to it; the one nearer the
                // cursor is taken, and of two as near, as AutoCAD 2021 takes it, the one towards the point drawn from.
                foreach (double a in new[] { angle, angle + Math.PI })
                {
                    if (Covers(arc, a))
                    {
                        arc.PointAt(a, out double px, out double py);
                        var foot = new GeoPoint2(px, py);
                        double away = (foot - cursor).Length;

                        if (away >= taken - Tolerance.EqualPoint)
                        {
                            continue;
                        }

                        taken = away;
                        onObject.Add(new Candidate(CadSnapKind.Perpendicular, foot, arc.Handle, reach + away * 1E-9));
                    }
                }
            }

            if (Has(CadSnapModes.Tangent) && d > arc.Radius + Tolerance.EqualPoint)
            {
                double angle = Math.Atan2(fromCenter.Y, fromCenter.X);
                double spread = Math.Acos(arc.Radius / d);

                foreach (double a in new[] { angle + spread, angle - spread })
                {
                    if (Covers(arc, a))
                    {
                        arc.PointAt(a, out double tx, out double ty);
                        var touch = new GeoPoint2(tx, ty);
                        onObject.Add(
                            new Candidate(
                                CadSnapKind.Tangent,
                                touch,
                                arc.Handle,
                                reach + (touch - cursor).Length * 1E-9
                            )
                        );
                    }
                }
            }
        }

        private GeoPoint2 NearestOnArc(DisplayArc2 arc, GeoPoint2 cursor) => NearestOnArc(arc, cursor, Tolerance);

        private static GeoPoint2 NearestOnArc(DisplayArc2 arc, GeoPoint2 cursor, Tolerance tolerance)
        {
            double angle = Math.Atan2(cursor.Y - arc.Cy, cursor.X - arc.Cx);
            arc.PointAt(angle, out double nx, out double ny);

            if (ArcCoversPoint(arc, nx, ny, tolerance))
            {
                return new GeoPoint2(nx, ny);
            }

            arc.PointAt(arc.Start, out double sx, out double sy);
            arc.PointAt(arc.Start + arc.Sweep, out double ex, out double ey);
            var s = new GeoPoint2(sx, sy);
            var e = new GeoPoint2(ex, ey);
            return (s - cursor).Length <= (e - cursor).Length ? s : e;
        }

        /// <summary>
        /// An XLINE or a RAY, as AutoCAD snaps to them: the base point of a ray is an endpoint, whose run Extension follows back
        /// behind it, and the root point of an xline a midpoint; along them, nearest, perpendicular and the crossings with what
        /// else lies under the cursor, however far from the base point. A ray along +X from (100, 0) gives the perpendicular
        /// from (500, 80) at (500, 0), and none from (0, 80), whose foot lies behind it.
        /// </summary>
        private void AddRay(
            DisplayRay2 ray,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint,
            List<Candidate> near,
            List<Candidate> onObject,
            List<Candidate> nearest,
            List<Curve> curves,
            List<End> ends
        )
        {
            var origin = new GeoPoint2(ray.X, ray.Y);
            var way = new GeoVector2(ray.Dx, ray.Dy);
            double least = ray.IsBothWays ? double.NegativeInfinity : 0.0;
            GeoPoint2 foot = Foot(cursor, origin, way, least, out double tLine);
            double reach = (foot - cursor).Length;

            if (SnapOnHit)
            {
                if (!LineVisibleInBox(ray.BlockClip, origin, way, least, double.PositiveInfinity, cursor, aperture))
                {
                    return;
                }
            }
            else if (
                ray.BlockClip != null
                && (
                    reach > aperture
                    || !LineVisibleInAperture(
                        ray.BlockClip,
                        origin,
                        way,
                        true,
                        least,
                        double.PositiveInfinity,
                        cursor,
                        aperture,
                        foot,
                        tLine
                    )
                )
            )
            {
                return;
            }

            if (ray.IsBothWays)
            {
                if (Has(CadSnapModes.Midpoint))
                {
                    Near(near, CadSnapKind.Midpoint, origin, ray.Handle, cursor, aperture);
                }
            }
            else
            {
                if (Has(CadSnapModes.Endpoint))
                {
                    Near(near, CadSnapKind.Endpoint, origin, ray.Handle, cursor, aperture);
                }

                double toBase = (origin - cursor).Length;

                if (ends != null && toBase <= aperture)
                {
                    ends.Add(
                        new End
                        {
                            Point = origin,
                            Handle = ray.Handle,
                            Reach = toBase,
                            OnIt = reach,
                            Along = -way,
                        }
                    );
                }
            }

            if (!SnapOnHit && reach > aperture)
            {
                return;
            }

            curves.Add(Curve.Ray(origin, way, least, ray.Handle, reach, foot, ray));

            if (Has(CadSnapModes.Nearest))
            {
                nearest.Add(new Candidate(CadSnapKind.Nearest, foot, ray.Handle, reach));
            }

            if (basePoint.HasValue && Has(CadSnapModes.Perpendicular))
            {
                // The way is of unit length, so the distance along it is in drawing units.
                GeoPoint2 perpendicular = Foot(basePoint.Value, origin, way, least, out double t);

                if (t >= least - Tolerance.EqualPoint)
                {
                    onObject.Add(new Candidate(CadSnapKind.Perpendicular, perpendicular, ray.Handle, reach));
                }
            }
        }

        /// <summary>Whether a point lies inside a block clip region or on its boundary (walking any parent clips).</summary>
        private bool InClip(DisplayClipRegion clip, double x, double y) => clip.Reaches(x, y, Tolerance.EqualPoint);

        /// <summary>
        /// Whether any part of the line <paramref name="origin"/> + t * <paramref name="run"/> (<paramref name="least"/> &lt;= t &lt;= <paramref name="most"/>)
        /// that lies within <paramref name="aperture"/> of <paramref name="cursor"/> is visible inside <paramref name="clip"/>.
        /// </summary>
        private bool LineVisibleInAperture(
            DisplayClipRegion clip,
            GeoPoint2 origin,
            GeoVector2 run,
            bool isUnit,
            double least,
            double most,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2 foot,
            double tFoot
        )
        {
            if (InClip(clip, foot.X, foot.Y))
            {
                return true;
            }

            double runLength = isUnit ? 1.0 : run.Length;

            if (runLength <= Tolerance.EqualPoint)
            {
                return false;
            }

            GeoPoint2 proj = origin + run * tFoot;
            double dx = proj.X - cursor.X;
            double dy = proj.Y - cursor.Y;
            double half = Math.Sqrt(Math.Max(0.0, aperture * aperture - (dx * dx + dy * dy))) / runLength;
            double t0 = Math.Max(least, tFoot - half);
            double t1 = Math.Min(most, tFoot + half);
            return t0 <= t1 && SegmentMeetsClip(clip, origin + run * t0, origin + run * t1);
        }

        /// <summary>Whether any point of segment <paramref name="p0"/>-<paramref name="p1"/> lies inside <paramref name="clip"/>.</summary>
        private bool SegmentMeetsClip(DisplayClipRegion clip, GeoPoint2 p0, GeoPoint2 p1)
        {
            if (InClip(clip, p0.X, p0.Y) || InClip(clip, p1.X, p1.Y))
            {
                return true;
            }

            DisplayBox segBox = DisplayBox.Empty.Add(p0.X, p0.Y).Add(p1.X, p1.Y).Inflate(Tolerance.EqualPoint);

            if (!segBox.Intersects(clip.Bounds))
            {
                return false;
            }

            GeoVector2 r = p1 - p0;
            double rLen = r.Length;

            if (rLen <= Tolerance.EqualPoint)
            {
                return false;
            }

            _clipCuts.Clear();
            _clipCuts.Add(0.0);
            _clipCuts.Add(1.0);
            double slackT = Tolerance.EqualPoint / rLen;

            for (DisplayClipRegion region = clip; region != null; region = region.Parent)
            {
                double[] ring = region.Ring;
                int n = ring.Length / 2;

                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    double ex0 = ring[2 * j];
                    double ey0 = ring[2 * j + 1];
                    double sx = ring[2 * i] - ex0;
                    double sy = ring[2 * i + 1] - ey0;
                    double sLen = Math.Sqrt(sx * sx + sy * sy);
                    double denom = r.X * sy - r.Y * sx;

                    if (sLen <= 0.0 || Math.Abs(denom) <= Tolerance.EqualVector * rLen * sLen)
                    {
                        continue;
                    }

                    double qx = ex0 - p0.X;
                    double qy = ey0 - p0.Y;
                    double t = (qx * sy - qy * sx) / denom;
                    double u = (qx * r.Y - qy * r.X) / denom;
                    double slackU = Tolerance.EqualPoint / sLen;

                    if (t >= -slackT && t <= 1.0 + slackT && u >= -slackU && u <= 1.0 + slackU)
                    {
                        _clipCuts.Add(Math.Max(0.0, Math.Min(1.0, t)));
                    }
                }
            }

            return HasVisibleCut(clip, null, p0, r);
        }

        /// <summary>
        /// Whether any part of <paramref name="arc"/> that lies within <paramref name="aperture"/> of
        /// <paramref name="cursor"/> is visible inside <paramref name="clip"/>.
        /// </summary>
        private bool ArcVisibleInAperture(DisplayClipRegion clip, DisplayArc2 arc, GeoPoint2 cursor, double aperture)
        {
            GeoPoint2 on = NearestOnArc(arc, cursor);

            if (InClip(clip, on.X, on.Y))
            {
                return true;
            }

            if (!arc.VisibleBounds.Inflate(aperture + Tolerance.EqualPoint).Contains(cursor.X, cursor.Y))
            {
                return false;
            }

            double dx = cursor.X - arc.Cx;
            double dy = cursor.Y - arc.Cy;
            double d = Math.Sqrt(dx * dx + dy * dy);
            double twoPi = 2.0 * Math.PI;
            double diskStart;
            double diskEnd;

            if (d <= Tolerance.EqualPoint || d + arc.Radius <= aperture)
            {
                diskStart = 0.0;
                diskEnd = twoPi;
            }
            else
            {
                double centerAngle = Math.Atan2(dy, dx);
                double cosHalf = (d * d + arc.Radius * arc.Radius - aperture * aperture) / (2.0 * d * arc.Radius);

                if (cosHalf <= -1.0)
                {
                    diskStart = 0.0;
                    diskEnd = twoPi;
                }
                else
                {
                    double half = Math.Acos(Math.Max(-1.0, Math.Min(1.0, cosHalf)));
                    diskStart = centerAngle - half;
                    diskEnd = centerAngle + half;
                }
            }

            if (arc.IsCircle)
            {
                return ArcSpanMeetsClip(clip, arc, diskStart, diskEnd);
            }

            double arcStart = arc.Sweep >= 0.0 ? arc.Start : arc.Start + arc.Sweep;
            double arcEnd = arcStart + Math.Abs(arc.Sweep);

            // Shift the disk angular span by multiples of 2*pi to find every overlap with the arc's sweep.
            double shift = Math.Floor((arcStart - diskStart) / twoPi) * twoPi;

            for (int k = -1; k <= 2; k++)
            {
                double a0 = Math.Max(arcStart, diskStart + shift + k * twoPi);
                double a1 = Math.Min(arcEnd, diskEnd + shift + k * twoPi);

                if (a0 <= a1 + Tolerance.EqualAngleRad && ArcSpanMeetsClip(clip, arc, a0, Math.Max(a0, a1)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether any point on <paramref name="arc"/> between angles <paramref name="a0"/> and <paramref name="a1"/> lies inside <paramref name="clip"/>.</summary>
        private bool ArcSpanMeetsClip(DisplayClipRegion clip, DisplayArc2 arc, double a0, double a1)
        {
            arc.PointAt(a0, out double x0, out double y0);
            arc.PointAt(a1, out double x1, out double y1);
            arc.PointAt((a0 + a1) * 0.5, out double xm, out double ym);

            if (InClip(clip, x0, y0) || InClip(clip, x1, y1) || InClip(clip, xm, ym))
            {
                return true;
            }

            double span = a1 - a0;

            if (!(span > 0.0) || !Guard.IsFinite(span) || !(arc.Radius > 0.0) || !Guard.IsFinite(arc.Radius))
            {
                return false;
            }

            _clipCuts.Clear();
            _clipCuts.Add(a0);
            _clipCuts.Add(a1);
            double twoPi = 2.0 * Math.PI;
            double r2 = arc.Radius * arc.Radius;

            for (DisplayClipRegion region = clip; region != null; region = region.Parent)
            {
                double[] ring = region.Ring;
                int n = ring.Length / 2;

                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    double ex0 = ring[2 * j];
                    double ey0 = ring[2 * j + 1];
                    double dx = ring[2 * i] - ex0;
                    double dy = ring[2 * i + 1] - ey0;
                    double a = dx * dx + dy * dy;

                    if (a <= 0.0)
                    {
                        continue;
                    }

                    double fx = ex0 - arc.Cx;
                    double fy = ey0 - arc.Cy;
                    double b = 2.0 * (fx * dx + fy * dy);
                    double c = fx * fx + fy * fy - r2;
                    double disc = b * b - 4.0 * a * c;

                    if (disc < 0.0)
                    {
                        continue;
                    }

                    double root = Math.Sqrt(disc);
                    double slack = Tolerance.EqualPoint / Math.Sqrt(a);

                    for (int k = 0; k < 2; k++)
                    {
                        double t = (k == 0 ? -b - root : -b + root) / (2.0 * a);

                        if (t < -slack || t > 1.0 + slack)
                        {
                            continue;
                        }

                        double ang = Math.Atan2(ey0 + dy * t - arc.Cy, ex0 + dx * t - arc.Cx);
                        double offset = ang - a0;
                        offset -= Math.Floor(offset / twoPi) * twoPi;

                        if (offset <= span + Tolerance.EqualAngleRad)
                        {
                            _clipCuts.Add(a0 + Math.Min(span, offset));
                        }
                    }
                }
            }

            return HasVisibleCut(clip, arc, default, default);
        }

        /// <summary>Sorts the collected cut parameters in <see cref="_clipCuts"/> and tests every interior cut and sub-interval midpoint against <paramref name="clip"/>.</summary>
        private bool HasVisibleCut(DisplayClipRegion clip, DisplayArc2 arc, GeoPoint2 p0, GeoVector2 r)
        {
            if (_clipCuts.Count == 2)
            {
                return false;
            }

            _clipCuts.Sort();

            for (int k = 1; k < _clipCuts.Count; k++)
            {
                double t = _clipCuts[k];

                if (k + 1 < _clipCuts.Count && PointOnCutInClip(clip, arc, p0, r, t))
                {
                    return true;
                }

                if (PointOnCutInClip(clip, arc, p0, r, (_clipCuts[k - 1] + t) * 0.5))
                {
                    return true;
                }
            }

            return false;
        }

        private bool PointOnCutInClip(DisplayClipRegion clip, DisplayArc2 arc, GeoPoint2 p0, GeoVector2 r, double t)
        {
            if (arc != null)
            {
                arc.PointAt(t, out double x, out double y);
                return InClip(clip, x, y);
            }

            return InClip(clip, p0.X + r.X * t, p0.Y + r.Y * t);
        }

        private void AddIntersections(List<Curve> curves, GeoPoint2 cursor, double aperture, List<Candidate> near)
        {
            _meetHalf = SnapOnHit ? 0.0 : 3.0 * aperture;
            int count = curves.Count;

            if (count < 2)
            {
                return;
            }

            if (SnapOnHit)
            {
                // AutoCAD 2021's (osnap) and CAL int return the crossing of any two curves passing through the aperture
                // box, however far from the probe point the crossing lies.
                Candidate bestFar = null;

                for (int i = 0; i < count; i++)
                {
                    Curve a = curves[i];

                    for (int j = i + 1; j < count; j++)
                    {
                        Curve b = curves[j];

                        if (NeighbourPieces(a, b))
                        {
                            continue;
                        }

                        int points = Cross(a, b, false, out GeoPoint2 point0, out GeoPoint2 point1);

                        for (int k = 0; k < points; k++)
                        {
                            GeoPoint2 point = k == 0 ? point0 : point1;
                            double reach = (point - cursor).Length;

                            if ((bestFar == null || reach <= bestFar.Reach) && SameZ(a, b, point))
                            {
                                var candidate = new Candidate(
                                    CadSnapKind.Intersection,
                                    point,
                                    string.CompareOrdinal(a.Handle, b.Handle) <= 0 ? a.Handle : b.Handle,
                                    reach
                                );

                                if (bestFar == null || Compare(candidate, bestFar) < 0)
                                {
                                    bestFar = candidate;
                                }
                            }
                        }
                    }
                }

                if (bestFar != null)
                {
                    near.Add(bestFar);
                }

                return;
            }

            // Only the crossings within the aperture are kept, so a curve is boxed where it meets the aperture, grown by what
            // Cross allows beyond a curve (the point tolerance on either side, and a rounding error grown with the
            // coordinates), and two curves whose boxes are apart are not crossed. Start with world X; when that sweep would
            // visit more than 8 * count pairs, also count the two orthonormal axes of the dominant straight-curve direction
            // and sweep the cheapest of the three, breaking ties to world X.
            double slack = 2.0 * Tolerance.EqualPoint + 1E-9 * (Math.Abs(cursor.X) + Math.Abs(cursor.Y));
            DisplayBox[] boxes = BoxesIn(curves, cursor, aperture, slack, 1.0, 0.0);
            long pairsX = SortAndCount(boxes, false, out SweepKey[] order);

            if (pairsX == 0)
            {
                return;
            }

            bool byY = false;

            if (pairsX > 8L * count)
            {
                DominantAxis(curves, aperture, out double axisX, out double axisY);

                if (axisX == 1.0 && axisY == 0.0)
                {
                    long pairsY = SortAndCount(boxes, true, out SweepKey[] orderY);

                    if (pairsY == 0)
                    {
                        return;
                    }

                    if (pairsY < pairsX)
                    {
                        order = orderY;
                        byY = true;
                    }
                }
                else
                {
                    DisplayBox[] framed = BoxesIn(curves, cursor, aperture, slack, axisX, axisY);
                    long pairsU = SortAndCount(framed, false, out SweepKey[] orderU);

                    if (pairsU == 0)
                    {
                        return;
                    }

                    long pairsV = SortAndCount(framed, true, out SweepKey[] orderV);

                    if (pairsV == 0)
                    {
                        return;
                    }

                    if (pairsU < pairsX && pairsU <= pairsV)
                    {
                        boxes = framed;
                        order = orderU;
                    }
                    else if (pairsV < pairsX)
                    {
                        boxes = framed;
                        order = orderV;
                        byY = true;
                    }
                }
            }

            // Lay the chosen boxes out in sweep order (with the sweep axis in X) so the inner loop scans sequentially.
            var sorted = new DisplayBox[count];

            if (byY)
            {
                for (int p = 0; p < count; p++)
                {
                    DisplayBox box = boxes[order[p].Index];
                    sorted[p] = new DisplayBox(box.MinY, box.MinX, box.MaxY, box.MaxX);
                }
            }
            else
            {
                for (int p = 0; p < count; p++)
                {
                    sorted[p] = boxes[order[p].Index];
                }
            }

            // Of the crossings only the best is kept: the candidates of the built-in snaps are ordered by reach, kind, handle, X
            // and Y alone, so the best of them is the same in whatever order they are met, and a drawing with millions of
            // crossings under the aperture does not hold them all.
            Candidate best = null;

            for (int p = 0; p < count; p++)
            {
                int i = order[p].Index;
                DisplayBox box = sorted[p];

                for (int q = p + 1; q < count && sorted[q].MinX <= box.MaxX; q++)
                {
                    if (sorted[q].MaxY < box.MinY || sorted[q].MinY > box.MaxY)
                    {
                        continue;
                    }

                    int j = order[q].Index;

                    // The pair as it would be tried from the first of the list on: the lower place first.
                    Curve a = curves[Math.Min(i, j)];
                    Curve b = curves[Math.Max(i, j)];

                    if (NeighbourPieces(a, b))
                    {
                        continue;
                    }

                    int points = Cross(a, b, false, out GeoPoint2 point0, out GeoPoint2 point1);

                    for (int k = 0; k < points; k++)
                    {
                        GeoPoint2 point = k == 0 ? point0 : point1;
                        double reach = (point - cursor).Length;

                        if (reach <= aperture && (best == null || reach <= best.Reach) && SameZ(a, b, point))
                        {
                            var candidate = new Candidate(
                                CadSnapKind.Intersection,
                                point,
                                string.CompareOrdinal(a.Handle, b.Handle) <= 0 ? a.Handle : b.Handle,
                                reach
                            );

                            if (best == null || Compare(candidate, best) < 0)
                            {
                                best = candidate;
                            }
                        }
                    }
                }
            }

            if (best != null)
            {
                near.Add(best);
            }
        }

        /// <summary>
        /// Whether two curves crossing in 2D also meet at the same world Z (within <see cref="Tolerance.EqualPoint"/>);
        /// evaluates transformed sub-entities inside <see cref="DxfBlockReference"/>s rather than the INSERT's origin Z.
        /// Returns true when <see cref="EntityOf"/> is unavailable so pure 2D callers keep zero overhead.
        /// </summary>
        private bool SameZ(Curve a, Curve b, GeoPoint2 point)
        {
            if (EntityOf == null || string.IsNullOrEmpty(a.Handle) || string.IsNullOrEmpty(b.Handle))
            {
                return true;
            }

            DxfEntity entityA = EntityOf(a.Handle);
            DxfEntity entityB = EntityOf(b.Handle);

            if (entityA == null || entityB == null)
            {
                return true;
            }

            // Fast path when neither entity is a block reference.
            if (!(entityA is DxfBlockReference) && !(entityB is DxfBlockReference))
            {
                if (
                    CadCommands.TryEntityZAt(entityA, point, out double za, _gatherList)
                    && CadCommands.TryEntityZAt(entityB, point, out double zb, _gatherList)
                )
                {
                    return Math.Abs(za - zb) <= Tolerance.EqualPoint;
                }

                return true;
            }

            // Two curves of one INSERT: they meet where two curves of the block that pass through the point stand at one
            // height, as AutoCAD 2021's (osnap) takes it (a line at 0 and a line at 10 of one block give nothing for _int). The
            // curves are read where the point is, not from the summary of the whole block, which a block of 169,570 objects took
            // 30.6 s to make at the first crossing. A height that is one, or none, has nothing to tell apart and meets, as a
            // polyline that crosses itself does.
            if (ReferenceEquals(entityA, entityB) && entityA is DxfBlockReference same)
            {
                return CurvesOfOneInsertMeet(same, point);
            }

            var zsA = new List<double>(2);
            var zsB = new List<double>(2);
            double tol = Math.Max(Tolerance.EqualPoint, 1E-4);

            if (
                !CadCommands.TryEntityZsAt(_gatherList, entityA, point, tol, zsA)
                || !CadCommands.TryEntityZsAt(_gatherList, entityB, point, tol, zsB)
            )
            {
                return true;
            }

            for (int i = 0; i < zsA.Count; i++)
            {
                for (int j = 0; j < zsB.Count; j++)
                {
                    if (Math.Abs(zsA[i] - zsB[j]) <= Tolerance.EqualPoint)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // The curves of the references whose crossings were asked, each near the crossing asked and wide enough to hold the
        // crossings the aperture can reach (three apertures about the first), kept while the file is not edited: a move of the
        // cursor in a grid of crossings asks for many, and finds their curves already read. The last four references are kept.
        private readonly CadCommands.BlockCurvesNear[] _meetCurves = new CadCommands.BlockCurvesNear[4];
        private int _meetNext;
        private double _meetHalf;

        private bool CurvesOfOneInsertMeet(DxfBlockReference reference, GeoPoint2 point)
        {
            DxfBlockTableRecord record = reference.BlockTableRecord;
            int edits = record != null && record.IsResident ? record.File.EditCount : -1;
            double tolerance = Math.Max(Tolerance.EqualPoint, 1E-4);
            CadCommands.BlockCurvesNear near = null;

            foreach (CadCommands.BlockCurvesNear kept in _meetCurves)
            {
                if (
                    kept != null
                    && edits >= 0
                    && ReferenceEquals(kept.Reference, reference)
                    && kept.Edits == edits
                    && kept.Covers(point, tolerance)
                )
                {
                    near = kept;
                    break;
                }
            }

            if (near == null)
            {
                near = new CadCommands.BlockCurvesNear(
                    reference,
                    Document?.Database,
                    edits,
                    point,
                    Math.Max(_meetHalf, 10.0 * tolerance)
                );
                _meetCurves[_meetNext] = near;
                _meetNext = (_meetNext + 1) % _meetCurves.Length;
            }

            var zs = new List<double>(4);
            near.AddZsAt(point, tolerance, zs);

            // One curve, or none found, has nothing to tell apart and meets, as a polyline that crosses itself does.
            for (int i = 0; i < zs.Count; i++)
            {
                for (int j = i + 1; j < zs.Count; j++)
                {
                    if (Math.Abs(zs[i] - zs[j]) <= Tolerance.EqualPoint)
                    {
                        return true;
                    }
                }
            }

            return zs.Count < 2;
        }

        /// <summary>
        /// Picks a unit axis along the dominant direction of the straight curves for <see cref="AddIntersections"/> so its
        /// two orthonormal axes separate both end-to-end collinear pieces and side-by-side parallel lines; cardinal directions
        /// and scenes without a dominant straight direction return the X axis.
        /// </summary>
        private static void DominantAxis(List<Curve> curves, double aperture, out double axisX, out double axisY)
        {
            const int bins = 36;
            var weight = new double[bins];
            var sumCos = new double[bins];
            var sumSin = new double[bins];
            double totalWeight = 0.0;
            double cap = 2.0 * aperture;
            double cap2 = cap * cap;

            for (int i = 0; i < curves.Count; i++)
            {
                Curve curve = curves[i];

                if (curve.Radius >= 0.0)
                {
                    continue;
                }

                double dx = curve.Run.X;
                double dy = curve.Run.Y;
                double len2 = dx * dx + dy * dy;

                if (len2 <= 0.0)
                {
                    continue;
                }

                double w = curve.IsEndless || len2 >= cap2 ? cap : Math.Sqrt(len2);
                double invLen2 = 1.0 / len2;
                double cos2 = (dx * dx - dy * dy) * invLen2;
                double sin2 = 2.0 * dx * dy * invLen2;

                if (dy < 0.0 || (dy == 0.0 && dx < 0.0))
                {
                    dx = -dx;
                    dy = -dy;
                }

                int bin = (int)(Math.Atan2(dy, dx) * (bins / Math.PI));

                if (bin < 0 || bin >= bins)
                {
                    bin = 0;
                }

                totalWeight += w;
                weight[bin] += w;
                sumCos[bin] += w * cos2;
                sumSin[bin] += w * sin2;
            }

            int best = -1;
            double bestWeight = 0.0;

            for (int b = 0; b < bins; b++)
            {
                int next = b + 1 == bins ? 0 : b + 1;
                double pair = weight[b] + weight[next];

                if (pair > bestWeight)
                {
                    bestWeight = pair;
                    best = b;
                }
            }

            if (best >= 0 && bestWeight >= 0.25 * totalWeight)
            {
                int next = best + 1 == bins ? 0 : best + 1;
                double c2 = sumCos[best] + sumCos[next];
                double s2 = sumSin[best] + sumSin[next];

                if (c2 * c2 + s2 * s2 > 0.0)
                {
                    double angle = 0.5 * Math.Atan2(s2, c2);
                    axisX = Math.Cos(angle);
                    axisY = Math.Sin(angle);

                    if (Math.Abs(axisX) < 1E-12 || Math.Abs(axisY) < 1E-12)
                    {
                        axisX = 1.0;
                        axisY = 0.0;
                    }

                    return;
                }
            }

            axisX = 1.0;
            axisY = 0.0;
        }

        private readonly struct SweepKey : IComparable<SweepKey>
        {
            public readonly double Min;
            public readonly int Index;

            public SweepKey(double min, int index)
            {
                Min = min;
                Index = index;
            }

            public int CompareTo(SweepKey other)
            {
                int c = Min.CompareTo(other.Min);
                return c != 0 ? c : Index.CompareTo(other.Index);
            }
        }

        private static DisplayBox[] BoxesIn(
            List<Curve> curves,
            GeoPoint2 cursor,
            double aperture,
            double slack,
            double axisX,
            double axisY
        )
        {
            var boxes = new DisplayBox[curves.Count];

            for (int i = 0; i < boxes.Length; i++)
            {
                boxes[i] = BoxOf(curves[i], cursor, aperture, slack, axisX, axisY);
            }

            return boxes;
        }

        /// <summary>
        /// Sorts box indices by <c>MinX</c> (or <c>MinY</c> when <paramref name="byY"/> is set) with index tie-break, and
        /// counts the candidate pairs whose sweep intervals overlap by binary search.
        /// </summary>
        private static long SortAndCount(DisplayBox[] boxes, bool byY, out SweepKey[] order)
        {
            int count = boxes.Length;
            order = new SweepKey[count];

            for (int i = 0; i < count; i++)
            {
                order[i] = new SweepKey(byY ? boxes[i].MinY : boxes[i].MinX, i);
            }

            Array.Sort(order);
            long pairs = 0;

            for (int p = 0; p < count; p++)
            {
                int index = order[p].Index;
                double max = byY ? boxes[index].MaxY : boxes[index].MaxX;
                int lo = p + 1;
                int hi = count;

                while (lo < hi)
                {
                    int mid = lo + ((hi - lo) >> 1);

                    if (order[mid].Min <= max)
                    {
                        lo = mid + 1;
                    }
                    else
                    {
                        hi = mid;
                    }
                }

                pairs += lo - (p + 1);
            }

            return pairs;
        }

        /// <summary>
        /// The box of a curve for the sweep of <see cref="AddIntersections"/>, in the orthonormal frame centred at
        /// <paramref name="cursor"/> whose X axis is (<paramref name="axisX"/>, <paramref name="axisY"/>): where its own
        /// grown box meets the aperture square, grown by <paramref name="slack"/> and a projection rounding margin. A ray's box
        /// is the square itself, an arc's the one of its whole circle.
        /// </summary>
        private static DisplayBox BoxOf(
            Curve curve,
            GeoPoint2 cursor,
            double aperture,
            double slack,
            double axisX,
            double axisY
        )
        {
            if (curve.IsEndless)
            {
                double limit = aperture + slack;
                return new DisplayBox(-limit, -limit, limit, limit);
            }

            if (curve.Radius >= 0.0)
            {
                double cx = curve.Center.X - cursor.X;
                double cy = curve.Center.Y - cursor.Y;
                double cu = cx * axisX + cy * axisY;
                double cv = -cx * axisY + cy * axisX;
                double margin = slack + 1E-12 * (Math.Abs(cx) + Math.Abs(cy) + curve.Radius);
                double r = curve.Radius + margin;
                double limit = aperture + margin;
                return new DisplayBox(
                    Math.Max(cu - r, -limit),
                    Math.Max(cv - r, -limit),
                    Math.Min(cu + r, limit),
                    Math.Min(cv + r, limit)
                );
            }

            double ax = curve.A.X - cursor.X;
            double ay = curve.A.Y - cursor.Y;
            double bx = curve.B.X - cursor.X;
            double by = curve.B.Y - cursor.Y;
            double uA = ax * axisX + ay * axisY;
            double vA = -ax * axisY + ay * axisX;
            double uB = bx * axisX + by * axisY;
            double vB = -bx * axisY + by * axisX;
            double segMargin = slack + 1E-12 * (Math.Abs(ax) + Math.Abs(ay) + Math.Abs(bx) + Math.Abs(by));
            double segLimit = aperture + segMargin;
            return new DisplayBox(
                Math.Max(Math.Min(uA, uB) - segMargin, -segLimit),
                Math.Max(Math.Min(vA, vB) - segMargin, -segLimit),
                Math.Min(Math.Max(uA, uB) + segMargin, segLimit),
                Math.Min(Math.Max(vA, vB) + segMargin, segLimit)
            );
        }

        /// <summary>
        /// Whether two curves are consecutive pieces of one sampled curve (a spline, an ellipse), meeting at a sample vertex.
        /// Their meeting is no crossing: a piece of an ellipse 30 long runs on into the next one at the sample point, and the
        /// cursor there is on the ellipse alone. Pieces that do not touch end to end, where a spline crosses itself, and pieces
        /// of two curves of one block (which share the handle of the reference) are left to cross.
        /// </summary>
        private static bool NeighbourPieces(Curve a, Curve b)
        {
            if (!a.Sampled || !b.Sampled || a.Radius >= 0.0 || b.Radius >= 0.0 || !ReferenceEquals(a.Source, b.Source))
            {
                return false;
            }

            int apart = Math.Abs(a.Piece - b.Piece);
            return apart == 1 || (a.ClosedPieces > 0 && apart == a.ClosedPieces - 1);
        }

        /// <summary>
        /// Whether one curve is a clipped PDF underlay stroke and the other is that same underlay's own marked clip frame:
        /// AutoCAD 2021 never reports a fake intersection there, while nested XCLIP blocks and other lines in the same block
        /// still intersect normally.
        /// </summary>
        private static bool IsOwnPdfClipFrame(Curve a, Curve b) =>
            IsClippedByPdfFrame(a.Source as DisplayItem2, b.Source as DisplayItem2)
            || IsClippedByPdfFrame(b.Source as DisplayItem2, a.Source as DisplayItem2);

        private static bool IsClippedByPdfFrame(DisplayItem2 item, DisplayItem2 frame)
        {
            DisplayClipRegion frameClip = frame?.PdfClipFrame;

            if (frameClip == null || item == null)
            {
                return false;
            }

            for (DisplayClipRegion region = item.BlockClip; region != null; region = region.Parent)
            {
                if (ReferenceEquals(region, frameClip))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Where two curves cross, as up to two points, the number of them returned; <paramref name="extended"/>, where they
        /// would cross run on, segments as endless lines and arcs as whole circles.
        /// </summary>
        private int Cross(Curve a, Curve b, bool extended, out GeoPoint2 first, out GeoPoint2 second)
        {
            first = default;
            second = default;

            if (IsOwnPdfClipFrame(a, b))
            {
                return 0;
            }

            if (a.Radius < 0.0 && b.Radius < 0.0)
            {
                GeoVector2 r = a.Run;
                GeoVector2 s = b.Run;
                double denominator = r.X * s.Y - r.Y * s.X;
                double lengths = r.Length * s.Length;

                if (lengths <= 0.0 || Math.Abs(denominator) <= Tolerance.EqualVector * lengths)
                {
                    return 0;
                }

                GeoVector2 q = b.A - a.A;
                double t = (q.X * s.Y - q.Y * s.X) / denominator;
                double u = (q.X * r.Y - q.Y * r.X) / denominator;
                double slackT = Tolerance.EqualPoint / r.Length;
                double slackU = Tolerance.EqualPoint / s.Length;

                if (
                    extended
                    || (t >= a.Least - slackT && t <= a.Most + slackT && u >= b.Least - slackU && u <= b.Most + slackU)
                )
                {
                    first = a.A + r * t;
                    return 1;
                }

                return 0;
            }

            if (a.Radius >= 0.0 && b.Radius >= 0.0)
            {
                return CircleCircle(a, b, extended, out first, out second);
            }

            Curve line = a.Radius < 0.0 ? a : b;
            Curve circle = a.Radius < 0.0 ? b : a;
            return LineCircle(line, circle, extended, out first, out second);
        }

        private int LineCircle(Curve line, Curve circle, bool extended, out GeoPoint2 first, out GeoPoint2 second)
        {
            first = default;
            second = default;
            GeoVector2 d = line.Run;
            double length = d.Length;

            if (length <= 0.0)
            {
                return 0;
            }

            GeoVector2 f = line.A - circle.Center;
            double slack = Tolerance.EqualPoint / length;

            // When the line's origin is far from the circle centre relative to the radius (e.g. a distant XLINE),
            // |f|^2 swamps R^2 in b^2 - 4ac; project the circle centre onto the line first so the chord stays accurate.
            if (Math.Max(Math.Abs(f.X), Math.Abs(f.Y)) > 1E4 * Math.Max(circle.Radius, Tolerance.EqualPoint))
            {
                GeoVector2 u = d / length;
                double tProj = -(f.X * u.X + f.Y * u.Y);
                double fx = f.X + u.X * tProj;
                double fy = f.Y + u.Y * tProj;
                var footOnLine = new GeoPoint2(circle.Center.X + fx, circle.Center.Y + fy);
                double perp = Math.Sqrt(fx * fx + fy * fy);

                if (perp > circle.Radius)
                {
                    if (extended)
                    {
                        if (Math.Abs(perp - circle.Radius) <= Tolerance.EqualPoint)
                        {
                            first = footOnLine;
                            return 1;
                        }

                        return 0;
                    }

                    GeoPoint2 foot = line.IsEndless
                        ? Foot(circle.Center, line.A, d, line.Least, out double tf)
                        : Foot(circle.Center, line.A, line.B, out tf);

                    if (
                        Math.Abs((foot - circle.Center).Length - circle.Radius) <= Tolerance.EqualPoint
                        && tf >= line.Least - slack
                        && tf <= line.Most + slack
                        && circle.Covers(foot, Tolerance)
                    )
                    {
                        first = foot;
                        return 1;
                    }

                    return 0;
                }

                double halfChord = Math.Sqrt(Math.Max(0.0, (circle.Radius - perp) * (circle.Radius + perp)));
                double tCenter = tProj / length;
                double dt = halfChord / length;
                int hits = 0;

                for (int k = 0; k < 2; k++)
                {
                    double sign = k == 0 ? -1.0 : 1.0;
                    double t = tCenter + sign * dt;
                    var point = new GeoPoint2(
                        footOnLine.X + u.X * (sign * halfChord),
                        footOnLine.Y + u.Y * (sign * halfChord)
                    );

                    if (
                        extended
                        || (t >= line.Least - slack && t <= line.Most + slack && circle.Covers(point, Tolerance))
                    )
                    {
                        if (hits == 0)
                        {
                            first = point;
                        }
                        else
                        {
                            second = point;
                        }

                        hits++;
                    }
                }

                return hits;
            }

            double a = d.X * d.X + d.Y * d.Y;
            double b = 2.0 * (f.X * d.X + f.Y * d.Y);
            double c = f.X * f.X + f.Y * f.Y - circle.Radius * circle.Radius;
            double discriminant = b * b - 4.0 * a * c;

            if (discriminant < 0.0)
            {
                // A line within the tolerance of touching the circle touches it at the foot from the centre.
                GeoPoint2 foot = line.IsEndless
                    ? Foot(circle.Center, line.A, d, line.Least, out double tf)
                    : Foot(circle.Center, line.A, line.B, out tf);

                if (extended)
                {
                    // Run on, the line is endless: the foot is taken wherever it lies, the circle whole.
                    foot = line.A + d * (((circle.Center.X - line.A.X) * d.X + (circle.Center.Y - line.A.Y) * d.Y) / a);

                    if (Math.Abs((foot - circle.Center).Length - circle.Radius) <= Tolerance.EqualPoint)
                    {
                        first = foot;
                        return 1;
                    }

                    return 0;
                }

                if (
                    Math.Abs((foot - circle.Center).Length - circle.Radius) <= Tolerance.EqualPoint
                    && tf >= line.Least - slack
                    && tf <= line.Most + slack
                    && circle.Covers(foot, Tolerance)
                )
                {
                    first = foot;
                    return 1;
                }

                return 0;
            }

            double root = Math.Sqrt(discriminant);
            int count = 0;

            for (int k = 0; k < 2; k++)
            {
                double t = (k == 0 ? -b - root : -b + root) / (2.0 * a);
                GeoPoint2 point = line.A + d * t;

                if (extended || (t >= line.Least - slack && t <= line.Most + slack && circle.Covers(point, Tolerance)))
                {
                    if (count == 0)
                    {
                        first = point;
                    }
                    else
                    {
                        second = point;
                    }

                    count++;
                }
            }

            return count;
        }

        private int CircleCircle(Curve a, Curve b, bool extended, out GeoPoint2 first, out GeoPoint2 second)
        {
            first = default;
            second = default;
            GeoVector2 between = b.Center - a.Center;
            double d = between.Length;

            if (
                d <= Tolerance.EqualPoint
                || d > a.Radius + b.Radius + Tolerance.EqualPoint
                || d < Math.Abs(a.Radius - b.Radius) - Tolerance.EqualPoint
            )
            {
                return 0;
            }

            double along = (a.Radius * a.Radius - b.Radius * b.Radius + d * d) / (2.0 * d);
            double h = Math.Sqrt(Math.Max(0.0, a.Radius * a.Radius - along * along));
            GeoVector2 unit = between / d;
            GeoPoint2 middle = a.Center + unit * along;
            var normal = new GeoVector2(-unit.Y, unit.X);
            bool touching = h <= Tolerance.EqualPoint;

            // Where the circles touch the foot of the chord is that point, unless it lies off one of them by more than the point
            // tolerance, as it does when one is inside the other and nearly shares its centre (the foot of a circle of 100 and
            // one of 99.997 at 0.0021 is 142.856 from the first centre) or the small one is a half tolerance short of the big
            // one's edge: then the point is where the circles come closest, on the line through the centres, and is kept only
            // where it is within the tolerance of both circles, so that a touching point is never further off.
            if (
                touching
                && (
                    Math.Abs(Math.Abs(along) - a.Radius) > Tolerance.EqualPoint
                    || Math.Abs(Math.Abs(d - along) - b.Radius) > Tolerance.EqualPoint
                )
            )
            {
                middle = a.Center + unit * (along >= 0.0 ? a.Radius : -a.Radius);

                if (Math.Abs((middle - b.Center).Length - b.Radius) > Tolerance.EqualPoint)
                {
                    return 0;
                }
            }

            int count = 0;

            for (int k = 0; k < (touching ? 1 : 2); k++)
            {
                GeoPoint2 point =
                    touching ? middle
                    : k == 0 ? middle + normal * h
                    : middle - normal * h;

                if (extended || (a.Covers(point, Tolerance) && b.Covers(point, Tolerance)))
                {
                    if (count == 0)
                    {
                        first = point;
                    }
                    else
                    {
                        second = point;
                    }

                    count++;
                }
            }

            return count;
        }

        private bool Covers(DisplayArc2 arc, double angle)
        {
            if (arc.IsCircle)
            {
                return true;
            }

            arc.PointAt(angle, out double x, out double y);
            return ArcCoversPoint(arc, x, y, Tolerance);
        }

        private static bool ArcCoversPoint(DisplayArc2 arc, double x, double y, Tolerance tolerance)
        {
            if (arc.IsCircle || arc.CoversDirection(x, y))
            {
                return true;
            }

            // Within the sweep, or within the point tolerance of either end of it.
            arc.PointAt(arc.Start, out double sx, out double sy);
            arc.PointAt(arc.Start + arc.Sweep, out double ex, out double ey);
            double toStart = Math.Sqrt((x - sx) * (x - sx) + (y - sy) * (y - sy));
            double toEnd = Math.Sqrt((x - ex) * (x - ex) + (y - ey) * (y - ey));
            return Math.Min(toStart, toEnd) <= tolerance.EqualPoint;
        }

        private void Near(
            List<Candidate> list,
            CadSnapKind kind,
            GeoPoint2 point,
            string handle,
            GeoPoint2 cursor,
            double aperture
        )
        {
            double reach = (point - cursor).Length;

            if (SnapOnHit || reach <= aperture)
            {
                list.Add(new Candidate(kind, point, handle, reach));
            }
        }

        /// <summary>
        /// Whether any part of <paramref name="origin"/> + t * <paramref name="run"/> (<paramref name="least"/> &lt;= t &lt;=
        /// <paramref name="most"/>) inside the square aperture box around <paramref name="cursor"/> is visible in
        /// <paramref name="clip"/> (or exists when <paramref name="clip"/> is null). Reuses
        /// <see cref="DisplayClipRegion.SegmentMeets"/> and <see cref="DisplayClipRegion.ClipLine"/>.
        /// </summary>
        private bool LineVisibleInBox(
            DisplayClipRegion clip,
            GeoPoint2 origin,
            GeoVector2 run,
            double least,
            double most,
            GeoPoint2 cursor,
            double aperture
        )
        {
            var box = new DisplayBox(
                cursor.X - aperture,
                cursor.Y - aperture,
                cursor.X + aperture,
                cursor.Y + aperture
            );

            if (clip == null && least == 0.0 && most == 1.0)
            {
                return DisplayClipRegion.SegmentMeets(box, origin.X, origin.Y, origin.X + run.X, origin.Y + run.Y);
            }

            double t0 = least;
            double t1 = most;

            if (!DisplayClipRegion.ClipLine(box, origin.X, origin.Y, run.X, run.Y, ref t0, ref t1))
            {
                return false;
            }

            return clip == null || SegmentMeetsClip(clip, origin + run * t0, origin + run * t1);
        }

        /// <summary>
        /// Whether any part of <paramref name="arc"/> inside the square aperture box around <paramref name="cursor"/> is
        /// visible in <paramref name="clip"/> (or exists when <paramref name="clip"/> is null).
        /// </summary>
        private bool ArcVisibleInBox(
            DisplayClipRegion clip,
            DisplayArc2 arc,
            GeoPoint2 cursor,
            double aperture,
            double reach
        )
        {
            if (clip == null && reach <= aperture)
            {
                return true;
            }

            if (reach > aperture * 1.4142135623730951 + Tolerance.EqualPoint)
            {
                return false;
            }

            double minX = cursor.X - aperture;
            double maxX = cursor.X + aperture;
            double minY = cursor.Y - aperture;
            double maxY = cursor.Y + aperture;

            if (clip != null)
            {
                var box = new DisplayBox(minX, minY, maxX, maxY);

                if (!arc.VisibleBounds.Intersects(box.Inflate(Tolerance.EqualPoint)))
                {
                    return false;
                }
            }

            double pad = Tolerance.EqualPoint;
            bool InBox(double x, double y) => x >= minX - pad && x <= maxX + pad && y >= minY - pad && y <= maxY + pad;

            GeoPoint2 nearest = NearestOnArc(arc, cursor);

            if (InBox(nearest.X, nearest.Y) && (clip == null || InClip(clip, nearest.X, nearest.Y)))
            {
                return true;
            }

            double arcStart = arc.IsCircle ? 0.0 : (arc.Sweep >= 0.0 ? arc.Start : arc.Start + arc.Sweep);
            double arcSpan = arc.IsCircle ? 2.0 * Math.PI : Math.Abs(arc.Sweep);
            double arcEnd = arcStart + arcSpan;
            double twoPi = 2.0 * Math.PI;
            var angles = new List<double>(10) { arcStart, arcEnd };

            void AddAngle(double x, double y)
            {
                if (!InBox(x, y))
                {
                    return;
                }

                double angle = Math.Atan2(y - arc.Cy, x - arc.Cx);
                double offset = angle - arcStart;
                offset -= Math.Floor(offset / twoPi) * twoPi;

                if (offset <= arcSpan + Tolerance.EqualAngleRad)
                {
                    angles.Add(arcStart + Math.Min(arcSpan, offset));
                }
                else if (twoPi - offset <= Tolerance.EqualAngleRad)
                {
                    angles.Add(arcStart);
                }
            }

            double r2 = arc.Radius * arc.Radius;

            foreach (double x in new[] { minX, maxX })
            {
                double dx = x - arc.Cx;
                double dy2 = r2 - dx * dx;

                if (dy2 >= 0.0)
                {
                    double dy = Math.Sqrt(dy2);
                    AddAngle(x, arc.Cy - dy);

                    if (dy > 0.0)
                    {
                        AddAngle(x, arc.Cy + dy);
                    }
                }
            }

            foreach (double y in new[] { minY, maxY })
            {
                double dy = y - arc.Cy;
                double dx2 = r2 - dy * dy;

                if (dx2 >= 0.0)
                {
                    double dx = Math.Sqrt(dx2);
                    AddAngle(arc.Cx - dx, y);

                    if (dx > 0.0)
                    {
                        AddAngle(arc.Cx + dx, y);
                    }
                }
            }

            angles.Sort();

            for (int i = 0; i < angles.Count; i++)
            {
                arc.PointAt(angles[i], out double px, out double py);

                if (InBox(px, py) && (clip == null || InClip(clip, px, py)))
                {
                    return true;
                }

                if (i + 1 < angles.Count)
                {
                    double a0 = angles[i];
                    double a1 = angles[i + 1];

                    if (a1 - a0 > 0.0)
                    {
                        arc.PointAt((a0 + a1) * 0.5, out double mx, out double my);

                        if (InBox(mx, my) && (clip == null || ArcSpanMeetsClip(clip, arc, a0, a1)))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private bool ItemMeetsBox(DisplayItem2 item, GeoPoint2 cursor, double aperture)
        {
            var box = new DisplayBox(
                cursor.X - aperture,
                cursor.Y - aperture,
                cursor.X + aperture,
                cursor.Y + aperture
            );
            DisplayClipRegion clip = item.BlockClip;

            switch (item)
            {
                case DisplayPolyline2 chain:
                    return ChainMeetsBox(chain.Xy, chain.Count, chain.Closed, clip, cursor, aperture);
                case DisplayFill2 fill:
                    foreach (double[] ring in fill.Rings)
                    {
                        if (ChainMeetsBox(ring, ring.Length / 2, true, clip, cursor, aperture))
                        {
                            return true;
                        }
                    }

                    return false;
                case DisplayArc2 arc:
                    return ArcVisibleInBox(clip, arc, cursor, aperture, arc.DistanceTo(cursor.X, cursor.Y));
                case DisplayRay2 ray:
                    var origin = new GeoPoint2(ray.X, ray.Y);
                    var way = new GeoVector2(ray.Dx, ray.Dy);
                    double least = ray.IsBothWays ? double.NegativeInfinity : 0.0;
                    return LineVisibleInBox(clip, origin, way, least, double.PositiveInfinity, cursor, aperture);
                default:
                    return item.Bounds.Intersects(box) && (clip == null || clip.Meets(box));
            }
        }

        private bool ChainMeetsBox(
            IReadOnlyList<double> xy,
            int count,
            bool closed,
            DisplayClipRegion clip,
            GeoPoint2 cursor,
            double aperture
        )
        {
            if (count == 0)
            {
                return false;
            }

            if (count == 1)
            {
                return Math.Abs(xy[0] - cursor.X) <= aperture
                    && Math.Abs(xy[1] - cursor.Y) <= aperture
                    && (clip == null || InClip(clip, xy[0], xy[1]));
            }

            int segments = closed && count > 2 ? count : count - 1;

            for (int i = 0; i < segments; i++)
            {
                var a = new GeoPoint2(xy[2 * i], xy[2 * i + 1]);
                int j = (i + 1) % count;
                var b = new GeoPoint2(xy[2 * j], xy[2 * j + 1]);

                if (LineVisibleInBox(clip, a, b - a, 0.0, 1.0, cursor, aperture))
                {
                    return true;
                }
            }

            return false;
        }

        private static GeoPoint2 Foot(GeoPoint2 p, GeoPoint2 a, GeoPoint2 b, out double t)
        {
            GeoVector2 ab = b - a;
            double length2 = ab.X * ab.X + ab.Y * ab.Y;
            t = length2 <= 0.0 ? 0.0 : ((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / length2;
            double clamped = Math.Max(0.0, Math.Min(1.0, t));
            return a + ab * clamped;
        }

        /// <summary>The foot of a point on a line without end from <paramref name="a"/> along a unit way, held at <paramref name="least"/> along it at the back: nought for a ray, minus infinity for an xline.</summary>
        private static GeoPoint2 Foot(GeoPoint2 p, GeoPoint2 a, GeoVector2 way, double least, out double t)
        {
            t = (p.X - a.X) * way.X + (p.Y - a.Y) * way.Y;
            return a + way * Math.Max(least, t);
        }

        /// <summary>
        /// The best of the candidates: the nearest, then by kind, handle, X and Y; of candidates equal in all of these, the
        /// first found, so that the choice never rests on how a sort treats a tie.
        /// </summary>
        private Candidate Best(List<Candidate> list)
        {
            if (list.Count == 0)
            {
                return null;
            }

            bool anyCustom = false;
            double minReach = double.PositiveInfinity;

            foreach (Candidate candidate in list)
            {
                if (candidate.Kind == CadSnapKind.Custom)
                {
                    anyCustom = true;
                }

                if (candidate.Reach < minReach)
                {
                    minReach = candidate.Reach;
                }
            }

            double band = anyCustom ? minReach + Tolerance.EqualPoint : minReach;
            Candidate best = null;

            foreach (Candidate candidate in list)
            {
                if (best == null || Compare(candidate, best, anyCustom, band) < 0)
                {
                    best = candidate;
                }
            }

            return best;
        }

        private int Compare(Candidate a, Candidate b) => Compare(a, b, false, 0.0);

        private int Compare(Candidate a, Candidate b, bool anyCustom, double band)
        {
            // Where a plugin's point participates, every candidate within EqualPoint of the nearest reach ties on distance
            // (so a built-in point a rounding error off a custom one wins) while preserving a strict total order.
            int c;

            if (anyCustom)
            {
                bool aIn = a.Reach <= band;
                bool bIn = b.Reach <= band;
                c =
                    aIn != bIn ? (aIn ? -1 : 1)
                    : aIn ? 0
                    : a.Reach.CompareTo(b.Reach);
            }
            else
            {
                c = a.Reach.CompareTo(b.Reach);
            }

            if (c == 0)
            {
                c = a.Kind.CompareTo(b.Kind);
            }

            // Custom points tie by the order they were found in: snap loaded first, then entity, then the finder's order.
            if (c == 0 && a.Kind == CadSnapKind.Custom)
            {
                return a.Rank.CompareTo(b.Rank);
            }

            if (c == 0)
            {
                c = string.CompareOrdinal(a.Handle, b.Handle);
            }

            if (c == 0)
            {
                c = a.Point.X.CompareTo(b.Point.X);
            }

            return c != 0 ? c : a.Point.Y.CompareTo(b.Point.Y);
        }

        /// <summary>What <see cref="Gather"/> finds under the aperture.</summary>
        private sealed class Found
        {
            public List<Candidate> Near { get; } = new List<Candidate>();

            public List<Candidate> OnObject { get; } = new List<Candidate>();

            public List<Candidate> Nearest { get; } = new List<Candidate>();

            public List<Curve> Curves { get; } = new List<Curve>();

            /// <summary>The insertion points offered so far for each handle, so that the items of one reference offer them once.</summary>
            public Dictionary<string, InsertionOffer> Offered { get; } =
                new Dictionary<string, InsertionOffer>(StringComparer.Ordinal);

            /// <summary>The ends of lines and arcs near the cursor, gathered only while a point is acquired; null otherwise.</summary>
            public List<End> Ends { get; set; }
        }

        private sealed class Candidate
        {
            public Candidate(
                CadSnapKind kind,
                GeoPoint2 point,
                string handle,
                double reach,
                IReadOnlyList<IReadOnlyList<GeoPoint2>> tracks = null,
                object source = null,
                CadCustomSnap customSnap = null,
                int rank = 0,
                double? explicitZ = null,
                string secondHandle = null,
                bool secondHandleFirst = false
            )
            {
                Kind = kind;
                Point = point;
                Handle = handle;
                Reach = reach;
                Tracks = tracks;
                Source = source;
                CustomSnap = customSnap;
                Rank = rank;
                ExplicitZ = explicitZ;
                SecondHandle = secondHandle;
                SecondHandleFirst = secondHandleFirst;
            }

            /// <summary>The handle of the second entity for a two-entity snap (e.g. Apparent Intersection).</summary>
            public string SecondHandle { get; }

            /// <summary>Whether <see cref="SecondHandle"/> was clicked first before the object under the cursor.</summary>
            public bool SecondHandleFirst { get; }

            /// <summary>Explicit world Z when resolved across two skew entities (e.g. Apparent Intersection).</summary>
            public double? ExplicitZ { get; }

            /// <summary>The plugin's snap that gave a <see cref="CadSnapKind.Custom"/> point; null for the others.</summary>
            public CadCustomSnap CustomSnap { get; }

            /// <summary>The order a custom point was found in: by snap, then entity, then the finder's own order; breaks a tie between custom points.</summary>
            public int Rank { get; }

            public CadSnapKind Kind { get; }

            public GeoPoint2 Point { get; }

            public string Handle { get; }

            public double Reach { get; }

            public IReadOnlyList<IReadOnlyList<GeoPoint2>> Tracks { get; }

            public object Source { get; }
        }

        /// <summary>A straight segment (a radius below nought) or an arc, crossed with others for intersections.</summary>
        private sealed class Curve
        {
            private DisplayArc2 _arc;

            public GeoPoint2 A { get; private set; }

            public GeoPoint2 B { get; private set; }

            /// <summary>The way from <see cref="A"/> to <see cref="B"/>; of a line without end, its unit way exactly.</summary>
            public GeoVector2 Run { get; private set; }

            /// <summary>How far back along <see cref="Run"/> from <see cref="A"/> a straight curve reaches: nought for a segment and a ray, minus infinity for an xline.</summary>
            public double Least { get; private set; }

            /// <summary>How far on along <see cref="Run"/> from <see cref="A"/> a straight curve reaches: one for a segment, infinity for a ray and an xline.</summary>
            public double Most { get; private set; } = 1.0;

            /// <summary>Whether it is an XLINE or a RAY, whose <see cref="B"/> lies one unit along it from its base point.</summary>
            public bool IsEndless { get; private set; }

            public GeoPoint2 Center { get; private set; }

            public double Radius { get; private set; } = -1.0;

            public string Handle { get; private set; }

            /// <summary>How far the cursor lies from it.</summary>
            public double Reach { get; private set; }

            /// <summary>The point of a segment nearest the cursor; for an arc, see <see cref="NearestTo"/>.</summary>
            public GeoPoint2 Foot { get; private set; }

            /// <summary>Whether it is a piece of a curve drawn as a chain (a spline, an ellipse), whose run means nothing.</summary>
            public bool Sampled { get; private set; }

            /// <summary>The display item a piece of a sampled curve is of, null for another curve.</summary>
            public object Source { get; private set; }

            /// <summary>The number of the piece in its chain.</summary>
            public int Piece { get; private set; }

            /// <summary>The number of pieces of a closed chain, whose last runs on into its first; nought for an open one.</summary>
            public int ClosedPieces { get; private set; }

            public static Curve Segment(
                GeoPoint2 a,
                GeoPoint2 b,
                string handle,
                double reach,
                GeoPoint2 foot,
                bool sampled,
                object source = null,
                int piece = 0,
                int closedPieces = 0
            ) =>
                new Curve
                {
                    A = a,
                    B = b,
                    Run = b - a,
                    Handle = handle,
                    Reach = reach,
                    Foot = foot,
                    Sampled = sampled,
                    Source = source,
                    Piece = piece,
                    ClosedPieces = closedPieces,
                };

            public static Curve Ray(
                GeoPoint2 origin,
                GeoVector2 way,
                double least,
                string handle,
                double reach,
                GeoPoint2 foot,
                object source = null
            ) =>
                new Curve
                {
                    A = origin,
                    B = origin + way,
                    Run = way,
                    Least = least,
                    Most = double.PositiveInfinity,
                    IsEndless = true,
                    Handle = handle,
                    Reach = reach,
                    Foot = foot,
                    Source = source,
                };

            public static Curve Arc(DisplayArc2 arc, double reach) =>
                new Curve
                {
                    _arc = arc,
                    Center = new GeoPoint2(arc.Cx, arc.Cy),
                    Radius = arc.Radius,
                    Handle = arc.Handle,
                    Reach = reach,
                    Source = arc,
                };

            /// <summary>The point of the curve nearest a point: the foot on a segment, on an arc the point at its angle, else the nearer end.</summary>
            public GeoPoint2 NearestTo(GeoPoint2 cursor, Tolerance tolerance) =>
                _arc == null ? Foot : NearestOnArc(_arc, cursor, tolerance);

            public bool Covers(GeoPoint2 point, Tolerance tolerance) =>
                _arc == null || ArcCoversPoint(_arc, point.X, point.Y, tolerance);
        }
    }
}
