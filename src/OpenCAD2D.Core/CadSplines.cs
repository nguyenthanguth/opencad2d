using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The flags of a SPLINE record as AutoCAD 2021 reads one of a DXF, of <c>entmake</c> and of <c>entmod</c>: the periodic
    /// flag 2048 is dropped from a record whose knots are clamped (AutoCAD honours it only on its own unclamped form, and
    /// reads the clamped one as a closed spline, 70 3115 as 1067), and the planar flag 8 is what the points say.
    /// </summary>
    internal static class CadSplines
    {
        private const int Planar = 8;
        private const int Periodic = 2048;

        /// <summary>Settles the splines of a drawing just read from a DXF.</summary>
        internal static void AsRead(DxfDatabase database)
        {
            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                DxfSpace space = block.EntitySpace;

                for (int i = 0; space != null && i < space.Count; i++)
                {
                    if (space[i].Type == "SPLINE")
                    {
                        Settle(space[i]);
                    }
                }
            }
        }

        /// <summary>Settles the flags 8 and 2048 of one spline from its knots and points.</summary>
        internal static void Settle(DxfItem item)
        {
            var knots = new List<double>();
            var control = new List<GeoPoint3>();
            var fit = new List<GeoPoint3>();
            var point = new double[3];
            int flags = 0;
            int degree = 3;

            foreach (DxfTypedValue group in item.File.OwnGroupsOf(item, 0))
            {
                int code = group.TypeCode;

                if (!double.TryParse(group.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                {
                    continue;
                }

                switch (code)
                {
                    case 70:
                        flags = (int)number;
                        break;
                    case 71:
                        degree = (int)number;
                        break;
                    case 40:
                        knots.Add(number);
                        break;
                    case 10:
                    case 11:
                        point[0] = number;
                        point[1] = 0.0;
                        break;
                    case 20:
                    case 21:
                        point[1] = number;
                        break;
                    case 30:
                        control.Add(new GeoPoint3(point[0], point[1], number));
                        break;
                    case 31:
                        fit.Add(new GeoPoint3(point[0], point[1], number));
                        break;
                }
            }

            int wanted = flags;

            if ((flags & Periodic) != 0 && Clamped(knots, degree))
            {
                wanted &= ~Periodic;
            }

            List<GeoPoint3> points = control.Count > 0 ? control : fit;

            if (points.Count > 0)
            {
                bool planar = DxfCurveTools.TryPlane(
                    points,
                    default(GeoVector3),
                    DxfCurveTools.AutoCadSlack,
                    true,
                    out GeoVector3 _,
                    out bool _
                );
                wanted = planar ? wanted | Planar : wanted & ~Planar;
            }

            if (wanted != flags)
            {
                var values = new[] { new KeyValuePair<int, string>(70, wanted.ToString(CultureInfo.InvariantCulture)) };
                item.File.SetValues(item, values, new[] { 100, 70 }, false);
            }
        }

        // The first and the last knot stand once more than the degree.
        private static bool Clamped(List<double> knots, int degree) =>
            degree > 0
            && knots.Count > 2 * degree + 1
            && knots[degree] - knots[0] <= 1E-10
            && knots[knots.Count - 1] - knots[knots.Count - 1 - degree] <= 1E-10;
    }
}
