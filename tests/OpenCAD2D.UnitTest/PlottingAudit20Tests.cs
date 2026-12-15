using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit20 findings in Plotting: primary paper-space limits in CadPlotPage,
    /// refused cross-space page setups in CadPublishList, positive SVG dimensions and stroke widths,
    /// plot stamp .pss trailing quote and newline sanitisation, finite/overflow guards in CadPlotPage/EPS/PSOUT,
    /// invalid path character handling in -EXPORT Pdf / -PUBLISH / CadPublishList / CadPlotStyleFolder,
    /// out-of-range raster pixel settings, SameRatio infinity overflow, clipped closed polyline closing edge,
    /// infinite linetype pattern sizes, and case-insensitive pixel paper sizes in -PLOT.
    /// </summary>
    public class PlottingAudit20Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(TestRun.Folder("plot-audit20"), Guid.NewGuid().ToString("N"));

        public PlottingAudit20Tests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        // #13: CadPlotPage.LimitsOf uses $PLIMMIN/$PLIMMAX for primary *Paper_Space (Layout1) as CadLimits.PaperBox does.
        [Fact]
        public void PlotPageLimits_OnPrimaryLayout_FollowsUpdatedPaperLimitsAndPageSetup()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            CadDocument doc = CadDocument.From(db, Path.Combine(_folder, "limits.dxf"));
            CadSpace layout1 = doc.Spaces.First(s => !s.IsModel);
            doc.CurrentSpace = layout1;

            // LIMMIN/LIMMAX are read only on a layout showing its paper (as AutoCAD 2021), so the header is written directly.
            CadLimits.SetPrimaryPaperLimits(db, new GeoPoint2(10.0, 20.0), new GeoPoint2(200.0, 150.0));

            var settings = new CadPlotSettings { Area = CadPlotArea.Limits, FitToPaper = true };
            CadPlotPage page = CadPlotPage.Compute(doc, layout1, settings, DisplayBox.Empty);

            Assert.Equal(new DisplayBox(10.0, 20.0, 200.0, 150.0), page.Area);

            // Applying a new A4 page setup updates $PLIMMIN/$PLIMMAX via SyncPrimaryPaperLimits; Limits must track it.
            var a4 = new CadPlotSettings
            {
                Paper = CadPaper.Standard[4],
                Landscape = false,
                Area = CadPlotArea.Layout,
                FitToPaper = false,
            };
            Assert.True(a4.ApplyTo(doc, layout1).Succeeded);

            CadPlotPage afterSetup = CadPlotPage.Compute(doc, layout1, settings, DisplayBox.Empty);
            DisplayBox expectedPaper = CadLimits.PaperBox(doc, layout1);
            Assert.Equal(expectedPaper, afterSetup.Area);
        }

        // #14: CadPublishList.SettingsOf and Plan must skip sheets whose page setup was refused for their space kind.
        [Fact]
        public void PublishList_DsdWithModelSetupOnLayout_SkipsSheetInPlanAndReturnsNullSettings()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0)));
            string dwgPath = Path.Combine(_folder, "plan.dxf");
            db.Save(dwgPath);
            CadDocument doc = CadDocument.Open(dwgPath);

            var modelSetup = new CadPlotSettings { Area = CadPlotArea.Extents, FitToPaper = true };
            Assert.True(modelSetup.SaveAsPageSetup(doc, "ModelSetup", true).Succeeded);
            doc.SaveAs(dwgPath);

            string dsdPath = Path.Combine(_folder, "refused.dsd");
            File.WriteAllText(
                dsdPath,
                "[DWF6Version]\r\nVer=1\r\n[DWF6MinorVersion]\r\nMinorVer=1\r\n"
                    + "[DWF6Sheet:S1]\r\nDWG="
                    + dwgPath
                    + "\r\nLayout=Layout1\r\nSetup=ModelSetup\r\n"
                    + "[Target]\r\nType=6\r\nDWF="
                    + Path.Combine(_folder, "out.pdf")
                    + "\r\nOUT="
                    + _folder
                    + "\\\r\n",
                new UTF8Encoding(false)
            );

            var list = new CadPublishList(doc);
            list.Load(dsdPath, false);

            CadPublishSheet sheet = Assert.Single(list.Sheets);
            Assert.False(sheet.IsLoaded);
            Assert.Contains("model tab setup", sheet.Status, StringComparison.OrdinalIgnoreCase);
            Assert.Null(list.SettingsOf(sheet));

            IReadOnlyList<CadPublishStep> steps = list.Plan(null);
            CadPublishStep step = Assert.Single(steps);
            Assert.NotNull(step.Skipped);
            Assert.Null(step.Settings);
        }

        // #15: CadSvgWriter never writes zero height/width/viewBox for 1D geometry or zero stroke-width for small drawings.
        [Fact]
        public void SvgWriter_1DLineAndSmallDrawing_HavePositiveDimensionsViewBoxAndStrokeWidth()
        {
            // (a) Horizontal 1D line (0,0)-(100,0)
            DxfDatabase db1d = CadTemplate.CreateMetric();
            db1d.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            CadDocument doc1d = CadDocument.From(db1d, "line1d.dxf");
            CadVectorPicture pic1d = CadVectorPicture.Of(doc1d, doc1d.ModelSpace, null, DisplayBox.Empty);
            string svg1d = Encoding.UTF8.GetString(CadSvgWriter.Write(pic1d));

            XDocument xml1d = XDocument.Parse(svg1d);
            double w1d = double.Parse(xml1d.Root.Attribute("width").Value, CultureInfo.InvariantCulture);
            double h1d = double.Parse(xml1d.Root.Attribute("height").Value, CultureInfo.InvariantCulture);
            string[] vb1d = xml1d.Root.Attribute("viewBox").Value.Split(' ');
            double vbW = double.Parse(vb1d[2], CultureInfo.InvariantCulture);
            double vbH = double.Parse(vb1d[3], CultureInfo.InvariantCulture);
            Assert.True(w1d > 0.0, "Expected positive SVG width, got " + xml1d.Root.Attribute("width").Value);
            Assert.True(h1d > 0.0, "Expected positive SVG height, got " + xml1d.Root.Attribute("height").Value);
            Assert.True(vbW > 0.0, "Expected positive viewBox width, got " + vb1d[2]);
            Assert.True(vbH > 0.0, "Expected positive viewBox height, got " + vb1d[3]);

            // (b) Small drawing (0.05 x 0.05 in metres)
            DxfDatabase dbSmall = CadTemplate.CreateMetric();
            dbSmall.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0.05, 0.05, 0)));
            CadDocument docSmall = CadDocument.From(dbSmall, "small.dxf");
            CadVectorPicture picSmall = CadVectorPicture.Of(docSmall, docSmall.ModelSpace, null, DisplayBox.Empty);
            string svgSmall = Encoding.UTF8.GetString(CadSvgWriter.Write(picSmall));

            XDocument xmlSmall = XDocument.Parse(svgSmall);
            XNamespace ns = "http://www.w3.org/2000/svg";
            XElement stroke = Assert.Single(xmlSmall.Root.Elements(ns + "polyline"));
            double strokeWidth = double.Parse(stroke.Attribute("stroke-width").Value, CultureInfo.InvariantCulture);
            Assert.True(
                strokeWidth > 0.0,
                "Expected positive stroke-width for small drawing, got " + stroke.Attribute("stroke-width").Value
            );
        }

        // #16: CadPlotStampFile preserves trailing quotes in PIA values and sanitises newlines to prevent block injection.
        [Fact]
        public void PlotStampFile_PreservesTrailingQuote_AndBlocksNewlineInjection()
        {
            string quotedPath = Path.Combine(_folder, "quoted.pss");
            var quoted = new CadPlotStamp
            {
                UserFields = new[] { "24\" x 36\"" },
                UserField1 = "24\" x 36\"",
                UserField2 = "18\" x 24\"",
            };
            quoted.SaveParameterFile(quotedPath);

            var readQuoted = new CadPlotStamp();
            readQuoted.LoadParameterFile(quotedPath);
            Assert.Equal("24\" x 36\"", readQuoted.UserField1);
            Assert.Equal("18\" x 24\"", readQuoted.UserField2);
            Assert.Equal(new[] { "24\" x 36\"" }, readQuoted.UserFields);

            string injectedPath = Path.Combine(_folder, "injected.pss");
            var injected = new CadPlotStamp
            {
                UserFields = new[] { "Line1\n}\n}\n}\npreview{\nxoffset=888" },
                UserField1 = "A\n}\n}\n}\npreview{\nxoffset=999",
                OffsetX = 5.0,
            };
            injected.SaveParameterFile(injectedPath);

            var readInjected = new CadPlotStamp();
            readInjected.LoadParameterFile(injectedPath);
            Assert.Equal(5.0, readInjected.OffsetX, 9);
            Assert.DoesNotContain('\n', readInjected.UserField1);
            Assert.DoesNotContain('\r', readInjected.UserField1);
        }

        // #17: CadPlotPage.IsEmpty, BlankAreaForSheet, CadEpsWriter and PSOUT reject infinite area widths and overflowing transforms.
        [Fact]
        public void PlotPageAndEpsWriter_OverflowingAreaOrTransform_AreEmptyOrRejected()
        {
            CadDocument doc = PlotTests.Plan();

            // Display box with finite corners whose Width overflows to +Infinity.
            var fixedSettings = new CadPlotSettings
            {
                Area = CadPlotArea.Display,
                FitToPaper = false,
                PaperUnits = 1.0,
                DrawingUnits = 1.0,
                Centered = false,
            };
            CadPlotPage wide = CadPlotPage.Compute(
                doc,
                doc.ModelSpace,
                fixedSettings,
                new DisplayBox(-1e308, 0.0, 1e308, 100.0)
            );
            Assert.True(wide.IsEmpty);

            // Display box whose DrawingToSheet.E overflows to -Infinity.
            var largeScale = new CadPlotSettings
            {
                Area = CadPlotArea.Display,
                FitToPaper = false,
                PaperUnits = 100.0,
                DrawingUnits = 1.0,
                Centered = false,
            };
            CadPlotPage overflowE = CadPlotPage.Compute(
                doc,
                doc.ModelSpace,
                largeScale,
                new DisplayBox(1e307, 0.0, 1e307 + 100.0, 100.0)
            );
            Assert.True(overflowE.IsEmpty);

            // BlankAreaForSheet with infinite-width limits falls back to printable box instead of returning infinite Area.
            DxfDatabase emptyDb = CadTemplate.CreateMetric();
            emptyDb.Limmin = new GeoPoint2(-1e308, 0.0);
            emptyDb.Limmax = new GeoPoint2(1e308, 100.0);
            CadDocument emptyDoc = CadDocument.From(emptyDb, "empty-lim.dxf");
            CadPlotPage blank = CadPlotPage.Compute(
                emptyDoc,
                emptyDoc.ModelSpace,
                new CadPlotSettings { Area = CadPlotArea.Extents },
                DisplayBox.Empty
            );
            Assert.False(blank.IsEmpty);
            Assert.False(double.IsNaN(blank.Area.Width) || double.IsInfinity(blank.Area.Width));

            // CadEpsWriter rejects infinite-width area and overflowing offsets instead of writing NaN.
            CadVectorPicture pic = CadVectorPicture.Of(doc, doc.ModelSpace, null, DisplayBox.Empty);
            Assert.Throws<ArgumentException>(() =>
                CadEpsWriter.Write(pic, new DisplayBox(-1e308, 0.0, 1e308, 100.0), 1.0, 100.0, 100.0, "bad")
            );
            Assert.Throws<ArgumentException>(() =>
                CadEpsWriter.Write(pic, new DisplayBox(1e307, 0.0, 1e307 + 100.0, 100.0), 100.0, 100.0, 100.0, "bad")
            );

            // PSOUT rejects Window (-1e308,0)..(1e308,100), picked (typed, 1e308 is past what AutoCAD reads), cleanly without writing NaN to EPS.
            string epsPath = Path.Combine(_folder, "huge.eps");
            CadCommandSession session = Session(doc);
            Run(session, "PSOUT", epsPath, "W", P(-1e308, 0), P(1e308, 100));
            Assert.False(File.Exists(epsPath));
            Assert.Contains(session.History, line => line.Contains("Invalid window"));
        }

        // #18: -EXPORT Pdf, -PUBLISH and CadPublishList reject or guard invalid path characters without throwing on net48.
        [Fact]
        public void ExportPdfPublishAndPublishList_RejectOrGuardInvalidPathCharacters()
        {
            CadDocument doc = PlotTests.Plan();
            CadCommandSession session = Session(doc);
            session.Remembered["filedia"] = 0;

            // -EXPORT Pdf with bad|name.pdf writes "Invalid file name." instead of throwing ArgumentException.
            Run(session, "-EXPORT", "Pdf", "E", "N", "bad|name.pdf");
            Assert.Contains(session.History, line => line.Contains("Invalid file name."));
            session.Escape();

            // -PUBLISH with bad|name.dsd writes "Could not locate sheet list file." and repeats the prompt without throwing.
            Run(session, "-PUBLISH", "bad|name.dsd");
            Assert.True(session.IsRunning);
            Assert.Contains(session.History, line => line.Contains("Could not locate sheet list file."));
            session.Escape();

            // CadPublishList loaded from a .dsd with invalid OUT and DWG characters does not throw on OutputFolder/MultiSheetFile/SheetFile/Plan.
            string dsdPath = Path.Combine(_folder, "badpaths.dsd");
            File.WriteAllText(
                dsdPath,
                "[DWF6Version]\r\nVer=1\r\n[DWF6MinorVersion]\r\nMinorVer=1\r\n"
                    + "[DWF6Sheet:S1]\r\nDWG=bad|file.dwg\r\nLayout=Model\r\n"
                    + "[Target]\r\nType=6\r\nDWF=bad|out.pdf\r\nOUT=bad|dir\r\n",
                new UTF8Encoding(false)
            );
            var list = new CadPublishList(doc);
            list.Load(dsdPath, false);

            string folder = list.OutputFolder();
            string multi = list.MultiSheetFile();
            string sheetFile = list.SheetFile(list.Sheets[0]);
            IReadOnlyList<CadPublishStep> steps = list.Plan(null);

            Assert.NotNull(folder);
            Assert.NotNull(multi);
            Assert.NotNull(sheetFile);
            Assert.Single(steps);
        }

        // #19: CadPlotStyleFolder.Load, EnsureBuiltIns and Names handle invalid folder paths on net48 without throwing.
        [Fact]
        public void PlotStyleFolder_InvalidFolderPath_FallsBackAndDoesNotThrow()
        {
            string badFolder = @"C:\bad|folder";
            CadDocument doc = PlotTests.Plan();
            doc.PlotStyleFolder = badFolder;

            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(doc, "monochrome.ctb");
            Assert.NotNull(resolver.Sheet);
            Assert.Equal(0x000000, resolver.PenFor(0xFF0000, "0", null).Rgb);

            IReadOnlyList<string> written = CadPlotStyleFolder.EnsureBuiltIns(badFolder);
            Assert.Empty(written);

            IReadOnlyList<string> names = CadPlotStyleFolder.Names(badFolder, false);
            Assert.Empty(names);
        }

        // #21: CadPlotSettings.Read with out-of-range raster pixel size preserves the rest of the layout's plot settings.
        [Fact]
        public void PlotSettingsRead_RasterLayoutWithOutOfRangePixels_PreservesOtherSettings()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            DxfLayout layout = db
                .LayoutDictionary.Cast<DxfDBDictionaryEntry>()
                .Select(e => e.Value)
                .OfType<DxfLayout>()
                .First(l => !l.ModelType);
            layout.PlotConfigurationName = CadPlotSettings.PngDevice;
            layout.PlotPaperUnits = DxfPlotPaperUnit.Pixels;
            layout.PlotPaperMargins = new DxfExtents2d(new GeoPoint2(0, 0), new GeoPoint2(0, 0));
            layout.CanonicalMediaName = "User_(10.00_x_10.00_MM)";
            layout.PlotType = DxfPlotType.Extents;
            layout.CurrentStyleSheet = "grayscale.ctb";

            CadDocument doc = CadDocument.From(db, "raster-badpx.dxf");
            CadSpace layoutSpace = doc.Spaces.First(s => !s.IsModel);

            CadPlotSettings settings = CadPlotSettings.Read(doc, layoutSpace);

            Assert.Equal(CadPlotSettings.PngDevice, settings.DeviceName);
            Assert.Equal(CadPlotArea.Extents, settings.Area);
            Assert.Equal("grayscale.ctb", settings.StyleSheet);
            Assert.True(settings.Paper.IsPixels);
        }

        // #22: CadPlotSettings.SameRatio returns false when a ratio overflows to +Infinity instead of matching 1:1.
        [Fact]
        public void PlotSettingsSameRatio_OverflowToInfinity_DoesNotMatchStandardScale()
        {
            Assert.False(CadPlotSettings.SameRatio(1e308, 1e-308, 1.0, 1.0));

            CadDocument doc = PlotTests.Plan();
            DxfLayout modelLayout = CadPlotSettings.LayoutOf(doc, doc.ModelSpace);
            modelLayout.StdScaleType = DxfStdScaleType.ScaleToFit;
            var settings = new CadPlotSettings
            {
                PaperUnits = 1e308,
                DrawingUnits = 1e-308,
                FitToPaper = false,
            };
            Assert.True(settings.ApplyTo(doc, doc.ModelSpace).Succeeded);

            DxfLayout updated = CadPlotSettings.LayoutOf(doc, doc.ModelSpace);
            Assert.False(updated.UseStandardScale);
            Assert.Equal(DxfStdScaleType.ScaleToFit, updated.StdScaleType);
        }

        // #23: CadVectorPicture preserves the closing edge of a closed polyline partially clipped by XCLIP.
        [Fact]
        public void VectorPicture_ClosedPolylineClippedByXClip_PreservesClosingEdge()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "BOX", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            var rect = new DxfPolyline { Closed = true };
            rect.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            rect.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            rect.AddVertexAt(2, new GeoPoint2(100, 100), 0, 0, 0);
            rect.AddVertexAt(3, new GeoPoint2(0, 100), 0, 0, 0);
            block.AppendEntity(rect);

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(insert);
            string handle = insert.Handle;

            CadDocument doc = CadDocument.From(db, "xclip-closed.dxf");
            CadCommandSession session = Session(doc);
            Run(session, "XCLIPFRAME", "0");
            // Clip so V0(0,0) and V3(0,100) are inside, while V1(100,0) and V2(100,100) are outside.
            Run(session, "XCLIP", new[] { handle }, Enter, "New boundary", "Rectangular", P(-10, -10), P(50, 110));

            CadVectorPicture pic = CadVectorPicture.Of(doc, doc.ModelSpace, null, DisplayBox.Empty);

            CadVectorStroke stroke = Assert.Single(pic.Items.OfType<CadVectorStroke>());
            Assert.Equal(4, stroke.Xy.Length);
            Assert.Equal(0.0, stroke.Xy[0], 6);
            Assert.Equal(100.0, stroke.Xy[1], 6);
            Assert.Equal(0.0, stroke.Xy[2], 6);
            Assert.Equal(0.0, stroke.Xy[3], 6);

            // Also verify V0, V1, V3 inside and V2 outside joins continuously as V3 -> V0 -> V1.
            Run(session, "XCLIP", new[] { handle }, Enter, "Delete");
            Run(
                session,
                "XCLIP",
                new[] { handle },
                Enter,
                "New boundary",
                "Polygonal",
                P(-10, -10),
                P(110, -10),
                P(110, 50),
                P(50, 50),
                P(50, 110),
                P(-10, 110),
                Enter
            );
            CadVectorPicture pic3 = CadVectorPicture.Of(doc, doc.ModelSpace, null, DisplayBox.Empty);
            CadVectorStroke stroke3 = Assert.Single(pic3.Items.OfType<CadVectorStroke>());
            Assert.Equal(6, stroke3.Xy.Length);
            Assert.Equal(0.0, stroke3.Xy[0], 6);
            Assert.Equal(100.0, stroke3.Xy[1], 6);
            Assert.Equal(0.0, stroke3.Xy[2], 6);
            Assert.Equal(0.0, stroke3.Xy[3], 6);
            Assert.Equal(100.0, stroke3.Xy[4], 6);
            Assert.Equal(0.0, stroke3.Xy[5], 6);
        }

        // #48: CadPlotPatterns.Dashes guards infinite or overflowing pattern sizes so dashes never contain NaN/Infinity.
        [Fact]
        public void PlotPatternsDashes_InfiniteOrOverflowingPatternSize_ReturnsFiniteDashes()
        {
            double[] huge = CadPlotPatterns.Dashes(2, 1e308);
            double[] inf = CadPlotPatterns.Dashes(2, double.PositiveInfinity);

            Assert.NotNull(huge);
            Assert.NotNull(inf);
            Assert.All(huge, d => Assert.True(!double.IsNaN(d) && !double.IsInfinity(d) && d >= 0.0));
            Assert.All(inf, d => Assert.True(!double.IsNaN(d) && !double.IsInfinity(d) && d >= 0.0));
        }

        // #50: -PLOT raster pixel size accepts uppercase "PIXELS".
        [Fact]
        public void DashPlot_RasterPixelSize_AcceptsUppercasePixels()
        {
            CadDocument doc = PlotTests.Plan();
            CadCommandSession session = Session(doc);

            Run(session, "-PLOT", "Y", Enter, CadPlotSettings.PngDevice, "2480 x 1754 PIXELS");

            Assert.DoesNotContain(session.History, line => line.Contains("not found"));
            Assert.Contains("paper units", session.Prompt.Message, StringComparison.OrdinalIgnoreCase);
            session.Escape();
        }

        // Round 2 #1: Rooted OUT path in .dsd is kept as written (using Absolute) across Load and Save.
        [Fact]
        public void PublishList_RootedOutPath_PreservedVerbatimOnLoadAndSave()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0)));
            string dwgPath = Path.Combine(_folder, "plan.dxf");
            db.Save(dwgPath);
            CadDocument doc = CadDocument.Open(dwgPath);

            string dsdPath = Path.Combine(_folder, "rooted-out.dsd");
            File.WriteAllText(
                dsdPath,
                "[DWF6Version]\r\nVer=1\r\n[DWF6MinorVersion]\r\nMinorVer=1\r\n"
                    + "[DWF6Sheet:S1]\r\nDWG="
                    + dwgPath
                    + "\r\nLayout=Model\r\n"
                    + "[Target]\r\nType=5\r\nDWF=C:/Plans/out/plot.pdf\r\nOUT=C:/Plans/out\r\n",
                new UTF8Encoding(false)
            );

            var list = new CadPublishList(doc);
            list.Load(dsdPath, false);
            Assert.Equal("C:/Plans/out", list.Options.OutputFolder);

            string savedPath = Path.Combine(_folder, "saved.dsd");
            list.Save(savedPath);
            CadDsdFile saved = CadDsdFile.Read(savedPath);
            string savedOut = saved.Find("Target").Get("OUT");
            Assert.StartsWith("C:/Plans/out", savedOut, StringComparison.Ordinal);
        }

        // Round 2 #3: A sheet whose imported page-setup file was initially missing succeeds when retried once the file exists.
        [Fact]
        public void PublishList_SettingsOfAndPlan_RetryAfterTransientPageSetupFailure()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0)));
            string dwgPath = Path.Combine(_folder, "sheet.dxf");
            db.Save(dwgPath);
            CadDocument doc = CadDocument.Open(dwgPath);

            string setupDwg = Path.Combine(_folder, "setups.dxf");
            string dsdPath = Path.Combine(_folder, "retry.dsd");
            File.WriteAllText(
                dsdPath,
                "[DWF6Version]\r\nVer=1\r\n[DWF6MinorVersion]\r\nMinorVer=1\r\n"
                    + "[DWF6Sheet:S1]\r\nDWG="
                    + dwgPath
                    + "\r\nLayout=Layout1\r\nSetup=ExtPaper|"
                    + setupDwg
                    + "\r\n"
                    + "[Target]\r\nType=6\r\nDWF="
                    + Path.Combine(_folder, "out.pdf")
                    + "\r\nOUT="
                    + _folder
                    + "\\\r\n",
                new UTF8Encoding(false)
            );

            var list = new CadPublishList(doc);
            list.Load(dsdPath, false);
            CadPublishSheet sheet = Assert.Single(list.Sheets);
            Assert.False(sheet.IsLoaded);
            Assert.Null(list.SettingsOf(sheet));
            Assert.NotNull(list.Plan(null)[0].Skipped);

            // Now create the external setup drawing with a paper-space page setup named ExtPaper.
            DxfDatabase extDb = CadTemplate.CreateMetric();
            CadDocument extDoc = CadDocument.From(extDb, setupDwg);
            var paperSetup = new CadPlotSettings { Area = CadPlotArea.Layout, FitToPaper = false };
            Assert.True(paperSetup.SaveAsPageSetup(extDoc, "ExtPaper", false).Succeeded);
            extDoc.SaveAs(setupDwg);

            CadPlotSettings retried = list.SettingsOf(sheet);
            Assert.NotNull(retried);
            Assert.True(sheet.IsLoaded);
            CadPublishStep step = Assert.Single(list.Plan(null));
            Assert.Null(step.Skipped);
            Assert.NotNull(step.Settings);
        }

        // Round 2 #4: Raster-pixel fallback to DefaultPixels still applies saved PlotRotation (Landscape/UpsideDown).
        [Fact]
        public void PlotSettingsRead_RasterLayoutWithOutOfRangePixels_PreservesPlotRotation()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            DxfLayout layout = db
                .LayoutDictionary.Cast<DxfDBDictionaryEntry>()
                .Select(e => e.Value)
                .OfType<DxfLayout>()
                .First(l => !l.ModelType);
            layout.PlotConfigurationName = CadPlotSettings.PngDevice;
            layout.PlotPaperUnits = DxfPlotPaperUnit.Pixels;
            layout.PlotPaperMargins = new DxfExtents2d(new GeoPoint2(0, 0), new GeoPoint2(0, 0));
            layout.CanonicalMediaName = "User_(10.00_x_10.00_MM)";
            layout.PlotRotation = DxfPlotRotation.Degrees270;

            CadDocument doc = CadDocument.From(db, "raster-rot.dxf");
            CadSpace layoutSpace = doc.Spaces.First(s => !s.IsModel);

            CadPlotSettings settings = CadPlotSettings.Read(doc, layoutSpace);

            Assert.True(settings.Paper.IsPixels);
            Assert.False(settings.Landscape);
            Assert.True(settings.UpsideDown);
        }

        // Round 2 #5: A 1D line in SVG gets a viewBox padded by at least half the stroke width so nothing is clipped.
        [Fact]
        public void SvgWriter_1DLine_PadsViewBoxByHalfStrokeSoNothingIsCut()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0))
                {
                    LineWeight = DxfLineWeight.LineWeight200,
                }
            );
            CadDocument doc = CadDocument.From(db, "wide1d.dxf");
            CadVectorPicture pic = CadVectorPicture.Of(doc, doc.ModelSpace, null, DisplayBox.Empty);
            string svg = Encoding.UTF8.GetString(CadSvgWriter.Write(pic));

            XDocument xml = XDocument.Parse(svg);
            XNamespace ns = "http://www.w3.org/2000/svg";
            string[] vb = xml.Root.Attribute("viewBox").Value.Split(' ');
            double vbH = double.Parse(vb[3], CultureInfo.InvariantCulture);
            XElement poly = Assert.Single(xml.Root.Elements(ns + "polyline"));
            double sw = double.Parse(poly.Attribute("stroke-width").Value, CultureInfo.InvariantCulture);
            string[] firstPt = poly.Attribute("points").Value.Split(' ')[0].Split(',');
            double y = double.Parse(firstPt[1], CultureInfo.InvariantCulture);

            Assert.True(vbH >= sw - 1e-4, $"Expected viewBox height {vbH} >= stroke-width {sw}");
            Assert.True(y >= sw / 2.0 - 1e-4, $"Expected line y {y} >= half stroke {sw / 2.0}");
            Assert.True(y + sw / 2.0 <= vbH + 1e-4, $"Expected line bottom {y + sw / 2.0} <= viewBox height {vbH}");
        }
    }
}
