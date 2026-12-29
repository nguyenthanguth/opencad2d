using GeometryHelper.Geometry;

// Where the values of this namespace and those of the library beneath turn into each other. Nothing here is public: a tool
// references OpenCAD2D.Mgd.dll alone.
namespace OpenCAD2D.Geometry
{
    public partial struct Point3d
    {
        internal static Point3d From(GeoPoint3 point) => new(point.X, point.Y, point.Z);

        internal GeoPoint3 ToGeo() => new(X, Y, Z);
    }

    public partial struct Vector3d
    {
        internal static Vector3d From(GeoVector3 vector) => new(vector.X, vector.Y, vector.Z);

        internal GeoVector3 ToGeo() => new(X, Y, Z);

        internal Point3d AsPoint() => new(X, Y, Z);
    }

    public partial struct Point2d
    {
        internal static Point2d From(GeoPoint2 point) => new(point.X, point.Y);

        internal GeoPoint2 ToGeo() => new(X, Y);
    }
}

namespace OpenCAD2D.DatabaseServices
{
    // The names the generated wrappers call.
    internal static partial class Wrapping
    {
        internal static OpenCAD2D.Geometry.Point3d From(GeoPoint3 point) => OpenCAD2D.Geometry.Point3d.From(point);

        internal static OpenCAD2D.Geometry.Vector3d From(GeoVector3 vector) => OpenCAD2D.Geometry.Vector3d.From(vector);

        internal static GeoPoint3 To(OpenCAD2D.Geometry.Point3d point) => point.ToGeo();

        internal static GeoVector3 To(OpenCAD2D.Geometry.Vector3d vector) => vector.ToGeo();
    }
}
