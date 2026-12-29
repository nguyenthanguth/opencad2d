using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices.Filters
{
    /// <summary>
    /// A filter of what a block reference shows, as AutoCAD's <c>Filter</c>: kept in the dictionary ACAD_FILTER of the
    /// reference's extension dictionary.
    /// </summary>
    public abstract class Filter : DBObject
    {
        private protected Filter(DxfDBObject own)
            : base(own) { }

        private protected Filter(Database database, ulong handle)
            : base(database, handle) { }
    }

    /// <summary>
    /// The clip boundary of a block reference or an external reference, as AutoCAD's <c>SpatialFilter</c> (XCLIP): put under
    /// SPATIAL in the dictionary ACAD_FILTER of the reference's extension dictionary. A new one has the square (0, 0) to
    /// (1, 1) as its boundary.
    /// </summary>
    /// <remarks>
    /// The points of the boundary are in the clip coordinate system. For a filter a tool defines, that system carries into
    /// the block's own coordinates as it is, so that a tool gives the points in the block's coordinates: a point of the
    /// drawing is taken there with <c>BlockTransform.Inverse()</c>.
    /// </remarks>
    public class SpatialFilter : Filter
    {
        // A plane at 1E+300 is no plane, and one the query bounds do not have lies at 1E+10.
        private const double None = 1e300;
        private const double Far = 1e10;

        // What a filter in no drawing holds.
        private SpatialFilterDefinition _loose = new SpatialFilterDefinition(
            new Point2dCollection(new[] { new Point2d(0, 0), new Point2d(1, 1) }),
            Vector3d.ZAxis,
            0.0,
            None,
            None,
            true
        );

        private bool _looseInverted;

        /// <summary>Makes a filter in no drawing; <see cref="DBDictionary.SetAt"/> puts it in one.</summary>
        public SpatialFilter()
            : base(new DxfXrecord()) { }

        internal SpatialFilter(Database database, ulong handle)
            : base(database, handle) { }

        private DxfSpatialFilter Record => (DxfSpatialFilter)Dxf;

        private protected override RXClass Kind => Home == null ? RXClasses.Of(typeof(SpatialFilter)) : base.Kind;

        /// <summary>
        /// Gets or sets the boundary: its points, the plane they lie on, the depth and whether the clip is on. Setting it
        /// turns a clip that was turned inside out back.
        /// </summary>
        public SpatialFilterDefinition Definition
        {
            get
            {
                if (Home == null)
                {
                    return _loose;
                }

                DxfSpatialFilter filter = Record;
                IReadOnlyList<GeoPoint2> points = filter.IsInverted ? filter.InvertedBoundary : filter.Points;
                return new SpatialFilterDefinition(
                    new Point2dCollection(points.Select(Wrapping.From).ToArray()),
                    new Vector3d(filter.Normal.X, filter.Normal.Y, filter.Normal.Z),
                    -filter.WorldToClip[11] + 0.0,
                    filter.FrontClip ?? None,
                    filter.BackClip ?? None,
                    filter.IsEnabled
                );
            }
            set
            {
                CadSpatialClips.Definition definition = Checked(value);

                if (Home == null)
                {
                    RequireWrite();
                    _loose = new SpatialFilterDefinition(
                        value.GetPoints(),
                        new Vector3d(definition.Normal.X, definition.Normal.Y, definition.Normal.Z),
                        value.Elevation,
                        definition.Front ?? None,
                        definition.Back ?? None,
                        value.Enabled
                    );
                    _looseInverted = false;
                }
                else
                {
                    Change<DxfSpatialFilter>(filter => CadSpatialClips.Redefine(filter, definition));
                }
            }
        }

        /// <summary>
        /// Gets or sets whether the clip hides what the boundary holds and shows the rest, as XCLIP's Invert clip. As in
        /// AutoCAD, what is set on a filter in no drawing is lost when it is put in one.
        /// </summary>
        public bool Inverted
        {
            get => Home == null ? _looseInverted : Record.IsInverted;
            set
            {
                if (Home == null)
                {
                    RequireWrite();
                    _looseInverted = value;
                }
                else
                {
                    Change<DxfSpatialFilter>(filter => CadSpatialClips.Invert(filter, value, Home.Document));
                }
            }
        }

        /// <summary>Gets the matrix that carries a point of the clip coordinate system out of it.</summary>
        public Matrix3d ClipSpaceToWorldCoordinateSystemTransform
        {
            get
            {
                Matrix3d into = Matrix(
                    Home == null
                        ? CadSpatialClips.ClipMatrix(
                            new GeoVector3(_loose.Normal.X, _loose.Normal.Y, _loose.Normal.Z),
                            _loose.Elevation
                        )
                        : Record.WorldToClip
                );

                // An inverse writes some of its noughts as -0.
                return new Matrix3d(into.Inverse().ToArray().Select(v => v + 0.0).ToArray());
            }
        }

        /// <summary>
        /// Gets the matrix into the block's coordinates that stands with the boundary: the identity for a filter a tool
        /// defines, the inverse of the reference's placing as it was for one XCLIP made.
        /// </summary>
        public Matrix3d OriginalInverseBlockTransform =>
            Home == null ? Matrix3d.Identity : Matrix(Record.InverseBlockTransform);

        /// <summary>Gets the box of what the clip lets be seen, as the reference that has the filter stands.</summary>
        /// <returns>The box; for a filter of no reference, that of the boundary.</returns>
        public Extents3d GetQueryBounds()
        {
            DxfBlockReference owner = Home == null ? null : CadSpatialClips.ReferenceOf(Record);
            return Seen(owner == null ? Matrix3d.Identity : Wrapping.From(owner.BlockTransform));
        }

        /// <summary>Gets the box of what the clip lets be seen of a reference.</summary>
        /// <param name="blockReference">The reference.</param>
        /// <returns>The box in the world.</returns>
        public virtual Extents3d GetQueryBounds(BlockReference blockReference) =>
            Seen((blockReference ?? throw new NullReferenceException()).BlockTransform);

        /// <summary>
        /// Gets whether a box in the block's coordinates meets the box around the boundary, seen along the clip system's
        /// axis, touching counted: as AutoCAD 2021 answers, the box's two opposite corners are taken into the clip system,
        /// and the boundary's own shape, the depth and whether the clip is on are not looked at.
        /// </summary>
        /// <param name="ext">The box.</param>
        /// <returns>True where they meet.</returns>
        public bool ClipVolumeIntersectsExtents(Extents3d ext)
        {
            Matrix3d into = (OriginalInverseBlockTransform * ClipSpaceToWorldCoordinateSystemTransform).Inverse();
            (Point2d low, Point2d high) = Box(Definition);
            Point3d a = ext.MinPoint.TransformBy(into);
            Point3d b = ext.MaxPoint.TransformBy(into);
            return Math.Min(a.X, b.X) <= high.X
                && Math.Max(a.X, b.X) >= low.X
                && Math.Min(a.Y, b.Y) <= high.Y
                && Math.Max(a.Y, b.Y) >= low.Y;
        }

        /// <summary>Gets the view along the boundary's plane: its middle, a unit before it, up, and how large it is.</summary>
        /// <returns>The view.</returns>
        public SpatialFilterVolume GetVolume()
        {
            (Point2d low, Point2d high) = Box(Definition);
            Matrix3d outward = ClipSpaceToWorldCoordinateSystemTransform;
            double x = (low.X + high.X) / 2;
            double y = (low.Y + high.Y) / 2;
            return new SpatialFilterVolume(
                new Point3d(x, y, -1).TransformBy(outward),
                new Point3d(x, y, 0).TransformBy(outward),
                Vector3d.YAxis.TransformBy(outward),
                new Vector2d(high.X - low.X, high.Y - low.Y)
            );
        }

        // Puts what a filter in no drawing holds into a dictionary, its extended data with it; whether it was turned inside
        // out is not kept, as in AutoCAD.
        internal void PutInto(DxfDBDictionary entries, string key)
        {
            IReadOnlyList<DxfTypedValue> data = Dxf.XData;
            DxfSpatialFilter made = CadSpatialClips.Add(entries, key, Checked(_loose));

            if (data.Count > 0)
            {
                made.XData = data;
            }

            Remake(made);
        }

        private Extents3d Seen(Matrix3d placing)
        {
            SpatialFilterDefinition definition = Definition;
            (Point2d low, Point2d high) = Box(definition);
            double back = definition.BackClip == None ? -Far : definition.BackClip;
            double front = definition.FrontClip == None ? Far : definition.FrontClip;
            Matrix3d into = placing * OriginalInverseBlockTransform * ClipSpaceToWorldCoordinateSystemTransform;

            // AutoCAD 2021 places the two opposite corners of the prism and boxes those, not all eight.
            Point3d a = new Point3d(low.X, low.Y, back).TransformBy(into);
            Point3d b = new Point3d(high.X, high.Y, front).TransformBy(into);
            return new Extents3d(
                new Point3d(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z)),
                new Point3d(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z))
            );
        }

        // The box around the boundary in the clip coordinate system.
        private static (Point2d Low, Point2d High) Box(SpatialFilterDefinition definition)
        {
            Point2d[] points = definition.GetPoints().Cast<Point2d>().ToArray();
            return (
                new Point2d(points.Min(p => p.X), points.Min(p => p.Y)),
                new Point2d(points.Max(p => p.X), points.Max(p => p.Y))
            );
        }

        private static Matrix3d Matrix(IReadOnlyList<double> rows) =>
            new Matrix3d(rows.Concat(new[] { 0.0, 0.0, 0.0, 1.0 }).ToArray());

        // What AutoCAD 2021 refuses: fewer than two points (eDegenerateGeometry) and a front plane behind the back one. Two
        // planes at one place keep the front one. A number no file can hold, and a normal of no length, are refused too.
        private static CadSpatialClips.Definition Checked(SpatialFilterDefinition value)
        {
            Point2d[] points = value.GetPoints().Cast<Point2d>().ToArray();

            if (points.Length < 2)
            {
                throw new Exception(ErrorStatus.DegenerateGeometry);
            }

            double front = value.FrontClip;
            double back = value.BackClip;

            if (
                !double.IsFinite(front)
                || !double.IsFinite(back)
                || !double.IsFinite(value.Elevation)
                || points.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y))
                || !(value.Normal.Length > 0)
                || (front != None && back != None && front < back)
            )
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            // AutoCAD 2021 keeps a normal along Z of length one, so that the height reads as it was given; another it keeps as
            // given.
            Vector3d normal = value.Normal;

            if (normal.Z > 0 && normal.GetNormal().IsEqualTo(Vector3d.ZAxis))
            {
                normal = Vector3d.ZAxis;
            }

            return new CadSpatialClips.Definition
            {
                Points = points.Select(Wrapping.To).ToArray(),
                Normal = new GeoVector3(normal.X, normal.Y, normal.Z),
                Elevation = value.Elevation,
                Front = front == None ? null : front,
                Back = back == None || back == front ? null : back,
                Enabled = value.Enabled,
            };
        }
    }

    /// <summary>What a clip boundary is, as AutoCAD's <c>SpatialFilterDefinition</c>.</summary>
    public struct SpatialFilterDefinition
    {
        private readonly Point2d[] _points;

        /// <summary>Makes a definition.</summary>
        /// <param name="pts">The points: two for a rectangle's opposite corners, more for a polygon.</param>
        /// <param name="normal">The direction the clip coordinate system looks along.</param>
        /// <param name="elevation">How far the boundary's plane lies along the normal.</param>
        /// <param name="frontClip">The front plane's height above the boundary's; 1E+300 for none.</param>
        /// <param name="backClip">The back plane's height above the boundary's; 1E+300 for none.</param>
        /// <param name="enabled">Whether the clip is on.</param>
        public SpatialFilterDefinition(
            Point2dCollection pts,
            Vector3d normal,
            double elevation,
            double frontClip,
            double backClip,
            bool enabled
        )
        {
            _points = (pts ?? throw new ArgumentNullException("source")).Cast<Point2d>().ToArray();
            Normal = normal;
            Elevation = elevation;
            FrontClip = frontClip;
            BackClip = backClip;
            Enabled = enabled;
        }

        /// <summary>Gets the direction the clip coordinate system looks along.</summary>
        public Vector3d Normal { get; }

        /// <summary>Gets how far the boundary's plane lies along the normal.</summary>
        public double Elevation { get; }

        /// <summary>Gets the front plane's height; 1E+300 for none.</summary>
        public double FrontClip { get; }

        /// <summary>Gets the back plane's height; 1E+300 for none.</summary>
        public double BackClip { get; }

        /// <summary>Gets whether the clip is on.</summary>
        public bool Enabled { get; }

        /// <summary>Gets the points, a copy.</summary>
        /// <returns>The points.</returns>
        public Point2dCollection GetPoints() =>
            new Point2dCollection(_points ?? throw new ArgumentNullException("source"));
    }

    /// <summary>A view of a filter, as AutoCAD's <c>SpatialFilterVolume</c>.</summary>
    public struct SpatialFilterVolume
    {
        /// <summary>Makes a view.</summary>
        /// <param name="fromPoint">Where it is looked from.</param>
        /// <param name="toPoint">Where it is looked to.</param>
        /// <param name="upDir">What is up.</param>
        /// <param name="viewField">How wide and high it is.</param>
        public SpatialFilterVolume(Point3d fromPoint, Point3d toPoint, Vector3d upDir, Vector2d viewField)
        {
            FromPoint = fromPoint;
            ToPoint = toPoint;
            UpDirection = upDir;
            ViewField = viewField;
        }

        /// <summary>Gets where it is looked from.</summary>
        public Point3d FromPoint { get; }

        /// <summary>Gets where it is looked to.</summary>
        public Point3d ToPoint { get; }

        /// <summary>Gets what is up.</summary>
        public Vector3d UpDirection { get; }

        /// <summary>Gets how wide and high it is.</summary>
        public Vector2d ViewField { get; }
    }
}
