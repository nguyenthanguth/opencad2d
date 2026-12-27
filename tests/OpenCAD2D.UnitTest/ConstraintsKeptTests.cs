using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 ties constraints to polylines with arcs, which the presenter does not work out. An edit that does not
    /// reshape such a polyline leaves the constraints as they were read, where it used to drop every one of them.
    /// </summary>
    public sealed class ConstraintsKeptTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Theory]
        [InlineData("line")]
        [InlineData("polyline")]
        [InlineData("both")]
        public void AMoveLeavesTheConstraintsOfAPolylineWithAnArc(string moved)
        {
            CadDocument d = Blank();
            var polyline = new DxfPolyline(3);

            foreach (GeoPoint2 p in new[] { P(0, 0), P(100, 0), P(100, 60) })
            {
                polyline.AddVertexAt(polyline.NumberOfVertices, p, 0, 0, 0);
            }

            var line = new DxfLine(new GeoPoint3(140, 30, 0), new GeoPoint3(180, 40, 0));
            d.Database.ModelSpace.AppendEntity(polyline);
            d.Database.ModelSpace.AppendEntity(line);
            CadCommandSession session = Run(
                Session(d),
                "GCHORIZONTAL",
                P(50, 0),
                "GCCOINCIDENT",
                P(100, 60),
                P(140, 30)
            );
            int Tied() =>
                d
                    .Database.ToText()
                    .Split('\n')
                    .Count(l => l.TrimEnd().EndsWith("Constraint", StringComparison.Ordinal));
            int tied = Tied();
            Assert.True(tied > 0);

            // As the drawing would be read from AutoCAD: a segment of the polyline is an arc.
            polyline.SetBulgeAt(1, 0.5);
            string[] handles =
                moved == "line" ? new[] { line.Handle }
                : moved == "polyline" ? new[] { polyline.Handle }
                : new[] { line.Handle, polyline.Handle };
            Run(session, "MOVE", handles, Enter, "0,0", "5,5");

            Assert.Equal(tied, Tied());
        }
    }
}
