using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An angle constraint edited to 30 where one of its two lines is held by a fix constraint. The expected values are those of
    /// AutoCAD 2021's accoreconsole: DCANGULAR on lines from (0, 0) to (100, 0) and from (70, 70) to (0, 0), GCFIX, then
    /// -PARAMETERS Edit ang1 30.
    /// </summary>
    public sealed class AngleConstraintFixedTests
    {
        [Theory]
        // What GCFIX is answered with, then the first line's and the second line's ends after the edit.
        [InlineData("O", 35, 35, 0, 0, 96.5926, 25.8819, 70, 70, 0, 0)]
        [InlineData("O", 50, 0, 0, 0, 100, 0, 85.7321, 49.4975, 0, 0)]
        [InlineData(null, 69, 69, 0, 0, 100, 0, 70, 70, -15.7321, 20.5025)]
        [InlineData(null, 100, 0, 0, 0, 100, 0, 85.7321, 49.4975, 0, 0)]
        public void TheLineThatIsNotHeld_Turns(
            string option,
            double x,
            double y,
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
            Run(session, "LINE", "0,0", "100,0", Enter);
            Run(session, "LINE", "70,70", "0,0", Enter);
            Run(session, "DCANGULAR", P(50, 0), P(35, 35), P(90, 20), Enter);

            if (option == null)
            {
                Run(session, "GCFIX", P(x, y));
            }
            else
            {
                Run(session, "GCFIX", option, P(x, y));
            }

            Run(session, "-PARAMETERS", "E", "ang1", "30");

            DxfLine[] lines = All<DxfLine>(session.Document.ModelSpace).ToArray();
            double[] expected = { a, b, c, d, e, f, g, h };
            double[] found = lines
                .SelectMany(l => new[] { l.StartPoint.X, l.StartPoint.Y, l.EndPoint.X, l.EndPoint.Y })
                .ToArray();

            for (int i = 0; i < expected.Length; i++)
            {
                Assert.True(
                    System.Math.Abs(expected[i] - found[i]) <= 0.001,
                    "found " + string.Join(" ", found.Select(v => v.ToString("0.####")))
                );
            }
        }
    }
}
