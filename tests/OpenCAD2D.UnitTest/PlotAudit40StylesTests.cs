using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit40 plot-style rows (rows 2, 4, 11, 14) measured against AutoCAD 2021 accoreconsole:
    /// TrueColor bypassing CTB (colour, grayscale, screening, lineweight, linetype, end/join), STB localized-name lookup
    /// and built-in monochrome.stb Normal colour, TrueColor white vs ACI 7 black inversion, and exact integer screening.
    /// </summary>
    public sealed class PlotAudit40StylesTests
    {
        private static readonly string Folder = TestRun.Folder("plot40a-styles");

        private static string Fresh(string name)
        {
            string folder = Path.Combine(Folder, name + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        private static DisplayItem2 ItemOf(CadDocument document, string handle) =>
            document.GetDisplay(document.ModelSpace).Items.Single(i => i.Handle == handle);

        // ---- Row 2: TrueColor objects bypass CTB completely (colour, grayscale, screening, lineweight, linetype, end/join)

        [Theory]
        [InlineData("monochrome.ctb")]
        [InlineData("grayscale.ctb")]
        [InlineData("Screening 25%.ctb")]
        [InlineData("Screening 50%.ctb")]
        [InlineData("Screening 75%.ctb")]
        public void Row2_TrueColorThroughStandardCtb_KeepsTrueRgb(string ctb)
        {
            var db = new DxfDatabase("AC1027");
            var tcRed = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0))
            {
                Color = DxfColor.FromRgb(255, 0, 0),
            };
            var tcBlue = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(50, 10, 0))
            {
                Color = DxfColor.FromRgb(0, 128, 255),
            };
            var tcWhite = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(50, 20, 0))
            {
                Color = DxfColor.FromRgb(255, 255, 255),
            };
            var aciRed = new DxfLine(new GeoPoint3(0, 30, 0), new GeoPoint3(50, 30, 0)) { ColorIndex = 1 };
            db.ModelSpace.AppendEntity(tcRed);
            db.ModelSpace.AppendEntity(tcBlue);
            db.ModelSpace.AppendEntity(tcWhite);
            db.ModelSpace.AppendEntity(aciRed);

            CadDocument doc = CadDocument.From(db, "tc-ctb.dxf");
            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(doc, ctb);

            Assert.Equal(0xFF0000, resolver.PenFor(ItemOf(doc, tcRed.Handle)).Rgb);
            Assert.Equal(0x0080FF, resolver.PenFor(ItemOf(doc, tcBlue.Handle)).Rgb);
            Assert.Equal(0xFFFFFF, resolver.PenFor(ItemOf(doc, tcWhite.Handle)).Rgb);
            Assert.NotEqual(0xFF0000, resolver.PenFor(ItemOf(doc, aciRed.Handle)).Rgb);
        }

        [Fact]
        public void Row2_TrueColorThroughCustomCtb_DoesNotInheritNearestAciLineweightLinetypeOrCaps()
        {
            string folder = Fresh("tc-custom");
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();
            CadPlotStyle c1 = sheet.StyleForColorIndex(1);
            c1.Rgb = 0x0000FF;
            c1.Screening = 50;
            c1.LineWeightIndex = sheet.LineWeightIndexOf(1.00);
            c1.Linetype = 1; // Dashed
            c1.LineEnd = CadPlotLineEnd.Butt;
            c1.LineJoin = CadPlotLineJoin.Miter;
            sheet.Save(Path.Combine(folder, "custom.ctb"));

            var db = new DxfDatabase("AC1027");
            var tcRed = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0))
            {
                Color = DxfColor.FromRgb(255, 0, 0),
                LineWeight = DxfLineWeight.LineWeight025,
            };
            var aciRed = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(50, 10, 0))
            {
                ColorIndex = 1,
                LineWeight = DxfLineWeight.LineWeight025,
            };
            db.ModelSpace.AppendEntity(tcRed);
            db.ModelSpace.AppendEntity(aciRed);

            CadDocument doc = CadDocument.From(db, "tc-custom.dxf");
            doc.PlotStyleFolder = folder;
            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(doc, "custom.ctb");

            // TrueColor RGB(255,0,0) bypasses CTB Color_1 completely (measured in AutoCAD 2021).
            CadPlotPen tcPen = resolver.PenFor(ItemOf(doc, tcRed.Handle));
            Assert.Equal(0xFF0000, tcPen.Rgb);
            Assert.False(tcPen.HasLineWeight);
            Assert.False(tcPen.HasLinetype);
            Assert.Equal(CadPlotLineEnd.Object, tcPen.LineEnd);
            Assert.Equal(CadPlotLineJoin.Object, tcPen.LineJoin);

            // ACI 1 still gets Color_1's style.
            CadPlotPen aciPen = resolver.PenFor(ItemOf(doc, aciRed.Handle));
            Assert.Equal(0x8080FF, aciPen.Rgb);
            Assert.True(aciPen.HasLineWeight);
            Assert.Equal(1.00, aciPen.LineWeight, 6);
            Assert.True(aciPen.HasLinetype);
            Assert.Equal(CadPlotLineEnd.Butt, aciPen.LineEnd);
            Assert.Equal(CadPlotLineJoin.Miter, aciPen.LineJoin);
        }

        [Fact]
        public void Row2_PdfUnderlayThroughMonochromeCtb_KeepsOwnColours_MatchingAutoCad2021()
        {
            string folder = Fresh("pdf-underlay-mono");
            var pdf = new PdfTestFile();
            int pages = pdf.Reserve();
            int content = pdf.AddStream(string.Empty, "1 0 0 rg 10 10 80 40 re f 0 0 1 RG 2 w 10 10 m 90 50 l S");
            int page = pdf.Add(
                "<< /Type /Page /Parent " + pages + " 0 R /MediaBox [0 0 100 60] /Contents " + content + " 0 R >>"
            );
            pdf.Set(pages, "<< /Type /Pages /Count 1 /Kids [" + page + " 0 R] >>");
            int root = pdf.Add("<< /Type /Catalog /Pages " + pages + " 0 R >>");
            string pdfPath = Path.Combine(folder, "colour.pdf");
            File.WriteAllBytes(pdfPath, pdf.Build(root));

            DxfDatabase db = CadTemplate.CreateMetric();
            var aciRed = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0)) { ColorIndex = 1 };
            var tcGreen = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(50, 10, 0))
            {
                Color = DxfColor.FromRgb(0, 200, 0),
            };
            db.ModelSpace.AppendEntity(aciRed);
            db.ModelSpace.AppendEntity(tcGreen);
            string dxfPath = Path.Combine(folder, "host.dxf");
            db.Save(dxfPath);

            CadPdfCache.Clear();
            CadDocument doc = CadDocument.Open(dxfPath);
            CadCommandSession session = Session(doc);
            Run(session, "-PDFATTACH", pdfPath, Enter, "0,0", "25.4", Enter);

            DxfPdfUnderlay underlay = Assert.Single(All<DxfPdfUnderlay>(doc.ModelSpace));
            DisplayItem2[] underlayItems = doc.GetDisplay(doc.ModelSpace)
                .Items.Where(i => i.Handle == underlay.Handle && i.Style != null && i.Style.Rgb != 0xFFFFFF)
                .ToArray();
            Assert.Contains(underlayItems, i => i.Style.Rgb == 0xFF0000);
            Assert.Contains(underlayItems, i => i.Style.Rgb == 0x0000FF);

            CadPlotStyleResolver mono = CadPlotStyleResolver.Create(doc, "monochrome.ctb");

            // Measured in AutoCAD 2021 (underlay2_mono.pdf): ACI 1 turns black under monochrome.ctb,
            // while both TrueColor entities and PDF underlay strokes/fills keep their own colours.
            Assert.Equal(0x000000, mono.PenFor(ItemOf(doc, aciRed.Handle)).Rgb);
            Assert.Equal(0x00C800, mono.PenFor(ItemOf(doc, tcGreen.Handle)).Rgb);

            foreach (DisplayItem2 item in underlayItems.Where(i => i.Style.Rgb == 0xFF0000 || i.Style.Rgb == 0x0000FF))
            {
                Assert.Equal(0, item.Style.ColorIndex);
                int pen = mono.PenFor(item).Rgb;
                Assert.Equal(item.Style.Rgb, pen);
                int plotted = item.Style.Underlay == null ? pen : item.Style.Underlay.Apply(pen, 0xFFFFFF);
                Assert.Equal(item.Style.Rgb, plotted);
            }

            // Turning on the underlay's own Monochrome flag still greys its items via DisplayUnderlayLook.
            Run(session, "PDFADJUST", new[] { underlay.Handle }, Enter, "Monochrome", "Yes");
            Assert.True(underlay.Monochrome);
            DisplayItem2 redFill = doc.GetDisplay(doc.ModelSpace)
                .Items.First(i => i.Handle == underlay.Handle && i.Style != null && i.Style.Rgb == 0xFF0000);
            Assert.NotNull(redFill.Style.Underlay);
            int penRgb = mono.PenFor(redFill).Rgb;
            Assert.Equal(0xFF0000, penRgb);
            int plottedRgb = redFill.Style.Underlay.Apply(penRgb, 0xFFFFFF);
            Assert.Equal((plottedRgb >> 16) & 0xFF, (plottedRgb >> 8) & 0xFF);
            Assert.Equal((plottedRgb >> 8) & 0xFF, plottedRgb & 0xFF);
        }

        // ---- Row 4: STB StyleNamed matches name first, then localized_name; built-in monochrome.stb leaves Normal object colour

        [Fact]
        public void Row4a_StyleNamed_FindsByNameFirst_ThenLocalizedName()
        {
            string text =
                "description=\"AutoCAD style STB\n"
                + "aci_table_available=FALSE\n"
                + "scale_factor=1.0\n"
                + "apply_factor=FALSE\n"
                + "custom_lineweight_display_units=0\n"
                + "plot_style{\n"
                + " 0{\n  name=\"Normal\n  localized_name=\"Normal\n  color=-1\n  color_policy=1\n }\n"
                + " 1{\n  name=\"Style_1\n  localized_name=\"Style 1\n  color=-16777216\n  color_policy=5\n }\n"
                + " 2{\n  name=\"30%_Screen\n  localized_name=\"30% Screen\n  color=-16777216\n  color_policy=5\n  screen=30\n }\n"
                + " 3{\n  name=\"Alpha\n  localized_name=\"Beta\n  color=-1040187392\n  mode_color=-1040187392\n  color_policy=5\n }\n"
                + " 4{\n  name=\"Beta\n  localized_name=\"Gamma\n  color=-1040122112\n  mode_color=-1040122112\n  color_policy=5\n }\n"
                + "}\n";

            CadPlotStyleSheet sheet = CadPlotStyleSheet.FromText(text, isNamed: true);

            // Localized name with spaces finds Style_1 and 30%_Screen.
            CadPlotStyle style1 = sheet.StyleNamed("Style 1");
            Assert.NotNull(style1);
            Assert.Equal("Style_1", style1.Name);
            Assert.Equal(0x000000, style1.Rgb);

            CadPlotStyle screen30 = sheet.StyleNamed("30% Screen");
            Assert.NotNull(screen30);
            Assert.Equal("30%_Screen", screen30.Name);
            Assert.Equal(30, screen30.Screening);

            // Name takes precedence over another style's localized name.
            CadPlotStyle beta = sheet.StyleNamed("Beta");
            Assert.NotNull(beta);
            Assert.Equal("Beta", beta.Name);
        }

        [Fact]
        public void Row4b_BuiltInMonochromeStb_LeavesNormalObjectColor_AndMapsStyle1Black()
        {
            CadPlotStyleSheet mono = CadPlotStyleFolder.BuiltIn("monochrome.stb");

            Assert.NotNull(mono);
            CadPlotStyle normal = mono.StyleNamed("Normal");
            Assert.NotNull(normal);
            Assert.True(normal.UsesObjectColor);

            CadPlotStyle style1 = mono.StyleNamed("Style 1");
            Assert.NotNull(style1);
            Assert.False(style1.UsesObjectColor);
            Assert.Equal(0x000000, style1.Rgb);
            Assert.Same(style1, mono.StyleNamed("Style_1"));
        }

        // ---- Row 11: Only ACI 7 turns black on white paper; TrueColor (255,255,255) stays white

        [Theory]
        [InlineData("")]
        [InlineData("acad.ctb")]
        [InlineData("monochrome.stb")]
        public void Row11_OnlyAci7TurnsBlack_TrueColorWhiteStaysWhite(string styleSheet)
        {
            var db = new DxfDatabase("AC1027");
            var aci7 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0)) { ColorIndex = 7 };
            var tcWhite = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(50, 10, 0))
            {
                Color = DxfColor.FromRgb(255, 255, 255),
            };
            db.ModelSpace.AppendEntity(aci7);
            db.ModelSpace.AppendEntity(tcWhite);

            CadDocument doc = CadDocument.From(db, "white-aci7.dxf");
            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(doc, styleSheet);

            Assert.Equal(0x000000, resolver.PenFor(ItemOf(doc, aci7.Handle)).Rgb);
            Assert.Equal(0xFFFFFF, resolver.PenFor(ItemOf(doc, tcWhite.Handle)).Rgb);
        }

        // ---- Row 14: Screening formula matches AutoCAD 2021 at 25%, 50% and 75%

        [Theory]
        // ACI 1 red (#FF0000)
        [InlineData(1, 25, 0xFFC0C0)]
        [InlineData(1, 50, 0xFF8080)]
        [InlineData(1, 75, 0xFF4040)]
        // ACI 7 black (#000000 on paper)
        [InlineData(7, 25, 0xC0C0C0)]
        [InlineData(7, 50, 0x808080)]
        [InlineData(7, 75, 0x404040)]
        // ACI 8 grey (#808080)
        [InlineData(8, 25, 0xE0E0E0)]
        [InlineData(8, 50, 0xC0C0C0)]
        [InlineData(8, 75, 0xA0A0A0)]
        public void Row14_ScreeningFormula_MatchesAutoCad2021At25_50_75Percent(short aci, int percent, int expectedRgb)
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0)) { ColorIndex = aci };
            db.ModelSpace.AppendEntity(line);
            CadDocument doc = CadDocument.From(db, "screen.dxf");

            string ctb = "Screening " + percent + "%.ctb";
            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(doc, ctb);

            Assert.Equal(expectedRgb, resolver.PenFor(ItemOf(doc, line.Handle)).Rgb);
        }

        [Theory]
        // Exact AutoCAD 2021 measured grey channels (#DCDCDC -> 220, #767676 -> 118) at 25%, 50%, 75%
        [InlineData(0xDCDCDC, 25, 0xF7F7F7)]
        [InlineData(0xDCDCDC, 50, 0xEEEEEE)]
        [InlineData(0xDCDCDC, 75, 0xE5E5E5)]
        [InlineData(0x767676, 25, 0xDDDDDD)]
        [InlineData(0x767676, 50, 0xBBBBBB)]
        [InlineData(0x767676, 75, 0x999999)]
        public void Row14_ScreeningFormula_MatchesAutoCad2021OnNonPowerOfTwoChannels(
            int styleRgb,
            int percent,
            int expectedRgb
        )
        {
            string folder = Fresh("screen-ch");
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();
            CadPlotStyle style = sheet.StyleForColorIndex(1);
            style.Rgb = styleRgb;
            style.Screening = percent;
            sheet.Save(Path.Combine(folder, "s.ctb"));

            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0)) { ColorIndex = 1 };
            db.ModelSpace.AppendEntity(line);
            CadDocument doc = CadDocument.From(db, "screen-ch.dxf");
            doc.PlotStyleFolder = folder;

            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(doc, "s.ctb");
            Assert.Equal(expectedRgb, resolver.PenFor(ItemOf(doc, line.Handle)).Rgb);
        }
    }
}
