using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// GCTANGENT and GCEQUAL where a fix holds one of the two, as AutoCAD 2021 answers them (accoreconsole, 2026-12-27): the
    /// free object moves and no radius changes; of polyline segments fixed whole one free vertex of the second slides.
    /// </summary>
    public class ConstraintTangentEqualTests
    {
        private static CadCommandSession New()
        {
            CadCommandSession s = Session(Blank());
            s.Tolerance = Tolerance.Default;
            return s;
        }

        private static string Shapes(CadCommandSession s) =>
            string.Join(
                " ",
                s.Document.ModelSpace.Block.Where(e => !e.IsErased)
                    .Select(e =>
                        e is DxfCircle c ? $"C {R(c.Center.X)},{R(c.Center.Y)} {R(c.Radius)}"
                        : e is DxfLine l
                            ? $"L {R(l.StartPoint.X)},{R(l.StartPoint.Y)} {R(l.EndPoint.X)},{R(l.EndPoint.Y)}"
                        : e is DxfPolyline p
                            ? "P "
                                + string.Join(
                                    " ",
                                    Enumerable
                                        .Range(0, p.NumberOfVertices)
                                        .Select(i => $"{R(p.GetPoint2dAt(i).X)},{R(p.GetPoint2dAt(i).Y)}")
                                )
                        : ""
                    )
            );

        private static string R(double d) =>
            (d + 0.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

        private static CadCommandSession Circles(double x, double y, params double[] fixedAt)
        {
            CadCommandSession s = New();
            Run(s, "CIRCLE", P(0, 0), "20");
            Run(s, "CIRCLE", P(x, y), "30");

            if (fixedAt.Length == 2)
            {
                Run(s, "GCFIX", "O", P(fixedAt[0], fixedAt[1]));
            }

            return s;
        }

        [Theory]
        // Both free: the second moves. The first fixed: the second. The second fixed: the first.
        [InlineData(100, 0, null, null, "C 0,0 20 C 50,0 30")]
        [InlineData(100, 0, 0.0, 20.0, "C 0,0 20 C 50,0 30")]
        [InlineData(100, 0, 100.0, 30.0, "C 50,0 20 C 100,0 30")]
        [InlineData(100, 60, 0.0, 20.0, "C 0,0 20 C 42.875,25.725 30")]
        public void A_tangent_circle_moves_its_centre_and_keeps_its_radius(
            double x,
            double y,
            double? fixX,
            double? fixY,
            string expected
        )
        {
            CadCommandSession s = fixX is double a ? Circles(x, y, a, fixY.Value) : Circles(x, y);

            Run(s, "GCTANGENT", P(0, 20), P(x, y + 30));

            Assert.Equal(expected, Shapes(s));
        }

        // The circles made tangent before keep their radii too, not those of the new pair alone.
        [Fact]
        public void Three_circles_made_tangent_in_turn_keep_their_radii()
        {
            CadCommandSession s = New();
            Run(s, "CIRCLE", P(0, 0), "20");
            Run(s, "CIRCLE", P(100, 10), "30");
            Run(s, "CIRCLE", P(40, 80), "10");
            Run(s, "GCTANGENT", P(20, 0), P(130, 10));
            Run(s, "GCTANGENT", P(100, 40), P(50, 80));
            DxfCircle[] circles = All<DxfCircle>(s.Document.ModelSpace).ToArray();

            Run(s, "GCTANGENT", P(circles[2].Center.X + 10, circles[2].Center.Y), P(-20, 0));

            Assert.Equal(new[] { "20", "30", "10" }, All<DxfCircle>(s.Document.ModelSpace).Select(c => R(c.Radius)));
        }

        [Fact]
        public void A_tangent_line_moves_as_it_stands_to_a_fixed_circle_and_a_circle_to_a_fixed_line()
        {
            CadCommandSession s = New();
            Run(s, "LINE", P(-60, 50), P(60, 50), Enter);
            Run(s, "CIRCLE", P(0, 0), "20");
            Run(s, "GCFIX", "O", P(0, -20));
            Run(s, "GCTANGENT", P(30, 50), P(0, -20));
            Assert.Equal("L -60,20 60,20 C 0,0 20", Shapes(s));

            CadCommandSession t = New();
            Run(t, "LINE", P(-60, 50), P(60, 50), Enter);
            Run(t, "CIRCLE", P(0, 0), "20");
            Run(t, "GCFIX", "O", P(30, 50));
            Run(t, "GCTANGENT", P(30, 50), P(0, -20));
            Assert.Equal("L -60,50 60,50 C 0,30 20", Shapes(t));
        }

        [Theory]
        // (0,0)-(100,30)-(150,0): the second segment made as long as the first, then the first as the second.
        [InlineData(false, "P 0,0 100,30 189.525,-23.715")]
        [InlineData(true, "P 44.15,13.245 100,30 150,0")]
        public void Equal_segments_of_a_polyline_fixed_whole_slide_one_free_vertex(bool secondFirst, string expected)
        {
            CadCommandSession s = New();
            Run(s, "PLINE", P(0, 0), P(100, 30), P(150, 0), Enter);
            Run(s, "GCFIX", "O", P(37, 11.1));
            Run(s, "GCFIX", "O", P(125, 15));

            if (secondFirst)
            {
                Run(s, "GCEQUAL", P(125, 15), P(37, 11.1));
            }
            else
            {
                Run(s, "GCEQUAL", P(37, 11.1), P(125, 15));
            }

            Assert.Equal(expected, Shapes(s));
        }

        // A segment beside it that no fix holds does not keep the end: it goes with it.
        [Fact]
        public void The_end_of_a_fixed_segment_slides_where_the_segment_after_it_is_free()
        {
            CadCommandSession s = New();
            Run(s, "LINE", P(80, -60), P(150, -20), Enter);
            Run(s, "PLINE", P(0, 0), P(100, 30), P(150, 0), Enter);
            Run(s, "GCFIX", "O", P(105.9, -45.2));
            Run(s, "GCFIX", "O", P(37, 11.1));
            Run(s, "GCEQUAL", P(105.9, -45.2), P(37, 11.1));

            Assert.Equal("L 80,-60 150,-20 P 0,0 77.222,23.167 150,0", Shapes(s));
        }

        [Fact]
        public void Equal_to_a_fixed_line_a_fixed_segment_moves_its_free_end()
        {
            CadCommandSession s = New();
            Run(s, "LINE", P(0, 50), P(60, 70), Enter);
            Run(s, "PLINE", P(0, 0), P(100, 30), P(150, 0), Enter);
            Run(s, "GCFIX", "O", P(30, 60));
            Run(s, "GCFIX", "O", P(125, 15));
            Run(s, "GCEQUAL", P(30, 60), P(125, 15));

            Assert.Equal("L 0,50 60,70 P 0,0 100,30 154.233,-2.54", Shapes(s));
        }
    }
}
