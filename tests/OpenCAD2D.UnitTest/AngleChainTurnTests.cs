using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An angle constraint whose second line has another tied to its end, turned as AutoCAD 2021's accoreconsole turns it (probe i
    /// of C17): the two turn together, rigidly, about the point a lone second line turns about.
    /// </summary>
    public sealed class AngleChainTurnTests
    {
        [Theory]
        // The second line's ends, the third line's far end, the value typed, and where AutoCAD puts the second line and that end.
        [InlineData(0, 0, 13.4284, 46.6216, 22.543, 7.4757, "96.756", 0, 0, -5.708, 48.180, 17.878, 15.635)]
        [InlineData(
            31.262,
            24.983,
            71.2709,
            61.8931,
            116.3378,
            61.2882,
            "40.15",
            32.344,
            23.757,
            73.951,
            58.855,
            118.947,
            56.252
        )]
        public void TheChainTurnsWithTheSecondLine(
            double x0,
            double y0,
            double x1,
            double y1,
            double farX,
            double farY,
            string value,
            double sx,
            double sy,
            double ex,
            double ey,
            double endX,
            double endY
        )
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            Run(session, "LINE", P(x0, y0), P(x1, y1), Enter);
            Run(session, "LINE", P(x1, y1), P(farX, farY), Enter);
            double Along(double from, double to, double f) => from + f * (to - from);
            Run(
                session,
                "GCCOINCIDENT",
                P(Along(x0, x1, 0.9), Along(y0, y1, 0.9)),
                P(Along(x1, farX, 0.1), Along(y1, farY, 0.1))
            );
            Run(session, "DCANGULAR", P(37, 0), P(Along(x0, x1, 0.37), Along(y0, y1, 0.37)), P(60, 25), Enter);

            Run(session, "-PARAMETERS", "E", "ang1", value);

            DxfLine[] lines = All<DxfLine>(session.Document.ModelSpace).ToArray();
            double[] found =
            {
                lines[1].StartPoint.X,
                lines[1].StartPoint.Y,
                lines[1].EndPoint.X,
                lines[1].EndPoint.Y,
                lines[2].StartPoint.X,
                lines[2].StartPoint.Y,
                lines[2].EndPoint.X,
                lines[2].EndPoint.Y,
            };
            double[] wanted = { sx, sy, ex, ey, ex, ey, endX, endY };

            for (int i = 0; i < wanted.Length; i++)
            {
                Assert.InRange(found[i], wanted[i] - 0.002, wanted[i] + 0.002);
            }
        }
    }
}
