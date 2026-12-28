using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>An entity that runs along a path, as AutoCAD's <c>Curve</c>.</summary>
    public abstract class Curve : Entity
    {
        private protected Curve(DxfEntity own)
            : base(own) { }

        private protected Curve(Database database, ulong handle)
            : base(database, handle) { }

        private protected static GeoPoint3 To(Point3d point) => new GeoPoint3(point.X, point.Y, point.Z);

        private protected static Point3d From(GeoPoint3 point) => new Point3d(point.X, point.Y, point.Z);
    }

    /// <summary>A straight line, as AutoCAD's <c>Line</c>: from (0, 0, 0) to (30, 40, 0) is 50 long.</summary>
    public class Line : Curve
    {
        /// <summary>Makes a line of no length at the origin, in no drawing.</summary>
        public Line()
            : base(new DxfLine()) { }

        /// <summary>Makes a line between two points, in no drawing.</summary>
        /// <param name="pointer1">The start.</param>
        /// <param name="pointer2">The end.</param>
        public Line(Point3d pointer1, Point3d pointer2)
            : base(new DxfLine(To(pointer1), To(pointer2))) { }

        internal Line(Database database, ulong handle)
            : base(database, handle) { }

        /// <summary>Gets or sets the start.</summary>
        public virtual Point3d StartPoint
        {
            get => From(((DxfLine)Dxf).StartPoint);
            set => Change<DxfLine>(line => line.StartPoint = To(value));
        }

        /// <summary>Gets or sets the end.</summary>
        public virtual Point3d EndPoint
        {
            get => From(((DxfLine)Dxf).EndPoint);
            set => Change<DxfLine>(line => line.EndPoint = To(value));
        }

        /// <summary>Gets the length.</summary>
        public double Length => ((DxfLine)Dxf).Delta.Length;
    }

    /// <summary>A circle, as AutoCAD's <c>Circle</c>.</summary>
    public class Circle : Curve
    {
        /// <summary>Makes a circle of radius 0 at the origin, in no drawing.</summary>
        public Circle()
            : base(new DxfCircle()) { }

        /// <summary>Makes a circle, in no drawing.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="normal">The normal of the circle's plane.</param>
        /// <param name="radius">The radius, above 0.</param>
        public Circle(Point3d center, Vector3d normal, double radius)
            : base(Make(center, normal, radius)) { }

        internal Circle(Database database, ulong handle)
            : base(database, handle) { }

        /// <summary>Gets or sets the centre.</summary>
        public Point3d Center
        {
            get => From(((DxfCircle)Dxf).Center);
            set => Change<DxfCircle>(circle => circle.Center = To(value));
        }

        /// <summary>Gets or sets the radius; above 0, else eDegenerateGeometry.</summary>
        public double Radius
        {
            get => ((DxfCircle)Dxf).Radius;
            set
            {
                Positive(value);
                Change<DxfCircle>(circle => circle.Radius = value);
            }
        }

        /// <summary>Gets or sets the normal of the circle's plane.</summary>
        public Vector3d Normal
        {
            get
            {
                GeoVector3 normal = ((DxfCircle)Dxf).Normal;
                return new Vector3d(normal.X, normal.Y, normal.Z);
            }
            set => Change<DxfCircle>(circle => circle.Normal = new GeoVector3(value.X, value.Y, value.Z));
        }

        private static DxfCircle Make(Point3d center, Vector3d normal, double radius)
        {
            Positive(radius);
            DxfCircle made = null;
            Refusals.Run(() => made = new DxfCircle(To(center), new GeoVector3(normal.X, normal.Y, normal.Z), radius));
            return made;
        }

        private static void Positive(double radius)
        {
            if (!(radius > 0.0))
            {
                throw new Exception(ErrorStatus.DegenerateGeometry);
            }
        }
    }
}
