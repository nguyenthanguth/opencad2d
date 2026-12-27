using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Areas and moments of one shape at the origin and ten kilometres off are the same, and a gap within tolerance between two
    /// curves of a region does not move them. Every number is in millimetres.
    /// </summary>
    public sealed class AreasFarFromTheOriginTests
    {
        private static double QuickArea(double dx, double dy)
        {
            CadDocument document = Plan();
            var room = new DxfPolyline { Closed = true };
            room.AddVertexAt(0, new GeoPoint2(dx, dy), 0.0, 0.0, 0.0);
            room.AddVertexAt(1, new GeoPoint2(dx + 3333.3333, dy + 0.1234), 0.0, 0.0, 0.0);
            room.AddVertexAt(2, new GeoPoint2(dx + 3331.7, dy + 2777.7777), 0.0, 0.0, 0.0);
            room.AddVertexAt(3, new GeoPoint2(dx + 1.1111, dy + 2775.5), 0.0, 0.0, 0.0);
            document.Database.ModelSpace.AppendEntity(room);
            CadQuickMeasure.Reading reading = CadQuickMeasure.Read(
                document,
                new GeoPoint2(dx + 1500.0, dy + 1400.0),
                0.5,
                a => a.ToString("R", CultureInfo.InvariantCulture),
                v => v.ToString("R", CultureInfo.InvariantCulture),
                v => v.ToString("R", CultureInfo.InvariantCulture)
            );
            Assert.StartsWith("Area = ", reading.Report[0]);
            return double.Parse(reading.Report[0].Substring(7), CultureInfo.InvariantCulture);
        }

        [Fact]
        public void TheQuickAreaOfARoomTenKilometresOff_IsThatAtTheOrigin() =>
            Assert.Equal(QuickArea(0.0, 0.0), QuickArea(10000000.0, 7000000.0), 4);

        // A square of 100 with a gap of 0.004 at one corner.
        private static CadMassProperties Gapped(double dx, double dy, out DxfRegionShape shape)
        {
            var tolerance = new Tolerance(0.01, 1E-6);
            GeoPoint3 At(double x, double y) => new GeoPoint3(dx + x, dy + y, 0.0);
            var curves = new List<DxfCurve>
            {
                new DxfLine(At(0, 0), At(100, 0)),
                new DxfLine(At(100, 0), At(100, 100)),
                new DxfLine(At(100, 100.004), At(0, 100)),
                new DxfLine(At(0, 100), At(0, 0)),
            };
            shape = DxfRegionShape.Create(curves, new List<IEnumerable<DxfCurve>>(), tolerance);
            return CadMassProperties.Of(new[] { shape }, tolerance);
        }

        [Fact]
        public void AGapWithinTolerance_IsClosedByItsChord()
        {
            CadMassProperties near = Gapped(0.0, 0.0, out DxfRegionShape shape);
            CadMassProperties far = Gapped(100000.0, 100000.0, out _);

            // The chord from (100, 100) to (100, 100.004) makes the square 100 by 100 and a sliver of 0.2.
            Assert.Equal(10000.2, near.Area, 6);
            Assert.Equal(shape.Area, near.Area, 6);
            Assert.Equal(near.Area, far.Area, 6);
            Assert.Equal(near.Centroid.X + 100000.0, far.Centroid.X, 6);
            Assert.Equal(near.Centroid.Y + 100000.0, far.Centroid.Y, 6);
        }

        // vlax-curve-getArea of a closed spline, ten kilometres off as at the origin: AutoCAD 2021 gives 6748.814 at both.
        private static double SplineArea(double at)
        {
            CadDocument document = Blank();
            var points = new[]
            {
                new GeoPoint3(at, at, 0),
                new GeoPoint3(at + 80, at + 17, 0),
                new GeoPoint3(at + 60, at + 90, 0),
                new GeoPoint3(at + 2, at + 75, 0),
            };
            var spline = new DxfSpline { FitData = new DxfFitData(points, 3, 0.0) };
            document.Database.ModelSpace.AppendEntity(spline);
            CadCommandSession session = Session(document);
            session.Feed("(vl-load-com)");
            session.Feed("(rtos (vlax-curve-getArea (handent \"" + spline.Handle + "\")) 2 6)");
            string said = session.History[session.History.Count - 1].Trim('"');
            return double.Parse(said, CultureInfo.InvariantCulture);
        }

        [Fact]
        public void TheAreaLispReadsOfASplineTenKilometresOff_IsThatAtTheOrigin() =>
            Assert.Equal(SplineArea(0.0), SplineArea(10000000.0), 4);
    }
}
