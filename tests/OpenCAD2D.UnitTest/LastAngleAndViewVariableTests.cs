using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// LASTANGLE, SNAPANG, VIEWCTR's Z, the point LASTPOINT is offered as and FILLETRAD -5, as AutoCAD 2021 has them
    /// (measured in accoreconsole).
    /// </summary>
    public class LastAngleAndViewVariableTests
    {
        private static CadCommandSession Drawing(out CadDocument document)
        {
            document = CadDocument.From(new DxfDatabase("AC1032"), "variables.dxf");
            return Session(document);
        }

        private static double Number(CadCommandSession session, string name)
        {
            CadSystemVariable variable = session.Registry.FindVariable(name);
            Assert.NotNull(variable);
            return variable.GetNumbers(session)[0];
        }

        [Fact]
        public void LastAngleIsTheWayTheLastLineOrArcRanAtItsEnd()
        {
            CadCommandSession session = Drawing(out _);
            Assert.Equal(0.0, Number(session, "LASTANGLE"), 6);

            Run(session, "LINE", P(0, 30), P(10, 40), Enter);
            Assert.Equal(Math.PI / 4, Number(session, "LASTANGLE"), 6);

            Run(session, "CIRCLE", P(50, 50), "5");
            Assert.Equal(Math.PI / 4, Number(session, "LASTANGLE"), 6);

            Run(session, "ARC", P(10, 0), P(7.0710678118654755, 7.0710678118654755), P(0, 10));
            Assert.Equal(Math.PI, Math.Abs(Number(session, "LASTANGLE")), 6);

            Run(session, "PLINE", P(20, 0), P(30, 10), Enter);
            Assert.Equal(Math.PI / 4, Number(session, "LASTANGLE"), 6);
        }

        [Theory]
        [InlineData("3DPOLY", "0,0", "-10,10", 135.0)]
        [InlineData("3DPOLY", "0,0,0", "10,10,9", 0.0)]
        [InlineData("LINE", "0,0,0", "10,10,5", 0.0)]
        [InlineData("LINE", "0,0,7", "10,10,7", 45.0)]
        [InlineData("LINE", "3,3", "3,3", 0.0)]
        public void LastAngleFollowsA3dPolylineAndIsNoughtForALineThatRisesOrHasNoLength(
            string command,
            string from,
            string to,
            double degrees
        )
        {
            CadCommandSession session = Drawing(out _);
            Run(session, "LINE", P(0, 0), P(0, 10), Enter);

            Run(session, command, from, to, Enter);

            Assert.Equal(degrees, Number(session, "LASTANGLE") * 180.0 / Math.PI, 6);
        }

        [Fact]
        public void UndoingA3dPolylinesSegmentPutsLastAngleBackAndClosingSetsIt()
        {
            CadCommandSession session = Drawing(out _);
            Run(session, "LINE", P(0, 0), P(0, 10), Enter);
            Run(session, "3DPOLY", "0,0", "10,0", "U");
            Assert.Equal(Math.PI / 2, Number(session, "LASTANGLE"), 6);

            Run(session, "10,0", "10,10", "C");
            Assert.Equal(-3 * Math.PI / 4, Number(session, "LASTANGLE"), 6);
        }

        [Fact]
        public void SnapAngIsKeptInTheDrawingsActiveViewport()
        {
            CadCommandSession session = Drawing(out CadDocument document);

            Run(session, "SNAPANG", "45");

            Assert.Equal(Math.PI / 4, Number(session, "SNAPANG"), 6);
            Assert.True(document.Undo());
            Assert.Equal(0.0, Number(session, "SNAPANG"), 6);
            Assert.True(document.Redo());
            Assert.Equal(Math.PI / 4, Number(session, "SNAPANG"), 6);
            DxfDatabase again = DxfDatabase.Parse(document.Database.ToText());
            Assert.Equal(Math.PI / 4, Number(Session(CadDocument.From(again, "again.dxf")), "SNAPANG"), 6);
        }

        [Fact]
        public void TheViewCentreStandsAtTheElevation()
        {
            CadCommandSession session = Drawing(out _);
            Run(session, "ELEVATION", "7.5");

            Assert.Equal(7.5, session.Registry.FindVariable("VIEWCTR").GetNumbers(session)[2], 6);
        }

        [Theory]
        [InlineData("-1234567.891", "<-1.23456789E+06,5.37500000,-0.50000000>")]
        [InlineData("1234567.891", "<1234567.89100000,5.37500000,-0.50000000>")]
        public void LastPointIsOfferedWithAnExponentWhereItIsLongerThanSixteen(string x, string offered)
        {
            CadCommandSession session = Drawing(out _);
            Run(session, "LUPREC", "8", "ID", x + ",5.375,-0.5", "LASTPOINT");

            Assert.Contains(offered, session.Prompt.Text);
        }

        [Fact]
        public void ANegativeFilletRadiusIsRefusedAndNotAskedAgain()
        {
            CadCommandSession session = Drawing(out CadDocument document);
            Run(session, "FILLETRAD", "-5");

            Assert.False(session.IsRunning);
            Assert.Equal(0.0, document.Database.Filletrad);
        }
    }
}
