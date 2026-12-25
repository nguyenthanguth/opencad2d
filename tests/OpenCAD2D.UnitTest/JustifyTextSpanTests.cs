using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// JUSTIFYTEXT to Align and Fit keeps the middle of the ink of the words where it was and spreads the two points as far
    /// as the ink reaches, as AutoCAD 2021's does: each number is the TEXT's groups 40, 41, 10 and 11 after it, read in
    /// AutoCAD's console on a text 10 high at (100, 100).
    /// </summary>
    public sealed class JustifyTextSpanTests
    {
        [InstalledFontTheory("Arial")]
        [InlineData("arial.ttf", "Hgpx", "Align", 9.968626, 1.0, 100.052754, 100.011075, 132.562986)]
        [InlineData("arial.ttf", "Hgpx", "Fit", 10.0, 0.996863, 100.052754, 100.0, 132.562986)]
        [InlineData("arial.ttf", "Hgpx ", "Align", 8.908411, 1.0, 101.835448, 100.385332, 134.345680)]
        [InlineData("arial.ttf", "Hgpx ", "Fit", 10.0, 0.890841, 101.835448, 100.0, 134.345680)]
        [InlineData("arial.ttf", "  ab  ", "Align", 4.817743, 1.0, 104.008649, 102.548709, 118.974543)]
        public void ALeftTextSpanned_KeepsItsInk_WithTheFontsOffAndOn(
            string font,
            string words,
            string option,
            double height,
            double widthFactor,
            double x,
            double y,
            double end
        )
        {
            Span(font, words, option, height, widthFactor, x, y, end, fontsOn: false);
            Span(font, words, option, height, widthFactor, x, y, end, fontsOn: true);
        }

        private static void Span(
            string font,
            string words,
            string option,
            double height,
            double widthFactor,
            double x,
            double y,
            double end,
            bool fontsOn
        )
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Under test", FileName = font });
            var text = new DxfDBText
            {
                Position = new GeoPoint3(100, 100, 0),
                Height = 10.0,
                TextString = words,
            };
            database.ModelSpace.AppendEntity(text);
            text.TextStyleName = "Under test";
            CadDocument document = CadDocument.From(database, "justify.dxf");
            string handle = text.Handle;

            if (fontsOn)
            {
                document.Fonts = new CadFonts(
                    new[] { Environment.GetFolderPath(Environment.SpecialFolder.Fonts) },
                    string.Empty,
                    null
                );
            }

            Run(Session(document), "JUSTIFYTEXT", new[] { handle }, Enter, option);

            var made = (DxfDBText)document.FindEntity(handle);
            Assert.Equal(height, made.Height, 2);
            Assert.Equal(widthFactor, made.WidthFactor, 3);
            Assert.Equal(x, made.Position.X, 2);
            Assert.Equal(y, made.Position.Y, 2);
            Assert.Equal(end, made.AlignmentPoint.X, 2);
            Assert.Equal(y, made.AlignmentPoint.Y, 2);
        }
    }
}
