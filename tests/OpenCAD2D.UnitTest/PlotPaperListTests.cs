using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    public sealed class PlotPaperListTests
    {
        [Fact]
        public void CadPaperStandard_KeepsOriginalTenFirst_ThenAddsAutoCadDwgToPdfMediaInOrder()
        {
            IReadOnlyList<CadPaper> list = CadPaper.Standard;

            // Original 10 entries kept untouched in order at indices 0..9.
            var original = new (string Name, double Width, double Height, string Canonical)[]
            {
                ("ISO A0", 1189.0, 841.0, "ISO_A0_(1189.00_x_841.00_MM)"),
                ("ISO A1", 841.0, 594.0, "ISO_A1_(841.00_x_594.00_MM)"),
                ("ISO A2", 594.0, 420.0, "ISO_A2_(594.00_x_420.00_MM)"),
                ("ISO A3", 420.0, 297.0, "ISO_A3_(420.00_x_297.00_MM)"),
                ("ISO A4", 297.0, 210.0, "ISO_A4_(297.00_x_210.00_MM)"),
                ("ANSI A", 279.4, 215.9, "ANSI_A_(279.40_x_215.90_MM)"),
                ("ANSI B", 431.8, 279.4, "ANSI_B_(431.80_x_279.40_MM)"),
                ("ANSI C", 558.8, 431.8, "ANSI_C_(558.80_x_431.80_MM)"),
                ("ANSI D", 863.6, 558.8, "ANSI_D_(863.60_x_558.80_MM)"),
                ("ANSI E", 1117.6, 863.6, "ANSI_E_(1117.60_x_863.60_MM)"),
            };

            for (int i = 0; i < original.Length; i++)
            {
                CadPaper sheet = list[i];
                Assert.Equal(original[i].Name, sheet.Name);
                Assert.Equal(original[i].Width, sheet.Width, 6);
                Assert.Equal(original[i].Height, sheet.Height, 6);
                Assert.Equal(5.0, sheet.MarginLeft, 6);
                Assert.Equal(5.0, sheet.MarginBottom, 6);
                Assert.Equal(5.0, sheet.MarginRight, 6);
                Assert.Equal(5.0, sheet.MarginTop, 6);
                Assert.Equal(original[i].Canonical, sheet.CanonicalName);
            }

            Assert.Same(list[3], CadPaper.Default);

            // 10 original + 89 remaining AutoCAD 2021 DWG To PDF.pc3 media (93 measured minus the 4 exact-label ISO A1..A4 landscape collisions).
            Assert.Equal(99, list.Count);
            Assert.Equal(list.Count, list.Select(p => p.Label).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(
                list.Count,
                list.Select(p => p.CanonicalName).Distinct(StringComparer.OrdinalIgnoreCase).Count()
            );

            // First appended AutoCAD entry: ISO full bleed B5 landscape (margins 0).
            CadPaper firstAdded = list[10];
            Assert.Equal("ISO full bleed B5", firstAdded.Name);
            Assert.Equal("ISO full bleed B5 (250.00 x 176.00 MM)", firstAdded.Label);
            Assert.Equal("ISO_full_bleed_B5_(250.00_x_176.00_MM)", firstAdded.CanonicalName);
            Assert.Equal(250.0, firstAdded.Width, 6);
            Assert.Equal(176.0, firstAdded.Height, 6);
            Assert.Equal(0.0, firstAdded.MarginLeft, 6);
            Assert.Equal(0.0, firstAdded.MarginBottom, 6);
            Assert.Equal(0.0, firstAdded.MarginRight, 6);
            Assert.Equal(0.0, firstAdded.MarginTop, 6);

            // Representative ARCH full bleed sheet in inches (exact mm size, AutoCAD Inches canonical/label, margins 0).
            CadPaper archD = list.Single(p => p.CanonicalName == "ARCH_full_bleed_D_(36.00_x_24.00_Inches)");
            Assert.Equal("ARCH full bleed D", archD.Name);
            Assert.Equal("ARCH full bleed D (36.00 x 24.00 Inches)", archD.Label);
            Assert.Equal(914.4, archD.Width, 6);
            Assert.Equal(609.6, archD.Height, 6);
            Assert.Equal(0.0, archD.MarginLeft, 6);
            Assert.Equal(0.0, archD.MarginBottom, 6);
            Assert.Equal(0.0, archD.MarginRight, 6);
            Assert.Equal(0.0, archD.MarginTop, 6);

            // Representative expand sheet (margins 5, 10, 5, 10).
            CadPaper expandA3 = list.Single(p => p.CanonicalName == "ISO_expand_A3_(420.00_x_297.00_MM)");
            Assert.Equal("ISO expand A3 (420.00 x 297.00 MM)", expandA3.Label);
            Assert.Equal(5.0, expandA3.MarginLeft, 6);
            Assert.Equal(10.0, expandA3.MarginBottom, 6);
            Assert.Equal(5.0, expandA3.MarginRight, 6);
            Assert.Equal(10.0, expandA3.MarginTop, 6);

            // Representative standard portrait ISO and ARCH/ANSI sheets (margins 5, 17, 5, 17).
            CadPaper isoA0Portrait = list.Single(p => p.CanonicalName == "ISO_A0_(841.00_x_1189.00_MM)");
            Assert.Equal(841.0, isoA0Portrait.Width, 6);
            Assert.Equal(1189.0, isoA0Portrait.Height, 6);
            Assert.Equal(5.0, isoA0Portrait.MarginLeft, 6);
            Assert.Equal(17.0, isoA0Portrait.MarginBottom, 6);
            Assert.Equal(5.0, isoA0Portrait.MarginRight, 6);
            Assert.Equal(17.0, isoA0Portrait.MarginTop, 6);

            // AutoCAD order preserved: full bleed -> ISO expand/standard -> ARCH -> ANSI -> ANSI A portrait last.
            int idxFullBleedA3 = IndexOf(list, "ISO_full_bleed_A3_(420.00_x_297.00_MM)");
            int idxArchFullBleedD = IndexOf(list, "ARCH_full_bleed_D_(36.00_x_24.00_Inches)");
            int idxAnsiFullBleedA = IndexOf(list, "ANSI_full_bleed_A_(8.50_x_11.00_Inches)");
            int idxIsoExpandA0 = IndexOf(list, "ISO_expand_A0_(841.00_x_1189.00_MM)");
            int idxArchE1 = IndexOf(list, "ARCH_E1_(30.00_x_42.00_Inches)");
            int idxAnsiELast = IndexOf(list, "ANSI_E_(34.00_x_44.00_Inches)");
            int idxAnsiALandscape = IndexOf(list, "ANSI_A_(11.00_x_8.50_Inches)");
            int idxAnsiAPortrait = IndexOf(list, "ANSI_A_(8.50_x_11.00_Inches)");

            Assert.True(idxFullBleedA3 < idxArchFullBleedD);
            Assert.True(idxArchFullBleedD < idxAnsiFullBleedA);
            Assert.True(idxAnsiFullBleedA < idxIsoExpandA0);
            Assert.True(idxIsoExpandA0 < idxArchE1);
            Assert.True(idxArchE1 < idxAnsiELast);
            Assert.True(idxAnsiELast < idxAnsiALandscape);
            Assert.True(idxAnsiALandscape < idxAnsiAPortrait);
            Assert.Equal(list.Count - 1, idxAnsiAPortrait);
        }

        [Theory]
        [InlineData("ISO_full_bleed_A3_(420.00_x_297.00_MM)", 420.0, 297.0, 0.0, 0.0, 0.0, 0.0)]
        [InlineData("ISO_expand_A4_(210.00_x_297.00_MM)", 210.0, 297.0, 5.0, 10.0, 5.0, 10.0)]
        [InlineData("ARCH_full_bleed_D_(36.00_x_24.00_Inches)", 914.4, 609.6, 0.0, 0.0, 0.0, 0.0)]
        [InlineData("ARCH_E1_(30.00_x_42.00_Inches)", 762.0, 1066.8, 5.0, 17.0, 5.0, 17.0)]
        [InlineData("ANSI_A_(11.00_x_8.50_Inches)", 279.4, 215.9, 5.0, 17.0, 5.0, 17.0)]
        [InlineData("ANSI_A_(279.40_x_215.90_MM)", 279.4, 215.9, 5.0, 5.0, 5.0, 5.0)]
        public void StandardSheets_RoundTripThroughLayoutAndPageSetupDxf(
            string canonical,
            double width,
            double height,
            double left,
            double bottom,
            double right,
            double top
        )
        {
            CadPaper expected = CadPaper.Standard.Single(p => p.CanonicalName == canonical);
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "sheets.dxf");
            CadSpace layoutSpace = document.Spaces.First(s => !s.IsModel);

            CadPlotSettings layoutSettings = CadPlotSettings.Read(document, layoutSpace);
            layoutSettings.Paper = expected;
            Assert.True(layoutSettings.ApplyTo(document, layoutSpace).Succeeded);

            var namedSettings = new CadPlotSettings { Paper = expected };
            Assert.True(namedSettings.SaveAsPageSetup(document, "TestSetup", true).Succeeded);

            // Group 4, size (44/45) and margins (40..43) are written directly in LAYOUT and PLOTSETTINGS.
            DxfLayout writtenLayout = document.Database.Layouts.Single(l => l.LayoutName == layoutSpace.Name);
            Assert.Equal(canonical, writtenLayout.CanonicalMediaName);
            Assert.Equal(width, writtenLayout.PlotPaperSize.X, 6);
            Assert.Equal(height, writtenLayout.PlotPaperSize.Y, 6);
            Assert.Equal(left, writtenLayout.PlotPaperMargins.MinPoint.X, 6);
            Assert.Equal(bottom, writtenLayout.PlotPaperMargins.MinPoint.Y, 6);
            Assert.Equal(right, writtenLayout.PlotPaperMargins.MaxPoint.X, 6);
            Assert.Equal(top, writtenLayout.PlotPaperMargins.MaxPoint.Y, 6);

            var writtenSetup = (DxfPlotSettings)document.Database.PlotSettingsDictionary["TestSetup"];
            Assert.Equal(canonical, writtenSetup.CanonicalMediaName);
            Assert.Equal(width, writtenSetup.PlotPaperSize.X, 6);
            Assert.Equal(height, writtenSetup.PlotPaperSize.Y, 6);

            // Round-trip through DXF text.
            string dxfText = document.Database.ToText();
            CadDocument reopened = CadDocument.From(DxfDatabase.Parse(dxfText), "sheets.dxf");
            CadSpace reopenedLayout = reopened.Spaces.Single(s => s.Name == layoutSpace.Name);

            CadPlotSettings readLayout = CadPlotSettings.Read(reopened, reopenedLayout);
            Assert.Same(expected, readLayout.Paper);
            Assert.Equal(canonical, readLayout.Paper.CanonicalName);

            CadPlotSettings readSetup = CadPlotSettings.ReadPageSetup(reopened, reopened.ModelSpace, "TestSetup");
            Assert.NotNull(readSetup);
            Assert.Same(expected, readSetup.Paper);
            Assert.Equal(canonical, readSetup.Paper.CanonicalName);
        }

        [Fact]
        public void ReadingAutoCadDxfWithFloatRoundedInchPaperSize_PicksMatchingStandardSheet()
        {
            // AutoCAD 2021 DWG To PDF.pc3 writes float-rounded mm for inch media (e.g. 36x24 in -> 914.4000244140625 x 609.5999755859375).
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "acad-archd.dxf");
            CadSpace layoutSpace = document.Spaces.First(s => !s.IsModel);
            CadPaper archD = CadPaper.Standard.Single(p =>
                p.CanonicalName == "ARCH_full_bleed_D_(36.00_x_24.00_Inches)"
            );
            CadPlotSettings settings = CadPlotSettings.Read(document, layoutSpace);
            settings.Paper = archD;
            Assert.True(settings.ApplyTo(document, layoutSpace).Succeeded);

            string dxfText = document
                .Database.ToText()
                .Replace("914.4\n", "914.4000244140625\n")
                .Replace("609.6\n", "609.5999755859375\n");
            CadDocument reopened = CadDocument.From(DxfDatabase.Parse(dxfText), "acad-archd.dxf");
            CadSpace reopenedLayout = reopened.Spaces.Single(s => s.Name == layoutSpace.Name);

            CadPlotSettings read = CadPlotSettings.Read(reopened, reopenedLayout);
            Assert.Same(archD, read.Paper);
        }

        [Fact]
        public void EveryStandardSheet_RoundTripsThroughLayoutDxf()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "all-sheets.dxf");
            CadSpace layoutSpace = document.Spaces.First(s => !s.IsModel);

            foreach (CadPaper sheet in CadPaper.Standard)
            {
                CadPlotSettings settings = CadPlotSettings.Read(document, layoutSpace);
                settings.Paper = sheet;
                Assert.True(settings.ApplyTo(document, layoutSpace).Succeeded, sheet.CanonicalName);

                DxfLayout layout = document.Database.Layouts.Single(l => l.LayoutName == layoutSpace.Name);
                Assert.Equal(sheet.CanonicalName, layout.CanonicalMediaName);
                Assert.Equal(sheet.Width, layout.PlotPaperSize.X, 6);
                Assert.Equal(sheet.Height, layout.PlotPaperSize.Y, 6);

                CadPlotSettings read = CadPlotSettings.Read(document, layoutSpace);
                Assert.Same(sheet, read.Paper);
            }
        }

        private static int IndexOf(IReadOnlyList<CadPaper> list, string canonical)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].CanonicalName == canonical)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
