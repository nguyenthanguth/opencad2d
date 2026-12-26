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

        // AutoCAD 2021, accoreconsole (probe l2/review1/ac/x): in a block placed at (100, 500) scaled -1 by 1 and at (300, 500)
        // scaled 1 by -1 turned 30 degrees, an attribute definition of tag TAG and value "val" held in the middle is placed by
        // its tag, and under MIRRTEXT 1 an MTEXT held at its middle left is mirrored in its plane: its normal down the Z axis.
        [Theory]
        [InlineData("-1", "1", "0", 93.590, 548.750, 90.0, 550.0, 90.0, 540.0, -1.0, 0.0)]
        [InlineData("1", "-1", "30", 329.926, 460.986, 333.660, 461.699, 328.660, 470.359, 0.866025, 0.5)]
        public void ExplodeUnderMirrtext1_PlacesADefinitionByItsTagAndMirrorsAnMText(
            string sx,
            string sy,
            string turn,
            double firstX,
            double firstY,
            double heldX,
            double heldY,
            double x,
            double y,
            double alongX,
            double alongY
        )
        {
            CadCommandSession session = Session(Blank());
            session.Document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            session.Document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            session.Feed("(setvar \"MIRRTEXT\" 1)");
            session.Feed(
                "(entmake '((0 . \"ATTDEF\") (100 . \"AcDbEntity\") (100 . \"AcDbText\") (10 10.0 50.0 0.0) (40 . 2.5) "
                    + "(1 . \"val\") (72 . 1) (11 10.0 50.0 0.0) (100 . \"AcDbAttributeDefinition\") (3 . \"p\") "
                    + "(2 . \"TAG\") (70 . 0) (74 . 2)))"
            );
            session.Feed("(setq ss (ssadd (entlast)))");
            session.Feed(
                "(entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (100 . \"AcDbMText\") (10 10.0 40.0 0.0) (40 . 2.5) "
                    + "(41 . 30.0) (71 . 4) (1 . \"MTEXT g\")))"
            );
            session.Feed("(command \"_.-BLOCK\" \"B\" \"0,0\" (ssadd (entlast) ss) \"\")");
            string at = sy == "1" ? "100,500" : "300,500";
            session.Feed($"(command \"_.-INSERT\" \"B\" \"{at}\" \"{sx}\" \"{sy}\" \"{turn}\")");
            session.Feed("");
            session.Feed("(command \"_.EXPLODE\" (entlast))");

            DxfAttributeDefinition definition = Assert.Single(All<DxfAttributeDefinition>(session.Document.ModelSpace));
            Assert.Equal(firstX, definition.Position.X, 2);
            Assert.Equal(firstY, definition.Position.Y, 2);
            Assert.Equal(heldX, definition.AlignmentPoint.X, 2);
            Assert.Equal(heldY, definition.AlignmentPoint.Y, 2);

            DxfMText words = Assert.Single(All<DxfMText>(session.Document.ModelSpace));
            Assert.Equal(-1.0, words.Normal.Z, 9);
            Assert.Equal(x, words.Location.X, 2);
            Assert.Equal(y, words.Location.Y, 2);
            Assert.Equal(alongX, words.Direction.X, 4);
            Assert.Equal(alongY, words.Direction.Y, 4);
            Assert.Equal(DxfAttachmentPoint.MiddleLeft, words.Attachment);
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
