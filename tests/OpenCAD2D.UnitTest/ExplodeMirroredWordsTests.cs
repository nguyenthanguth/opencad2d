using System;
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

        // AutoCAD 2021, accoreconsole (probe l2/ac/f4): "AB g" 2.5 high in txt.shx in a block inserted at (100, 500) scaled
        // -1 by 1 and exploded under MIRRTEXT 1. Held by the right, the middle or both ends the words are written backwards as
        // well, both their points mirrored (held at 10 by the right, its first point 0.83: AutoCAD 90 and 99.17), where the
        // library keeps them readable. With no font here the first point is as the block holds it.
        [Theory]
        [InlineData(2, 10.0)]
        [InlineData(5, 30.0)]
        [InlineData(4, 10.0)]
        public void ExplodeUnderMirrtext1_WritesWordsHeldByASecondPointBackwards(int held, double second)
        {
            CadCommandSession session = Session(Blank());
            session.Document.Database.TextStyleTable["Standard"].FileName = "nofont.shx";
            session.Feed("(setvar \"MIRRTEXT\" 1)");
            session.Feed(
                FormattableString.Invariant(
                    $"(entmake (list '(0 . \"TEXT\") '(10 10.0 30.0 0.0) '(40 . 2.5) '(1 . \"AB g\") '(72 . {held}) '(11 {second} 30.0 0.0)))"
                )
            );
            double first = Assert.Single(All<DxfDBText>(session.Document.ModelSpace)).Position.X;
            session.Feed("(command \"_.-BLOCK\" \"B\" \"0,0\" (entlast) \"\")");
            session.Feed("(command \"_.-INSERT\" \"B\" \"100,500\" \"-1\" \"1\" \"0\")");
            session.Feed("(command \"_.EXPLODE\" (entlast))");

            DxfDBText text = Assert.Single(All<DxfDBText>(session.Document.ModelSpace));
            Assert.True(text.IsMirroredInX);
            Assert.Equal(1.0, text.Normal.Z, 9);
            Assert.Equal(100.0 - first, text.Position.X, 9);
            Assert.Equal(100.0 - second, text.AlignmentPoint.X, 9);

            session.Feed("(command \"_.U\")");
            Assert.Empty(All<DxfDBText>(session.Document.ModelSpace));
        }
    }
}
