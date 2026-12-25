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
        // The underline of %%u is no ink.
        [InlineData("arial.ttf", "%%uHgpx", "Fit", 10.0, 0.996863, 100.052754, 100.0, 132.562986)]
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

        // Written upside down, the ink hangs below the baseline, and its middle stays there.
        [InstalledFontFact("Arial")]
        public void AnUpsideDownTextAligned_KeepsItsInk() =>
            Span(
                "arial.ttf",
                "Hgpx ",
                "Align",
                8.908411,
                1.0,
                101.835448,
                99.614668,
                134.345680,
                fontsOn: true,
                upsideDown: true
            );

        // AutoCAD goes by the ink of an SHX font too: the two points are apart by how far the ink reaches from the start of
        // the baseline, about the middle of the ink, so that "  ab  " of txt.shx 10 high, fitted from (100, 100), takes a
        // width factor of 0.611 from (111.019, 100) to (147.685, 100). Held here by the presenter's own font.
        [Theory]
        [InlineData("  ab  ", "Fit")]
        [InlineData("  ab  ", "Align")]
        public void AnShxTextSpanned_GoesByItsInk(string words, string option)
        {
            CadDocument drawn = Words("opencad2d.shx", words.Replace("%%u", ""), out _);
            drawn.Fonts = new CadFonts(Array.Empty<string>(), "opencad2d", null);
            drawn.Regen();
            DisplayBox ink = drawn.GetDisplay(drawn.ModelSpace).ExtentsBounds;
            CadDocument document = Words("opencad2d.shx", words, out string handle);
            document.Fonts = new CadFonts(Array.Empty<string>(), "opencad2d", null);

            Run(Session(document), "JUSTIFYTEXT", new[] { handle }, Enter, option);

            var made = (DxfDBText)document.FindEntity(handle);
            double scale = option == "Fit" ? made.WidthFactor : made.Height / 10.0;
            double middle = ((ink.MinX + ink.MaxX) / 2.0) - 100.0;
            Assert.True(scale < 0.99, "scaled by " + scale);
            Assert.Equal(ink.MaxX - 100.0, made.AlignmentPoint.X - made.Position.X, 1);
            Assert.Equal(100.0 + (middle * (1.0 - scale)), made.Position.X, 1);
        }

        // An SHX letter leans point by point: the x of "Hgpx" of txt.shx reaches 36.667 and leans from its own top, 6.667, so
        // that AutoCAD spans 38.453 at 15 degrees, not 36.667 and the lean of the H's 10.
        [Fact]
        public void AnObliqueShxTextFitted_SpansAsFarAsItsStrokesReach()
        {
            CadDocument drawn = Words("opencad2d.shx", "kv  ", out string first);
            ((DxfDBText)drawn.FindEntity(first)).Oblique = Math.PI / 12.0;
            drawn.Fonts = new CadFonts(Array.Empty<string>(), "opencad2d", null);
            drawn.Regen();
            double reach = drawn.GetDisplay(drawn.ModelSpace).ExtentsBounds.MaxX - 100.0;
            CadDocument document = Words("opencad2d.shx", "kv  ", out string handle);
            ((DxfDBText)document.FindEntity(handle)).Oblique = Math.PI / 12.0;
            document.Fonts = new CadFonts(Array.Empty<string>(), "opencad2d", null);

            Run(Session(document), "JUSTIFYTEXT", new[] { handle }, Enter, "Fit");

            var made = (DxfDBText)document.FindEntity(handle);
            Assert.Equal(reach, made.AlignmentPoint.X - made.Position.X, 2);
        }

        private static CadDocument Words(string font, string words, out string handle, bool upsideDown = false)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Under test", FileName = font });
            var text = new DxfDBText
            {
                Position = new GeoPoint3(100, 100, 0),
                Height = 10.0,
                TextString = words,
                IsMirroredInY = upsideDown,
            };
            database.ModelSpace.AppendEntity(text);
            text.TextStyleName = "Under test";
            CadDocument document = CadDocument.From(database, "justify.dxf");
            handle = text.Handle;
            return document;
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
            bool fontsOn,
            bool upsideDown = false
        )
        {
            CadDocument document = Words(font, words, out string handle, upsideDown);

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
