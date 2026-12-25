using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words of a mirrored block exploded follow MIRRTEXT, as AutoCAD 2021's (measured in accoreconsole): readable with
    /// 0, written backwards with 1, their normal up the Z axis either way.
    /// </summary>
    public class ExplodeMirroredWordsTests
    {
        [Theory]
        [InlineData("0", false)]
        [InlineData("1", true)]
        public void ExplodeOfAMirroredInsert_TurnsItsWordsAsMirrtextSays(string mirrtext, bool backwards)
        {
            CadCommandSession session = Session(Blank());
            session.Feed("(setvar \"MIRRTEXT\" " + mirrtext + ")");
            session.Feed("(command \"_.TEXT\" \"_J\" \"_MC\" \"10,0\" \"2.5\" \"0\" \"AB\")");
            session.Feed("(command \"_.-BLOCK\" \"B\" \"0,0\" (entlast) \"\")");
            session.Feed("(command \"_.-INSERT\" \"B\" \"100,50\" \"-1\" \"1\" \"0\")");
            session.Feed("(command \"_.EXPLODE\" (entlast))");

            DxfDBText text = Assert.Single(All<DxfDBText>(session.Document.ModelSpace));
            Assert.Equal(1.0, text.Normal.Z, 9);
            Assert.Equal(backwards, text.IsMirroredInX);
            Assert.Equal(0.0, text.Rotation, 9);
            Assert.Equal(90.0, text.AlignmentPoint.X, 2);
            Assert.Equal(50.0, text.AlignmentPoint.Y, 6);
            Assert.Equal(backwards, text.Position.X > 90.0);
        }
    }
}
