using System;
using GeometryHelper.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Matrix3d = OpenCAD2D.Geometry.Matrix3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>The conversions and checks the wrappers made from Tables/Wrappers.tsv call.</summary>
    internal static partial class Wrapping
    {
        // AutoCAD 2021 refuses a normal of length 9e-6 and takes one of 1e-5.
        private const double ShortestNormal = 1e-5;

        // A new object of the library, what it refuses told as AutoCAD's exception.
        internal static T Made<T>(Func<T> make)
        {
            T made = default;
            Refusals.Run(() => made = make());
            return made;
        }

        internal static void Direction(Vector3d normal)
        {
            if (normal.Length < ShortestNormal)
            {
                throw new Exception(ErrorStatus.DegenerateGeometry);
            }
        }

        internal static OpenCAD2D.Geometry.Point2d From(GeoPoint2 point) => OpenCAD2D.Geometry.Point2d.From(point);

        internal static GeoPoint2 To(OpenCAD2D.Geometry.Point2d point) => point.ToGeo();

        internal static GeoTransform3 To(Matrix3d transform)
        {
            var numbers = new double[4, 4];

            for (int row = 0; row < 4; row++)
            {
                for (int column = 0; column < 4; column++)
                {
                    numbers[row, column] = transform[row, column];
                }
            }

            return new GeoTransform3(numbers);
        }

        internal static Matrix3d From(GeoTransform3 transform)
        {
            var numbers = new double[16];

            for (int i = 0; i < 16; i++)
            {
                numbers[i] = transform[i / 4, i % 4];
            }

            return new Matrix3d(numbers);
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
