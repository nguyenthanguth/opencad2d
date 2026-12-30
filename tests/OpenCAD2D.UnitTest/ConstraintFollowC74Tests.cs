using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What follows a MOVE of one of the objects a constraint ties, as AutoCAD 2021's accoreconsole answered (C74).</summary>
    public sealed class ConstraintFollowC74Tests
    {
        [Fact]
        public void AnArcFollowsTheLineItTouchesWhole()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var arc = new DxfArc(new GeoPoint3(400.2, 323.5, 0), 38, 0.4, 4.1);
            document.Database.ModelSpace.AppendEntity(arc);
            Run(session, "(command \"_.LINE\" '(306.68184605 588.21322652) '(326.3 550.1) \"\")");
            Run(session, "(command \"_.GCTANGENT\" '(316.49 569.16) '(375.0 352.0))");

            Run(session, "(command \"_.MOVE\" (entlast) \"\" \"_non\" '(0 0) \"_non\" '(3 8))");

            // AutoCAD moves the arc by the least that keeps it touching, its angles as they were.
            Assert.Equal(405.82699295, arc.Center.X, 3);
            Assert.Equal(326.3964017, arc.Center.Y, 3);
            Assert.Equal(0.4, arc.StartAngle, 4);
            Assert.Equal(4.1, arc.EndAngle, 4);
        }

        [Fact]
        public void TheAxisOfASymmetryStaysWhenItsFirstPointIsMoved()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(
                session,
                "(command \"_.LINE\" '(1000 1000) '(1100 1020) \"\")",
                "(command \"_.LINE\" '(1146.88279302 1017.65586035) '(1230 1140) \"\")",
                "(command \"_.LINE\" '(1120 950) '(1130 1150) \"\")"
            );
            Run(session, "(command \"_.GCSYMMETRIC\" \"2P\" '(1100 1020) '(1146.88279302 1017.65586035) '(1123 1010))");
            DxfLine first = All<DxfLine>(document.ModelSpace)[0];

            Run(
                session,
                "(command \"_.MOVE\" (handent \""
                    + first.Handle
                    + "\") \"\" \"_non\" '(0 0) \"_non\" '(39.22322703 7.84464541))"
            );

            DxfLine second = All<DxfLine>(document.ModelSpace)[1];
            DxfLine axis = All<DxfLine>(document.ModelSpace)[2];
            Near(new GeoPoint3(1120, 950, 0), axis.StartPoint, 1E-4);
            Near(new GeoPoint3(1130, 1150, 0), axis.EndPoint, 1E-4);
            Near(new GeoPoint3(1108.63770133, 1029.3739217, 0), second.StartPoint, 1E-4);
            Near(new GeoPoint3(1191.75490831, 1151.71806135, 0), second.EndPoint, 1E-4);
        }
    }
}
