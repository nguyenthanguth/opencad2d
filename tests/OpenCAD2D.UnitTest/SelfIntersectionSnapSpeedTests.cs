using System;
using System.Diagnostics;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>INT typed on one large polyline crosses only the sides at the point, not every side with every other.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class SelfIntersectionSnapSpeedTests
    {
        [Fact]
        [Trait("Category", "Timing")]
        public void TypedOnAPolylineOf100000Vertices_AsksWithoutCrossingEverySide()
        {
            // A circle of 100000 sides: crossing every side with every other took 22 s; only those at the point are crossed.
            CadDocument document = Blank();
            var corners = new GeoPoint2[100000];

            for (int i = 0; i < corners.Length; i++)
            {
                double a = 2 * Math.PI * i / corners.Length;
                corners[i] = new GeoPoint2(1000 * Math.Cos(a), 1000 * Math.Sin(a));
            }

            // Set in one go: a vertex added one by one reads all those before it.
            var polyline = new DxfPolyline();
            polyline.SetFromGeCurve(new GeoPolylineArc2(corners));
            document.Database.ModelSpace.AppendEntity(polyline);
            document = CadDocument.From(document.Database, "big.dxf");
            CadCommandSession session = Session(document);
            session.SnapAperture = 1.0;
            Run(session, "LINE");
            session.SnapOverride = CadSnapModes.Intersection;
            var watch = Stopwatch.StartNew();

            Run(session, "1000,0.5");

            Assert.True(watch.ElapsedMilliseconds < 3000, watch.ElapsedMilliseconds + " ms");
            Assert.Equal("Specify next point or [Undo]:", session.PromptText);
        }
    }
}
