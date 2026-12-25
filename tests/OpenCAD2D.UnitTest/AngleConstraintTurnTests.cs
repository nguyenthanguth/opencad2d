using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A lone angle constraint between two lines. The expected values are those of AutoCAD 2021's accoreconsole (DIMANGULAR,
    /// DIMCONSTRAINT Convert, then -PARAMETERS Edit): the first picked line stays, the second turns about the point where they cross
    /// and keeps its length. Parked: with the second line picked first, or a line drawn against the sector, the pick order is not
    /// kept in the drawing and OpenCAD2D turns the line the angle runs to.
    /// </summary>
    public sealed class AngleConstraintTurnTests
    {
        private static double[] Ends(DxfLine line) =>
            new[] { line.StartPoint.X, line.StartPoint.Y, line.EndPoint.X, line.EndPoint.Y };

        [Theory]
        // The two lines, the points picked on them in order, the angle typed, and where each line ends up.
        [InlineData("0,0", "100,0", "0,0", "70,70", 50, 0, 35, 35, "30", 0, 0, 100, 0, 0, 0, 85.7321, 49.4975)]
        [InlineData(
            "10,0",
            "100,0",
            "20,20",
            "70,70",
            50,
            0,
            35,
            35,
            "30",
            10,
            0,
            100,
            0,
            24.4949,
            14.1421,
            85.7321,
            49.4975
        )]
        [InlineData("0,0", "100,0", "0,0", "70,70", 50, 0, 35, 35, "100", 0, 0, 100, 0, 0, 0, -17.1903, 97.491)]
        public void ALoneAngleConstraint_TurnsTheSecondLine(
            string from1,
            string to1,
            string from2,
            string to2,
            double pickX,
            double pickY,
            double nextX,
            double nextY,
            string angle,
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
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", from1, to1, Enter);
            Run(session, "LINE", from2, to2, Enter);
            Run(session, "DCANGULAR", P(pickX, pickY), P(nextX, nextY), P(90, 20), Enter);

            Run(session, "-PARAMETERS", "E", "ang1", angle);

            DxfLine[] lines = All<DxfLine>(session.Document.ModelSpace).ToArray();
            double[] expected = { a, b, c, d, e, f, g, h };
            double[] found = Ends(lines[0]).Concat(Ends(lines[1])).ToArray();

            for (int i = 0; i < expected.Length; i++)
            {
                Assert.InRange(found[i], expected[i] - 0.001, expected[i] + 0.001);
            }
        }
    }
}
