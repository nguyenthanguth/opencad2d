using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXTEND and TRIM as AutoCAD 2021 meets edges (measured in accoreconsole): Project UCS projects along the Z axis of a UCS
    /// turned out of the plan and Project View along the view, a tilted circle is met as the ellipse it is seen as, a climbing
    /// 3D polyline inside a block is met in plan, and Edge Extend runs a polyline's segments on by the kind of polyline.
    /// </summary>
    public class ExtendProjectionTests
    {
        [Theory]
        [InlineData(1.0, 20.0)]
        [InlineData(2.0, 10.0)]
        public void A_UCS_turned_out_of_the_plan_projects_along_its_Z_for_UCS_and_not_for_View(double mode, double end)
        {
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            // A UCS turned 30 about X comes with a file alone: the window draws from above and refuses to set one.
            var database = new DxfDatabase("AC1027");
            database.Ucs = new GeoCoordinateSystem3(
                GeoPoint3.Origin,
                new GeoVector3(1, 0, 0),
                new GeoVector3(0, Math.Sqrt(0.75), 0.5)
            );
            database.ModelSpace.AppendEntity(line);
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(20, 4, -10), new GeoPoint3(20, 4, 10)));
            CadDocument document = CadDocument.From(database, "turned.dxf");

            Run(Session(document), "PROJMODE", mode.ToString(), "EXTEND", P(9, 0), Enter);

            Near(new GeoPoint3(end, 0, 0), line.EndPoint, 1E-6);
        }

        [Fact]
        public void A_climbing_3D_polyline_in_a_block_is_reached_in_plan()
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "CLIMB" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(Path(false, new GeoPoint3(20, -10, 0), new GeoPoint3(20, 10, 8)));
            var line = new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(10, 100, 0));
            document.Database.ModelSpace.AppendEntity(line);
            document.Database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 100, 0), block));

            Run(Session(document), "EXTEND", P(9, 100), Enter);

            Near(new GeoPoint3(20, 100, 0), line.EndPoint, 1E-6);
        }

        [Fact]
        public void A_tilted_circle_is_met_as_it_is_seen_along_the_view()
        {
            var line = new DxfLine(new GeoPoint3(0, 205, 0), new GeoPoint3(10, 205, 0));
            var circle = new DxfCircle(new GeoPoint3(30, 200, 0), new GeoVector3(0, -0.5, Math.Sqrt(0.75)), 10.0);
            CadDocument document = With(line, circle);

            Run(Session(document), "PROJMODE", "2", "EXTEND", P(9, 205), Enter);

            // The circle is seen as an ellipse 10 by 8.66 about (30, 200): at y = 205 it starts at x = 30 - 10 sqrt(2 / 3).
            Near(new GeoPoint3(30.0 - (10.0 * Math.Sqrt(2.0 / 3.0)), 205, 0), line.EndPoint, 1E-6);
        }

        [Fact]
        public void A_line_that_climbs_a_little_still_reaches_the_edge()
        {
            var line = new DxfLine(new GeoPoint3(0, 300, 3.051), new GeoPoint3(26, 300, 3.029));
            CadDocument document = With(line, new DxfLine(new GeoPoint3(50, 290, -9), new GeoPoint3(50, 310, -9)));

            Run(Session(document), "EXTEND", P(25, 300), Enter);

            Near(new GeoPoint3(50, 300, 3.0086923), line.EndPoint, 1E-6);
        }

        // Each row is a point AutoCAD 2021 reaches at EDGEMODE 1: of a lightweight polyline only the first segment runs on past
        // the start and the last past the end (an arc round its circle), of a 2D or 3D polyline every segment runs on.
        [Theory]
        [InlineData("lw", -50, -50, 0.0)]
        [InlineData("lw", -50, 150, -30.0)]
        [InlineData("lw", 150, 150, 130.0)]
        [InlineData("2d", -50, 150, -11.2372)]
        [InlineData("2d", 150, 150, 111.2372)]
        [InlineData("3d", -50, 150, 0.0)]
        [InlineData("3d", 150, 150, 100.0)]
        public void Edge_Extend_runs_a_polyline_on_as_its_kind_does(string kind, double x, double y, double end)
        {
            // From (0, 0) up to (0, 100), an arc of bulge 0.5 to (100, 100), down to (100, 0); the 3D one has no arc.
            DxfEntity edge = Edge(kind);
            double way = x < 0 ? 20.0 : -20.0;
            var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + way, y, 0));
            CadDocument document = With(edge, line);

            Run(
                Session(document),
                "TRIMEXTENDMODE",
                "0",
                "EDGEMODE",
                "1",
                "EXTEND",
                new[] { edge.Handle },
                Enter,
                P(x + way - (way / 20.0), y),
                Enter
            );

            Near(new GeoPoint3(end, y, 0), line.EndPoint, 1E-4);
        }

        [Fact]
        public void Edge_Extend_takes_an_elliptical_arc_as_its_whole_ellipse()
        {
            // The upper half of an ellipse of radii 50 and 25 about the origin; the lower half lies 24.4949 below at x = 10.
            var arc = new DxfEllipse(
                GeoPoint3.Origin,
                new GeoVector3(0, 0, 1),
                new GeoVector3(50, 0, 0),
                0.5,
                0.0,
                Math.PI
            );
            var line = new DxfLine(new GeoPoint3(10, -100, 0), new GeoPoint3(10, -80, 0));
            CadDocument document = With(arc, line);

            Run(
                Session(document),
                "TRIMEXTENDMODE",
                "0",
                "EDGEMODE",
                "1",
                "EXTEND",
                new[] { arc.Handle },
                Enter,
                P(10, -81),
                Enter
            );

            Near(new GeoPoint3(10, -24.4949, 0), line.EndPoint, 1E-4);
        }

        private static DxfEntity Edge(string kind)
        {
            var corners = new[]
            {
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(0, 100, 0),
                new GeoPoint3(100, 100, 0),
                new GeoPoint3(100, 0, 0),
            };

            switch (kind)
            {
                case "lw":
                    var light = new DxfPolyline();

                    for (int i = 0; i < corners.Length; i++)
                    {
                        light.AddVertexAt(i, new GeoPoint2(corners[i].X, corners[i].Y), i == 1 ? 0.5 : 0.0, 0.0, 0.0);
                    }

                    return light;
                case "2d":
                    var heavy = new DxfPolyline2d();

                    for (int i = 0; i < corners.Length; i++)
                    {
                        heavy.AppendVertex(new DxfVertex2d(corners[i], i == 1 ? 0.5 : 0.0, 0.0, 0.0, 0.0));
                    }

                    return heavy;
                default:
                    return Path(false, corners);
            }
        }

        private static DxfPolyline3d Path(bool closed, params GeoPoint3[] corners) =>
            new DxfPolyline3d(DxfPoly3dType.SimplePoly, corners, closed);

        private static CadDocument With(params DxfEntity[] entities)
        {
            CadDocument document = Blank();

            foreach (DxfEntity entity in entities)
            {
                document.Database.ModelSpace.AppendEntity(entity);
            }

            return document;
        }
    }
}
