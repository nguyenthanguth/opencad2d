using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A dimension tied into a block reference that is then scaled unevenly keeps its points, also when the reference is moved
    /// afterwards, as AutoCAD 2021 (accoreconsole, entmod of groups 41 and 42 to 2 and 1); scaled evenly, it follows.
    /// </summary>
    public class TiedInsertMadeUnevenTests
    {
        [Theory]
        [InlineData("2.0", 20.0, 11.0)]
        [InlineData("1.0", 10.0, 5.0)]
        public void ADimensionTiedIntoIt_FollowsOnlyAnEvenScale(string y, double x, double end)
        {
            CadCommandSession session = Session(Blank());
            session.Feed("(setvar \"DIMASSOC\" 2)");
            session.Feed(
                "(progn (entmake '((0 . \"BLOCK\") (2 . \"B\") (70 . 0) (10 0.0 0.0 0.0)))"
                    + " (entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 5.0 0.0))) (entmake '((0 . \"ENDBLK\")))"
                    + " (entmake '((0 . \"INSERT\") (2 . \"B\") (10 0.0 0.0 0.0))) (setq i (entlast))"
                    + " (command \"_.DIMLINEAR\" \"_END\" \"0,0\" \"_END\" \"10,5\" \"5,15\"))"
            );
            session.Feed(
                "(progn (entmod (subst '(41 . 2.0) '(41 . 1.0) (subst '(42 . "
                    + y
                    + ") '(42 . 1.0) (subst '(43 . "
                    + y
                    + ") '(43 . 1.0) (entget i))))) (command \"_.MOVE\" i \"\" \"0,0\" \"0,1\"))"
            );
            DxfDimension dimension = session.Document.ModelSpace.Block.OfType<DxfDimension>().Single();
            var aligned = Assert.IsAssignableFrom<DxfRotatedDimension>(dimension);
            Assert.Equal(x, aligned.XLine2Point.X, 6);
            Assert.Equal(end, aligned.XLine2Point.Y, 6);
        }
    }
}
