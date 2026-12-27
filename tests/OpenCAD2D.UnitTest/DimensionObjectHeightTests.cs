using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Heights of dimensions under a UCS 5 up and turned 30 degrees, as AutoCAD 2021 has them (accoreconsole, 2026-12-27): an
    /// angular dimension of two lines keeps the lines' own height, and an ordinate's leader ends at the height of its point.
    /// </summary>
    public sealed class DimensionObjectHeightTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Turned() =>
            Run(
                Session(CadDocument.From(new DxfDatabase("AC1032"), "height.dxf")),
                "UCS",
                "O",
                "10,20,5",
                "UCS",
                "Z",
                "30"
            );

        [Fact]
        public void AnAngularDimensionOfTwoLinesKeepsTheirHeight()
        {
            CadCommandSession session = Turned();
            Run(session, "LINE", "0,0,1", "40,0,1", Enter);
            string first = session.Document.Database.ModelSpace.Last().Handle;
            Run(session, "LINE", "0,0,1", "30,30,1", Enter);
            string second = session.Document.Database.ModelSpace.Last().Handle;

            Run(session, "DIMANGULAR", new[] { first }, new[] { second }, "30,10,0");

            DxfLineAngularDimension2 made = All<DxfLineAngularDimension2>(session.Document.ModelSpace).Single();
            Assert.Equal(6.0, made.XLine1Start.Z, 9);
            Assert.Equal(6.0, made.XLine2End.Z, 9);
            Assert.Equal(5.0, made.ArcPoint.Z, 9);
        }

        [Fact]
        public void AnOrdinatesLeaderEndsAtTheHeightOfItsPoint()
        {
            CadCommandSession session = Turned();

            Run(session, "DIMORDINATE", "20,10,3", "20,30,8");

            DxfOrdinateDimension made = All<DxfOrdinateDimension>(session.Document.ModelSpace).Single();
            Assert.Equal(8.0, made.DefiningPoint.Z, 9);
            Assert.Equal(13.0, made.LeaderEndPoint.Z, 9);
        }
    }
}
