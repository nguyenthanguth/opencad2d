using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the Display, Open and Save and Plot and Publish tabs of Options keep (package 2 of 4): the settings new to them, read back from
    /// the file as written and as they always were where the file has none, the variables LAYOUTCREATEVIEWPORT, PAPERUPDATE and
    /// XDWGFADECTL, and what the canvas draws of them: the layout's paper, its shadow and printable area, the area round the paper, and
    /// the fade of an external reference.
    /// </summary>
    public sealed class OptionsDisplayAndPlotSettingsTests
    {
        [Fact]
        public void TheNewSettings_StartAsEverythingAlwaysWas()
        {
            var settings = new GlobalSettings();

            Assert.True(settings.ShowToolTips);
            Assert.True(settings.ShowShortcutKeysInToolTips);
            Assert.True(settings.ShowPrintableArea);
            Assert.True(settings.ShowPaperBackground);
            Assert.True(settings.ShowPaperShadow);
            Assert.Empty(settings.WindowColors);
            Assert.Equal(9, settings.RecentFilesCount);
            Assert.Equal(9, settings.RecentFilesInMenu);
            Assert.False(settings.ShowFullPathInTitle);
            Assert.Equal(CadExportJob.Dwg, settings.DefaultSaveFormat);
            Assert.True(settings.UseDefaultPlotDevice);
            Assert.Equal(CadPlotSettings.PdfDevice, settings.DefaultPlotDevice);
            Assert.Equal(string.Empty, settings.PlotToFileFolder);
            Assert.False(settings.HideSystemPrinters);
            Assert.Equal(string.Empty, settings.DefaultPlotStyleTable);
            Assert.Equal("Normal", settings.DefaultLayerPlotStyle);
            Assert.Equal("ByLayer", settings.DefaultObjectPlotStyle);
        }

        [Fact]
        public void TheNewSettings_RoundTripThroughTheFile()
        {
            var settings = new GlobalSettings
            {
                ShowToolTips = false,
                ShowShortcutKeysInToolTips = false,
                ShowPrintableArea = false,
                ShowPaperBackground = false,
                ShowPaperShadow = false,
                RecentFilesCount = 4,
                RecentFilesInMenu = 30,
                ShowFullPathInTitle = true,
                DefaultSaveFormat = "AutoCAD 2007/LT2007 DXF (*.dxf)",
                UseDefaultPlotDevice = false,
                DefaultPlotDevice = "Office printer",
                PlotToFileFolder = @"D:\CAD\Plots",
                HideSystemPrinters = true,
                DefaultPlotStyleTable = "monochrome.stb",
                DefaultLayerPlotStyle = "ByBlock",
                DefaultObjectPlotStyle = "Normal",
            };
            settings.SetWindowColor(GlobalSettings.ModelCrosshairs, 0xFF0000);
            settings.SetWindowColor(GlobalSettings.LayoutUniform, 0x303030);
            settings.SetWindowColor(GlobalSettings.PreviewUniform, 0x404040);

            GlobalSettings read = GlobalSettings.FromJson(settings.ToJson());

            Assert.False(read.ShowToolTips);
            Assert.False(read.ShowShortcutKeysInToolTips);
            Assert.False(read.ShowPrintableArea);
            Assert.False(read.ShowPaperBackground);
            Assert.False(read.ShowPaperShadow);
            Assert.Equal(4, read.RecentFilesCount);
            Assert.Equal(30, read.RecentFilesInMenu);
            Assert.True(read.ShowFullPathInTitle);
            Assert.Equal("AutoCAD 2007/LT2007 DXF (*.dxf)", read.DefaultSaveFormat);
            Assert.False(read.UseDefaultPlotDevice);
            Assert.Equal("Office printer", read.DefaultPlotDevice);
            Assert.Equal(@"D:\CAD\Plots", read.PlotToFileFolder);
            Assert.True(read.HideSystemPrinters);
            Assert.Equal("monochrome.stb", read.DefaultPlotStyleTable);
            Assert.Equal("ByBlock", read.DefaultLayerPlotStyle);
            Assert.Equal("Normal", read.DefaultObjectPlotStyle);
            Assert.Equal(
                new[]
                {
                    new KeyValuePair<string, int>(GlobalSettings.LayoutUniform, 0x303030),
                    new KeyValuePair<string, int>(GlobalSettings.ModelCrosshairs, 0xFF0000),
                    new KeyValuePair<string, int>(GlobalSettings.PreviewUniform, 0x404040),
                },
                read.WindowColors.ToArray()
            );
        }

        [Fact]
        public void AFileWithNoneOfThem_ReadsAsTheDefaults_AndAColourThatIsNoColourOrAnElementNotKnownIsLeftOut()
        {
            GlobalSettings plain = GlobalSettings.FromJson("{\"format\":1}");
            Assert.True(plain.ShowPaperShadow);
            Assert.Empty(plain.WindowColors);

            GlobalSettings odd = GlobalSettings.FromJson(
                "{\"format\":1,\"options\":{\"windowColors\":{\"model.crosshairs\":\"#FF0000\",\"model.autotrack\":\"red\",\"layout.nothing\":\"#00FF00\"}}}"
            );

            Assert.Equal(new[] { GlobalSettings.ModelCrosshairs }, odd.WindowColors.Keys.ToArray());
        }

        [Fact]
        public void AValueOutOfRange_IsRefusedByTheSetting()
        {
            var settings = new GlobalSettings();

            Assert.Throws<ArgumentOutOfRangeException>(() => settings.RecentFilesCount = 10);
            Assert.Throws<ArgumentOutOfRangeException>(() => settings.RecentFilesCount = -1);
            Assert.Throws<ArgumentOutOfRangeException>(() => settings.RecentFilesInMenu = 51);
            Assert.Throws<ArgumentException>(() => settings.DefaultSaveFormat = "Plain text");
            Assert.Throws<ArgumentException>(() => settings.SetWindowColor("model.grid", 0));
            settings.RecentFilesCount = 9;
            settings.RecentFilesInMenu = 50;
            settings.RecentFilesCount = 0;
        }

        [Fact]
        public void TheSettingsKeepTheLargerOfTheTwoRecentCounts_PinnedFilesAside()
        {
            var settings = new GlobalSettings { RecentFilesCount = 2, RecentFilesInMenu = 12 };
            DateTime start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

            for (int i = 1; i <= 20; i++)
            {
                settings.NoteFileOpened(@"D:\Plans\plan" + i.ToString("00") + ".dxf", start.AddMinutes(i));
            }

            Assert.Equal(12, settings.RecentFiles.Count);
            Assert.Equal(@"D:\Plans\plan20.dxf", settings.RecentFiles[0].Path);
        }

        [Fact]
        public void ACloneOfTheSettings_HoldsItsOwnColours()
        {
            var settings = new GlobalSettings();
            settings.SetWindowColor(GlobalSettings.BlockCrosshairs, 0x112233);

            GlobalSettings copy = settings.Clone();
            copy.SetWindowColor(GlobalSettings.BlockCrosshairs, null);
            copy.SetWindowColor(GlobalSettings.ModelAutosnap, 0x445566);

            Assert.Equal(new[] { GlobalSettings.BlockCrosshairs }, settings.WindowColors.Keys.ToArray());
            Assert.Equal(new[] { GlobalSettings.ModelAutosnap }, copy.WindowColors.Keys.ToArray());
        }

        [Fact]
        public void ChangesOfTheColours_AreMergedIntoTheSettingsInUse_AsOtherKeysAre()
        {
            var live = new GlobalSettings();
            live.SetWindowColor(GlobalSettings.ModelCrosshairs, 0xFF0000);
            GlobalSettings working = live.Clone();
            string opened = working.ToJson();
            working.SetWindowColor(GlobalSettings.ModelCrosshairs, null);
            working.SetWindowColor(GlobalSettings.BlockAutotrack, 0x00FF00);

            GlobalSettings merged = working.WithChangesAppliedTo(opened, live);

            Assert.Equal(new[] { GlobalSettings.BlockAutotrack }, merged.WindowColors.Keys.ToArray());
        }

        [Fact]
        public void TheThreeNewVariables_StartOffTheWayAutoCADsDefaultsAre_AndKeepTheirRanges()
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal("1", Value(session, "LAYOUTCREATEVIEWPORT"));
            Assert.Equal("0", Value(session, "PAPERUPDATE"));
            Assert.Equal("50", Value(session, "XDWGFADECTL"));

            Run(session, "SETVAR", "XDWGFADECTL", "55");
            Assert.Equal("55", Value(session, "XDWGFADECTL"));
            Run(session, "SETVAR", "XDWGFADECTL", "-90");
            Assert.Equal("-90", Value(session, "XDWGFADECTL"));
            Run(session, "SETVAR", "XDWGFADECTL", "91");
            Assert.Equal("-90", Value(session, "XDWGFADECTL"));
            Run(session, "SETVAR", "LAYOUTCREATEVIEWPORT", "2");
            Assert.Equal("1", Value(session, "LAYOUTCREATEVIEWPORT"));
            Run(session, "SETVAR", "PAPERUPDATE", "1");
            Assert.Equal("1", Value(session, "PAPERUPDATE"));
        }

        private static string Value(CadCommandSession session, string name) =>
            session.Registry.FindVariable(name).GetValue(session);

        [Fact]
        public void ALayoutMadeWithLayoutNew_HasNoViewport_WhereLAYOUTCREATEVIEWPORTIs0()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "LAYOUTCREATEVIEWPORT", "0");
            Run(session, "-LAYOUT", "New", "Plan");

            CadSpace plan = document.Spaces.Single(s => s.Name == "Plan");
            Assert.DoesNotContain(All<DxfViewport>(plan), v => v.Number != 1);
        }

        [Fact]
        public void ALayoutMadeWithLayoutNew_GetsAViewportOverItsPrintableArea_AsAutoCADMakesOneByDefault()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "-LAYOUT", "New", "Plan");

            CadSpace plan = document.Spaces.Single(s => s.Name == "Plan");
            DxfViewport viewport = Assert.Single(All<DxfViewport>(plan), v => v.Number != 1);
            DisplayBox printable = plan.PrintableBounds;
            Assert.False(printable.IsEmpty);
            Assert.Equal((printable.MinX + printable.MaxX) / 2.0, viewport.CenterPoint.X, 6);
            Assert.Equal((printable.MinY + printable.MaxY) / 2.0, viewport.CenterPoint.Y, 6);
            Assert.Equal(printable.Width, viewport.Width, 6);
            Assert.Equal(printable.Height, viewport.Height, 6);

            // The current layout is not the one the viewport went into: it went into the layout made.
            Assert.Empty(All<DxfViewport>(document.ModelSpace));
            Run(session, "U");
            Assert.DoesNotContain(document.Spaces, s => s.Name == "Plan");
        }

        // ---- What the canvas draws

        // A drawing of the metric template: its Layout1 is an A3 sheet with margins, as a new drawing has.
        private static CadDocument Sheet() => CadDocument.From(CadTemplate.CreateMetric(), "sheet.dxf");

        private static SKBitmap Layout(
            CadDocument document,
            CanvasOptions options,
            out Func<double, double, SKPoint> at
        )
        {
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            var bitmap = new SKBitmap(500, 400, SKColorType.Rgba8888, SKAlphaType.Premul);
            var view = new CadView(500, 400);
            view.ZoomTo(new DisplayBox(-40, -50, 450, 310), 0.0);
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.Render(canvas, document, layout, view, options.ForSpace(layout));
            }

            at = (x, y) =>
            {
                view.DrawingToPixel(x, y, out double px, out double py);
                return new SKPoint((float)px, (float)py);
            };
            return bitmap;
        }

        private static int Rgb(SKColor color) => (color.Red << 16) | (color.Green << 8) | color.Blue;

        [Fact]
        public void TheLayoutIsDrawnAsItAlwaysWas_WithTheOptionsAtTheirDefaults()
        {
            CadDocument document = Sheet();
            DisplayBox paper = document.Spaces.First(s => !s.IsModel).PaperBounds;
            var options = new CanvasOptions { Background = 0x202020, Paper = 0xFFFFFF };

            using (SKBitmap bitmap = Layout(document, options, out Func<double, double, SKPoint> at))
            {
                SKPoint inside = at(paper.MinX + 50, paper.MinY + 50);
                SKPoint shadow = at(paper.MaxX, paper.MinY);
                Assert.Equal(0xFFFFFF, Rgb(bitmap.GetPixel((int)inside.X, (int)inside.Y)));
                // Below the paper's lower edge and four pixels in from its right one: the shadow's strip.
                Assert.NotEqual(0x202020, Rgb(bitmap.GetPixel((int)shadow.X - 2, (int)shadow.Y + 2)));
            }
        }

        [Fact]
        public void ThePaperShadow_IsLeftOut_WhereDisplayPaperShadowIsOff()
        {
            CadDocument document = Sheet();
            DisplayBox paper = document.Spaces.First(s => !s.IsModel).PaperBounds;

            using (
                SKBitmap on = Layout(
                    document,
                    new CanvasOptions { Background = 0x202020 },
                    out Func<double, double, SKPoint> at
                )
            )
            using (
                SKBitmap off = Layout(
                    document,
                    new CanvasOptions { Background = 0x202020, ShowPaperShadow = false },
                    out _
                )
            )
            {
                SKPoint corner = at(paper.MaxX, paper.MinY);
                int x = (int)corner.X - 2;
                int y = (int)corner.Y + 2;
                Assert.NotEqual(0x202020, Rgb(on.GetPixel(x, y)));
                Assert.Equal(0x202020, Rgb(off.GetPixel(x, y)));
            }
        }

        [Fact]
        public void ThePaperBackground_IsTheColourRoundIt_WhereDisplayPaperBackgroundIsOff()
        {
            CadDocument document = Sheet();
            DisplayBox paper = document.Spaces.First(s => !s.IsModel).PaperBounds;
            var options = new CanvasOptions
            {
                Background = 0x202020,
                Paper = 0xFFFFFF,
                ShowPaperBackground = false,
            };

            using (SKBitmap bitmap = Layout(document, options, out Func<double, double, SKPoint> at))
            {
                SKPoint inside = at(paper.MinX + 50, paper.MinY + 50);
                Assert.Equal(0x202020, Rgb(bitmap.GetPixel((int)inside.X, (int)inside.Y)));
            }
        }

        [Fact]
        public void TheAreaRoundThePaper_IsTheColourChosenForTheLayout_AndModelSpaceKeepsTheCanvasBackground()
        {
            CadDocument document = Sheet();
            DisplayBox paper = document.Spaces.First(s => !s.IsModel).PaperBounds;
            var options = new CanvasOptions
            {
                Background = 0x202020,
                WindowColors = new Dictionary<string, int> { [GlobalSettings.LayoutUniform] = 0x334455 },
            };

            using (SKBitmap bitmap = Layout(document, options, out Func<double, double, SKPoint> at))
            {
                SKPoint outside = at(paper.MinX - 25, paper.MaxY + 25);
                Assert.Equal(0x334455, Rgb(bitmap.GetPixel((int)outside.X, (int)outside.Y)));
            }

            Assert.Same(options, options.ForSpace(document.ModelSpace));
            Assert.Equal(0x202020, options.ForSpace(document.ModelSpace).Background);
            Assert.Equal(0x334455, options.ForSpace(document.Spaces.First(s => !s.IsModel)).Background);
            Assert.Equal(0x202020, options.Background);
        }

        [Fact]
        public void TheBackgroundOfALayout_IsTheGroundRoundTheSheet_WherePaperBackgroundIsOff()
        {
            CadDocument document = Sheet();
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            var options = new CanvasOptions { Background = 0x202020, Paper = 0xFFFFFF };

            Assert.Equal(0xFFFFFF, options.ForSpace(layout).BackgroundOf(layout));

            options.ShowPaperBackground = false;
            Assert.Equal(0x202020, options.ForSpace(layout).BackgroundOf(layout));
            Assert.Equal(0x202020, options.ForSpace(document.ModelSpace).BackgroundOf(document.ModelSpace));
        }

        [Fact]
        public void APictureThatIsOutput_DrawsNoPrintableArea_ButKeepsTheRestOfTheOptions()
        {
            var options = new CanvasOptions
            {
                Background = 0x202020,
                ShowPrintableArea = true,
                ShowPaperShadow = false,
            };

            CanvasOptions output = options.WithoutPrintableArea();

            Assert.False(output.ShowPrintableArea);
            Assert.True(options.ShowPrintableArea);
            Assert.Equal(0x202020, output.Background);
            Assert.False(output.ShowPaperShadow);
            Assert.Same(output, output.WithoutPrintableArea());
        }

        [Fact]
        public void TheOptionsOfASpace_AreTheSameObject_WhereNothingChangesThem()
        {
            CadDocument document = Blank();
            var options = new CanvasOptions { Background = 0x202020 };

            Assert.Same(options, options.ForSpace(document.Spaces.First(s => !s.IsModel)));
            Assert.Same(options, options.ForSpace(null));
        }

        [Fact]
        public void ThePrintableArea_IsADashedLineInsideThePaper_WhereDisplayPrintableAreaIsOn()
        {
            CadDocument document = Sheet();
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            DisplayBox printable = layout.PrintableBounds;
            Assert.False(printable.IsEmpty);
            Assert.True(printable.MinX > layout.PaperBounds.MinX + 1.0);

            using (
                SKBitmap off = Layout(
                    document,
                    new CanvasOptions { Background = 0x202020 },
                    out Func<double, double, SKPoint> at
                )
            )
            using (
                SKBitmap on = Layout(
                    document,
                    new CanvasOptions { Background = 0x202020, ShowPrintableArea = true },
                    out _
                )
            )
            {
                int x = (int)at(printable.MinX, 0).X;
                int top = (int)at(0, printable.MaxY).Y;
                int bottom = (int)at(0, printable.MinY).Y;
                int drawn = 0;
                int plain = 0;

                for (int y = top + 3; y < bottom - 3; y++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        drawn += Rgb(on.GetPixel(x + dx, y)) != 0xFFFFFF ? 1 : 0;
                        plain += Rgb(off.GetPixel(x + dx, y)) != 0xFFFFFF ? 1 : 0;
                    }
                }

                Assert.True(drawn > 20, "the dashes: " + drawn);
                Assert.Equal(0, plain);
            }
        }

        [Fact]
        public void AllTheContentOfAnExternalReference_IsFadedByXrefFade_LayerZeroToo_AndOtherContentIsNot()
        {
            string folder = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "gk-xref-fade-" + Guid.NewGuid().ToString("N")
            );
            System.IO.Directory.CreateDirectory(folder);

            try
            {
                DxfDatabase reference = CadTemplate.CreateMetric();
                reference.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS" });
                reference.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0))
                    {
                        Layer = "WALLS",
                        Color = DxfColor.FromRgb(255, 255, 255),
                    }
                );
                reference.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 2, 0), new GeoPoint3(10, 2, 0))
                    {
                        Color = DxfColor.FromRgb(255, 255, 255),
                    }
                );
                string referencePath = System.IO.Path.Combine(folder, "plan.dxf");
                reference.Save(referencePath);

                DxfDatabase host = CadTemplate.CreateMetric();
                host.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 4, 0), new GeoPoint3(10, 4, 0))
                    {
                        Color = DxfColor.FromRgb(255, 255, 255),
                    }
                );
                string hostPath = System.IO.Path.Combine(folder, "host.dxf");
                host.Save(hostPath);
                CadDocument document = CadDocument.Open(hostPath);
                Run(Session(document), "-XREF", "A", referencePath, P(0, 0), "1", "1", "0");
                Assert.Single(All<DxfBlockReference>(document.ModelSpace));

                int Pixel(double fade, double y)
                {
                    var view = new CadView(200, 100);
                    view.ZoomTo(new DisplayBox(-5, -3, 15, 7), 0.0);

                    using (var bitmap = new SKBitmap(200, 100, SKColorType.Rgba8888, SKAlphaType.Premul))
                    using (var canvas = new SKCanvas(bitmap))
                    using (var renderer = new SkiaCanvasRenderer())
                    {
                        canvas.Clear(SKColors.Black);
                        renderer.Render(
                            canvas,
                            document,
                            document.ModelSpace,
                            view,
                            new CanvasOptions { Background = 0x000000, XrefFade = fade }
                        );
                        view.DrawingToPixel(5, y, out double px, out double py);
                        // The line is one pixel wide and may straddle two rows: its light is the sum of the rows about it.
                        return Enumerable.Range(-2, 5).Sum(dy => bitmap.GetPixel((int)px, (int)py + dy).Red);
                    }
                }

                int light = Pixel(0.0, 4);
                Assert.InRange(light, 200, 600);
                Assert.Equal(light, Pixel(0.0, 0));

                Assert.Equal(light, Pixel(0.5, 4));
                Assert.InRange(Pixel(0.5, 0), light * 0.45, light * 0.55);

                // The reference's layer 0 content is drawn on the INSERT's layer, and is faded as the rest of it is.
                Assert.Equal(light, Pixel(0.0, 2));
                Assert.InRange(Pixel(0.5, 2), light * 0.45, light * 0.55);
            }
            finally
            {
                System.IO.Directory.Delete(folder, true);
            }
        }
    }
}
