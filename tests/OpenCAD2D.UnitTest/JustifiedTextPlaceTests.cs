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
            DisplayText2 shown = document.GetDisplay(document.CurrentSpace).Items.OfType<DisplayText2>().Single();
            CadTextOutlines.Setting set = CadTextOutlines.Set(shown);

            Assert.Equal(x, shown.X + set.Letters[0].Start, 0.012);
            Assert.Equal(x, text.Position.X, 0.012);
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
