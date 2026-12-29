using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.DatabaseServices
{
    // The corners of a solid of AutoCAD have one elevation in the solid's plane, that of the corner set last: a DxfSolid
    // keeps one for each, so what sets a corner is written here.
    public partial class Solid
    {
        /// <summary>Makes a triangle, its fourth corner the third, in no drawing.</summary>
        /// <param name="pointer1">The first corner.</param>
        /// <param name="pointer2">The second corner.</param>
        /// <param name="pointer3">The third corner, whose Z all the corners take.</param>
        public Solid(Point3d pointer1, Point3d pointer2, Point3d pointer3)
            : this(pointer1, pointer2, pointer3, pointer3) { }

        /// <summary>
        /// Makes a quadrilateral in no drawing. The third corner is across from the first: (0,0), (30,0), (0,20), (30,20)
        /// is a rectangle of 30 by 20.
        /// </summary>
        /// <param name="pointer1">The first corner.</param>
        /// <param name="pointer2">The second corner.</param>
        /// <param name="pointer3">The third corner.</param>
        /// <param name="pointer4">The fourth corner, whose Z all the corners take.</param>
        public Solid(Point3d pointer1, Point3d pointer2, Point3d pointer3, Point3d pointer4)
            : base(Wrapping.Made(() => Make(pointer1, pointer2, pointer3, pointer4))) { }

        /// <summary>
        /// Sets a corner, 0 to 3, in world coordinates. All the corners take its distance along the normal: setting one
        /// corner 7 up lifts the whole solid to 7.
        /// </summary>
        /// <param name="index">The corner.</param>
        /// <param name="pointValue">Where it goes.</param>
        /// <exception cref="Runtime.Exception">eInvalidIndex outside 0 to 3.</exception>
        public void SetPointAt(short index, Point3d pointValue)
        {
            Wrapping.Corner(index);
            Change<DxfSolid>(solid =>
            {
                GeoPoint3 point = Wrapping.To(pointValue);
                solid.SetPointAt(index, point);
                GeoVector3 normal = solid.Normal;
                double elevation = Along(point, normal);

                for (short other = 0; other < 4; other++)
                {
                    GeoPoint3 corner = solid.GetPointAt(other);
                    double off = elevation - Along(corner, normal);

                    // Below a millionth of a micrometre the corner is there already.
                    if (System.Math.Abs(off) > 1e-9)
                    {
                        solid.SetPointAt(other, corner.Add(normal.Multiply(off)));
                    }
                }
            });
        }

        private static double Along(GeoPoint3 point, GeoVector3 normal) =>
            point.X * normal.X + point.Y * normal.Y + point.Z * normal.Z;

        private static DxfSolid Make(Point3d first, Point3d second, Point3d third, Point3d fourth)
        {
            double z = fourth.Z;
            return new DxfSolid(AtHeight(first, z), AtHeight(second, z), AtHeight(third, z), AtHeight(fourth, z));
        }

        private static GeoPoint3 AtHeight(Point3d point, double z) => new GeoPoint3(point.X, point.Y, z);
    }
}
