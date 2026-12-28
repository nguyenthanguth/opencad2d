using System;
using GeometryHelper.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>The conversions and checks the wrappers made from Tables/Wrappers.tsv call.</summary>
    internal static class Wrapping
    {
        // AutoCAD 2021 refuses a normal of length 9e-6 and takes one of 1e-5.
        private const double ShortestNormal = 1e-5;

        internal static Point3d From(GeoPoint3 point) => new Point3d(point.X, point.Y, point.Z);

        internal static Vector3d From(GeoVector3 vector) => new Vector3d(vector.X, vector.Y, vector.Z);

        internal static GeoPoint3 To(Point3d point) => new GeoPoint3(point.X, point.Y, point.Z);

        internal static GeoVector3 To(Vector3d vector) => new GeoVector3(vector.X, vector.Y, vector.Z);

        // A new object of the library, what it refuses told as AutoCAD's exception.
        internal static T Made<T>(Func<T> make)
        {
            T made = default;
            Refusals.Run(() => made = make());
            return made;
        }

        internal static void Direction(Vector3d normal)
        {
            if (To(normal).Length < ShortestNormal)
            {
                throw new Exception(ErrorStatus.DegenerateGeometry);
            }
        }

        internal static void Corner(short index)
        {
            if (index < 0 || index > 3)
            {
                throw new Exception(ErrorStatus.InvalidIndex);
            }
        }
    }
}
