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

        // The record an id names, for a variable of an object: null for the null id, of the object's drawing where it is in one.
        internal static T Record<T>(OpenCAD2D.DatabaseServices.ObjectId id, Database home)
            where T : GeometryHelper.Dxf.DxfDBObject
        {
            if (id.IsNull)
            {
                return null;
            }

            if (home != null && !ReferenceEquals(id.Database, home))
            {
                throw new Exception(ErrorStatus.WrongDatabase);
            }

            return id.Database.Find(id.Number) as T ?? throw new Exception(ErrorStatus.NotThatKindOfClass);
        }

        // The refusals of the dimension variables, as AutoCAD 2021 answers them on a style and on a dimension.
        internal static void From0To2(int value) => Within(value, 0, 2, ErrorStatus.MustBe0to2);

        internal static void From0To3(int value) => Within(value, 0, 3, ErrorStatus.MustBe0to3);

        internal static void From0To4(int value) => Within(value, 0, 4, ErrorStatus.MustBe0to4);

        internal static void From0To8(int value) => Within(value, 0, 8, ErrorStatus.MustBe0to8);

        internal static void From1To6(int value) => Within(value, 1, 6, ErrorStatus.MustBe1to6);

        internal static void From1To8(int value) => Within(value, 1, 8, ErrorStatus.MustBe1to8);

        // The zeros left out are 0 to 15; AutoCAD 2021 names the refusal from 1.
        internal static void Zeros(int value) => Within(value, 0, 15, ErrorStatus.MustBe1to15);

        internal static void Above0(double value) => Stored.Positive(value, ErrorStatus.MustBePositive);

        internal static void NotBelow0(double value) => Stored.NotNegative(value, ErrorStatus.MustBeNonNegative);

        internal static void NotNought(double value) => Stored.NotNought(value);

        internal static void Weight(LineWeight value) => Stored.Weight(value, ErrorStatus.BadLineWeightValue);

        private static void Within(int value, int least, int most, ErrorStatus refusal) =>
            Stored.Range(value, least, most, refusal);
    }
}
