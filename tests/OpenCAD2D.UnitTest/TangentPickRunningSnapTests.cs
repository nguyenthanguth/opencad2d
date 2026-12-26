using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A point given where only an object is touched, after <c>_tan</c> or at Ttr's prompts, takes no running object snap,
    /// as AutoCAD 2021's <c>(command)</c> takes none: with OSMODE 4133, a new profile's, or 1, the circle of Tan, Tan, Tan in
    /// a triangle of side 100 has the radius 28.8675.
    /// </summary>
    public class TangentPickRunningSnapTests
    {
        private static CadCommandSession Triangle(int osmode)
        {
            CadCommandSession session = Session(Blank());
            Run(session, "LINE", "0,0", "100,0", "50,86.60254", "0,0", Enter);
            session.SnapAperture = 1.0;
            Run(session, "(setvar \"OSMODE\" " + osmode + ")");
            return session;
        }

        [Theory]
        [InlineData(1)]
        [InlineData(4133)]
        public void TanTanTanFromLisp_TouchesTheThreeLines(int osmode)
        {
            CadCommandSession session = Triangle(osmode);

            Run(session, "(command \"_CIRCLE\" \"3P\" \"_tan\" '(50 0) \"_tan\" '(75 43.3) \"_tan\" '(25 43.3))");

            DxfCircle circle = Assert.Single(All<DxfCircle>(session.Document.ModelSpace));
            Assert.Equal(28.8675, circle.Radius, 3);
        }

        [Fact]
        public void TtrFromLisp_TouchesTheTwoLinesPicked()
        {
            CadCommandSession session = Triangle(1);

            Run(session, "(command \"_CIRCLE\" \"_Ttr\" '(50 0) '(75 43.3) 10)");

            DxfCircle circle = Assert.Single(All<DxfCircle>(session.Document.ModelSpace));
            Assert.Equal(10.0, circle.Center.Y, 3);
            Assert.Equal(82.679492, circle.Center.X, 4);
        }

        /// <summary>A point the circle passes through takes the running snaps, as before and as AutoCAD 2021.</summary>
        [Fact]
        public void APointWithNoTan_StillTakesTheRunningSnap()
        {
            CadCommandSession session = Triangle(1);

            Run(session, "(command \"_CIRCLE\" \"2P\" '(60 0) '(0.5 0))");

            DxfCircle circle = Assert.Single(All<DxfCircle>(session.Document.ModelSpace));
            Assert.Equal(50.0, circle.Radius, 9);
            Assert.Equal(50.0, circle.Center.X, 9);
        }
    }
}
