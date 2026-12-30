using System;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021, reading a DXF, drops a constraint off by 3E-10 mm or more (C74): what a solve corrects by a speck is
    /// written back, however small the correction beside the coordinates.
    /// </summary>
    public sealed class ConstraintKeptC74Tests
    {
        [Theory]
        [InlineData("500.000000005")]
        [InlineData("500.0000000005")]
        public void ALineMadeLevelIsLevelToTheBit(string y)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "(command \"_.LINE\" \"500,500\" \"600," + y + "\" \"\")");

            Run(session, "(command \"_.GCHORIZONTAL\" \"550,500\")");

            DxfLine line = All<DxfLine>(document.ModelSpace)[0];
            Assert.True(Math.Abs(line.EndPoint.Y - line.StartPoint.Y) <= 1E-11);
        }

        [Fact]
        public void APointPutOnALineBySpeckIsOnIt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(
                session,
                "(command \"_.LINE\" \"400,300\" \"700,300\" \"\")",
                "(command \"_.LINE\" \"500,300.000000005\" \"500,400\" \"\")"
            );

            Run(session, "(command \"_.GCCOINCIDENT\" \"500,300\" \"_O\" \"450,300\")");

            DxfLine on = All<DxfLine>(document.ModelSpace)[0];
            DxfLine point = All<DxfLine>(document.ModelSpace)[1];
            double along = (on.EndPoint.X - on.StartPoint.X);
            double up = (on.EndPoint.Y - on.StartPoint.Y);
            double off =
                Math.Abs(along * (point.StartPoint.Y - on.StartPoint.Y) - up * (point.StartPoint.X - on.StartPoint.X))
                / Math.Sqrt(along * along + up * up);
            Assert.True(off <= 1E-11, "off by " + off);
        }
    }
}
