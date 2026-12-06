using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit40 row 3: standard landscape ISO A1..A4 and ANSI paper margins match AutoCAD 2021's
    /// DWG To PDF.pc3 (5 mm left/right, 17 mm bottom/top), landscape ISO A0 matches AutoCAD's portrait ISO A0 turned
    /// 90° (17 mm left/right, 5 mm bottom/top), portrait and full-bleed sheets remain accurate, and CadPaper.Standard
    /// carries no duplicate ANSI entries.
    /// </summary>
    public sealed class PlotAudit40PaperTests
    {
        [Theory]
        [InlineData("ISO_A1_(841.00_x_594.00_MM)", 841.0, 594.0, 831.0, 560.0)]
        [InlineData("ISO_A2_(594.00_x_420.00_MM)", 594.0, 420.0, 584.0, 386.0)]
        [InlineData("ISO_A3_(420.00_x_297.00_MM)", 420.0, 297.0, 410.0, 263.0)]
        [InlineData("ISO_A4_(297.00_x_210.00_MM)", 297.0, 210.0, 287.0, 176.0)]
        [InlineData("ANSI_A_(11.00_x_8.50_Inches)", 279.4, 215.9, 269.4, 181.9)]
        [InlineData("ANSI_B_(17.00_x_11.00_Inches)", 431.8, 279.4, 421.8, 245.4)]
        [InlineData("ANSI_C_(22.00_x_17.00_Inches)", 558.8, 431.8, 548.8, 397.8)]
        [InlineData("ANSI_D_(34.00_x_22.00_Inches)", 863.6, 558.8, 853.6, 524.8)]
        [InlineData("ANSI_E_(34.00_x_44.00_Inches)", 863.6, 1117.6, 853.6, 1083.6)]
        public void Row3_StandardSheets_HaveAutoCadDwgToPdfMargins_5By17Mm(
            string canonical,
            double width,
            double height,
            double printableWidth,
            double printableHeight
        )
        {
            CadPaper sheet = CadPaper.Standard.Single(p => p.CanonicalName == canonical);

            Assert.Equal(width, sheet.Width, 6);
            Assert.Equal(height, sheet.Height, 6);
            Assert.Equal(5.0, sheet.MarginLeft, 6);
            Assert.Equal(17.0, sheet.MarginBottom, 6);
            Assert.Equal(5.0, sheet.MarginRight, 6);
            Assert.Equal(17.0, sheet.MarginTop, 6);
            Assert.Equal(printableWidth, sheet.Width - sheet.MarginLeft - sheet.MarginRight, 6);
            Assert.Equal(printableHeight, sheet.Height - sheet.MarginBottom - sheet.MarginTop, 6);
        }

        [Fact]
        public void Row3_IsoA0Landscape_HasTurnedPortraitMargins_17By5Mm_MatchingAutoCad()
        {
            // AutoCAD 2021 DWG To PDF.pc3 only defines portrait ISO A0 (841 x 1189, margins 5/17/5/17);
            // turning it landscape puts the 5 mm margins on the long (top/bottom) edges and 17 mm on the
            // short (left/right) edges, yielding 1155 x 831 mm printable area (AutoCAD reports 831.00 mm).
            CadPaper sheet = CadPaper.Standard[0];

            Assert.Equal("ISO_A0_(1189.00_x_841.00_MM)", sheet.CanonicalName);
            Assert.Equal(1189.0, sheet.Width, 6);
            Assert.Equal(841.0, sheet.Height, 6);
            Assert.Equal(17.0, sheet.MarginLeft, 6);
            Assert.Equal(5.0, sheet.MarginBottom, 6);
            Assert.Equal(17.0, sheet.MarginRight, 6);
            Assert.Equal(5.0, sheet.MarginTop, 6);
            Assert.Equal(1155.0, sheet.Width - sheet.MarginLeft - sheet.MarginRight, 6);
            Assert.Equal(831.0, sheet.Height - sheet.MarginBottom - sheet.MarginTop, 6);

            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0)));
            CadDocument doc = CadDocument.From(db, "sq100_a0.dxf");
            var settings = new CadPlotSettings
            {
                Paper = sheet,
                Area = CadPlotArea.Extents,
                FitToPaper = true,
                Centered = true,
                Landscape = true,
            };

            CadPlotPage page = CadPlotPage.Compute(doc, doc.ModelSpace, settings, DisplayBox.Empty);

            Assert.Equal(new DisplayBox(17.0, 5.0, 1172.0, 836.0), page.Printable);
            Assert.Equal(831.0, page.Area.Width * page.Scale, 6);
            Assert.Equal(831.0, page.Area.Height * page.Scale, 6);
        }

        [Fact]
        public void Row3_CadPaperStandard_HasNoDuplicateAnsiOrEquivalentSheets()
        {
            IReadOnlyList<CadPaper> list = CadPaper.Standard;

            // No duplicate MM-suffixed ANSI landscape entries beside AutoCAD's Inch entries.
            Assert.DoesNotContain(list, p =>
                p.CanonicalName.StartsWith("ANSI_", StringComparison.Ordinal)
                && p.CanonicalName.EndsWith("_MM)", StringComparison.Ordinal)
            );

            // Every pair in CadPaper.Standard is distinct by IsSameAs.
            for (int i = 0; i < list.Count; i++)
            {
                for (int j = i + 1; j < list.Count; j++)
                {
                    Assert.False(
                        list[i].IsSameAs(list[j]),
                        "Duplicate sheets in CadPaper.Standard: "
                            + list[i].CanonicalName
                            + " and "
                            + list[j].CanonicalName
                    );
                }
            }
        }

        [Fact]
        public void Row3_Square100FittedOnIsoA4Landscape_Plots176By176Mm_MatchingAutoCad()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0)));
            CadDocument doc = CadDocument.From(db, "sq100.dxf");
            var settings = new CadPlotSettings
            {
                Paper = CadPaper.Standard[4], // ISO A4 landscape
                Area = CadPlotArea.Extents,
                FitToPaper = true,
                Centered = true,
                Landscape = true,
            };

            CadPlotPage page = CadPlotPage.Compute(doc, doc.ModelSpace, settings, DisplayBox.Empty);

            Assert.Equal(new DisplayBox(5.0, 17.0, 292.0, 193.0), page.Printable);
            Assert.Equal(176.0, page.Area.Width * page.Scale, 6);
            Assert.Equal(176.0, page.Area.Height * page.Scale, 6);
        }

        [Fact]
        public void Row3_LegacyAnsiMmSavedDxf_StillReadsBackCleanly()
        {
            CadPaper legacy = CadPaper.FromLayout("ANSI_A_(279.40_x_215.90_MM)", 279.4, 215.9, 5.0, 5.0, 5.0, 5.0);

            Assert.NotNull(legacy);
            Assert.Equal("ANSI A", legacy.Name);
            Assert.Equal(279.4, legacy.Width, 6);
            Assert.Equal(215.9, legacy.Height, 6);
            Assert.Equal(5.0, legacy.MarginBottom, 6);
        }
    }
}
