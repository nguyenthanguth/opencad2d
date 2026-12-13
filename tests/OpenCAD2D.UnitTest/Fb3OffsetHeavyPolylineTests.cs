using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// OFFSET takes a heavy 2D polyline, the kind old DXF exporters write, as AutoCAD 2021 does: the offset is a heavy
    /// polyline too, on the same layer, with the same look. Every number is in millimetres.
    /// </summary>
    public sealed class Fb3OffsetHeavyPolylineTests
    {
        /// <summary>A heavy polyline (0, 0), (100, 0), (100, 50) on layer Steel, open, colour 3.</summary>
        private static DxfPolyline2d AddHeavy(CadDocument document)
        {
            var heavy = new DxfPolyline2d { Layer = "Steel", ColorIndex = 3 };
            heavy.AppendVertex(new DxfVertex2d(new GeoPoint3(0, 0, 0), 0.0, 0.0, 0.0, 0.0));
            heavy.AppendVertex(new DxfVertex2d(new GeoPoint3(100, 0, 0), 0.0, 0.0, 0.0, 0.0));
            heavy.AppendVertex(new DxfVertex2d(new GeoPoint3(100, 50, 0), 0.0, 0.0, 0.0, 0.0));
            document.Database.ModelSpace.AppendEntity(heavy);
            return heavy;
        }

        private static List<DxfPolyline2d> Heavies(CadDocument document) => All<DxfPolyline2d>(document.ModelSpace);

        [Fact]
        public void AHeavyPolylineOffsetByTen_GivesAHeavyPolylineOnItsLayer()
        {
            CadDocument document = Plan();
            DxfPolyline2d source = AddHeavy(document);
            CadCommandSession session = Session(document);
            session.Tolerance = Tight;

            Run(session, "OFFSET", "10", new[] { source.Handle }, P(50, 20), Enter);

            Assert.DoesNotContain("Cannot offset that object.", session.History);
            List<DxfPolyline2d> heavies = Heavies(document);
            Assert.Equal(2, heavies.Count);
            DxfPolyline2d made = heavies.Single(h => h.Handle != source.Handle);
            Assert.Equal("Steel", made.Layer);
            Assert.Equal(3, made.ColorIndex);
            Assert.Equal(2.0, made.EndParam);
            // The offset to the left of (0, 0)-(100, 0) runs along y = 10, the corner coming in to meet.
            Near(new GeoPoint3(0, 10, 0), made.GetPointAtParameter(0.0));
            Near(new GeoPoint3(90, 10, 0), made.GetPointAtParameter(1.0));
            Near(new GeoPoint3(90, 50, 0), made.GetPointAtParameter(2.0));
        }

        [Fact]
        public void AHeavyPolylineOffsetThroughAPointWithEraseOn_ReplacesTheSourceByTheOffset()
        {
            CadDocument document = Plan();
            DxfPolyline2d source = AddHeavy(document);
            CadCommandSession session = Session(document);
            session.Tolerance = Tight;
            string handle = source.Handle;

            Run(session, "OFFSET", "Erase", "Yes", "Through", new[] { handle }, P(50, -20), Enter);

            Assert.Null(document.FindEntity(handle));
            DxfPolyline2d made = Assert.Single(Heavies(document));
            Assert.Equal("Steel", made.Layer);
            Near(new GeoPoint3(0, -20, 0), made.GetPointAtParameter(0.0));
        }

        [Fact]
        public void AHeavyPolylineOffsetByTheEditor_IsNotRefused()
        {
            CadDocument document = Plan();
            DxfPolyline2d source = AddHeavy(document);
            CadCommandSession session = Session(document);
            session.Tolerance = Tight;

            IReadOnlyList<DxfCurve> made = session.Editor.Offset(source, 10.0, P(50, 20));

            Assert.IsType<DxfPolyline2d>(Assert.Single(made));
        }

        [Fact]
        public void ATaperedHeavyPolylineOffsetByTen_KeepsTheWidthsOfItsSegments()
        {
            // (0, 0) to (100, 0) with a bulge of 0.3, widening from 0 to 5, then (100, 0) to (100, 50) narrowing from 5 to 0.
            CadDocument document = Plan();
            var tapered = new DxfPolyline2d { Layer = "Steel" };
            tapered.AppendVertex(new DxfVertex2d(new GeoPoint3(0, 0, 0), 0.3, 0.0, 5.0, 0.0));
            tapered.AppendVertex(new DxfVertex2d(new GeoPoint3(100, 0, 0), 0.0, 5.0, 0.0, 0.0));
            tapered.AppendVertex(new DxfVertex2d(new GeoPoint3(100, 50, 0), 0.0, 0.0, 0.0, 0.0));
            document.Database.ModelSpace.AppendEntity(tapered);
            CadCommandSession session = Session(document);
            session.Tolerance = Tight;

            IReadOnlyList<DxfCurve> made = session.Editor.Offset(tapered, 10.0, P(50, 30));

            DxfPolyline2d offset = Assert.IsType<DxfPolyline2d>(Assert.Single(made));
            List<DxfVertex2d> vertices = offset.ToList();
            Assert.Equal(3, vertices.Count);
            Assert.Equal(0.0, vertices[0].StartWidth, 9);
            Assert.Equal(5.0, vertices[0].EndWidth, 9);
            Assert.Equal(5.0, vertices[1].StartWidth, 9);
            Assert.Equal(0.0, vertices[1].EndWidth, 9);
        }
    }
}
