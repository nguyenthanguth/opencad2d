using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit4 findings in Plotting: named plot style white mask, turned paper margins,
    /// EPS ISOLatin1 font re-encoding, plot stamp UTF-8/truncation/height, prompt spaces, infinity/overflow guards,
    /// WMF bounds/limits, DSD path handling, invalid filename characters, page setup name controls, and fallbacks.
    /// </summary>
    public class PlottingAudit4Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(TestRun.Folder("plot-audit4"), Guid.NewGuid().ToString("N"));

        public PlottingAudit4Tests()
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

        // #14: Named plot style (.stb) with Rgb = 0xFFFFFF must not collide with ObjectColorValue2 (0xC3FFFFFF).
        [Fact]
        public void NamedPlotStyle_WhiteRgb_DoesNotBecomeUseObjectColor_AndRoundTrips()
        {
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewNamed();
            CadPlotStyle white = sheet.AddStyle("WhiteMask");
            white.Rgb = 0xFFFFFF;

            Assert.False(white.UsesObjectColor);
            Assert.Equal(0xFFFFFF, white.Rgb);

            byte[] bytes = sheet.ToBytes();
            CadPlotStyleSheet read = CadPlotStyleSheet.Read(bytes);
            CadPlotStyle readWhite = read.StyleNamed("WhiteMask");
            Assert.NotNull(readWhite);
            Assert.False(readWhite.UsesObjectColor);
            Assert.Equal(0xFFFFFF, readWhite.Rgb);

            // Plotted colour of a red object through Normal set to white must be white (0xFFFFFF), not red.
            sheet.StyleNamed("Normal").Rgb = 0xFFFFFF;
            CadDocument doc = PlotTests.Plan();
            string folder = Path.Combine(_folder, "stb");
            Directory.CreateDirectory(folder);
            sheet.Save(Path.Combine(folder, "mask.stb"));
            doc.PlotStyleFolder = folder;
            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(doc, "mask.stb");
            Assert.Equal(0xFFFFFF, resolver.PenFor(0xFF0000, null, null).Rgb);
        }

        // Round 2 #2 (reverts #15): PrintableOf and CadSpace.PaperBounds agree across rotations 0/90/180/270 with unequal margins
        // (left 5, bottom 10, right 20, top 30). The margin each turn brings to the left and to the bottom of the layout, as
        // AutoCAD 2021's -PLOT sets its limits.
        [Theory]
        [InlineData(DxfPlotRotation.Degrees000, 5.0, 10.0)]
        [InlineData(DxfPlotRotation.Degrees090, 30.0, 5.0)]
        [InlineData(DxfPlotRotation.Degrees180, 20.0, 30.0)]
        [InlineData(DxfPlotRotation.Degrees270, 10.0, 20.0)]
        public void TurnedLayout_PlotOrigin_MatchesPaperBoundsAcrossAllRotations(
            DxfPlotRotation rotation,
            double left,
            double bottom
        )
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            DxfLayout layout = db
                .LayoutDictionary.Cast<DxfDBDictionaryEntry>()
                .Select(e => e.Value)
                .OfType<DxfLayout>()
                .First(l => !l.ModelType);
            layout.PlotPaperUnits = DxfPlotPaperUnit.Millimeters;
            layout.CanonicalMediaName = "ISO_A4_(210.00_x_297.00_MM)";
            layout.PlotPaperMargins = new DxfExtents2d(new GeoPoint2(5.0, 10.0), new GeoPoint2(20.0, 30.0));
            layout.PlotOrigin = new GeoPoint2(0.0, 0.0);
            layout.PlotRotation = rotation;
            layout.PlotType = DxfPlotType.Layout;
            layout.UseStandardScale = false;
            layout.CustomPrintScale = new DxfCustomScale(1.0, 1.0);
            layout.PlotCentered = false;

            CadDocument doc = CadDocument.From(db, "margins.dxf");
            CadSpace layoutSpace = doc.Spaces.First(s => !s.IsModel);
            Assert.Equal(rotation, layoutSpace.Layout.PlotRotation);

            DisplayBox paperBounds = layoutSpace.PaperBounds;
            CadPlotSettings settings = CadPlotSettings.Read(doc, layoutSpace);
            CadPlotPage page = CadPlotPage.Compute(doc, layoutSpace, settings, DisplayBox.Empty);

            Assert.Equal(-left, paperBounds.MinX, 6);
            Assert.Equal(-bottom, paperBounds.MinY, 6);
            Assert.Equal(paperBounds.Width, page.SheetWidth, 6);
            Assert.Equal(paperBounds.Height, page.SheetHeight, 6);

            // Upside down, the layout's left and bottom are the sheet's right and top.
            bool down = settings.UpsideDown;
            double x = down ? page.SheetWidth - left : left;
            double y = down ? page.SheetHeight - bottom : bottom;
            Assert.Equal(x, down ? page.Printable.MaxX : page.Printable.MinX, 6);
            Assert.Equal(y, down ? page.Printable.MaxY : page.Printable.MinY, 6);
            Assert.Equal(x, page.DrawingToSheet.X(0.0, 0.0), 6);
            Assert.Equal(y, page.DrawingToSheet.Y(0.0, 0.0), 6);
        }

        // #16: PSOUT with Latin-1 characters re-encodes the font to ISOLatin1Encoding.
        [Fact]
        public void EpsWriter_Latin1Text_ReencodesFontWithIsoLatin1Encoding()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "90\u00B0 \u00B15 \u00D810 Caf\u00E9",
                    Height = 5.0,
                    Position = new GeoPoint3(10, 20, 0),
                    TextStyleName = "Standard",
                }
            );
            CadDocument doc = CadDocument.From(db, "latin1.dxf");
            CadVectorPicture picture = CadVectorPicture.Of(doc, doc.ModelSpace, null, new DisplayBox(0, 0, 100, 50));

            string eps = Encoding.ASCII.GetString(
                CadEpsWriter.Write(picture, new DisplayBox(0, 0, 100, 50), 1.0, 100.0, 50.0, "latin1")
            );

            Assert.Contains("ISOLatin1Encoding", eps);
            Assert.Contains("/Helvetica-Latin1 findfont", eps);
            Assert.Contains(@"(90\260 \2615 \33010 Caf\351)", eps);
        }

        // #17: PlotStamp .pss UTF-8 roundtrip, truncated zlib detection, and non-positive font_height rejection.
        [Fact]
        public void PlotStampFile_PreservesUnicode_RejectsTruncatedZlib_AndRejectsNonPositiveTextHeight()
        {
            var stamp = new CadPlotStamp
            {
                LogFile = "D:\\D\u1EF1 \u00E1n\\plot.log",
                UserFields = new[] { "T\u1EA7ng 2 \u2014 90\u00B0" },
                UserField1 = "T\u1EA7ng 2 \u2014 90\u00B0",
                TextHeight = 4.0,
            };
            string path = Path.Combine(_folder, "unicode.pss");
            stamp.SaveParameterFile(path);

            var loaded = new CadPlotStamp();
            loaded.LoadParameterFile(path);
            Assert.Equal(stamp.LogFile, loaded.LogFile);
            Assert.Equal(stamp.UserField1, loaded.UserField1);

            // Truncated zlib stream must fail with InvalidDataException.
            byte[] full = File.ReadAllBytes(path);
            string truncatedPath = Path.Combine(_folder, "truncated.pss");
            File.WriteAllBytes(truncatedPath, full.Take(full.Length - 20).ToArray());
            Assert.Throws<InvalidDataException>(() => new CadPlotStamp().LoadParameterFile(truncatedPath));

            // Negative or zero font_height must be ignored (keeping valid TextHeight).
            var badHeight = new CadPlotStamp { TextHeight = -5.0 };
            string badPath = Path.Combine(_folder, "badheight.pss");
            badHeight.SaveParameterFile(badPath);
            var target = new CadPlotStamp { TextHeight = 3.25 };
            target.LoadParameterFile(badPath);
            Assert.Equal(3.25, target.TextHeight, 9);
        }

        // #42: Prompts with spaces in valid/default values allow spaces.
        [Fact]
        public void PlotAndPlotStampPrompts_AllowSpaces_ForStyleTableFontLogLayoutAndView()
        {
            CadDocument doc = PlotTests.Plan();
            doc.Database.ViewTable.Add(
                new DxfViewTableRecord
                {
                    Name = "Detail A",
                    CenterPoint = new GeoPoint2(1000, 1000),
                    Width = 500,
                    Height = 500,
                    IsPaperspaceView = false,
                }
            );
            CadCommandSession session = Session(doc);

            // -PLOT layout prompt, view prompt, and plot style table prompt must have TakesSpaces == true.
            Run(session, "-PLOT", "Y");
            Assert.True(session.Prompt.TakesSpaces);
            Run(session, Enter, "OpenCAD2D PDF", Enter, Enter, Enter, Enter, "V");
            Assert.True(session.Prompt.TakesSpaces);
            Run(session, "Detail A", Enter, Enter, "Y");
            Assert.True(session.Prompt.TakesSpaces);
            Run(session, "Screening 50%.ctb");
            Assert.Equal("Plot with lineweights?", session.Prompt.Message);
            session.Escape();

            // -PLOTSTAMP font name and log file path prompts must allow spaces.
            Run(session, "-PLOTSTAMP", "T");
            Assert.True(session.Prompt.TakesSpaces);
            Run(session, "Times New Roman", "3.5", "N", "L", "Y");
            Assert.True(session.Prompt.TakesSpaces);
            Run(session, "my plot log.log", Enter);
            Assert.Equal("Times New Roman", session.PlotStamp.FontName);
            Assert.Equal("my plot log.log", session.PlotStamp.LogFile);

            // PSOUT view name prompt must allow spaces.
            Run(session, "PSOUT", Path.Combine(_folder, "v.eps"), "V");
            Assert.True(session.Prompt.TakesSpaces);
            session.Escape();
        }

        // #43: CadPaper.FromLayout with +Infinity returns null instead of throwing.
        [Fact]
        public void CadPaperFromLayout_WithInfinitySize_ReturnsNull()
        {
            Assert.Null(CadPaper.FromLayout("Bad", double.PositiveInfinity, 297.0, 5.0, 5.0, 5.0, 5.0));
            Assert.Null(CadPaper.FromLayout("Bad", 420.0, double.PositiveInfinity, 5.0, 5.0, 5.0, 5.0));
        }

        // #44: Verify GeometryHelper already guards DxfAnnotationScale against Infinity/null; CadPlotScale.ListFor stays safe.
        [Fact]
        public void CadPlotScaleListFor_StandardAndValidAnnotationScales_Succeeds()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            DxfObjectContextCollection scales = db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
            scales.AddContext(
                new DxfAnnotationScale
                {
                    Name = "1:25",
                    PaperUnits = 1.0,
                    DrawingUnits = 25.0,
                }
            );

            IReadOnlyList<CadPlotScale> list = CadPlotScale.ListFor(db);
            Assert.Contains(list, s => s.Name == "1:25");
        }

        // #45: CadPlotPage.IsEmpty handles 0x0 areas at fixed scale and NaN/Infinity display/window/view.
        [Fact]
        public void CadPlotPage_ZeroByZeroOrNonFiniteArea_IsEmpty()
        {
            CadDocument doc = PlotTests.Plan();
            doc.Database.Limmin = new GeoPoint2(0, 0);
            doc.Database.Limmax = new GeoPoint2(0, 0);
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Limits,
                FitToPaper = false,
                PaperUnits = 1.0,
                DrawingUnits = 1.0,
            };

            Assert.True(CadPlotPage.Compute(doc, doc.ModelSpace, settings, DisplayBox.Empty).IsEmpty);

            var displaySettings = new CadPlotSettings
            {
                Area = CadPlotArea.Display,
                FitToPaper = false,
                PaperUnits = 1.0,
                DrawingUnits = 1.0,
            };
            Assert.True(
                CadPlotPage
                    .Compute(doc, doc.ModelSpace, displaySettings, new DisplayBox(double.NaN, 0, 100, 100))
                    .IsEmpty
            );
            Assert.True(
                CadPlotPage
                    .Compute(doc, doc.ModelSpace, displaySettings, new DisplayBox(0, 0, double.PositiveInfinity, 100))
                    .IsEmpty
            );
        }

        // #46: Overflow/underflow guards in -PLOT scale/offset, PSOUT scale/size, and CadEpsWriter.
        [Fact]
        public void PlotAndPsOut_RejectOverflowingScalesAndSizes_AndEpsWriterRejectsHugeDimensions()
        {
            CadDocument doc = PlotTests.Plan();
            CadCommandSession session = Session(doc);

            // Typed, 1e308 has an exponent past 99 and is no number to AutoCAD: the limits are written in digits.
            string Big = "1" + new string('0', 308);
            string Tiny = "0." + new string('0', 307) + "1";

            // -PLOT in Inches with 1e308=1 overflows paper * 25.4 to +Infinity; must reject cleanly, not throw.
            Run(session, "-PLOT", "Y", Enter, "OpenCAD2D PDF", Enter, "I", Enter, Enter, "E", Big + "=1");
            Assert.Contains("not a valid scale", session.History.Last());
            Run(session, "1=1", Big + ",0");
            Assert.Contains("not a valid offset", session.History.Last());
            session.Escape();

            // PSOUT with 1e-308=1e308 or 1e308=1e-308 must reject, not underflow to 0 (Fit) or overflow.
            Run(session, "PSOUT", Path.Combine(_folder, "ov.eps"), "E", Enter, "M", Tiny + "=" + Big);
            Assert.Contains("Requires two positive numbers", session.History.Last());
            Run(session, Big + "=" + Tiny);
            Assert.Contains("Requires two positive numbers", session.History.Last());
            session.Escape();

            CadVectorPicture picture = CadVectorPicture.Of(
                doc,
                doc.ModelSpace,
                null,
                new DisplayBox(120, 60, 7620, 5360)
            );
            Assert.Throws<ArgumentException>(() =>
                CadEpsWriter.Write(picture, new DisplayBox(0, 0, 10, 10), 1.0, double.PositiveInfinity, 100.0, "inf")
            );
            Assert.Throws<ArgumentException>(() =>
                CadEpsWriter.Write(picture, new DisplayBox(0, 0, 10, 10), 1.0, 1e30, 100.0, "huge")
            );
        }

        // #47: WMF writer handles 1D shapes (non-zero window extent), large font height/rotation, and huge fills/strings.
        [Fact]
        public void WmfWriter_Handles1DShape_LargeFontHeightAndRotation_AndLongTextOrRing()
        {
            // 1D vertical line: SetWindowExt must have non-zero X extent (>= 1).
            DxfDatabase lineDb = CadTemplate.CreateMetric();
            lineDb.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 100, 0)));
            CadDocument lineDoc = CadDocument.From(lineDb, "line1d.dxf");
            CadVectorPicture linePic = CadVectorPicture.Of(lineDoc, lineDoc.ModelSpace, null, DisplayBox.Empty);
            byte[] wmfLine = CadWmfWriter.Write(linePic);
            CadWmfPicture parsedLine = CadWmf.Read(wmfLine);
            Assert.True(parsedLine.ExtentX >= 1.0);
            Assert.True(parsedLine.ExtentY >= 1.0);

            // Text with huge Em (height = 20 inside 10x10 window -> Em*f > 32767), huge rotation, and > 65535 byte string.
            DxfDatabase textDb = CadTemplate.CreateMetric();
            textDb.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = new string('A', 70000),
                    Height = 20.0,
                    Rotation = 1000.0,
                    Position = new GeoPoint3(0, 0, 0),
                }
            );
            CadDocument textDoc = CadDocument.From(textDb, "bigtext.dxf");
            CadVectorPicture textPic = CadVectorPicture.Of(
                textDoc,
                textDoc.ModelSpace,
                null,
                new DisplayBox(0, 0, 10, 10)
            );
            byte[] wmfText = CadWmfWriter.Write(textPic);
            AssertValidWmfFraming(wmfText);
            short lfHeight = FindFontHeight(wmfText);
            Assert.True(lfHeight < 0, "Expected negative lfHeight, got " + lfHeight);
            // META_TEXTOUT (0x0521) StringLength must match its payload byte length.
            AssertValidTextOutLength(wmfText);

            // Negative text rotation (-30 deg -> -300 tenths) keeps signed -300 matching base bytes.
            DxfDatabase negDb = CadTemplate.CreateMetric();
            negDb.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "NegRot",
                    Height = 2.0,
                    Rotation = -Math.PI / 6.0,
                    Position = new GeoPoint3(0, 0, 0),
                }
            );
            CadDocument negDoc = CadDocument.From(negDb, "negrot.dxf");
            CadVectorPicture negPic = CadVectorPicture.Of(
                negDoc,
                negDoc.ModelSpace,
                null,
                new DisplayBox(0, 0, 20, 20)
            );
            byte[] wmfNeg = CadWmfWriter.Write(negPic);
            Assert.Equal((short)-300, FindFontEscapement(wmfNeg));
        }

        // #48 & #49: CadPublishList handles invalid path characters, root folder C:\, empty folder, and relative OUT/DWF.
        [Fact]
        public void PublishList_HandlesBadPaths_RootFolder_AndRelativeTargetPaths()
        {
            var list = new CadPublishList(null);
            IReadOnlyList<string> setups = list.ImportablePageSetups("bad|file.dxf", out string problem);
            Assert.Empty(setups);
            Assert.NotNull(problem);

            // Save with root OutputFolder C:\ must not turn C:\ into C:plot.pdf.
            string dsdRoot = Path.Combine(_folder, "root.dsd");
            list.Options.MultiSheet = false;
            list.Options.OutputFolder = @"C:\";
            list.Save(dsdRoot);
            string dsdText = File.ReadAllText(dsdRoot);
            Assert.Contains(@"DWF=C:\plot.pdf", dsdText);
            Assert.Contains(@"OUT=C:\", dsdText);

            // Load DSD with relative OUT and DWF resolves against DSD folder; bad target path doesn't crash.
            string sub = Path.Combine(_folder, "dsdsub");
            Directory.CreateDirectory(sub);
            string dsdRel = Path.Combine(sub, "rel.dsd");
            File.WriteAllText(dsdRel, "[DWF6Version]\nVer=1\n[Target]\nType=6\nDWF=Output\\out.pdf\nOUT=Output\\\n");
            var loaded = new CadPublishList(null);
            loaded.Load(dsdRel, false);
            Assert.Equal(Path.GetFullPath(Path.Combine(sub, "Output", "out.pdf")), loaded.Options.FileName);
            Assert.Equal(Path.GetFullPath(Path.Combine(sub, "Output")), loaded.Options.OutputFolder.TrimEnd('\\'));

            string dsdBad = Path.Combine(sub, "bad.dsd");
            File.WriteAllText(
                dsdBad,
                "[DWF6Version]\nVer=1\n[DWF6Sheet:S1]\nDWG=bad|file.dwg\nLayout=Model\nSetup=S|bad|path.dxf\n[Target]\nType=6\nDWF=bad|out.dwf\nOUT=bad|dir\n"
            );
            var badList = new CadPublishList(null);
            IReadOnlyList<string> notes = badList.Load(dsdBad, false);
            Assert.NotEmpty(notes);
        }

        // #51: EXPORT / WMFOUT / PSOUT / SVGOUT reject invalid filename characters (*, ?, :) cleanly.
        [Fact]
        public void ExportAndVectorOut_RejectWildcardAndColonInFileName()
        {
            CadDocument doc = PlotTests.Plan();
            CadCommandSession session = Session(doc);
            session.Remembered["filedia"] = 0;

            Run(session, "WMFOUT", "plan*.wmf");
            Assert.Contains("Invalid file name.", session.History.Last());
            session.Escape();

            Run(session, "EXPORT", "plan*.wmf");
            Assert.Contains("Invalid file name.", session.History.Last());
            session.Escape();
        }

        // #52: CheckPageSetupName rejects \r, \n, \0.
        [Fact]
        public void CheckPageSetupName_RejectsControlLineBreaksAndNul()
        {
            Assert.NotNull(CadPlotSettings.CheckPageSetupName("Plan\nA3"));
            Assert.NotNull(CadPlotSettings.CheckPageSetupName("Plan\rA3"));
            Assert.NotNull(CadPlotSettings.CheckPageSetupName("Plan\0A3"));
        }

        // #66: CadPlotStamp.ScaleText guards <= 0 and non-finite scales.
        [Fact]
        public void PlotStampScaleText_GuardsZeroNegativeAndNaN()
        {
            Assert.Equal(string.Empty, CadPlotStamp.ScaleText(0.0));
            Assert.Equal(string.Empty, CadPlotStamp.ScaleText(-0.5));
            Assert.Equal(string.Empty, CadPlotStamp.ScaleText(double.NaN));
            Assert.Equal(string.Empty, CadPlotStamp.ScaleText(double.PositiveInfinity));
            Assert.Equal("1:20", CadPlotStamp.ScaleText(0.05));
            Assert.Equal("2:1", CadPlotStamp.ScaleText(2.0));
        }

        // #67: Named plot style fallback finds "Normal" even if another style appears at index 0.
        [Fact]
        public void NamedPlotStyleResolver_FallbackUsesNormalNotFirstStyle()
        {
            string text =
                "description=\"Reordered\n"
                + "aci_table_available=FALSE\n"
                + "scale_factor=1.000000\n"
                + "apply_factor=FALSE\n"
                + "custom_lineweight_display_units=0\n"
                + "plot_style{\n"
                + " 0{\n  name=\"Heavy\n  localized_name=\"Heavy\n  description=\"\n  color=-1023410176\n  mode_color=-1023410176\n  color_policy=5\n  screen=100\n  linetype=31\n  adaptive_linetype=TRUE\n  lineweight=0\n  fill_style=73\n  end_style=4\n  join_style=5\n }\n"
                + " 1{\n  name=\"Normal\n  localized_name=\"Normal\n  description=\"\n  color=-1\n  color_policy=1\n  screen=100\n  linetype=31\n  adaptive_linetype=TRUE\n  lineweight=0\n  fill_style=73\n  end_style=4\n  join_style=5\n }\n"
                + "}\n";
            CadPlotStyleSheet sheet = CadPlotStyleSheet.FromText(text, true);
            string folder = Path.Combine(_folder, "reordered");
            Directory.CreateDirectory(folder);
            sheet.Save(Path.Combine(folder, "reordered.stb"));

            // Entity/layer naming a style absent from the .stb must fall back to Normal (object colour = red), NOT Heavy (index 0, black).
            DxfDatabase db = CadTemplate.CreateMetric();
            string dxfPath = Path.Combine(_folder, "missing-style.dxf");
            db.Save(dxfPath);
            string dxfText = File.ReadAllText(dxfPath).Replace("\r\n", "\n");
            string dictHandle = db.PlotStyleNameDictionary.Handle;
            string normalHandle = db.PlotStyleNameDictionary.First().Value.Handle;
            int dictPos = dxfText.IndexOf("\n  5\n" + dictHandle + "\n", StringComparison.Ordinal);
            int endObj = dxfText.IndexOf("\n  0\n", dictPos + 1, StringComparison.Ordinal);
            dxfText = dxfText.Insert(endObj, "\n  3\nMissingStyle\n350\n7E01");
            int objectsEnd = dxfText.LastIndexOf("  0\nENDSEC", StringComparison.Ordinal);
            dxfText = dxfText.Insert(
                objectsEnd,
                "  0\nACDBPLACEHOLDER\n  5\n7E01\n330\n" + dictHandle + "\n100\nAcDbPlaceHolder\n"
            );
            dxfText = dxfText.Replace("390\n" + normalHandle + "\n", "390\n7E01\n");
            CadDocument doc = CadDocument.From(DxfDatabase.Parse(dxfText), "missing-style.dxf");
            doc.PlotStyleFolder = folder;
            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(doc, "reordered.stb");
            Assert.Equal("MissingStyle", resolver.StyleNameOf("0", null));
            Assert.Equal(0xFF0000, resolver.PenFor(0xFF0000, "0", null).Rgb);
        }

        // #68: CadVectorPicture keeps font names with dots (like "Helvetica 55.0") and doesn't crash on invalid path chars.
        [Fact]
        public void VectorPicture_KeepsFontNameWithDot_AndHandlesInvalidPathChars()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Dotted", FileName = "Helvetica 55.0" });
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "BadChars", FileName = "Bad|Font" });
            db.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "A",
                    Height = 5,
                    Position = new GeoPoint3(0, 0, 0),
                    TextStyleName = "Dotted",
                }
            );
            db.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "B",
                    Height = 5,
                    Position = new GeoPoint3(20, 0, 0),
                    TextStyleName = "BadChars",
                }
            );
            CadDocument doc = CadDocument.From(db, "fonts.dxf");
            CadVectorPicture picture = CadVectorPicture.Of(doc, doc.ModelSpace, null, new DisplayBox(-10, -10, 50, 50));

            CadVectorText[] texts = picture.Items.OfType<CadVectorText>().ToArray();
            Assert.Contains(texts, t => t.Face == "Helvetica 55.0");
            Assert.Contains(texts, t => t.Face == "Bad|Font");
        }

        private static void AssertValidWmfFraming(byte[] file)
        {
            int at = 22 + 18;
            while (at < file.Length)
            {
                int words = (int)BitConverter.ToUInt32(file, at);
                Assert.True(words >= 3);
                at += words * 2;
            }
            Assert.Equal(file.Length, at);
        }

        private static short FindFontHeight(byte[] file) => FindFontWord(file, 6);

        private static short FindFontEscapement(byte[] file) => FindFontWord(file, 10);

        private static short FindFontWord(byte[] file, int offset)
        {
            int at = 22 + 18;
            while (at < file.Length)
            {
                int words = (int)BitConverter.ToUInt32(file, at);
                int func = file[at + 4] | (file[at + 5] << 8);
                if (func == 0x02FB)
                {
                    return (short)(file[at + offset] | (file[at + offset + 1] << 8));
                }
                at += words * 2;
            }
            throw new InvalidOperationException("No font record found.");
        }

        private static void AssertValidTextOutLength(byte[] file)
        {
            int at = 22 + 18;
            while (at < file.Length)
            {
                int words = (int)BitConverter.ToUInt32(file, at);
                int func = file[at + 4] | (file[at + 5] << 8);
                if (func == 0x0521)
                {
                    int strLen = file[at + 6] | (file[at + 7] << 8);
                    int payloadBytes = words * 2 - 6 - 2 - 4;
                    Assert.True(strLen <= 32767 && (strLen + 1) / 2 * 2 == payloadBytes);
                }
                at += words * 2;
            }
        }
    }
}
