using System;
using GeometryHelper.Dxf;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.DatabaseServices
{
    public partial class Ray
    {
        // AutoCAD 2021 takes a point 1.01e-12 from the base and refuses one 1e-12 from it.
        private const double SamePoint = 1e-12;

        /// <summary>
        /// Gets the point one unit along the ray, or sets the direction by a point the ray goes through: from (1, 1, 0),
        /// setting (1, 11, 0) turns the ray up the Y axis and reads back (1, 2, 0).
        /// </summary>
        /// <exception cref="ArgumentException">The point set is the base point.</exception>
        public Point3d SecondPoint
        {
            get => Wrapping.From(((DxfRay)Dxf).SecondPoint);
            set
            {
                if (Wrapping.To(value).DistanceTo(((DxfRay)Dxf).BasePoint) <= SamePoint)
                {
                    throw new ArgumentException("The second point of a ray is its base point.", nameof(value));
                }

                Change<DxfRay>(ray => ray.SecondPoint = Wrapping.To(value));
            }
        }
    }
}
