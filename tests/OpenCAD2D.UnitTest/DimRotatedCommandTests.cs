using System;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>DIMROTATED, which asks the angle of the dimension line first, as AutoCAD 2021 does.</summary>
    public class DimRotatedCommandTests
    {
        [Fact]
        public void TheAngleIsAskedFirst_ThenTheOriginsAndThePlace()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "DIMROTATED", "30", P(0, 0), P(40, 10), P(20, 30));

            var dimension = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.False(session.IsRunning);
            // 40 cos 30 + 10 sin 30, as AutoCAD 2021 measures it.
            Assert.Equal(39.641, dimension.Measurement, 3);
            Assert.Equal("DIMROTATED", document.NextUndo.Name);
        }

        [Fact]
        public void EnterTakesNought_AndALineSelectedIsMeasuredAlongIt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 50), P(40, 60), Enter);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;

            Run(session, "DIMROTATED", Enter, Enter, new[] { line }, P(20, 80));

            var dimension = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.Equal(40.0, dimension.Measurement, 9);
        }

        [Fact]
        public void TwoPointsGiveTheAngle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "DIMROTATED", P(0, 0), P(10, 10), P(40, 0), P(20, 30), P(0, 60));

            var dimension = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            // 20 cos 45 less 30 sin 45 along the line, its length whichever way.
            Assert.Equal(10.0 * Math.Sqrt(2.0) / 2.0, dimension.Measurement, 9);
        }

        [Fact]
        public void ALispCallMakesOne()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            session.Lisp.Run("(command \"_.DIMROTATED\" 30 '(0 0) '(40 10) '(20 30))");

            var dimension = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.Equal(39.641, dimension.Measurement, 3);
        }

        [Fact]
        public void EnterRepeatsItAskingTheAngleAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "DIMROTATED", "30", P(0, 0), P(40, 10), P(20, 30), Enter);

            Assert.Contains("angle of dimension line <0>", session.Prompt.Text, StringComparison.Ordinal);
        }
    }
}
