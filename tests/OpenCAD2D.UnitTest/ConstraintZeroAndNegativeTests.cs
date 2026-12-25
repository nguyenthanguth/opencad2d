using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The values of nought and below it that a dimensional constraint is given, as AutoCAD 2021's -PARAMETERS takes them: a
    /// distance of 0 makes a line a point, and a radius of -5 is 5.
    /// </summary>
    public class ConstraintZeroAndNegativeTests
    {
        private static CadDocument Drawing(out CadCommandSession session, params object[] drawn)
        {
            CadDocument document = Blank();
            session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, drawn);
            return document;
        }

        [Theory]
        [InlineData("DCHORIZONTAL", 100, 0)]
        [InlineData("DCVERTICAL", 0, 100)]
        [InlineData("DCALIGNED", 60, 80)]
        public void ADistanceOfNought_MakesTheLineAPoint(string command, double x, double y)
        {
            CadDocument document = Drawing(out CadCommandSession session, "LINE", P(0, 0), P(x, y), Enter);
            Run(session, command, P(0, 0), P(x, y), P(x / 2 - 20, y / 2 + 20), Enter);

            Run(session, "-PARAMETERS", "Edit", "d1", "0", "eXit");

            DxfLine line = All<DxfLine>(document.ModelSpace).Single();
            Assert.Equal(0.0, line.StartPoint.DistanceTo(line.EndPoint), 6);
            Run(session, "U");
            line = All<DxfLine>(document.ModelSpace).Single();
            Assert.Equal(x, line.EndPoint.X, 6);
            Assert.Equal(y, line.EndPoint.Y, 6);
        }

        // A point has no direction of its own: AutoCAD 2021 lays the line of 100 from (0, 0) to (60, 80), set to 0 and then
        // to 50, from (0, 0) to (50, 0).
        [Theory]
        [InlineData("DCHORIZONTAL", 100, 0, 50, 0)]
        [InlineData("DCVERTICAL", 0, 100, 0, 50)]
        [InlineData("DCALIGNED", 60, 80, 50, 0)]
        public void APointGivenALengthAgain_IsALineAsAutoCadLaysIt(
            string command,
            double x,
            double y,
            double endX,
            double endY
        )
        {
            CadDocument document = Drawing(out CadCommandSession session, "LINE", P(0, 0), P(x, y), Enter);
            Run(session, command, P(0, 0), P(x, y), P(x / 2 - 20, y / 2 + 20), Enter);
            Run(session, "-PARAMETERS", "Edit", "d1", "0");

            Run(session, "-PARAMETERS", "Edit", "d1", "50");

            DxfLine line = All<DxfLine>(document.ModelSpace).Single();
            Assert.Equal(0.0, line.StartPoint.X, 6);
            Assert.Equal(0.0, line.StartPoint.Y, 6);
            Assert.Equal(endX, line.EndPoint.X, 6);
            Assert.Equal(endY, line.EndPoint.Y, 6);
        }

        [Theory]
        [InlineData("DCRADIUS", "rad1", "-5")]
        [InlineData("DCDIAMETER", "dia1", "-10")]
        public void ANegativeSizeOfACircle_IsTheSize(string command, string name, string value)
        {
            CadDocument document = Drawing(out CadCommandSession session, "CIRCLE", P(0, 0), "20");
            Run(session, command, P(20, 0), P(30, 30), Enter);

            Run(session, "-PARAMETERS", "Edit", name, value, "eXit");

            Assert.Equal(5.0, All<DxfCircle>(document.ModelSpace).Single().Radius, 6);
            Assert.StartsWith(name + "=" + value, All<DxfDimension>(document.ModelSpace).Single().DimensionText);
        }
    }
}
