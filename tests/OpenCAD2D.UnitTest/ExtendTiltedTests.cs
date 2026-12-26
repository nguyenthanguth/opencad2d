using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXTEND of an end that leaves its plane, with Project UCS: the end is carried to where its shadow meets the edge, along
    /// its own direction, as AutoCAD 2021 extends it (measured: (0, 30, 0) to (10, 30, 5) reaches (20, 30, 10) at x = 20). TRIM
    /// cuts in plan too, a flat curve reaches a tilted edge, and a climbing end is picked as it is seen from above.
    /// </summary>
    public class ExtendTiltedTests
    {
        [Theory]
        [InlineData(0.0)]
        [InlineData(8.0)]
        public void A_3D_polyline_reaches_the_edge_in_plan(double edgeHeight)
        {
            CadDocument document = Blank();
            var polyline = new DxfPolyline3d(
                DxfPoly3dType.SimplePoly,
                new[] { new GeoPoint3(0, 30, 0), new GeoPoint3(10, 30, 5) },
                false
            );
            document.Database.ModelSpace.AppendEntity(polyline);
            document.Database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(20, 20, edgeHeight), new GeoPoint3(20, 40, edgeHeight))
            );

            Run(Session(document), "EXTEND", P(10, 30), Enter);

            GeoPoint3 end = All<DxfPolyline3d>(document.ModelSpace).Single().EndPoint;
            Near(new GeoPoint3(20, 30, 10), end, 1E-6);
        }

        [Fact]
        public void A_line_that_climbs_reaches_the_edge_in_plan()
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0, 30, 0), new GeoPoint3(10, 30, 5));
            document.Database.ModelSpace.AppendEntity(line);
            document.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(20, 20, 0), new GeoPoint3(20, 40, 0)));

            Run(Session(document), "EXTEND", P(10, 30), Enter);

            Near(new GeoPoint3(20, 30, 10), line.EndPoint, 1E-6);
        }

        private static CadDocument With(params DxfEntity[] entities)
        {
            CadDocument document = Blank();

            foreach (DxfEntity entity in entities)
            {
                document.Database.ModelSpace.AppendEntity(entity);
            }

            return document;
        }

        private static DxfLine Line(double x1, double y1, double z1, double x2, double y2, double z2) =>
            new DxfLine(new GeoPoint3(x1, y1, z1), new GeoPoint3(x2, y2, z2));

        private static DxfPolyline3d Path(params GeoPoint3[] corners) =>
            new DxfPolyline3d(DxfPoly3dType.SimplePoly, corners, false);

        [Fact]
        public void The_end_of_a_climbing_line_is_picked_as_it_is_seen_from_above()
        {
            DxfLine line = Line(0, 30, 0, 10, 30, -30);
            CadDocument document = With(line, Line(20, 20, 0, 20, 40, 0));

            Run(Session(document), "EXTEND", P(9, 30), Enter);

            Near(new GeoPoint3(0, 30, 0), line.StartPoint, 1E-6);
            Near(new GeoPoint3(20, 30, -60), line.EndPoint, 1E-6);
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(7.0)]
        public void A_3D_polyline_edge_that_climbs_is_reached_in_plan(double height)
        {
            DxfLine line = Line(0, 30, height, 10, 30, height);
            CadDocument document = With(line, Path(new GeoPoint3(20, 20, 3), new GeoPoint3(20, 40, -9)));

            Run(Session(document), "EXTEND", P(9, 30), Enter);

            Near(new GeoPoint3(20, 30, height), line.EndPoint, 1E-6);
        }

        [Fact]
        public void A_flat_line_reaches_a_tilted_line_in_plan()
        {
            DxfLine line = Line(0, 30, 0, 10, 30, 0);
            CadDocument document = With(line, Line(20, 20, -5, 20, 40, 15));

            Run(Session(document), "EXTEND", P(9, 30), Enter);

            Near(new GeoPoint3(20, 30, 0), line.EndPoint, 1E-6);
        }

        [Fact]
        public void TRIM_cuts_a_climbing_line_where_it_crosses_the_edge_in_plan()
        {
            DxfLine line = Line(0, 30, 0, 40, 30, 20);
            CadDocument document = With(line, Line(20, 20, 0, 20, 40, 0));

            Run(Session(document), "TRIM", P(35, 30), Enter);

            DxfLine left = All<DxfLine>(document.ModelSpace).Single(l => l.StartPoint.X < 10);
            Near(new GeoPoint3(20, 30, 10), left.EndPoint, 1E-6);
        }

        [Fact]
        public void TRIM_cuts_a_3D_polyline_where_it_crosses_the_edge_in_plan()
        {
            CadDocument document = With(
                Path(new GeoPoint3(0, 30, 0), new GeoPoint3(10, 30, 0), new GeoPoint3(40, 30, 30)),
                Line(20, 20, 4, 20, 40, 4)
            );

            Run(Session(document), "TRIM", P(35, 30), Enter);

            DxfPolyline3d left = All<DxfPolyline3d>(document.ModelSpace).Single();
            Near(new GeoPoint3(20, 30, 10), left.EndPoint, 1E-6);
        }

        [Fact]
        public void A_fence_trims_a_climbing_line()
        {
            DxfLine line = Line(0, 30, 0, 40, 30, -40);
            CadDocument document = With(line, Line(20, 20, 0, 20, 40, 0));

            Run(Session(document), "TRIM", "F", P(35, 25), P(35, 35), Enter, Enter);

            DxfLine left = All<DxfLine>(document.ModelSpace).Single(l => l.StartPoint.X < 10);
            Near(new GeoPoint3(20, 30, -20), left.EndPoint, 1E-6);
        }

        [Theory]
        [InlineData("EXTEND", 9.0, 20.0, 10.0)]
        [InlineData("TRIM", 35.0, 20.0, 10.0)]
        public void A_crossing_window_takes_a_climbing_line(string command, double x, double endX, double endZ)
        {
            double length = command == "EXTEND" ? 10 : 40;
            DxfLine line = Line(0, 30, 0, length, 30, length / 2);
            CadDocument document = With(line, Line(20, 20, 0, 20, 40, 0));

            Run(Session(document), command, "C", P(x + 2, 25), P(x - 2, 35), Enter);

            DxfLine left = All<DxfLine>(document.ModelSpace).Single(l => l.StartPoint.X < 10);
            Near(new GeoPoint3(endX, 30, endZ), left.EndPoint, 1E-6);
        }

        [Theory]
        [InlineData("EXTEND", 10.0, 9.0)]
        [InlineData("TRIM", 40.0, 35.0)]
        public void The_preview_shows_a_climbing_line_and_leaves_it(string command, double length, double x)
        {
            DxfLine line = Line(0, 30, 0, length, 30, length / 2);
            CadDocument document = With(line, Line(20, 20, 0, 20, 40, 0));
            CadCommandSession session = Session(document);
            Run(session, command);

            Assert.NotEmpty(session.Prompt.Preview.Items(P(x, 30)));
            Near(new GeoPoint3(length, 30, length / 2), line.EndPoint, 1E-9);
        }

        [Fact]
        public void With_Project_None_TRIM_leaves_a_line_that_passes_over_the_edge()
        {
            DxfLine line = Line(0, 30, 0, 40, 30, 20);
            CadDocument document = With(line, Line(20, 20, 0, 20, 40, 0));
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "PROJMODE", "0");
            Run(session, "SETVAR", "TRIMEXTENDMODE", "0");

            Run(session, "TRIM", Enter, P(35, 30), Enter);

            Near(new GeoPoint3(40, 30, 20), line.EndPoint, 1E-6);
        }
    }
}
