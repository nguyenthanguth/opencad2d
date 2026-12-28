using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The flags of a SPLINE record as AutoCAD 2021 gives them: the planar flag 8 is what the points say, of a DXF, of
    /// <c>entmake</c> and of <c>entmod</c>; and after <c>entmod</c> the periodic flag 2048 is dropped from a record whose knots
    /// are clamped. A DXF read and <c>entmake</c> need no such drop: the library reads their records as AutoCAD reads a DXF,
    /// and a periodic form it clamps is periodic.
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

        /// <summary>Settles the flag 8 of one spline from its points, and after <c>entmod</c> its flag 2048 from its knots.</summary>
        /// <param name="item">The record of the spline.</param>
        /// <param name="listed">Whether <c>entmod</c> has just written the record from a list.</param>
        internal static void Settle(DxfItem item, bool listed = false)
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

            if (listed && (flags & Periodic) != 0 && Clamped(knots, degree))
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

        /// <summary>
        /// The normal AutoCAD 2021's <c>entget</c> lists for a spline whose points lie in one plane and whose record holds no
        /// 210: of the plane, turned to have a z above nought, else a y, else an x (points in the plane y = 0 give (0, 1, 0));
        /// of points on one line, square to it and to Z, and Z for a level line.
        /// </summary>
        /// <param name="points">The control points, or the fit points of a spline with none.</param>
        /// <param name="normal">The unit normal.</param>
        /// <returns>False where the points lie in no one plane, or there is none.</returns>
        internal static bool TryNormal(IReadOnlyList<GeoPoint3> points, out GeoVector3 normal)
        {
            normal = GeoVector3.ZAxis;

            if (
                points.Count == 0
                || !DxfCurveTools.TryPlane(
                    points,
                    default(GeoVector3),
                    DxfCurveTools.AutoCadSlack,
                    true,
                    out GeoVector3 found,
                    out bool straight
                )
            )
            {
                return false;
            }

            double slack = Tolerance.Default.EqualVector;

            if (straight)
            {
                GeoVector3 along = default;

                foreach (GeoPoint3 point in points)
                {
                    if ((point - points[0]).Length > along.Length)
                    {
                        along = point - points[0];
                    }
                }

                if (along.Length > 0.0 && Math.Abs(along.Z) / along.Length > slack)
                {
                    GeoVector3 across = GeoVector3.ZAxis.CrossProduct(along);
                    normal = across.Length / along.Length > slack ? across / across.Length : GeoVector3.XAxis;
                }

                return true;
            }

            double sign =
                Math.Abs(found.Z) > slack ? found.Z
                : Math.Abs(found.Y) > slack ? found.Y
                : found.X;
            normal = (sign < 0.0 ? found * -1.0 : found) / found.Length;
            return true;
        }

        /// <summary>
        /// The parameters a spline is worked through piece by piece from <paramref name="from"/> to <paramref name="to"/>: the
        /// two ends and every knot between them, each once, in the order they are passed. A cubic of the knots 0, 0, 0, 0, 10,
        /// 25, 25, 25, 25 run from 0 to 25 gives 0, 10 and 25; within one span the spline is one polynomial (or rational).
        /// </summary>
        internal static List<double> KnotBreaks(DxfSpline spline, double from, double to)
        {
            double slack = Math.Abs(to - from) * 1E-9;
            double low = Math.Min(from, to) + slack;
            double high = Math.Max(from, to) - slack;
            var breaks = new List<double> { Math.Min(from, to) };

            foreach (double knot in spline.Knots)
            {
                if (knot > low && knot < high && knot - breaks[breaks.Count - 1] > slack)
                {
                    breaks.Add(knot);
                }
            }

            breaks.Add(Math.Max(from, to));

            if (to < from)
            {
                breaks.Reverse();
            }

            return breaks;
        }

        // The first and the last knot stand once more than the degree.
        private static bool Clamped(List<double> knots, int degree) =>
            degree > 0
            && knots.Count > 2 * degree + 1
            && knots[degree] - knots[0] <= 1E-10
            && knots[knots.Count - 1] - knots[knots.Count - 1 - degree] <= 1E-10;
    }
}
