using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Where justified TrueType words stand: drawn where AutoCAD 2021 stores their first point, and Aligned and Fit by
    /// JUSTIFYTEXT as it makes them (accoreconsole). The figures are its own, at a point at (100, 0).
    /// </summary>
    public sealed class JustifiedTextPlaceTests
    {
        private static (CadCommandSession Session, DxfDatabase Database, CadDocument Document) Drawing(string font)
        {
            var database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Face", FileName = font });
            var document = CadDocument.From(database);
            return (new CadCommandSession(document), database, document);
        }

        // Where the canvas, the plot and the viewer start the first letter: the point, less the advances, as the outlines set it.
        [Theory]
        [InlineData("arial.ttf", "jf", 2, 92.530696)]
        [InlineData("arial.ttf", "jf", 1, 96.585948)]
        [InlineData("arial.ttf", "AVATAR", 1, 72.063438)]
        [InlineData("times.ttf", "jf", 2, 89.480894)]
        [InlineData("times.ttf", "jf", 1, 95.306371)]
        [InlineData("times.ttf", "AVATAR", 2, 38.349016)]
        public void CentredAndRightWords_AreDrawnWhereAutoCadStandsThem(string font, string words, int across, double x)
        {
            (DxfDBText text, DisplayText2 shown) = Justified(font, words, across);

            Assert.Equal(x, Start(shown), 0.012);
            Assert.Equal(x, text.Position.X, 0.012);
        }

        // The words end by their last letter, or the pen, though a letter before it reaches farther. The first point stored is
        // the library's, which still takes the farthest letter, so only the words drawn are held here.
        [Theory]
        [InlineData("arial.ttf", "i\u0303", 1, 98.448158)]
        [InlineData("times.ttf", "f\u0309", 2, 95.082913)]
        [InlineData("arial.ttf", "A\u0309", 2, 90.682128)]
        public void WordsWithAnInnerOverhang_AreDrawnByTheirEndLetters(
            string font,
            string words,
            int across,
            double x
        ) => Assert.Equal(x, Start(Justified(font, words, across).Shown), 0.012);

        private static double Start(DisplayText2 shown) => shown.X + CadTextOutlines.Set(shown).Letters[0].Start;

        // A TEXT 10 high centred (1) or on the right (2) at (100, 0), and what is drawn of it.
        private static (DxfDBText Text, DisplayText2 Shown) Justified(string font, string words, int across)
        {
            (_, DxfDatabase database, CadDocument document) = Drawing(font);
            database.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            var text = new DxfDBText
            {
                TextString = words,
                Height = 10.0,
                TextStyleName = "Face",
                Position = new GeoPoint3(100.0, 0.0, 0.0),
            };
            database.ModelSpace.AppendEntity(text);
            text.HorizontalMode = across == 1 ? DxfTextHorizontalMode.TextCenter : DxfTextHorizontalMode.TextRight;
            text.AlignmentPoint = new GeoPoint3(100.0, 0.0, 0.0);
            return (text, document.GetDisplay(document.CurrentSpace).Items.OfType<DisplayText2>().Single());
        }

        // The f of "f." in times italic reaches past the dot: the points span to the dot.
        [Fact]
        public void JustifyTextFit_SpansToTheLastLetter()
        {
            (CadCommandSession session, DxfDatabase database, _) = Drawing("timesi.ttf");
            session.Feed(
                "!(entmake (list (cons 0 \"TEXT\") (cons 1 \"f.\") (cons 7 \"Face\") (cons 40 3.0) (list 10 100.0 0.0 0.0)))"
            );
            session.Feed("!(command \"_.JUSTIFYTEXT\" (entlast) \"\" \"_F\")");
            DxfDBText text = database.ModelSpace.OfType<DxfDBText>().Single();

            Assert.Equal(100.116211, text.Position.X, 0.002);
            Assert.Equal(101.935244, text.AlignmentPoint.X, 0.002);
            Assert.Equal(0.777983, text.WidthFactor, 0.002);
        }

        // "jf" reaches past its last pen: the two points stand by the box, and the height and width stay.
        [Theory]
        [InlineData("arial.ttf", "_A", 102.240791)]
        [InlineData("arial.ttf", "_F", 102.240791)]
        [InlineData("times.ttf", "_A", 103.155732)]
        [InlineData("times.ttf", "_F", 103.155732)]
        public void JustifyTextAlignAndFit_SpanWordsThatOverhang(string font, string option, double secondX)
        {
            (CadCommandSession session, DxfDatabase database, _) = Drawing(font);
            session.Feed(
                "!(entmake (list (cons 0 \"TEXT\") (cons 1 \"jf\") (cons 7 \"Face\") (cons 40 3.0) (list 10 100.0 0.0 0.0)))"
            );
            session.Feed("!(command \"_.JUSTIFYTEXT\" (entlast) \"\" \"" + option + "\")");
            DxfDBText text = database.ModelSpace.OfType<DxfDBText>().Single();

            Assert.Equal(100.0, text.Position.X, 0.002);
            Assert.Equal(0.0, text.Position.Y, 0.002);
            Assert.Equal(secondX, text.AlignmentPoint.X, 0.002);
            Assert.Equal(3.0, text.Height, 0.002);
            Assert.Equal(1.0, text.WidthFactor, 0.002);
        }
    }
}
