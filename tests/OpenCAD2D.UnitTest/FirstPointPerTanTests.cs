using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// PER and TAN typed at a command's first point are drawn from the last point, as AutoCAD 2021 draws them (measured in
    /// accoreconsole): with LASTPOINT at (50, 90), PER on the line of y = -40 is (50, -40), and with LASTPOINT at (200, 90),
    /// TAN on the circle of radius 10 about the origin of x = 200 picked at (210, 0) is (209.9381, 1.1111).
    /// </summary>
    public class FirstPointPerTanTests
    {
        private static CadCommandSession Drawing(out CadDocument document)
        {
            var db = new DxfDatabase("AC1032");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(-30, -40, 0), new GeoPoint3(100, -40, 0)));
            db.ModelSpace.AppendEntity(new DxfCircle { Center = new GeoPoint3(200, 0, 0), Radius = 10 });
            db.ModelSpace.AppendEntity(new DxfCircle { Center = new GeoPoint3(600, 0, 0), Radius = 3 });
            var block = new DxfBlockTableRecord { Name = "BK" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle { Center = new GeoPoint3(0, 0, 0), Radius = 3 });
            document = CadDocument.From(db, "first-point.dxf");
            return Session(document);
        }

        [Theory]
        [InlineData("ID")]
        [InlineData("RECTANG")]
        [InlineData("CIRCLE")]
        [InlineData("POLYGON|4")]
        [InlineData("ELLIPSE")]
        [InlineData("ELLIPSE|Center")]
        [InlineData("-INSERT|BK")]
        [InlineData("TEXT")]
        [InlineData("MTEXT")]
        [InlineData("DONUT|1|2")]
        [InlineData("POINT")]
        [InlineData("MLINE")]
        [InlineData("SPLINE")]
        [InlineData("PLINE")]
        [InlineData("SOLID")]
        [InlineData("DIST")]
        [InlineData("RAY")]
        [InlineData("LEADER")]
        [InlineData("MLEADER")]
        [InlineData("DIMLINEAR")]
        [InlineData("DIMORDINATE")]
        public void PerAndTanAtTheFirstPointAreDrawnFromTheLastPoint(string command)
        {
            foreach (bool tangent in new[] { false, true })
            {
                CadCommandSession session = Drawing(out _);
                session.SetLastPoint(new GeoPoint3(tangent ? 200 : 50, 90, 0));

                foreach (string input in command.Split('|'))
                {
                    Run(session, input);
                }

                session.FeedTyped(tangent ? "_tan" : "_per");
                Run(session, tangent ? "210,0" : "20,-40");

                Assert.Equal(tangent ? 209.9381 : 50.0, session.LastPoint.X, 3);
                Assert.Equal(tangent ? 1.1111 : -40.0, session.LastPoint.Y, 3);
                Run(session, Esc);
            }
        }

        [Fact]
        public void PerIsDrawnFromWhereLastPointStandsWhenThePointIsGiven()
        {
            CadCommandSession session = Drawing(out _);
            session.SetLastPoint(new GeoPoint3(50, 90, 0));

            Run(
                session,
                "(progn (command \"_.RECTANG\") (setvar \"LASTPOINT\" (quote (70 90))) (command \"_per\" (quote (20 -40))))"
            );

            Assert.Equal(70.0, session.LastPoint.X, 3);
            Assert.Equal(-40.0, session.LastPoint.Y, 3);
            Run(session, Esc);
        }

        [Theory]
        [InlineData("MOVE")]
        [InlineData("COPY")]
        [InlineData("ROTATE")]
        [InlineData("SCALE")]
        [InlineData("MIRROR")]
        public void PerAtTheBasePointIsDrawnFromTheLastPoint(string command)
        {
            CadCommandSession session = Drawing(out CadDocument document);
            string far = All<DxfCircle>(document.ModelSpace)[1].Handle;
            session.SetLastPoint(new GeoPoint3(50, 90, 0));

            Run(session, command, new[] { far }, Enter);
            session.FeedTyped("_per");
            Run(session, "20,-40");

            Assert.Equal(50.0, session.LastPoint.X, 3);
            Assert.Equal(-40.0, session.LastPoint.Y, 3);
            Run(session, Esc);
        }
    }
}
