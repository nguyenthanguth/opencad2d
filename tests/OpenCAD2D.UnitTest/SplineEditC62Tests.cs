using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// SPLINEDIT Edit vertex on splines that are not periodic, as AutoCAD 2021's console did it: Add puts the picked point in
    /// as a control point, and Next and Previous stop at the ends.
    /// </summary>
    public sealed class SplineEditC62Tests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        // A cubic of control points (0,0) (10,20) (20,0) (30,20) (40,0) (50,20) (60,0) and knots 0 0 0 0 1 2 3 4 4 4 4.
        private static (CadCommandSession, string) Seven()
        {
            CadDocument document = Blank();
            var points = Enumerable.Range(0, 7).Select(i => new GeoPoint3(10 * i, 20 * (i % 2), 0)).ToList();
            var spline = new DxfSpline
            {
                NurbsData = new DxfNurbsData(
                    3,
                    false,
                    false,
                    false,
                    points,
                    new List<double> { 0, 0, 0, 0, 1, 2, 3, 4, 4, 4, 4 },
                    null,
                    1E-10,
                    1E-10
                ),
            };
            document.Database.ModelSpace.AppendEntity(spline);
            return (Session(document), spline.Handle);
        }

        private static string Text(double x) => Math.Round(x, 4).ToString(CultureInfo.InvariantCulture);

        private static string Points(DxfSpline spline) =>
            string.Join(" ", spline.ControlPoints.Select(p => Text(p.X) + "," + Text(p.Y)));

        private static string Knots(DxfSpline spline) =>
            string.Join(" ", spline.NurbsData.GetKnots().Skip(3).Take(spline.NumControlPoints - 2).Select(Text));

        // The picked point, the knot AutoCAD put in and the control points it left.
        [Theory]
        [InlineData(21.57333333, 8.21333333, "0 1 1.2 2 3 4", "0,0 10,20 20,0 21.5733,8.2133 30,20 40,0 50,20 60,0")]
        [InlineData(30, 13.33333333, "0 1 2 2 3 4", "0,0 10,20 20,0 30,13.3333 30,20 40,0 50,20 60,0")]
        [InlineData(15, 30, "0 0.5246 1 2 3 4", "0,0 10,20 15,30 20,0 30,20 40,0 50,20 60,0")]
        [InlineData(100, 100, "0 1 2 3 3.6556 4", "0,0 10,20 20,0 30,20 40,0 100,100 50,20 60,0")]
        public void Add_PutsThePickedPointInAsAControlPoint(double x, double y, string knots, string points)
        {
            (CadCommandSession session, string handle) = Seven();

            Run(session, "SPLINEDIT", new[] { handle }, "E", "A", P(x, y), Enter, "X", "X");

            var spline = Entity<DxfSpline>(session.Document, handle);
            Assert.Equal(points, Points(spline));
            Assert.Equal(knots, Knots(spline));
            AssertReopens(session.Document);

            Run(session, "U");
            Assert.Equal(7, Entity<DxfSpline>(session.Document, handle).NumControlPoints);
            Run(session, "REDO");
            Assert.Equal(points, Points(Entity<DxfSpline>(session.Document, handle)));
        }

        [Theory]
        [InlineData("N N N N N N N N N", 6)]
        [InlineData("P", 0)]
        [InlineData("N N N N N N N N N P", 5)]
        public void NextAndPrevious_StopAtTheEnds(string keys, int moved)
        {
            (CadCommandSession session, string handle) = Seven();
            var inputs = new List<object> { "SPLINEDIT", new[] { handle }, "E", "M" };
            inputs.AddRange(keys.Split(' '));
            inputs.AddRange(new object[] { P(100, 100), "X", "X", "X" });

            Run(session, inputs.ToArray());

            var spline = Entity<DxfSpline>(session.Document, handle);
            GeoPoint3 at = spline.ControlPoints[moved];
            Assert.Equal((100.0, 100.0), (at.X, at.Y));
        }
    }
}
