using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// OpenCAD2D's own DCANGULAR. The expected values are those of AutoCAD 2021's accoreconsole (DCANGULAR, then -PARAMETERS
    /// Edit): the line or the end picked second turns, whichever way the angle runs and the lines are drawn, and keeps its
    /// length; an angle of three points moves as AutoCAD's when one of two lines is moved.
    /// </summary>
    public sealed class AngleConstraintPickOrderTests
    {
        private static CadCommandSession Lines(string from1, string to1, string from2, string to2)
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", from1, to1, Enter);
            Run(session, "LINE", from2, to2, Enter);
            return session;
        }

        private static void Same(CadCommandSession session, params double[] expected)
        {
            double[] found = All<DxfLine>(session.Document.ModelSpace)
                .SelectMany(l => new[] { l.StartPoint.X, l.StartPoint.Y, l.EndPoint.X, l.EndPoint.Y })
                .ToArray();
            Assert.Equal(expected.Length, found.Length);

            for (int i = 0; i < expected.Length; i++)
            {
                Assert.InRange(found[i], expected[i] - 0.001, expected[i] + 0.001);
            }
        }

        // The flat line (0,0)-(100,0) is drawn first and the slanting one (0,0)-(70,70) second, each either way round.
        [Theory]
        [InlineData("0,0", "100,0", "0,0", "70,70", 50, 0, 35, 35, 0, 0, 100, 0, 0, 0, 85.7321, 49.4975)]
        [InlineData("0,0", "100,0", "0,0", "70,70", 35, 35, 50, 0, 0, 0, 96.5926, 25.8819, 0, 0, 70, 70)]
        [InlineData("0,0", "100,0", "70,70", "0,0", 50, 0, 35, 35, 0, 0, 100, 0, 85.7321, 49.4975, 0, 0)]
        [InlineData("0,0", "100,0", "70,70", "0,0", 35, 35, 50, 0, 0, 0, 96.5926, 25.8819, 70, 70, 0, 0)]
        [InlineData("100,0", "0,0", "0,0", "70,70", 50, 0, 35, 35, 100, 0, 0, 0, 0, 0, 85.7321, 49.4975)]
        [InlineData("100,0", "0,0", "70,70", "0,0", 35, 35, 50, 0, 96.5926, 25.8819, 0, 0, 70, 70, 0, 0)]
        public void TheLinePickedSecondTurns(
            string from1,
            string to1,
            string from2,
            string to2,
            double pickX,
            double pickY,
            double nextX,
            double nextY,
            double a,
            double b,
            double c,
            double d,
            double e,
            double f,
            double g,
            double h
        )
        {
            CadCommandSession session = Lines(from1, to1, from2, to2);
            Run(session, "DCANGULAR", P(pickX, pickY), P(nextX, nextY), P(90, 20), Enter);

            Run(session, "-PARAMETERS", "E", "ang1", "30");

            Same(session, a, b, c, d, e, f, g, h);
        }

        // The sector of an angle between two lines and of three points as AutoCAD 2021 writes it in the constraint's node
        // (group 280): 0 and 1 with the line at 0 degrees picked first, 2 and 3 with the one at 45. Its AUDIT erased the
        // dimension of a constraint that wrote 0 for another sector.
        [Theory]
        [InlineData(50, 0, 35, 35, 90, 20, 0)]
        [InlineData(50, 0, 35, 35, -20, 90, 1)]
        [InlineData(35, 35, 50, 0, 90, 20, 2)]
        [InlineData(35, 35, 50, 0, -20, 90, 3)]
        public void TheSectorIsWrittenAsAutoCadWritesIt(
            double firstX,
            double firstY,
            double nextX,
            double nextY,
            double x,
            double y,
            int sector
        )
        {
            CadCommandSession session = Lines("0,0", "100,0", "0,0", "70,70");

            Run(session, "DCANGULAR", P(firstX, firstY), P(nextX, nextY), P(x, y), Enter);

            // The node ends with its two dependencies (groups 340) and the sector.
            Match node = Regex.Match(Written(session), @" 340 \w+ 340 \w+ 280 (\d) ");
            Assert.True(node.Success);
            Assert.Equal(sector.ToString(CultureInfo.InvariantCulture), node.Groups[1].Value);
        }

        // AutoCAD 2021 writes a line from the vertex with an angle of three points, to the end on the other line; its AUDIT
        // erased the dimension without it.
        [Fact]
        public void AnAngleOfThreePointsIsWrittenWithTheLineFromItsVertex()
        {
            CadCommandSession session = Lines("200,0", "300,0", "210,20", "280,90");

            Run(session, "DCANGULAR", "3Point", P(200, 0), P(300, 0), P(280, 90), P(290, 30), Enter);

            // The construction line: a point, the vertex (200, 0), and (80, 90) from it to the end on the other line.
            Assert.Matches(
                @" 330 0 90 0 10 200(\.0)? 20 0(\.0)? 30 0(\.0)? 10 (80\.0000\d*|80(\.0)?|79\.9999\d*) 20 (90(\.0\d*)?|89\.9999\d*) 30 ",
                Written(session)
            );
        }

        // The drawing as DXF, a space for each end of a line.
        private static string Written(CadCommandSession session) =>
            string.Join(" ", session.Document.Database.ToText().Split('\n').Select(line => line.Trim()));

        // The vertex and the two ends picked; the end picked second turns about the vertex and keeps its length.
        [Theory]
        [InlineData(100, 0, 70, 70, 0, 0, 100, 0, 0, 0, 85.7321, 49.4975)]
        [InlineData(70, 70, 100, 0, 0, 0, 96.5926, 25.8819, 0, 0, 70, 70)]
        public void TheEndOfThreePointsPickedSecondTurns_AndKeepsItsLength(
            double x1,
            double y1,
            double x2,
            double y2,
            double a,
            double b,
            double c,
            double d,
            double e,
            double f,
            double g,
            double h
        )
        {
            CadCommandSession session = Lines("0,0", "100,0", "0,0", "70,70");
            Run(session, "DCANGULAR", "3Point", P(0, 0), P(x1, y1), P(x2, y2), P(90, 20), Enter);

            Run(session, "-PARAMETERS", "E", "ang1", "30");

            Same(session, a, b, c, d, e, f, g, h);
        }

        // Two lines apart, the angle from the start of the flat one to their far ends (48 degrees): MOVE of either by (0, 10)
        // leaves the moved line where it was put and carries the other across its own ray.
        [Theory]
        [InlineData(50, 0, 0, 10, 100, 10, 5.0345, 24.4138, 75.0345, 94.4138)]
        [InlineData(45, 55, -4.9655, 4.4138, 95.0345, 4.4138, 10, 30, 80, 100)]
        public void MovingOneLineOfAThreePointAngle_MovesTheOtherAsAutoCad(
            double pickX,
            double pickY,
            double a,
            double b,
            double c,
            double d,
            double e,
            double f,
            double g,
            double h
        )
        {
            CadCommandSession session = Lines("0,0", "100,0", "10,20", "80,90");
            Run(session, "DCANGULAR", "3Point", P(0, 0), P(100, 0), P(80, 90), P(90, 30), Enter);

            Run(session, "MOVE", P(pickX, pickY), Enter, "0,0", "0,10");

            Same(session, a, b, c, d, e, f, g, h);
        }

        // The same with the two lines starting at one point, which the vertex is picked at: moving either carries the other.
        [Theory]
        [InlineData(50, 0)]
        [InlineData(35, 35)]
        public void MovingOneLineOfAThreePointAngle_AtASharedStart_CarriesTheOther(double pickX, double pickY)
        {
            CadCommandSession session = Lines("0,0", "100,0", "0,0", "70,70");
            Run(session, "DCANGULAR", "3Point", P(0, 0), P(100, 0), P(70, 70), P(90, 20), Enter);

            Run(session, "MOVE", P(pickX, pickY), Enter, "0,0", "0,10");

            Same(session, 0, 10, 100, 10, 0, 10, 70, 80);
        }
    }
}
