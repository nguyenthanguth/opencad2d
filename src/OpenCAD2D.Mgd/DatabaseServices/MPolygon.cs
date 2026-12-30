using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Enums;
using GeometryHelper.Geometry;
using OpenCAD2D.Colors;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Matrix3d = OpenCAD2D.Geometry.Matrix3d;
using Point2d = OpenCAD2D.Geometry.Point2d;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Tolerance = GeometryHelper.Tolerance;
using Vector2d = OpenCAD2D.Geometry.Vector2d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// Loops of polylines in one plane with their nesting, as AutoCAD's <c>MPolygon</c> answers questions of them: a box 100
    /// by 100 with a box 20 by 20 inside, balanced, has area 9600 and holds the point (5, 5) in its loop 0. It is for working
    /// out; it is not kept in a drawing yet.
    /// </summary>
    public class MPolygon : Entity
    {
        private readonly List<PolygonRing> _rings = new List<PolygonRing>();
        private double _elevation;
        private Vector3d _normal = Vector3d.ZAxis;
        private Vector2d _offset;
        private Color _patternColor;
        private bool _crossed;

        /// <summary>Makes a polygon of no loops, in no drawing.</summary>
        public MPolygon()
            : base(new DxfHatch()) { }

        private protected override RXClass Kind => RXClasses.Named("AcDbMPolygon");

        private DxfHatch Fill => (DxfHatch)Dxf;

        /// <summary>Gets the number of loops.</summary>
        public virtual int NumMPolygonLoops => _rings.Count;

        /// <summary>
        /// Gets the area: of the loops counted out less those counted in. Loops are all counted out until
        /// <see cref="BalanceTree"/>.
        /// </summary>
        public virtual double Area => _rings.Sum(r => r.Direction == LoopDirection.Interior ? -r.Area : r.Area);

        /// <summary>Gets the length of all the loops.</summary>
        public virtual double Perimeter => _rings.Sum(r => r.Length);

        /// <summary>Gets or sets the height of the polygon's plane above the origin.</summary>
        public virtual double Elevation
        {
            get => _elevation;
            set
            {
                RequireWrite();
                _elevation = value;
            }
        }

        /// <summary>Gets or sets the normal of the polygon's plane.</summary>
        public virtual Vector3d Normal
        {
            get => _normal;
            set
            {
                RequireWrite();
                _normal = value.GetNormal();
            }
        }

        /// <summary>Gets whether no loops were found to cross when the tree was last balanced.</summary>
        public virtual bool IsBalanced => !_crossed;

        /// <summary>Gets the middle of the polygon's box once the tree is balanced; (0, 0) before.</summary>
        public virtual Vector2d OffsetVector => _offset;

        /// <summary>
        /// Adds a circle's loop. A loop that crosses itself is refused, and one that crosses another too where asked.
        /// </summary>
        /// <param name="circle">The circle.</param>
        /// <param name="excludeCrossing">Whether a loop that crosses another is refused.</param>
        /// <param name="tolerance">How near is touching.</param>
        public virtual void AppendLoopFromBoundary(Circle circle, bool excludeCrossing, double tolerance)
        {
            ArgumentNullException.ThrowIfNull(circle);
            Point3d center = circle.Center;
            double r = circle.Radius;
            var ring = new PolygonRing(
                new[]
                {
                    (new Point2d(center.X + r, center.Y), 1.0),
                    (new Point2d(center.X - r, center.Y), 1.0),
                    (new Point2d(center.X + r, center.Y), 1.0),
                }
            );
            Add(_rings.Count, ring, excludeCrossing, tolerance);
        }

        /// <summary>
        /// Adds a closed polyline's loop. A corner nearer to the one before than the tolerance is one with it, as in AutoCAD
        /// 2021: a box whose corner (10, 0) is written twice has four corners.
        /// </summary>
        /// <param name="polyline">The polyline, closed.</param>
        /// <param name="excludeCrossing">Whether a loop that crosses another is refused.</param>
        /// <param name="tolerance">How near is touching.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for an open one, eAmbiguousInput for one that crosses.</exception>
        public virtual void AppendLoopFromBoundary(Polyline polyline, bool excludeCrossing, double tolerance)
        {
            ArgumentNullException.ThrowIfNull(polyline);

            if (!polyline.Closed)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            var vertices = Enumerable
                .Range(0, polyline.NumberOfVertices)
                .Select(i => (polyline.GetPoint2dAt(i), polyline.GetBulgeAt(i)))
                .ToList();
            Add(_rings.Count, PolygonRing.Closing(vertices, Near(tolerance)), excludeCrossing, tolerance);
        }

        /// <summary>Adds the loop of a closed 2D polyline.</summary>
        /// <param name="polyline2d">The polyline, closed.</param>
        /// <param name="excludeCrossing">Whether a loop that crosses another is refused.</param>
        /// <param name="tolerance">How near is touching.</param>
        public virtual void AppendLoopFromBoundary(Polyline2d polyline2d, bool excludeCrossing, double tolerance)
        {
            ArgumentNullException.ThrowIfNull(polyline2d);

            if (polyline2d.Dxf is not DxfPolyline2d source || !source.Closed)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            var vertices = source
                .Cast<DxfVertex2d>()
                .Select(v => (new Point2d(v.Position.X, v.Position.Y), v.Bulge))
                .ToList();
            Add(_rings.Count, PolygonRing.Closing(vertices, Near(tolerance)), excludeCrossing, tolerance);
        }

        /// <summary>Adds a loop.</summary>
        /// <param name="mpolygonLoop">The loop.</param>
        /// <param name="excludeCrossing">Whether a loop that crosses another is refused.</param>
        /// <param name="tolerance">How near is touching.</param>
        public virtual void AppendMPolygonLoop(MPolygonLoop mpolygonLoop, bool excludeCrossing, double tolerance) =>
            InsertMPolygonLoopAt(_rings.Count, mpolygonLoop, excludeCrossing, tolerance);

        /// <summary>Puts a loop in before another.</summary>
        /// <param name="loopIndex">From 0 to the number of loops.</param>
        /// <param name="mpolygonLoop">The loop.</param>
        /// <param name="excludeCrossing">Whether a loop that crosses another is refused.</param>
        /// <param name="tolerance">How near is touching.</param>
        public virtual void InsertMPolygonLoopAt(
            int loopIndex,
            MPolygonLoop mpolygonLoop,
            bool excludeCrossing,
            double tolerance
        )
        {
            ArgumentNullException.ThrowIfNull(mpolygonLoop);

            if (loopIndex < 0 || loopIndex > _rings.Count || mpolygonLoop.Count == 0)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            Add(loopIndex, PolygonRing.Of(mpolygonLoop), excludeCrossing, tolerance);
        }

        /// <summary>Takes a loop out.</summary>
        /// <param name="loopIndex">From 0.</param>
        public virtual void RemoveMPolygonLoopAt(int loopIndex)
        {
            RequireWrite();
            _rings.RemoveAt(Check(loopIndex));
        }

        /// <summary>Makes the polygon of loops, directions given by their nesting.</summary>
        /// <param name="mpolygonLoops">The loops.</param>
        /// <param name="excludeCrossing">Whether a loop that crosses another is refused.</param>
        /// <param name="tolerance">How near is touching.</param>
        public virtual void CreateLoops(MPolygonLoopCollection mpolygonLoops, bool excludeCrossing, double tolerance)
        {
            ArgumentNullException.ThrowIfNull(mpolygonLoops);

            foreach (MPolygonLoop loop in mpolygonLoops)
            {
                AppendMPolygonLoop(loop, excludeCrossing, tolerance);
            }

            Direct();
        }

        /// <summary>Makes the polygon of closed polylines and circles of a drawing, directions given by their nesting.</summary>
        /// <param name="ids">The boundaries.</param>
        /// <param name="excludeCrossing">Whether a loop that crosses another is refused.</param>
        /// <param name="tolerance">How near is touching.</param>
        public virtual void CreateLoopsFromBoundaries(ObjectIdCollection ids, bool excludeCrossing, double tolerance)
        {
            ArgumentNullException.ThrowIfNull(ids);

            foreach (ObjectId id in ids)
            {
                using Entity boundary = id.Database?.Find(id.Number) switch
                {
                    DxfCircle => new Circle(id.Database, id.Number),
                    DxfPolyline => new Polyline(id.Database, id.Number),
                    _ => throw new Exception(ErrorStatus.InvalidInput),
                };

                if (boundary is Circle circle)
                {
                    AppendLoopFromBoundary(circle, excludeCrossing, tolerance);
                }
                else
                {
                    AppendLoopFromBoundary((Polyline)boundary, excludeCrossing, tolerance);
                }
            }

            Direct();
        }

        /// <summary>
        /// Counts each loop out or in by how deep it lies in the others, and takes the middle of the box as the offset.
        /// </summary>
        public virtual void BalanceTree()
        {
            RequireWrite();

            if (_rings.Count == 0)
            {
                return;
            }

            Direct();
            _crossed = IncludesTouchingLoops(Tolerance.Default.EqualPoint);
            Extents3d box = GeometricExtents;
            _offset = new Vector2d((box.MinPoint.X + box.MaxPoint.X) / 2.0, (box.MinPoint.Y + box.MaxPoint.Y) / 2.0);
        }

        /// <summary>Does what <see cref="BalanceTree"/> does.</summary>
        public virtual void BalanceDisplay() => BalanceTree();

        /// <summary>Gets whether a loop is counted out or in.</summary>
        /// <param name="index">From 0.</param>
        /// <returns>The direction.</returns>
        public virtual LoopDirection GetLoopDirection(int index) => _rings[Check(index)].Direction;

        /// <summary>Counts a loop out or in.</summary>
        /// <param name="index">From 0.</param>
        /// <param name="dir">The direction.</param>
        public virtual void SetLoopDirection(int index, LoopDirection dir)
        {
            RequireWrite();
            _rings[Check(index)].Direction = dir;
        }

        /// <summary>Gets a loop.</summary>
        /// <param name="loopIndex">From 0.</param>
        /// <returns>A copy of its vertices, the first again at the end.</returns>
        public virtual MPolygonLoop GetMPolygonLoopAt(int loopIndex)
        {
            var loop = new MPolygonLoop();

            foreach ((Point2d point, double bulge) in _rings[Check(loopIndex)].Vertices)
            {
                loop.Add(new BulgeVertex(point, bulge));
            }

            return loop;
        }

        /// <summary>Gets the innermost loop a loop lies in.</summary>
        /// <param name="curLoop">From 0.</param>
        /// <returns>Its index, -1 for a loop in none, -2 for no such loop.</returns>
        public virtual int GetParentLoop(int curLoop)
        {
            if (curLoop < 0 || curLoop >= _rings.Count)
            {
                return -2;
            }

            int parent = -1;

            for (int i = 0; i < _rings.Count; i++)
            {
                if (i != curLoop && Holds(i, curLoop) && (parent < 0 || _rings[i].Area < _rings[parent].Area))
                {
                    parent = i;
                }
            }

            return parent;
        }

        /// <summary>Gets the loops that lie in a loop, however deep.</summary>
        /// <param name="curLoop">From 0.</param>
        /// <returns>Their indices.</returns>
        public virtual IntegerCollection GetChildLoops(int curLoop)
        {
            Check(curLoop);
            var children = new IntegerCollection();

            for (int i = 0; i < _rings.Count; i++)
            {
                for (int up = GetParentLoop(i); up >= 0; up = GetParentLoop(up))
                {
                    if (up == curLoop)
                    {
                        children.Add(i);
                        break;
                    }
                }
            }

            return children;
        }

        /// <summary>
        /// Gets the innermost loop that holds a point, its edge counted in where the tolerance is above 0; nothing for a point
        /// outside all. The height of the point is not looked at.
        /// </summary>
        /// <param name="worldPoint">The point.</param>
        /// <param name="tolerance">How near an edge is on it.</param>
        /// <returns>The indices of the loops.</returns>
        public virtual IntegerCollection IsPointInsideMPolygon(Point3d worldPoint, double tolerance)
        {
            GeoPoint2 point = InPlane(worldPoint);
            Tolerance near = Near(tolerance);
            List<int> holding = Enumerable
                .Range(0, _rings.Count)
                .Where(i =>
                    _rings[i].Shape is { } shape
                    && shape.Locate(point, near) is var at
                    && (at == PointLocation.Inside || (at == PointLocation.OnSide && tolerance > 0.0))
                )
                .ToList();
            var result = new IntegerCollection();

            foreach (int i in holding.Where(i => !holding.Any(other => other != i && Holds(i, other))))
            {
                result.Add(i);
            }

            return result;
        }

        /// <summary>Gets whether a point is on a loop.</summary>
        /// <param name="worldPoint">The point.</param>
        /// <param name="loopIndex">The loop.</param>
        /// <param name="tolerance">How near is on it.</param>
        /// <returns>True where it is.</returns>
        public virtual bool IsPointOnLoopBoundary(Point3d worldPoint, int loopIndex, double tolerance) =>
            _rings[Check(loopIndex)].Shape is { } shape
            && tolerance > 0.0
            && shape.Locate(InPlane(worldPoint), Near(tolerance)) == PointLocation.OnSide;

        /// <summary>Gets the loop whose edge is nearest a point.</summary>
        /// <param name="worldPoint">The point.</param>
        /// <returns>Its index, -1 where there is no loop.</returns>
        public virtual int GetClosestLoopTo(Point3d worldPoint)
        {
            GeoPoint2 point = InPlane(worldPoint);
            int best = -1;
            double least = double.MaxValue;

            for (int i = 0; i < _rings.Count; i++)
            {
                if (_rings[i].Shape is { } shape)
                {
                    double distance = point.DistanceTo(shape.GetClosestPointOnBoundary(point));

                    if (distance < least)
                    {
                        (best, least) = (i, distance);
                    }
                }
            }

            return best;
        }

        /// <summary>Gets whether two loops cross or touch.</summary>
        /// <param name="tolerance">How near is touching.</param>
        /// <returns>True where they do.</returns>
        public virtual bool IncludesTouchingLoops(double tolerance)
        {
            Tolerance near = Near(tolerance);

            for (int i = 0; i < _rings.Count; i++)
            {
                for (int j = i + 1; j < _rings.Count; j++)
                {
                    if (_rings[i].Shape is { } a && _rings[j].Shape is { } b && a.GetIntersections(b, near).Length > 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Gets whether a loop crosses or touches a loop of the polygon.</summary>
        /// <param name="mpolygonLoop">The loop.</param>
        /// <param name="tolerance">How near is touching.</param>
        /// <returns>True where it does.</returns>
        public virtual bool LoopCrossesMPolygon(MPolygonLoop mpolygonLoop, double tolerance) =>
            LoopCrossesMPolygon(mpolygonLoop, tolerance, false).Count > 0;

        /// <summary>Gets where a loop crosses or touches the loops of the polygon.</summary>
        /// <param name="mpolygonLoop">The loop.</param>
        /// <param name="tolerance">How near is touching.</param>
        /// <param name="findAll">Whether to go on after the first.</param>
        /// <returns>Each crossing: the point, the polygon's loop and the edge of the loop given.</returns>
        public virtual MPolygonCrossingCollection LoopCrossesMPolygon(
            MPolygonLoop mpolygonLoop,
            double tolerance,
            bool findAll
        )
        {
            ArgumentNullException.ThrowIfNull(mpolygonLoop);
            var found = new MPolygonCrossingCollection();
            Tolerance near = Near(tolerance);
            PolygonRing given = PolygonRing.Of(mpolygonLoop);

            for (int i = 0; i < _rings.Count; i++)
            {
                for (int e = 0; e < given.EdgeCount; e++)
                {
                    for (int f = 0; f < _rings[i].EdgeCount; f++)
                    {
                        foreach (GeoPoint2 p in given.Edge(e).GetIntersections(_rings[i].Edge(f), near))
                        {
                            found.Note(p, i, e, near);

                            if (!findAll && found.Count > 0)
                            {
                                return found;
                            }
                        }
                    }
                }
            }

            return found;
        }

        /// <summary>Gives the polygon a pattern.</summary>
        /// <param name="patType">Where the pattern comes from.</param>
        /// <param name="patName">Its name.</param>
        public virtual void SetPattern(HatchPatternType patType, string patName)
        {
            RequireWrite();
            using var hatch = new Hatch();
            hatch.SetHatchPattern(patType, patName);
            _patterned = true;
            Change<DxfHatch>(h => h.SetHatchPattern((DxfHatchPatternType)patType, hatch.PatternName));

            if (hatch.NumberOfPatternDefinitions > 0 && !hatch.IsSolidFill)
            {
                var lines = Enumerable
                    .Range(0, hatch.NumberOfPatternDefinitions)
                    .Select(i => hatch.GetPatternDefinitionAt(i))
                    .Select(d => new DxfPatternDefinition(
                        d.Angle,
                        d.BaseX,
                        d.BaseY,
                        d.OffsetX,
                        d.OffsetY,
                        d.GetDashes().Cast<double>().ToArray()
                    ))
                    .ToList();
                Change<DxfHatch>(h => h.SetPatternDefinitions(lines));
            }
        }

        /// <summary>Gets the name of the pattern, empty before one is set.</summary>
        public virtual string PatternName => _patterned ? Fill.PatternName : string.Empty;

        private bool _patterned;

        /// <summary>Gets where the pattern comes from.</summary>
        public virtual HatchPatternType PatternType =>
            PatternName.Length == 0 ? HatchPatternType.UserDefined : (HatchPatternType)Fill.PatternType;

        /// <summary>Gets or sets the scale of the pattern.</summary>
        public virtual double PatternScale
        {
            get => Fill.IsSolidFill ? 1.0 : Fill.PatternScale;
            set => Change<DxfHatch>(h => h.PatternScale = value);
        }

        /// <summary>Gets or sets the angle of the pattern, in radians.</summary>
        public virtual double PatternAngle
        {
            get => Fill.IsSolidFill ? 0.0 : Fill.PatternAngle;
            set => Change<DxfHatch>(h => h.PatternAngle = value);
        }

        /// <summary>Gets or sets the spacing of the lines of a user's pattern.</summary>
        public virtual double PatternSpace
        {
            get => PatternScale;
            set => PatternScale = value;
        }

        /// <summary>Gets or sets whether a user's pattern is drawn twice.</summary>
        public virtual bool PatternDouble
        {
            get => !Fill.IsSolidFill && Fill.PatternDouble;
            set => Change<DxfHatch>(h => h.PatternDouble = value);
        }

        /// <summary>Gets or sets the colour of the pattern's lines; by layer before one is set.</summary>
        public virtual Color PatternColor
        {
            get => _patternColor ?? Color.FromColorIndex(ColorMethod.ByLayer, 256);
            set
            {
                RequireWrite();
                _patternColor = value;
            }
        }

        /// <summary>Gets the number of lines of the pattern's definition.</summary>
        public virtual int NumPatternDefinitions => Fill.NumberOfPatternDefinitions;

        /// <summary>Gets a line of the pattern's definition.</summary>
        /// <param name="index">From 0.</param>
        /// <returns>The line.</returns>
        public virtual PatternDefinition GetPatternDefinitionAt(int index)
        {
            if (index < 0 || index >= NumPatternDefinitions)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            DxfPatternDefinition line = Fill.GetPatternDefinitionAt(index);
            var dashes = new DoubleCollection();

            foreach (double dash in line.GetDashes())
            {
                dashes.Add(dash);
            }

            return new PatternDefinition(
                line.Angle,
                new Point2d(line.BaseX, line.BaseY),
                new Point2d(line.OffsetX, line.OffsetY),
                dashes
            );
        }

        /// <summary>Gets the box of the loops.</summary>
        /// <exception cref="Runtime.Exception">eInvalidExtents for a polygon of no loops.</exception>
        public override Extents3d GeometricExtents
        {
            get
            {
                if (_rings.Count == 0)
                {
                    throw new Exception(ErrorStatus.InvalidExtents);
                }

                var box = new Extents3d();

                foreach (Polyline line in Outlines())
                {
                    box.AddExtents(line.GeometricExtents);
                }

                return box;
            }
        }

        /// <summary>Gets the plane of the polygon.</summary>
        /// <returns>The plane.</returns>
        public override Plane GetPlane() => new Plane(Point3d.Origin + _normal * _elevation, _normal);

        // The loops as polylines, which is what AutoCAD 2021 explodes a polygon into.
        internal IEnumerable<Polyline> Outlines()
        {
            foreach (PolygonRing ring in _rings)
            {
                var line = new Polyline();
                int count = ring.Vertices.Count;
                bool closed = ring.Closed;

                for (int i = 0; i < count - (closed ? 1 : 0); i++)
                {
                    line.AddVertexAt(i, ring.Vertices[i].Point, ring.Vertices[i].Bulge, 0, 0);
                }

                line.Closed = closed;
                line.Elevation = _elevation;
                line.Normal = _normal;
                yield return line;
            }
        }

        internal void Moved(Matrix3d by) => Transformed(by);

        // The point of the loops' plane under a world point, straight along the normal.
        private GeoPoint2 InPlane(Point3d world)
        {
            Point3d flat = world.TransformBy(Matrix3d.WorldToPlane(_normal));
            return new GeoPoint2(flat.X, flat.Y);
        }

        // The loops are in the coordinates of their plane, which moves with them. A reflection of the plane in itself runs
        // the loops the other way round, their arcs as they were: AutoCAD 2021 gives this.
        private protected override void Transformed(Matrix3d by)
        {
            Vector3d normal = _normal.TransformBy(by).GetNormal();
            Matrix3d map = Matrix3d.WorldToPlane(normal) * by * Matrix3d.PlaneToWorld(_normal);
            Point3d origin = new Point3d(0, 0, _elevation).TransformBy(map);
            Vector3d x = Vector3d.XAxis.TransformBy(map);
            Vector3d y = Vector3d.YAxis.TransformBy(map);
            bool reflected = x.X * y.Y - x.Y * y.X < 0.0;

            Point2d At(Point2d p)
            {
                Point3d moved = new Point3d(p.X, p.Y, _elevation).TransformBy(map);
                return new Point2d(moved.X, moved.Y);
            }

            foreach (PolygonRing ring in _rings)
            {
                ring.Move(At, reflected);
            }

            if (_offset.Length > 0.0)
            {
                _offset = At(new Point2d(_offset.X, _offset.Y)).GetAsVector();
            }

            _elevation = origin.Z;
            _normal = normal;
        }

        private protected override DBObject AsCopied(DBObject copy)
        {
            // The library copies the pattern alone; the loops are the wrapper's own.
            var polygon = new MPolygon();
            polygon.Took(this);
            polygon.Remake((DxfHatch)copy.Dxf);
            return polygon;
        }

        private protected override void Took(DBObject source)
        {
            if (source is not MPolygon other)
            {
                return;
            }

            _elevation = other._elevation;
            _normal = other._normal;
            _offset = other._offset;
            _crossed = other._crossed;
            _patternColor = other._patternColor;
            _patterned = other._patterned;
            List<PolygonRing> rings = other._rings.Select(r => r.Copy()).ToList();
            _rings.Clear();
            _rings.AddRange(rings);
        }

        private static Tolerance Near(double tolerance) =>
            new Tolerance(Math.Max(tolerance, 1e-10), Tolerance.Default.EqualVector);

        private int Check(int index) =>
            index >= 0 && index < _rings.Count ? index : throw new Exception(ErrorStatus.InvalidInput);

        // Whether the loop at "outer" has a point of the loop at "inner" strictly inside, and is the larger.
        private bool Holds(int outer, int inner)
        {
            if (_rings[outer].Shape is not { } shape || _rings[inner].Shape is not { } other)
            {
                return false;
            }

            if (shape.Area < other.Area)
            {
                return false;
            }

            for (int i = 0; i < _rings[inner].EdgeCount; i++)
            {
                GeoEdge2 edge = _rings[inner].Edge(i);

                foreach (GeoPoint2 point in new[] { edge.StartPoint, edge.MidPoint })
                {
                    PointLocation at = shape.Locate(point);

                    if (at != PointLocation.OnSide)
                    {
                        return at == PointLocation.Inside;
                    }
                }
            }

            // All of it on the other's edge: the later of two loops alike is the inner one.
            return shape.Area > other.Area || outer < inner;
        }

        private void Direct()
        {
            for (int i = 0; i < _rings.Count; i++)
            {
                int depth = 0;

                for (int up = GetParentLoop(i); up >= 0; up = GetParentLoop(up))
                {
                    depth++;
                }

                _rings[i].Direction = depth % 2 == 0 ? LoopDirection.Exterior : LoopDirection.Interior;
            }
        }

        private void Add(int at, PolygonRing ring, bool excludeCrossing, double tolerance)
        {
            RequireWrite();
            Tolerance near = Near(tolerance);

            if (ring.CrossingsOfItself(near).Count > 0)
            {
                throw new Exception(ErrorStatus.AmbiguousInput);
            }

            if (
                excludeCrossing
                && ring.Shape is { } made
                && _rings.Any(r => r.Shape is { } other && made.GetIntersections(other, near).Length > 0)
            )
            {
                throw new Exception(ErrorStatus.AmbiguousInput);
            }

            _rings.Insert(at, ring);
        }
    }

    // One loop: the vertices as they are read back, the first again at the end of a closed one.
    internal sealed class PolygonRing
    {
        private GeoPolygonArc2 _shape;
        private bool _shaped;

        internal PolygonRing(IEnumerable<(Point2d Point, double Bulge)> vertices) => Vertices = vertices.ToList();

        internal List<(Point2d Point, double Bulge)> Vertices { get; private set; }

        internal LoopDirection Direction { get; set; }

        internal bool Closed => Vertices.Count > 1 && Vertices[0].Point.IsEqualTo(Vertices[^1].Point);

        internal int EdgeCount => Vertices.Count - 1;

        internal static PolygonRing Closing(List<(Point2d Point, double Bulge)> vertices, Tolerance near)
        {
            // A segment shorter than the tolerance is no segment; one of more than half a turn is long however near its ends.
            bool Short((Point2d Point, double Bulge) from, Point2d to) =>
                Math.Abs(from.Bulge) <= 1.0 && from.Point.ToGeo().DistanceTo(to.ToGeo()) <= near.EqualPoint;

            var kept = new List<(Point2d Point, double Bulge)>();

            foreach ((Point2d Point, double Bulge) vertex in vertices)
            {
                if (kept.Count > 0 && Short(kept[^1], vertex.Point))
                {
                    kept[^1] = (kept[^1].Point, vertex.Bulge);
                }
                else
                {
                    kept.Add(vertex);
                }
            }

            while (kept.Count > 1 && Short(kept[^1], kept[0].Point))
            {
                kept.RemoveAt(kept.Count - 1);
            }

            if (kept.Count > 0)
            {
                kept.Add(kept[0]);
            }

            return new PolygonRing(kept);
        }

        internal static PolygonRing Of(MPolygonLoop loop) =>
            new PolygonRing(Enumerable.Range(0, loop.Count).Select(i => (loop[i].Vertex, loop[i].Bulge)));

        internal GeoEdge2 Edge(int index) =>
            new GeoEdge2(Vertices[index].Point.ToGeo(), Vertices[index + 1].Point.ToGeo(), Vertices[index].Bulge);

        // The loop as the library's polygon; null for one that is open or encloses nothing.
        internal GeoPolygonArc2 Shape
        {
            get
            {
                if (!_shaped)
                {
                    _shaped = true;
                    _shape = Closed ? Made() : null;
                }

                return _shape;
            }
        }

        internal double Area => Shape?.Area ?? 0.0;

        internal double Length => Enumerable.Range(0, Math.Max(0, EdgeCount)).Sum(i => Edge(i).Length);

        private GeoPolygonArc2 Made()
        {
            var points = new List<GeoPoint2>();
            var bulges = new List<double>();

            for (int i = 0; i < EdgeCount; i++)
            {
                points.Add(Vertices[i].Point.ToGeo());
                bulges.Add(Vertices[i].Bulge);
            }

            // A circle's two half turns are given a vertex more, which the library's polygon has to have.
            if (points.Count == 2 && (bulges[0] != 0.0 || bulges[1] != 0.0))
            {
                for (int i = 1; i >= 0; i--)
                {
                    GeoEdge2 edge = Edge(i);
                    double half = bulges[i] / (1.0 + Math.Sqrt(1.0 + bulges[i] * bulges[i]));
                    points.Insert(i + 1, edge.MidPoint);
                    bulges[i] = half;
                    bulges.Insert(i + 1, half);
                }
            }

            try
            {
                return new GeoPolygonArc2(points, bulges);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        internal List<GeoPoint2> CrossingsOfItself(Tolerance near)
        {
            var found = new List<GeoPoint2>();
            int count = EdgeCount;
            var edges = new (GeoEdge2 Edge, GeoPoint2 Middle, double Reach)[Math.Max(0, count)];

            for (int i = 0; i < count; i++)
            {
                edges[i] = Bounded(Edge(i));
            }

            for (int i = 0; i < count; i++)
            {
                for (int j = i + 2; j < count; j++)
                {
                    // The last edge and the first are neighbours in a closed loop.
                    if (i == 0 && j == count - 1 && Closed)
                    {
                        continue;
                    }

                    // Edges whose circles stand apart cannot meet: a loop of 5,000 corners is otherwise most of a second.
                    double apart = edges[i].Reach + edges[j].Reach + near.EqualPoint;

                    if (
                        Math.Abs(edges[i].Middle.X - edges[j].Middle.X) <= apart
                        && Math.Abs(edges[i].Middle.Y - edges[j].Middle.Y) <= apart
                    )
                    {
                        found.AddRange(edges[i].Edge.GetIntersections(edges[j].Edge, near));
                    }
                }
            }

            return found;
        }

        // The edge with a circle that holds all of it: on the chord up to half a turn, twice the arc's radius beyond.
        private static (GeoEdge2 Edge, GeoPoint2 Middle, double Reach) Bounded(GeoEdge2 edge)
        {
            GeoPoint2 start = edge.StartPoint;
            GeoPoint2 end = edge.EndPoint;
            var middle = new GeoPoint2((start.X + end.X) / 2.0, (start.Y + end.Y) / 2.0);
            double chord = start.DistanceTo(end);
            double bulge = Math.Abs(edge.Bulge);
            double reach = bulge <= 1.0 ? chord / 2.0 : chord * (1.0 + bulge * bulge) / (2.0 * bulge);
            return (edge, middle, reach);
        }

        internal void Move(Func<Point2d, Point2d> at, bool reversed)
        {
            var moved = Vertices.Select(v => (Point: at(v.Point), v.Bulge)).ToList();

            if (reversed)
            {
                // Read backwards, each vertex takes the bulge of the segment that now starts at it.
                int count = moved.Count;
                moved = Enumerable
                    .Range(0, count)
                    .Select(i => (moved[count - 1 - i].Point, i < count - 1 ? moved[count - 2 - i].Bulge : 0.0))
                    .ToList();
            }

            Vertices = moved;
            _shaped = false;
        }

        internal PolygonRing Copy() => new PolygonRing(Vertices) { Direction = Direction };
    }

    /// <summary>A loop of an <see cref="MPolygon"/>, as AutoCAD's <c>MPolygonLoop</c>.</summary>
    public sealed class MPolygonLoop : BulgeVertexCollection
    {
        /// <summary>Makes a loop of no vertices.</summary>
        public MPolygonLoop() { }

        /// <summary>Gets whether a loop crosses itself.</summary>
        /// <param name="mpolygonLoop">The loop asked about.</param>
        /// <param name="tolerance">How near is crossing.</param>
        /// <returns>True where it does.</returns>
        public bool LoopCrossesItself(MPolygonLoop mpolygonLoop, double tolerance) =>
            LoopCrossesItself(mpolygonLoop, tolerance, false).Count > 0;

        /// <summary>Gets where a loop crosses itself.</summary>
        /// <param name="mpolygonLoop">The loop asked about.</param>
        /// <param name="tolerance">How near is crossing.</param>
        /// <param name="findAll">Whether to go on after the first.</param>
        /// <returns>The crossings, their loop -1.</returns>
        public MPolygonCrossingCollection LoopCrossesItself(MPolygonLoop mpolygonLoop, double tolerance, bool findAll)
        {
            ArgumentNullException.ThrowIfNull(mpolygonLoop);
            var found = new MPolygonCrossingCollection();
            var near = new Tolerance(Math.Max(tolerance, 1e-10), Tolerance.Default.EqualVector);

            foreach (GeoPoint2 p in PolygonRing.Of(mpolygonLoop).CrossingsOfItself(near))
            {
                found.Note(p, -1, 0, near);

                if (!findAll)
                {
                    break;
                }
            }

            return found;
        }
    }

    /// <summary>A list of loops, as AutoCAD's <c>MPolygonLoopCollection</c>.</summary>
    public class MPolygonLoopCollection : CollectionBase
    {
        /// <summary>Makes a list of no loops.</summary>
        public MPolygonLoopCollection() { }

        /// <summary>Gets or sets a loop.</summary>
        /// <param name="index">From 0.</param>
        public MPolygonLoop this[int index]
        {
            get => (MPolygonLoop)InnerList[index];
            set => List[index] = value;
        }

        /// <summary>Adds a loop at the end.</summary>
        /// <param name="value">The loop.</param>
        /// <returns>Its index.</returns>
        public int Add(MPolygonLoop value) => List.Add(value);

        /// <summary>Puts a loop in before an index.</summary>
        /// <param name="index">From 0 to the count.</param>
        /// <param name="value">The loop.</param>
        public void Insert(int index, MPolygonLoop value) => List.Insert(index, value);

        /// <summary>Takes a loop out; one that is not there changes nothing.</summary>
        /// <param name="value">The loop.</param>
        public void Remove(MPolygonLoop value)
        {
            int index = InnerList.IndexOf(value);

            if (index >= 0)
            {
                RemoveAt(index);
            }
        }

        /// <summary>Gets whether a loop is in the list.</summary>
        /// <param name="value">The loop.</param>
        /// <returns>True where it is.</returns>
        public bool Contains(MPolygonLoop value) => InnerList.Contains(value);

        /// <summary>Gets where a loop is in the list.</summary>
        /// <param name="value">The loop.</param>
        /// <returns>The index, -1 where it is not there.</returns>
        public int IndexOf(MPolygonLoop value) => InnerList.IndexOf(value);

        /// <summary>Copies the loops into an array.</summary>
        /// <param name="Arr">The array.</param>
        /// <param name="index">Where the first goes.</param>
        public void CopyTo(MPolygonLoop[] Arr, int index) => InnerList.CopyTo(Arr, index);

        /// <summary>Takes anything, as AutoCAD's list does.</summary>
        /// <param name="value">What is put in.</param>
        protected override void OnValidate(object value) { }
    }

    /// <summary>A crossing of loops, as AutoCAD's <c>MPolygonCrossing</c>.</summary>
    public sealed class MPolygonCrossing : DisposableWrapper
    {
        /// <summary>Makes a crossing of nothing.</summary>
        public MPolygonCrossing() { }

        /// <summary>Gets or sets the point.</summary>
        public Point2d CrossingPoint { get; set; }

        /// <summary>Gets or sets the loop crossed, -1 for a loop's own.</summary>
        public int LoopIndex { get; set; } = -1;

        /// <summary>Gets or sets the edge.</summary>
        public int EdgeIndex { get; set; } = -1;
    }

    /// <summary>A list of crossings, as AutoCAD's <c>MPolygonCrossingCollection</c>.</summary>
    public sealed class MPolygonCrossingCollection : DisposableWrapper, IList
    {
        private readonly List<MPolygonCrossing> _items = new List<MPolygonCrossing>();

        /// <summary>Makes a list of no crossings.</summary>
        public MPolygonCrossingCollection() { }

        /// <summary>Gets how many there are.</summary>
        public int Count => _items.Count;

        /// <summary>Gets whether the size is fixed: false.</summary>
        public bool IsFixedSize => false;

        /// <summary>Gets whether the list is read only: false.</summary>
        public bool IsReadOnly => false;

        /// <summary>Gets whether the list is safe across threads: false.</summary>
        public bool IsSynchronized => false;

        /// <summary>Gets the object to lock on.</summary>
        public object SyncRoot => this;

        /// <summary>Gets or sets a crossing; AutoCAD 2021 writes <c>crossings[i]</c>.</summary>
        /// <param name="index">From 0.</param>
        [IndexerName("BUGG")]
        public MPolygonCrossing this[int index]
        {
            get => _items[index];
            set => _items[index] = value;
        }

        object IList.this[int index]
        {
            get => _items[index];
            set => _items[index] = (MPolygonCrossing)value;
        }

        /// <summary>Adds a crossing.</summary>
        /// <param name="value">The crossing.</param>
        /// <returns>Its index.</returns>
        public int Add(MPolygonCrossing value)
        {
            _items.Add(value);
            return _items.Count - 1;
        }

        /// <summary>Adds a crossing.</summary>
        /// <param name="value">The crossing.</param>
        /// <returns>Its index.</returns>
        public int Add(object value) => Add((MPolygonCrossing)value);

        /// <summary>Takes every crossing out.</summary>
        public void Clear() => _items.Clear();

        /// <summary>Gets whether a crossing is in the list.</summary>
        /// <param name="value">The crossing.</param>
        /// <returns>True where it is.</returns>
        public bool Contains(MPolygonCrossing value) => _items.Contains(value);

        /// <summary>Gets whether a crossing is in the list.</summary>
        /// <param name="value">The crossing.</param>
        /// <returns>True where it is.</returns>
        public bool Contains(object value) => value is MPolygonCrossing one && Contains(one);

        /// <summary>Gets where a crossing is.</summary>
        /// <param name="value">The crossing.</param>
        /// <returns>The index, -1 where it is not there.</returns>
        public int IndexOf(MPolygonCrossing value) => _items.IndexOf(value);

        /// <summary>Gets where a crossing is.</summary>
        /// <param name="value">The crossing.</param>
        /// <returns>The index, -1 where it is not there.</returns>
        public int IndexOf(object value) => value is MPolygonCrossing one ? IndexOf(one) : -1;

        /// <summary>Puts a crossing in.</summary>
        /// <param name="index">From 0 to the count.</param>
        /// <param name="value">The crossing.</param>
        public void Insert(int index, MPolygonCrossing value) => _items.Insert(index, value);

        /// <summary>Puts a crossing in.</summary>
        /// <param name="index">From 0 to the count.</param>
        /// <param name="value">The crossing.</param>
        public void Insert(int index, object value) => Insert(index, (MPolygonCrossing)value);

        /// <summary>Takes a crossing out.</summary>
        /// <param name="value">The crossing.</param>
        public void Remove(MPolygonCrossing value) => _items.Remove(value);

        /// <summary>Takes a crossing out.</summary>
        /// <param name="value">The crossing.</param>
        public void Remove(object value) => Remove(value as MPolygonCrossing);

        /// <summary>Takes out the crossing at an index.</summary>
        /// <param name="index">From 0.</param>
        public void RemoveAt(int index) => _items.RemoveAt(index);

        /// <summary>Copies the crossings into an array.</summary>
        /// <param name="myarray">The array.</param>
        /// <param name="index">Where the first goes.</param>
        public void CopyTo(MPolygonCrossing[] myarray, int index) => _items.CopyTo(myarray, index);

        /// <summary>Copies the crossings into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where the first goes.</param>
        public void CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);

        /// <summary>Walks the crossings.</summary>
        /// <returns>The walk.</returns>
        public IEnumerator GetEnumerator() => _items.GetEnumerator();

        // A point once, however many edges meet in it.
        internal void Note(GeoPoint2 point, int loop, int edge, Tolerance near)
        {
            if (!_items.Any(c => c.LoopIndex == loop && c.CrossingPoint.ToGeo().DistanceTo(point) <= near.EqualPoint))
            {
                _items.Add(
                    new MPolygonCrossing
                    {
                        CrossingPoint = Point2d.From(point),
                        LoopIndex = loop,
                        EdgeIndex = edge,
                    }
                );
            }
        }
    }
}
