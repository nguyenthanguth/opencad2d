using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXPLODE of an MTEXT in columns, as AutoCAD 2021 does it (accoreconsole, 2026-12-28): an MTEXT a column with that
    /// column's words, as wide as the column and put at the attachment point's side of it; a second EXPLODE breaks each into
    /// its TEXTs.
    /// </summary>
    public sealed class MTextColumnExplodeAcadTests
    {
        private static (CadDocument Document, CadCommandSession Session, DxfMText Mtext) Made(
            string contents,
            DxfColumnType type,
            double columnWidth,
            double gutter,
            double height,
            DxfAttachmentPoint attachment
        )
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "arial.ttf";
            var mtext = new DxfMText
            {
                Contents = contents,
                TextHeight = 2.0,
                Width = (2 * columnWidth) + gutter,
                Attachment = attachment,
                Location = new GeoPoint3(0, 0, 0),
                ColumnType = type,
                ColumnCount = 2,
                ColumnWidth = columnWidth,
                ColumnGutterWidth = gutter,
                ColumnAutoHeight = type == DxfColumnType.DynamicColumns,
                Height = height,
                Layer = "0",
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(db);
            return (document, Session(document), (DxfMText)document.FindEntity(mtext.Handle));
        }

        private const string Dynamic =
            @"bb llllll bb eeeee iii bb ffffff m dddd dddd pppp ffffff m dddd eeeee kkkkk jjjj ffffff llllll hh iii bb jjjj \S1^2; ffffff pppp llllll dddd a m";

        [Fact]
        public void EachColumnIsAnMTextOfItsOwnWords()
        {
            (CadDocument document, CadCommandSession session, DxfMText mtext) = Made(
                Dynamic,
                DxfColumnType.DynamicColumns,
                30.0,
                10.0,
                17.0,
                DxfAttachmentPoint.TopLeft
            );
            Run(session, "EXPLODE", new[] { mtext.Handle }, Enter);
            DxfMText[] made = All<DxfMText>(document.ModelSpace).OrderBy(m => m.Location.X).ToArray();

            Assert.Empty(All<DxfDBText>(document.ModelSpace));
            Assert.Equal(2, made.Length);
            Assert.Equal(
                "bb llllll bb eeeee iii bb ffffff m dddd dddd pppp ffffff m dddd eeeee kkkkk jjjj ffffff llllll hh iii ",
                made[0].Contents
            );
            Assert.Equal(@"bb jjjj \S1^2; ffffff pppp llllll dddd a m", made[1].Contents);
            Assert.Equal(new[] { 0.0, 40.0 }, made.Select(m => System.Math.Round(m.Location.X, 6)));

            foreach (DxfMText piece in made)
            {
                Assert.Equal(DxfColumnType.NoColumns, piece.ColumnType);
                Assert.Equal(30.0, piece.Width, 6);
                Assert.Equal(17.0, piece.Height, 6);
                Assert.Equal(2.0, piece.TextHeight, 6);
                Assert.Equal(DxfAttachmentPoint.TopLeft, piece.Attachment);
            }

            // A second EXPLODE makes the TEXTs, and UNDO brings the one MTEXT back.
            Run(session, "EXPLODE", made.Select(m => m.Handle).ToArray(), Enter);
            Assert.NotEmpty(All<DxfDBText>(document.ModelSpace));
            Run(session, "U", "U");
            Assert.Equal(DxfColumnType.DynamicColumns, Assert.Single(All<DxfMText>(document.ModelSpace)).ColumnType);
        }

        [Fact]
        public void APieceIsPutAtItsColumnsSideOfTheAttachment()
        {
            // AutoCAD 2021, bottom right: two columns 49 wide, 2 apart, the pieces at -51 and 0, their paragraph breaks kept.
            string words =
                @"eeeee jjjj ooo pppp pppp kkkkk nn ooo ccc\Pccc ffffff pppp nn iii bb llllll dddd eeeee llllll pppp hh ooo iii nn pppp dddd dddd iii a jjjj m nn iii jjjj llllll pppp g\Pdddd bb m a ccc bb pppp g llllll hh ffffff nn ccc hh bb ffffff llllll nn iii kkkkk\Piii pppp hh nn bb dddd eeeee llllll {\H3x;big} iii dddd bb llllll ffffff";
            (CadDocument document, CadCommandSession session, DxfMText mtext) = Made(
                words,
                DxfColumnType.StaticColumns,
                49.0,
                2.0,
                20.0,
                DxfAttachmentPoint.BottomRight
            );
            Run(session, "EXPLODE", new[] { mtext.Handle }, Enter);
            DxfMText[] made = All<DxfMText>(document.ModelSpace).OrderBy(m => m.Location.X).ToArray();

            Assert.Equal(new[] { -51.0, 0.0 }, made.Select(m => System.Math.Round(m.Location.X, 6)));
            Assert.EndsWith(@"llllll hh ffffff ", made[0].Contents);
            Assert.StartsWith("nn ccc hh bb", made[1].Contents);
        }

        [Fact]
        public void AColumnThatStartsInsideAParagraphLosesItsFirstLineIndent()
        {
            // AutoCAD 2021 writes the second column of "\pxi3,l2,r1;..." as "\pxl2,r1;...", and a paragraph after it "\pi3;".
            (CadDocument document, CadCommandSession session, DxfMText mtext) = Made(
                @"\pxi3,l2,r1;aaaa bbbb cccc dddd eeee ffff gggg hhhh iiii jjjj kkkk llll mmmm nnnn\Poooo pppp",
                DxfColumnType.StaticColumns,
                20.0,
                2.0,
                8.0,
                DxfAttachmentPoint.TopLeft
            );
            Run(session, "EXPLODE", new[] { mtext.Handle }, Enter);
            DxfMText[] made = All<DxfMText>(document.ModelSpace).OrderBy(m => m.Location.X).ToArray();

            Assert.Equal(2, made.Length);
            Assert.StartsWith(@"\pxi3,l2,r1;aaaa", made[0].Contents);
            Assert.StartsWith(@"\pxl2,r1;", made[1].Contents);
            // The indent comes back on the next paragraph, written as the editor writes it (AutoCAD writes \pi3;).
            Assert.Contains(@"\P\pxi3;oooo", made[1].Contents);
        }
    }
}
