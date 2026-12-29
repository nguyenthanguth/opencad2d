using System;
using GeometryHelper.Dxf;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.DatabaseServices
{
    public partial class Xline
    {
        /// <summary>
        /// Gets the point one unit along the xline, or sets the direction by a point it goes through: from (1, 1, 0), setting
        /// (1, 11, 0) turns the xline up the Y axis and reads back (1, 2, 0).
        /// </summary>
        /// <exception cref="ArgumentException">The point set is the base point.</exception>
        public Point3d SecondPoint
        {
            get => Wrapping.From(((DxfXline)Dxf).SecondPoint);
            set
            {
                if (Wrapping.To(value).DistanceTo(((DxfXline)Dxf).BasePoint) <= 1e-12)
                {
                    throw new ArgumentException("The second point of an xline is its base point.", nameof(value));
                }

                Change<DxfXline>(xline => xline.SecondPoint = Wrapping.To(value));
            }
        }
    }
}
