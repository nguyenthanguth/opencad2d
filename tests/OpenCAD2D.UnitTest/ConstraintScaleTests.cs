using System;
using System.Diagnostics;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Many constraints that do not hang together: each figure is solved by itself, and only what changed is drawn again.</summary>
    public class ConstraintScaleTests
    {
        [Fact]
        public void ANewDimensionalConstraint_LeavesThePicturesOfTheOthersAsTheyAre()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", "0,0", "100,0", Enter);
            Run(session, "LINE", "0,200", "100,200", Enter);
            Run(session, "DCLINEAR", P(0, 0), P(100, 0), P(50, -20), Enter);
            string[] before = Pictures(document).Single();

            Run(session, "DCLINEAR", P(0, 200), P(100, 200), P(50, 180), Enter);

            string[][] after = Pictures(document);
            Assert.Equal(2, after.Length);
            Assert.Equal(before, after[0]);
        }

        [Fact]
        public void AnEditThatChangesAConstraint_StillDrawsItsDimensionAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", "0,0", "100,0", Enter);
            Run(session, "LINE", "0,200", "100,200", Enter);
            Run(session, "DCLINEAR", P(0, 0), P(100, 0), P(50, -20), Enter);
            Run(session, "DCLINEAR", P(0, 200), P(100, 200), P(50, 180), Enter);
            string[][] before = Pictures(document);

            Run(session, "-PARAMETERS", "E", "d1", "150");

            string[][] after = Pictures(document);
            Assert.NotEqual(before[0], after[0]);
            Assert.Equal(before[1], after[1]);
            DxfDimension first = All<DxfDimension>(document.ModelSpace)[0];
            Assert.InRange(first.Measurement, 149.999999, 150.000001);
        }

        [Theory]
        // A line at 70 degrees: turned by 30 its words would read from above, and AutoCAD's dimensions never do.
        [InlineData("ROTATE", "30")]
        [InlineData("ROTATE", "150")]
        [InlineData("SCALE", "2")]
        [InlineData("MIRROR", "")]
        public void ADimensionTurnedWithItsLine_IsDrawnAgain(string command, string by)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", "0,0", "34.2,93.97", Enter);
            Run(session, "DCALIGNED", "0,0", "34.2,93.97", "40,30", Enter);
            DxfDimension dimension = All<DxfDimension>(document.ModelSpace)[0];
            double height = Words(dimension).TextHeight;
            string[] both = { All<DxfLine>(document.ModelSpace)[0].Handle, dimension.Handle };

            if (command == "MIRROR")
            {
                Run(session, command, both, Enter, "0,0", "100,0", "Y");
            }
            else
            {
                Run(session, command, both, Enter, "0,0", by);
            }

            DxfMText words = Words(All<DxfDimension>(document.ModelSpace)[0]);
            Assert.Equal(height, words.TextHeight, 9);
            Assert.True(Math.Cos(words.Rotation) > -1E-9, "the words stand at " + words.Rotation + " radians");
        }

        private static DxfMText Words(DxfDimension dimension) => dimension.DimBlock.OfType<DxfMText>().Single();

        // The handles of what each dimension is drawn with: a dimension drawn again gets new ones.
        private static string[][] Pictures(CadDocument document) =>
            All<DxfDimension>(document.ModelSpace).Select(d => d.DimBlock.Select(e => e.Handle).ToArray()).ToArray();
    }

    /// <summary>The time the solver takes for many figures that do not hang together.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class ConstraintScaleSpeedTests
    {
        [Fact]
        [Trait("Category", "Timing")]
        public void TwelveHundredLoneAngles_AreSolvedFigureByFigure()
        {
            CadDocument document = Blank();
            var set = new CadConstraintSet();
            var shapes = new System.Collections.Generic.Dictionary<string, CadShape>();

            for (int i = 0; i < 1200; i++)
            {
                double x = 200 * (i % 20);
                double y = 200 * (i / 20);
                string first = "A" + i;
                string second = "B" + i;
                shapes[first] = new CadShape(first, CadShapeKind.Line, new[] { x, y, x + 100, y });
                shapes[second] = new CadShape(second, CadShapeKind.Line, new[] { x, y, x + 70, y + 70 });
                set.Parameters.Add(new CadParameter("ang" + i, "45", 45.0, false));
                set.Dimensional.Add(
                    new CadDimConstraint(
                        CadDimKind.Angular,
                        new[] { new CadRef(first, -1, CadPart.Whole), new CadRef(second, -1, CadPart.Whole) },
                        "ang" + i
                    )
                    {
                        Direction = 1,
                    }
                );
            }

            var watch = Stopwatch.StartNew();

            CadSolveResult result = CadConstraintSolver.Solve(set, shapes, _ => 45.0, null);

            // 0.1 s on an idle machine; one rank over all 9 600 numbers took more than 10 s.
            Assert.True(watch.Elapsed.TotalSeconds < 4.0, "took " + watch.Elapsed.TotalSeconds + " s");
            Assert.True(result.Succeeded, result.Message);
            Assert.Equal(1200, result.Rank);
            Assert.Equal(9600 - 1200, result.Freedom);
        }
    }
}
