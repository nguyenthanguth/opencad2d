using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// STRETCH and MOVE of hatches and their boundaries as AutoCAD 2021 does them, measured by accoreconsole: STRETCH moves a
    /// hatch whole where its window holds the centre of the hatch's box, an associative hatch then follows the boundaries the
    /// stretch changed and lets them go where it changed none of them; a MOVE of walls along a longer line keeps the hatch.
    /// </summary>
    public sealed class HatchStretchMoveTests
    {
        private static (CadDocument Doc, CadCommandSession Session) Drawing(params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1027");

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            CadDocument document = CadDocument.From(database, "hatch-stretch.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return (document, session);
        }

        private static DxfPolyline Square(double x0, double y0, double x1, double y1) =>
            Chain(true, (x0, y0), (x1, y0), (x1, y1), (x0, y1));

        private static DxfPolyline Chain(bool closed, params (double X, double Y)[] points)
        {
            var polyline = new DxfPolyline();

            for (int i = 0; i < points.Length; i++)
            {
                polyline.AddVertexAt(i, new GeoPoint2(points[i].X, points[i].Y), 0.0, 0.0, 0.0);
            }

            polyline.Closed = closed;
            return polyline;
        }

        private static DxfLine Line(double x0, double y0, double x1, double y1) =>
            new DxfLine(new GeoPoint3(x0, y0, 0.0), new GeoPoint3(x1, y1, 0.0));

        private static DxfHatch Hatch(CadDocument document, CadCommandSession session, params object[] picks)
        {
            Run(
                session,
                new object[] { "-HATCH" }
                    .Concat(picks)
                    .Append(Enter)
                    .ToArray()
            );
            return Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
        }

        private static string Box(DxfHatch hatch)
        {
            GeoAabb3 box = hatch.GeometricExtents;
            return $"{box.Min.X:0.####},{box.Min.Y:0.####} {box.Max.X:0.####},{box.Max.Y:0.####}";
        }

        [Theory]
        // The window holds the centre of the box (50,50): moved whole.
        [InlineData(-10, -10, 110, 110, "50,0 150,100")]
        [InlineData(110, 110, 50, -10, "50,0 150,100")]
        [InlineData(-10, -10, 50, 110, "50,0 150,100")]
        [InlineData(40, 40, 60, 60, "50,0 150,100")]
        [InlineData(-10, 50, 110, 110, "50,0 150,100")]
        // A corner, a side or a part of the inside clear of the centre leaves it where it is.
        [InlineData(90, 90, 110, 110, "0,0 100,100")]
        [InlineData(90, 40, 110, 60, "0,0 100,100")]
        [InlineData(60, 20, 80, 35, "0,0 100,100")]
        [InlineData(75, -10, 110, 110, "0,0 100,100")]
        public void Stretch_MovesAHatchWithoutAssociationWhereItsWindowHoldsTheCentre(
            double x0,
            double y0,
            double x1,
            double y1,
            string expected
        )
        {
            (CadDocument document, CadCommandSession session) = Drawing(Square(0, 0, 100, 100));
            Run(session, "HPASSOC", "0");
            DxfHatch hatch = Hatch(document, session, P(10, 10));
            Run(session, "ERASE", new[] { document.ModelSpace.Block.OfType<DxfPolyline>().Single().Handle }, Enter);

            Run(session, "STRETCH", "C", P(x0, y0), P(x1, y1), Enter, P(0, 0), P(50, 0));

            Assert.Equal(expected, Box(hatch));
        }

        [Fact]
        public void Stretch_TakesTheCentreOfTheWholeHatchNotOfOneLoop()
        {
            (CadDocument document, CadCommandSession session) = Drawing(
                Square(0, 0, 100, 100),
                Square(200, 0, 300, 40)
            );
            Run(session, "HPASSOC", "0");
            DxfHatch hatch = Hatch(document, session, P(10, 10), P(210, 10));
            Run(
                session,
                "ERASE",
                document.ModelSpace.Block.OfType<DxfPolyline>().Select(p => p.Handle).ToArray(),
                Enter
            );

            // The box is (0,0) to (300,100): a window over the centre of the first square does not move it.
            Run(session, "STRETCH", "C", P(45, 45), P(55, 55), Enter, P(0, 0), P(50, 0));
            Assert.Equal("0,0 300,100", Box(hatch));

            Run(session, "STRETCH", "C", P(140, 30), P(210, 55), Enter, P(0, 0), P(50, 0));
            Assert.Equal("50,0 350,100", Box(hatch));
        }

        [Theory]
        // AutoCAD keeps the association: the walls stand on the longer line at 110 to 210.
        [InlineData(false)]
        [InlineData(true)]
        public void Move_OfAnAlcoveAlongALongerLineKeepsTheAssociation(bool separateWalls)
        {
            DxfEntity[] walls = separateWalls
                ? new DxfEntity[] { Line(0, 0, 0, 100), Line(0, 100, 100, 100), Line(100, 100, 100, 0) }
                : new DxfEntity[] { Chain(false, (0, 0), (0, 100), (100, 100), (100, 0)) };
            (CadDocument document, CadCommandSession session) = Drawing(
                new DxfEntity[] { Line(-200, 0, 400, 0) }
                    .Concat(walls)
                    .ToArray()
            );
            DxfHatch hatch = Hatch(document, session, P(50, 50));
            Assert.True(hatch.Associative);

            Run(session, "MOVE", walls.Select(w => w.Handle).ToArray(), Enter, P(0, 0), P(110, 0));

            Assert.True(hatch.Associative);
            Assert.Equal("110,0 210,100", Box(hatch));
        }

        [Fact]
        public void Stretch_OfAnAlcoveUnderALongerLineKeepsTheAssociation()
        {
            (CadDocument document, CadCommandSession session) = Drawing(
                Line(-200, 0, 400, 0),
                Line(0, 0, 0, 100),
                Line(0, 100, 100, 100),
                Line(100, 100, 100, 0)
            );
            DxfHatch hatch = Hatch(document, session, P(50, 50));

            Run(session, "STRETCH", "C", P(110, 110), P(-10, -10), Enter, P(0, 0), P(20, 0));

            Assert.True(hatch.Associative);
            Assert.Equal("20,0 120,100", Box(hatch));
        }

        [Fact]
        public void Move_OfAWallOffTheLineStillLetsTheAssociationGo()
        {
            (CadDocument document, CadCommandSession session) = Drawing(
                Line(-200, 0, 400, 0),
                Chain(false, (0, 0), (0, 100), (100, 100), (100, 0))
            );
            DxfHatch hatch = Hatch(document, session, P(50, 50));
            string walls = document.ModelSpace.Block.OfType<DxfPolyline>().Single().Handle;

            Run(session, "MOVE", new[] { walls }, Enter, P(0, 0), P(110, 20));

            Assert.False(hatch.Associative);
            Assert.Equal("0,0 100,100", Box(hatch));
        }

        [Theory]
        // The window holds the centre and no point of the boundary: the hatch goes alone, and lets the boundary go.
        [InlineData(40, 40, 60, 60, false, "50,0 150,100")]
        [InlineData(40, -10, 60, 60, false, "50,0 150,100")]
        // The window holds points of the boundary: the hatch follows them, the centre or not.
        [InlineData(-10, -10, 110, 60, true, "0,0 150,100")]
        [InlineData(40, -10, 110, 110, true, "0,0 150,100")]
        [InlineData(90, -10, 110, 110, true, "0,0 150,100")]
        [InlineData(-10, -10, 110, 110, true, "50,0 150,100")]
        public void Stretch_OfAnAssociativeHatchWithItsBoundaryFollowsWhatMoved(
            double x0,
            double y0,
            double x1,
            double y1,
            bool stays,
            string expected
        )
        {
            (CadDocument document, CadCommandSession session) = Drawing(Square(0, 0, 100, 100));
            DxfHatch hatch = Hatch(document, session, P(10, 10));

            Run(session, "STRETCH", "C", P(x0, y0), P(x1, y1), Enter, P(0, 0), P(50, 0));

            Assert.Equal(stays, hatch.Associative);
            Assert.Equal(expected, Box(hatch));
        }

        [Fact]
        public void Stretch_KeepsAnIslandThatStaysWhereTheHatchGoesByItsCentre()
        {
            var island = new DxfCircle(new GeoPoint3(20, 50, 0), new GeoVector3(0, 0, 1), 5.0);
            (CadDocument document, CadCommandSession session) = Drawing(Square(0, 0, 100, 100), island);
            DxfHatch hatch = Hatch(document, session, P(5, 5));
            Assert.Equal(2, hatch.NumberOfLoops);

            Run(session, "STRETCH", "C", P(40, -10), P(110, 110), Enter, P(0, 0), P(50, 0));

            Assert.True(hatch.Associative);
            Assert.Equal("0,0 150,100", Box(hatch));
            Assert.Equal(150.0 * 100.0 - System.Math.PI * 25.0, hatch.Area, 3);
        }
    }
}
