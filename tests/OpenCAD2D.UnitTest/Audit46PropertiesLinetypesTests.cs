using System;
using System.IO;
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
    /// AutoCAD 2021 parity tests for audit46 package l46b (rows 1, 3, 6, 9, 10, 12, 17, 18, 19, 21, 24):
    /// SETBYLAYERMODE bit mapping, CHPROP/CHANGE selected-object defaults and &lt;varies&gt;, MSLTSCALE model-space
    /// display scaling, LWUNITS = 0 inches across lineweight/layer/CHPROP, -LINETYPE Load reload and Set auto-load,
    /// -SETBYLAYER and SETBYLAYER details, LTSCALE re-prompting, Truecolor RGB validation, MATCHPROP details,
    /// -LINETYPE ?/Create/Load wording, and PSLTSCALE/MSLTSCALE AutoLISP setvar coercion.
    /// </summary>
    public class Audit46PropertiesLinetypesTests
    {
        private static void InTempFolder(Action<string> body)
        {
            string folder = Path.Combine(
                Path.GetTempPath(),
                "opencad2d-l46b-" + Guid.NewGuid().ToString("N").Substring(0, 8)
            );
            Directory.CreateDirectory(folder);

            try
            {
                body(folder);
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static CadDocument DrawingWithDashedAndLayers(out string e1Handle, out string e2Handle)
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L1" });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L2" });
            CadLinetypes.Load(
                document,
                CadLinetypeFile.BuiltIn.Where(l => l.Name == "DASHED" || l.Name == "CENTER"),
                CadLinetypeFile.BuiltInName
            );

            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0))
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                Layer = "L1",
                Linetype = "DASHED",
                LinetypeScale = 2.5,
                LineWeight = DxfLineWeight.LineWeight035,
                Thickness = 5.0,
                Transparency = new DxfTransparency(102), // 60%
            };
            var l2 = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0))
            {
                Color = DxfColor.FromRgb(11, 22, 33),
                Layer = "L2",
                Linetype = "ByBlock",
                LinetypeScale = 3.0,
                LineWeight = DxfLineWeight.ByLineWeightDefault,
                Thickness = 7.0,
                Transparency = new DxfTransparency(255), // 0%
            };

            document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, l1);
                s.Append(document.ModelSpace, l2);
            });
            e1Handle = l1.Handle;
            e2Handle = l2.Handle;
            return document;
        }

        // Row 1: AutoCAD 2021 (09b-sbl-settings.utf8.txt:154, 09c-sbl-bits.utf8.txt:59-73, 142-162):
        // bit 32 = ByBlock, bit 64 = Include blocks, bit 128 = Transparency.
        [Fact]
        public void Row01_SetByLayerMode_MapsBits32ByBlock64IncludeBlocks128Transparency()
        {
            CadDocument document = DrawingWithDashedAndLayers(out string e1, out _);
            CadCommandSession session = Session(document);

            // Bit 128 alone -> Current active settings: Transparency; ByBlock=No, Include blocks=No -> No/Yes => 192.
            Run(session, "SETBYLAYERMODE", "128");
            Run(session, "SETBYLAYER");
            Assert.Equal("Current active settings: Transparency", session.History.Last());
            Run(session, new[] { e1 }, Enter);
            Assert.Equal("Change ByBlock to ByLayer? [Yes/No] <No>:", session.PromptText);
            Run(session, "No");
            Assert.Equal("Include blocks? [Yes/No] <No>:", session.PromptText);
            Run(session, "Yes");

            DxfLine line = Entity<DxfLine>(document, e1);
            Assert.False(line.Transparency.IsByAlpha);
            Assert.Equal(1, line.Color.ColorIndex);
            Assert.Equal("192", session.Registry.FindVariable("SETBYLAYERMODE").GetValue(session));

            // 255 -> toggle Color off, answer No/No => 255 - 1 - 32 - 64 = 158.
            Run(session, "SETBYLAYERMODE", "255");
            Run(session, "SETBYLAYER", "S", "Color", Enter, new[] { e1 }, Enter, "No", "No");
            Assert.Equal("158", session.Registry.FindVariable("SETBYLAYERMODE").GetValue(session));
        }

        // Row 3: AutoCAD 2021 (06-chprop:172-204, 06b-change:288-323, measure.utf8.txt:70-382):
        // CHPROP and CHANGE -> Properties offer selected entity values or <varies>, and Enter preserves values.
        [Fact]
        public void Row03_ChPropAndChange_OfferSelectedValuesOrVaries_AndEnterPreserves()
        {
            CadDocument document = DrawingWithDashedAndLayers(out string e1, out string e2);
            CadCommandSession session = Session(document);

            // Drawing defaults are BYLAYER / 0 / ByLayer / 1.0 / ByLayer / 0 / ByLayer.
            // Single entity e1 must suggest e1's values, not drawing variables, and Enter must keep them.
            Run(session, "CHPROP", new[] { e1 }, Enter);
            Run(session, "Color");
            Assert.Equal("New color [Truecolor/COlorbook] <1 (red)>:", session.PromptText);
            Run(session, Enter, "LAyer");
            Assert.Equal("Enter new layer name <L1>:", session.PromptText);
            Run(session, Enter, "LType");
            Assert.Equal("Enter new linetype name <DASHED>:", session.PromptText);
            Run(session, Enter, "ltScale");
            Assert.Equal("Specify new linetype scale <2.5000>:", session.PromptText);
            Run(session, Enter, "LWeight");
            Assert.Equal("Enter new lineweight <0.35 mm>:", session.PromptText);
            Run(session, Enter, "Thickness");
            Assert.Equal("Specify new thickness <5.0000>:", session.PromptText);
            Run(session, Enter, "TRansparency");
            Assert.Equal("Specify transparency value <60>:", session.PromptText);
            Run(session, Enter, Enter);

            DxfLine after1 = Entity<DxfLine>(document, e1);
            Assert.Equal(1, after1.Color.ColorIndex);
            Assert.Equal("L1", after1.Layer);
            Assert.Equal("DASHED", after1.Linetype);
            Assert.Equal(2.5, after1.LinetypeScale);
            Assert.Equal(DxfLineWeight.LineWeight035, after1.LineWeight);
            Assert.Equal(5.0, after1.Thickness);
            Assert.Equal(102, after1.Transparency.Alpha);

            // Single entity e2 with Truecolor, ByBlock, Default, 0% transparency.
            Run(session, "CHPROP", new[] { e2 }, Enter, "Color");
            Assert.Equal("New color [Truecolor/COlorbook] <11,22,33>:", session.PromptText);
            Run(session, Enter, "LType");
            Assert.Equal("Enter new linetype name <ByBlock>:", session.PromptText);
            Run(session, Enter, "LWeight");
            Assert.Equal("Enter new lineweight <Default>:", session.PromptText);
            Run(session, Enter, "TRansparency");
            Assert.Equal("Specify transparency value <0>:", session.PromptText);
            Run(session, Enter, Enter);

            // Mixed selection e1 + e2 must show <varies> and Enter must preserve both.
            Run(session, "CHPROP", new[] { e1, e2 }, Enter, "Color");
            Assert.Equal("New color [Truecolor/COlorbook] <varies>:", session.PromptText);
            Run(session, Enter, "LAyer");
            Assert.Equal("Enter new layer name <varies>:", session.PromptText);
            Run(session, Enter, "LType");
            Assert.Equal("Enter new linetype name <varies>:", session.PromptText);
            Run(session, Enter, "ltScale");
            Assert.Equal("Specify new linetype scale <varies>:", session.PromptText);
            Run(session, Enter, "LWeight");
            Assert.Equal("Enter new lineweight <varies>:", session.PromptText);
            Run(session, Enter, "Thickness");
            Assert.Equal("Specify new thickness <varies>:", session.PromptText);
            Run(session, Enter, "TRansparency");
            Assert.Equal("Specify transparency value <varies>:", session.PromptText);
            Run(session, Enter, Enter);

            Assert.Equal(1, Entity<DxfLine>(document, e1).Color.ColorIndex);
            Assert.True(Entity<DxfLine>(document, e2).Color.IsByColor);
            Assert.Equal("L1", Entity<DxfLine>(document, e1).Layer);
            Assert.Equal("L2", Entity<DxfLine>(document, e2).Layer);
            Assert.Equal("DASHED", Entity<DxfLine>(document, e1).Linetype);
            Assert.Equal("ByBlock", Entity<DxfLine>(document, e2).Linetype);
            Assert.Equal(2.5, Entity<DxfLine>(document, e1).LinetypeScale);
            Assert.Equal(3.0, Entity<DxfLine>(document, e2).LinetypeScale);
            Assert.Equal(DxfLineWeight.LineWeight035, Entity<DxfLine>(document, e1).LineWeight);
            Assert.Equal(DxfLineWeight.ByLineWeightDefault, Entity<DxfLine>(document, e2).LineWeight);
            Assert.Equal(5.0, Entity<DxfLine>(document, e1).Thickness);
            Assert.Equal(7.0, Entity<DxfLine>(document, e2).Thickness);

            // CHANGE -> Properties -> Elev on two lines at Z=5 and Z=12 shows <varies> and preserves both.
            var ez1 = new DxfLine(new GeoPoint3(0, 20, 5), new GeoPoint3(10, 20, 5));
            var ez2 = new DxfLine(new GeoPoint3(0, 30, 12), new GeoPoint3(10, 30, 12));
            document.ApplyEdit("draw-z", null, s =>
            {
                s.Append(document.ModelSpace, ez1);
                s.Append(document.ModelSpace, ez2);
            });
            Run(session, "CHANGE", new[] { ez1.Handle, ez2.Handle }, Enter, "Properties", "Elev");
            Assert.Equal("Specify new elevation <varies>:", session.PromptText);
            Run(session, Enter, Enter);
            Assert.Equal(5.0, Entity<DxfLine>(document, ez1.Handle).StartPoint.Z);
            Assert.Equal(12.0, Entity<DxfLine>(document, ez2.Handle).StartPoint.Z);
        }

        // Row 6: MSLTSCALE = 1 scales Model Space dashes by 1 / CANNOSCALEVALUE, triggers redraw on change,
        // and does not scale Paper Space entities.
        [Fact]
        public void Row06_MsLtScale_ScalesModelSpaceDashesByCannoscale_AndRedrawsOnChange()
        {
            CadDocument document = Blank();
            CadLinetypes.Load(
                document,
                CadLinetypeFile.BuiltIn.Where(l => l.Name == "DASHED"),
                CadLinetypeFile.BuiltInName
            );
            CadAnnotationScale.EnsureList(document.Database);
            CadCommandSession session = Session(document);

            // Long enough for a pattern of 1905 (1:100): AutoCAD draws a line shorter than one pattern continuous.
            var modelLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5000, 0, 0)) { Linetype = "DASHED" };
            CadSpace paper = document.Spaces.First(s => !s.IsModel);
            var paperLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Linetype = "DASHED" };
            document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, modelLine);
                s.Append(paper, paperLine);
            });

            Run(session, "CANNOSCALE", "1:50");
            Run(session, "MSLTSCALE", "1");
            DisplayList2 modelAt50 = document.GetDisplay(document.ModelSpace);
            DisplayItem2 drawnModel = Assert.Single(modelAt50.Items, i => i.Handle == modelLine.Handle);
            Assert.Equal(12.7 * 50.0, drawnModel.Style.Dashes[0], 6);
            Assert.Equal(6.35 * 50.0, drawnModel.Style.Dashes[1], 6);
            Assert.Equal(50.0, modelAt50.ModelSpaceLinetypeScale, 6);

            // Paper space line is unaffected by MSLTSCALE.
            DisplayItem2 drawnPaper = Assert.Single(document.GetDisplay(paper).Items, i =>
                i.Handle == paperLine.Handle
            );
            Assert.Equal(12.7, drawnPaper.Style.Dashes[0], 6);
            Assert.Equal(6.35, drawnPaper.Style.Dashes[1], 6);

            // Turning MSLTSCALE off must immediately redraw model space back to 1.0x.
            Run(session, "MSLTSCALE", "0");
            DisplayList2 modelOff = document.GetDisplay(document.ModelSpace);
            DisplayItem2 drawnOff = Assert.Single(modelOff.Items, i => i.Handle == modelLine.Handle);
            Assert.Equal(12.7, drawnOff.Style.Dashes[0], 6);
            Assert.Equal(6.35, drawnOff.Style.Dashes[1], 6);
            Assert.Equal(1.0, modelOff.ModelSpaceLinetypeScale, 6);

            // Turning MSLTSCALE back on and changing CANNOSCALE to 1:100 must redraw to 100x.
            Run(session, "MSLTSCALE", "1");
            Run(session, "CANNOSCALE", "1:100");
            DisplayItem2 drawn100 = Assert.Single(document.GetDisplay(document.ModelSpace).Items, i =>
                i.Handle == modelLine.Handle
            );
            Assert.Equal(12.7 * 100.0, drawn100.Style.Dashes[0], 6);
            Assert.Equal(6.35 * 100.0, drawn100.Style.Dashes[1], 6);
        }

        // Row 9: AutoCAD 2021 (05-color-lw-tr-vars:332-343, 07-edge-cases:68-115, 09-sbl:95-115, measure.utf8.txt:389-458):
        // LWUNITS = 0 (inches) on -LWEIGHT, -LAYER LWeight, -LAYER ?, and CHPROP/CHANGE LWeight.
        [Fact]
        public void Row09_LwUnitsZero_UsesInchesAcrossLineweightLayerAndChProp()
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "L_LW" });
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, line));
            CadCommandSession session = Session(document);

            Run(session, "LWUNITS", "0");

            // -LWEIGHT ? lists all 5 exact AutoCAD 2021 inch lines (07-edge-cases.utf8.txt:75-79) and
            // 0.010 -> 25 (0.25 mm), 0.012 -> 30 (0.30 mm), 0.011 rounds to 0.012".
            Run(session, "-LWEIGHT", "?");
            Assert.Contains("ByLayer ByBlock  Default", session.History);
            Assert.Contains(" 0.000\"  0.002\"   0.004\"     0.005\"  0.006\"   0.007\"", session.History);
            Assert.Contains(" 0.008\"  0.010\"   0.012\"     0.014\"  0.016\"   0.020\"", session.History);
            Assert.Contains(" 0.021\"  0.024\"   0.028\"     0.031\"  0.035\"   0.039\"", session.History);
            Assert.Contains(" 0.042\"  0.047\"   0.055\"     0.062\"  0.079\"   0.083\"", session.History);
            Run(session, "0.010");
            Assert.Equal(DxfLineWeight.LineWeight025, document.Database.Celweight);

            Run(session, "-LWEIGHT");
            Assert.Contains("Current lineweight:  0.010\"", session.History);
            Run(session, "0.011");
            Assert.Equal(DxfLineWeight.LineWeight030, document.Database.Celweight);
            Assert.Contains("Lineweight rounded to nearest valid value of  0.012\"", session.History);

            // -LAYER LWeight prompts in inches and -LAYER ? displays in inches.
            Run(session, "-LAYER", "LWeight");
            Assert.Equal("Enter lineweight (0.0\" - 0.08\"):", session.PromptText);
            Run(session, "0.012");
            Assert.Equal("Enter name list of layers(s) for lineweight 0.01\" <0>:", session.PromptText);
            Run(session, "L_LW", "?", "L_LW", Enter);
            Assert.Equal(DxfLineWeight.LineWeight030, document.Database.LayerTable["L_LW"].LineWeight);
            Assert.Contains(session.History, h => h.Contains("\"L_LW\"") && h.Contains("0.012 \"."));

            // CHPROP LWeight parses inches and displays default in inches.
            Run(session, "CHPROP", new[] { line.Handle }, Enter, "LWeight", "0.012", "LWeight");
            Assert.Equal(DxfLineWeight.LineWeight030, Entity<DxfLine>(document, line.Handle).LineWeight);
            Assert.Equal("Enter new lineweight < 0.012\">:", session.PromptText);
            Run(session, "0.011", Enter);
            Assert.Contains("Lineweight rounded to nearest valid value of  0.012\"", session.History);
        }

        // Row 10: AutoCAD 2021 (04-linetype-scales:124-132, 10b-final-checks:30-46, measure2.utf8.txt:30-97):
        // -LINETYPE Set auto-loads from OpenCAD2D.lin; -LINETYPE Load prompts to reload already-loaded linetypes.
        [Fact]
        public void Row10_MinusLinetype_SetAutoLoadsBuiltIn_AndLoadReloadsExisting()
        {
            InTempFolder(folder =>
            {
                string customLin = Path.Combine(folder, "custom.lin");
                File.WriteAllText(
                    customLin,
                    "*DASHED,Custom dashed __ __ __\r\nA,2.0,-1.0\r\n*ALT_LT,Alternate dash dot\r\nA,1.5,-0.5,0,-0.5\r\n"
                );
                CadDocument document = Blank();
                CadCommandSession session = Session(document);

                // -LINETYPE Set DASHED auto-loads DASHED from default OpenCAD2D.lin.
                Run(session, "-LINETYPE", "Set", "DASHED", Enter);
                Assert.True(document.Database.LinetypeTable.Has("DASHED"));
                Assert.Equal("DASHED", document.Database.Celtype);
                string originalHandle = document.Database.LinetypeTable["DASHED"].Handle;
                Assert.Equal(19.05, document.Database.LinetypeTable["DASHED"].PatternLength, 6);

                // Reload DASHED with N -> leaves pattern untouched.
                Run(session, "-LINETYPE", "Load", "DASHED", customLin);
                Assert.Equal("Linetype \"DASHED\" is already loaded.  Reload it? <Y>", session.PromptText);
                Run(session, "N", Enter);
                Assert.Equal(19.05, document.Database.LinetypeTable["DASHED"].PatternLength, 6);

                // Reload DASHED with Y -> updates definition in place and says reloaded.
                Run(session, "-LINETYPE", "Load", "DASHED", customLin, "Y", Enter);
                Assert.Contains("Linetype \"DASHED\" reloaded.", session.History);
                Assert.Equal(originalHandle, document.Database.LinetypeTable["DASHED"].Handle);
                Assert.Equal(3.0, document.Database.LinetypeTable["DASHED"].PatternLength, 6);
                Assert.Equal("Custom dashed __ __ __", document.Database.LinetypeTable["DASHED"].AsciiDescription);

                // Wildcard * asks reload for DASHED (answer N) and loads ALT_LT.
                Run(session, "-LINETYPE", "Load", "*", customLin, "N", Enter);
                Assert.True(document.Database.LinetypeTable.Has("ALT_LT"));
                Assert.Contains("Linetype \"ALT_LT\" loaded.", session.History);
            });
        }

        // Row 12: AutoCAD 2021 (09-sbl:188-205, 09b-sbl-settings:128, 09c-sbl-bits:97-106):
        // -SETBYLAYER registered; SETBYLAYERMODE=0 prints empty settings and stops before Yes/No; Settings has no <done>.
        [Fact]
        public void Row12_MinusSetByLayerAndSetByLayerDetailsMatchAutoCad()
        {
            CadDocument document = DrawingWithDashedAndLayers(out string e1, out _);
            CadCommandSession session = Session(document);

            // -SETBYLAYER is registered.
            Assert.NotNull(session.Registry.Find("-SETBYLAYER"));
            Run(session, "-SETBYLAYER", "S");
            Assert.Equal("Enter a property to toggle [Color/LType/LWeight/Transparency/Material]:", session.PromptText);
            Run(session, Esc);

            // SETBYLAYERMODE = 0 -> prints "Current active settings:" (not "(empty)"), stops before Yes/No.
            Run(session, "SETBYLAYERMODE", "0");
            Run(session, "-SETBYLAYER");
            Assert.Equal("Current active settings:", session.History.Last());
            Run(session, new[] { e1 }, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("No properties selected to change.", session.History.Last());
            Assert.Equal("0", session.Registry.FindVariable("SETBYLAYERMODE").GetValue(session));

            // With SETBYLAYERMODE = 255, -SETBYLAYER resets properties to ByLayer.
            Run(session, "SETBYLAYERMODE", "255");
            Run(session, "-SETBYLAYER", new[] { e1 }, Enter, "Yes", "Yes");
            Assert.True(Entity<DxfLine>(document, e1).Color.IsByLayer);
        }

        // Row 17: AutoCAD 2021 (04-linetype-scales:358-369):
        // LTSCALE re-asks on 0, negative, and non-numeric input.
        [Fact]
        public void Row17_Ltscale_ReasksOnNonPositiveAndNonNumeric()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LTSCALE", "0");
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Enter new linetype scale factor <1.0000>:", session.PromptText);

            Run(session, "-1");
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());

            Run(session, "abc");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires numeric value.", session.History.Last());

            Run(session, "1.5");
            Assert.False(session.IsRunning);
            Assert.Equal(1.5, document.Database.Ltscale);
            Assert.Equal("Regenerating model.", session.History.Last());
        }

        // Row 18: AutoCAD 2021 (10-final-checks:35-44, measure.utf8.txt:485-501):
        // -LAYER Color -> Truecolor and CHPROP/CHANGE Color -> Truecolor print exact error and re-ask Red,Green,Blue:.
        [Fact]
        public void Row18_TruecolorInvalidInput_WritesAutoCadMessageAndReasksRgb()
        {
            CadDocument document = DrawingWithDashedAndLayers(out string e1, out _);
            CadCommandSession session = Session(document);

            const string expectedError = "Invalid color.  Type three comma separated values from 0 to 255.";

            // -LAYER Color -> Truecolor
            Run(session, "-LAYER", "Color", "Truecolor", "abc");
            Assert.Equal(expectedError, session.History.Last());
            Assert.Equal("Red,Green,Blue:", session.PromptText);
            Run(session, "10,20,300");
            Assert.Equal(expectedError, session.History.Last());
            Assert.Equal("Red,Green,Blue:", session.PromptText);
            Run(session, "1");
            Assert.Equal(expectedError, session.History.Last());
            Assert.Equal("Red,Green,Blue:", session.PromptText);
            Run(session, "10,20,30", "L1", Enter);
            DxfColor layerColor = document.Database.LayerTable["L1"].Color;
            Assert.True(layerColor.IsByColor);
            Assert.Equal(10, layerColor.Red);
            Assert.Equal(20, layerColor.Green);
            Assert.Equal(30, layerColor.Blue);

            // CHPROP Color -> Truecolor
            Run(session, "CHPROP", new[] { e1 }, Enter, "Color", "Truecolor", "abc");
            Assert.Equal(expectedError, session.History.Last());
            Assert.Equal("Red,Green,Blue:", session.PromptText);
            Run(session, "10,20,300");
            Assert.Equal(expectedError, session.History.Last());
            Assert.Equal("Red,Green,Blue:", session.PromptText);
            Run(session, "1");
            Assert.Equal(expectedError, session.History.Last());
            Assert.Equal("Red,Green,Blue:", session.PromptText);
            Run(session, "11,22,33", Enter);
            DxfColor entityColor = Entity<DxfLine>(document, e1).Color;
            Assert.True(entityColor.IsByColor);
            Assert.Equal(11, entityColor.Red);
            Assert.Equal(22, entityColor.Green);
            Assert.Equal(33, entityColor.Blue);
        }

        // Row 19 (updated for audit59 L4): MATCHPROP lists PlotStyle on CTB (PSTYLEMODE=1) too with two spaces
        // after the colon, accepts single pre-selection, and allows changing Settings between destination picks.
        [Fact]
        public void Row19_MatchProp_ListsPlotStyleOnCtb_AcceptsPreSelection_AndChangesSettingsMidCommand()
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "L1" });
            var src = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0))
            {
                Layer = "L1",
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
            };
            var dst1 = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            var dst2 = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0));
            document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, src);
                s.Append(document.ModelSpace, dst1);
                s.Append(document.ModelSpace, dst2);
            });

            CadCommandSession session = Session(document);
            session.UiRequested += (_, e) =>
            {
                if (e.Name == "MATCHPROP")
                {
                    // Mid-command Settings switches to Color only (turning off Layer).
                    session.MatchProperties = CadMatchProperties.Color;
                    e.Handled = true;
                }
            };

            // Pre-selection of 1 entity skips "Select source object:" and CTB lists PlotStyle with two spaces after ':'.
            document.Selection.Set(new[] { src.Handle });
            Run(session, "MATCHPROP");
            Assert.Equal("Select destination object(s) or [Settings]:", session.PromptText);
            string activeSettings = session.History.Last(h =>
                h.StartsWith("Current active settings:  ", StringComparison.Ordinal)
            );
            Assert.Contains("PlotStyle", activeSettings);

            // Pick dst1 (gets Color + Layer), then Settings (Color only), then pick dst2 (Color only), then Enter.
            Run(session, new[] { dst1.Handle }, "Settings", new[] { dst2.Handle }, Enter);
            Assert.False(session.IsRunning);

            Assert.Equal("L1", Entity<DxfLine>(document, dst1.Handle).Layer);
            Assert.Equal(1, Entity<DxfLine>(document, dst1.Handle).Color.ColorIndex);
            Assert.Equal("0", Entity<DxfLine>(document, dst2.Handle).Layer);
            Assert.Equal(1, Entity<DxfLine>(document, dst2.Handle).Color.ColorIndex);

            // One UNDO reverts both picks.
            Assert.True(document.Undo());
            Assert.Equal("0", Entity<DxfLine>(document, dst1.Handle).Layer);
            Assert.True(Entity<DxfLine>(document, dst1.Handle).Color.IsByLayer);
            Assert.True(Entity<DxfLine>(document, dst2.Handle).Color.IsByLayer);

            // STB drawing (PSTYLEMODE=0) includes PlotStyle in Current active settings.
            var stbDb = new DxfDatabase("AC1027");
            stbDb.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            var stbLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            stbDb.ModelSpace.AppendEntity(stbLine);
            CadDocument stbDoc = CadDocument.From(stbDb, "stb.dxf");
            CadCommandSession stbSession = Session(stbDoc);
            stbDoc.Selection.Set(new[] { stbLine.Handle });
            Run(stbSession, "MATCHPROP");
            string stbSettings = stbSession.History.Last(h =>
                h.StartsWith("Current active settings:", StringComparison.Ordinal)
            );
            Assert.Contains("PlotStyle", stbSettings);
            Run(stbSession, Esc);
        }

        // Row 21: AutoCAD 2021 (04-linetype-scales:45-55, 120-140, 196-209, measure2.utf8.txt:73, 111-125):
        // -LINETYPE ?, Create, Load wording.
        [Fact]
        public void Row21_MinusLinetype_QuestionCreateAndLoadWordingMatchesAutoCad()
        {
            InTempFolder(folder =>
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);

                // -LINETYPE ? prompt, column headers, and quoted names.
                Run(session, "-LINETYPE", "?");
                Assert.Equal("Enter name of linetype file to list <OpenCAD2D.lin>:", session.PromptText);
                Run(session, Enter);
                Assert.Contains("      Name          Description", session.History);
                Assert.Contains("---------------- -------------------", session.History);
                Assert.Contains(session.History, h => h.StartsWith("\"DASHED\"", StringComparison.Ordinal));

                // -LINETYPE Load quoted loaded message and "No matching linetypes found in file ...".
                Run(session, "Load", "DASHED", Enter);
                Assert.Contains("Linetype \"DASHED\" loaded.", session.History);
                Run(session, "Load", "NO_SUCH_LT_999", Enter);
                Assert.Contains("No matching linetypes found in file OpenCAD2D.lin.", session.History);

                // -LINETYPE Create prompt, "Creating new file", and duplicate overwrite prompt (N re-asks, Y overwrites).
                string newFile = Path.Combine(folder, "mycustom.lin");
                Run(session, "Create", "MYCUSTOM");
                Assert.StartsWith("Enter linetype file name for new linetype definition", session.PromptText);
                Run(session, newFile);
                Assert.Contains("Creating new file", session.History);
                Assert.DoesNotContain("Wait, checking if linetype already defined...", session.History);
                Run(session, "My custom", "A,1.0,-0.25");
                Assert.Contains("New linetype definition saved to file.", session.History);

                // Duplicate name in existing file asks Overwrite? <N>: N re-asks name, Y overwrites.
                Run(session, "Create", "MYCUSTOM", newFile);
                Assert.Contains("Wait, checking if linetype already defined...", session.History);
                Assert.Contains("\"MYCUSTOM\" already exists in this file.  Current definition is:", session.History);
                Assert.Equal("Overwrite? <N>", session.PromptText);
                Run(session, "N");
                Assert.Equal("Enter name of linetype to create:", session.PromptText);

                Run(session, "MYCUSTOM", newFile, "Y", "Updated custom", "A,3.0,-1.5", Enter);
                string fileContent = File.ReadAllText(newFile);
                Assert.Contains("*MYCUSTOM,Updated custom", fileContent);
                Assert.Contains("A,3,-1.5", fileContent);
                Assert.DoesNotContain("*MYCUSTOM,My custom", fileContent);
            });
        }

        // Row 24: AutoCAD 2021 (04-linetype-scales:270-277, 10b-final-checks:54-76, measure.utf8.txt:688-693):
        // AutoLISP (setvar) coerces out-of-range whole values on PSLTSCALE/MSLTSCALE to 0, while command line refuses.
        [Fact]
        public void Row24_PsltscaleAndMsltscale_LispSetvarCoercesOutOfRangeToZero_WhileCommandRefuses()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            CadSystemVariable pslt = session.Registry.FindVariable("PSLTSCALE");
            CadSystemVariable mslt = session.Registry.FindVariable("MSLTSCALE");

            // AutoLISP (setvar) coerces -1, 2, 2.0 to 0, accepts 1 as 1, rejects non-whole 1.5 and strings.
            Assert.True(pslt.SetFromLisp(session, 1));
            Assert.Equal(1, pslt.ValueForLisp(session));
            Assert.True(pslt.SetFromLisp(session, -1));
            Assert.Equal(0, pslt.ValueForLisp(session));
            Assert.True(pslt.SetFromLisp(session, 1));
            Assert.True(pslt.SetFromLisp(session, 2));
            Assert.Equal(0, pslt.ValueForLisp(session));
            Assert.True(pslt.SetFromLisp(session, 1));
            Assert.True(pslt.SetFromLisp(session, 2.0));
            Assert.Equal(0, pslt.ValueForLisp(session));
            Assert.False(pslt.SetFromLisp(session, 1.5));
            Assert.False(pslt.SetFromLisp(session, "abc"));

            Assert.True(mslt.SetFromLisp(session, 1));
            Assert.Equal(1, mslt.ValueForLisp(session));
            Assert.True(mslt.SetFromLisp(session, -1));
            Assert.Equal(0, mslt.ValueForLisp(session));
            Assert.True(mslt.SetFromLisp(session, 1));
            Assert.True(mslt.SetFromLisp(session, 2));
            Assert.Equal(0, mslt.ValueForLisp(session));
            Assert.True(mslt.SetFromLisp(session, 1));
            Assert.True(mslt.SetFromLisp(session, 2.0));
            Assert.Equal(0, mslt.ValueForLisp(session));
            Assert.False(mslt.SetFromLisp(session, 1.5));
            Assert.False(mslt.SetFromLisp(session, "abc"));

            // Command line still refuses out-of-range values with "Requires 0 or 1 only.".
            Run(session, "PSLTSCALE", "2");
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());
            Run(session, Esc);
            Run(session, "MSLTSCALE", "2");
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());
            Run(session, Esc);
        }

        // Round 2 Finding 1: -LINETYPE Load Reload must replace the whole definition (including clearing
        // embedded text/shape groups on same-count reload and rewriting all dashes cleanly on count change).
        [Fact]
        public void Round2_Finding1_MinusLinetypeReload_ClearsTextOnSameCountAndHandlesCountChange_AcrossSaveReopen()
        {
            InTempFolder(folder =>
            {
                string fileA = Path.Combine(folder, "a.lin");
                string fileB = Path.Combine(folder, "b.lin");
                string fileC = Path.Combine(folder, "c.lin");
                File.WriteAllText(fileA, "*MYGAS,Mine with GAS\r\nA,10,-4,[\"GAS\",STANDARD,S=2,R=0,X=-2,Y=-1],-6\r\n");
                File.WriteAllText(fileB, "*MYGAS,plain\r\nA,10,-4,-6\r\n");
                File.WriteAllText(fileC, "*MYGAS,four dashes\r\nA,5,-2,1,-2\r\n");

                CadDocument document = Blank();
                CadCommandSession session = Session(document);

                // Load MYGAS with embedded text "GAS".
                Run(session, "-LINETYPE", "Load", "MYGAS", fileA, Enter);
                DxfLinetypeTableRecord initial = document.Database.LinetypeTable["MYGAS"];
                string originalHandle = initial.Handle;
                Assert.Equal(3, initial.NumDashes);
                Assert.Equal("GAS", initial.TextAt(1));

                // Same-count reload (3 dashes -> 3 plain dashes) must clear TextAt(1) and survive save/reopen.
                Run(session, "-LINETYPE", "Load", "MYGAS", fileB, "Y", Enter);
                Assert.Contains("Linetype \"MYGAS\" reloaded.", session.History);
                DxfLinetypeTableRecord reloaded = document.Database.LinetypeTable["MYGAS"];
                Assert.Equal(originalHandle, reloaded.Handle);
                Assert.Equal("plain", reloaded.AsciiDescription);
                Assert.Equal(3, reloaded.NumDashes);
                Assert.Equal(20.0, reloaded.PatternLength, 6);
                Assert.Equal(string.Empty, reloaded.TextAt(1));

                string savedPlain = document.Database.ToText();
                DxfDatabase reopenedPlain = DxfDatabase.Parse(savedPlain);
                DxfLinetypeTableRecord reopenedRecord = reopenedPlain.LinetypeTable["MYGAS"];
                Assert.Equal(3, reopenedRecord.NumDashes);
                Assert.Equal(20.0, reopenedRecord.PatternLength, 6);
                Assert.Equal(string.Empty, reopenedRecord.TextAt(1));
                Assert.DoesNotContain("\n  9\nGAS\n", savedPlain.Replace("\r\n", "\n"));

                // Count-change reload (3 dashes -> 4 dashes) preserves handle, updates dashes, survives save/reopen and UNDO.
                Run(session, "-LINETYPE", "Load", "MYGAS", fileC, "Y", Enter);
                DxfLinetypeTableRecord fourDash = document.Database.LinetypeTable["MYGAS"];
                Assert.Equal(originalHandle, fourDash.Handle);
                Assert.Equal(4, fourDash.NumDashes);
                Assert.Equal(10.0, fourDash.PatternLength, 6);
                Assert.Equal(5.0, fourDash.DashLengthAt(0), 6);
                Assert.Equal(-2.0, fourDash.DashLengthAt(1), 6);
                Assert.Equal(1.0, fourDash.DashLengthAt(2), 6);
                Assert.Equal(-2.0, fourDash.DashLengthAt(3), 6);

                DxfDatabase reopenedFour = DxfDatabase.Parse(document.Database.ToText());
                Assert.Equal(4, reopenedFour.LinetypeTable["MYGAS"].NumDashes);
                Assert.Equal(10.0, reopenedFour.LinetypeTable["MYGAS"].PatternLength, 6);

                // Reload back to 3 dashes WITH text "GAS" (count change plain -> text), then UNDO.
                Run(session, "-LINETYPE", "Load", "MYGAS", fileA, "Y", Enter);
                DxfLinetypeTableRecord backToGas = document.Database.LinetypeTable["MYGAS"];
                Assert.Equal(originalHandle, backToGas.Handle);
                Assert.Equal(3, backToGas.NumDashes);
                Assert.Equal("GAS", backToGas.TextAt(1));

                Assert.True(document.Undo());
                Assert.Equal(4, document.Database.LinetypeTable["MYGAS"].NumDashes);
                Assert.Equal(string.Empty, document.Database.LinetypeTable["MYGAS"].TextAt(1));
            });
        }

        // Round 2 Finding 2: Command previews (BuildLoose) must use the same MSLTSCALE factor as the drawn model entity.
        [Fact]
        public void Round2_Finding2_MsLtScale_AppliesToBuildLooseCommandPreviews()
        {
            CadDocument document = Blank();
            CadLinetypes.Load(
                document,
                CadLinetypeFile.BuiltIn.Where(l => l.Name == "DASHED"),
                CadLinetypeFile.BuiltInName
            );
            CadAnnotationScale.EnsureList(document.Database);
            CadCommandSession session = Session(document);

            var drawnLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)) { Linetype = "DASHED" };
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, drawnLine));

            Run(session, "CANNOSCALE", "1:50");
            Run(session, "MSLTSCALE", "1");

            DisplayItem2 drawnModel = Assert.Single(document.GetDisplay(document.ModelSpace).Items, i =>
                i.Handle == drawnLine.Handle
            );
            Assert.Equal(635.0, drawnModel.Style.Dashes[0], 6);

            var looseLine = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(1000, 50, 0)) { Linetype = "DASHED" };
            DisplayItem2 previewItem = Assert.Single(document.BuildLoose(looseLine));
            Assert.Equal(drawnModel.Style.Dashes[0], previewItem.Style.Dashes[0], 6);
            Assert.Equal(drawnModel.Style.Dashes[1], previewItem.Style.Dashes[1], 6);

            // In Paper Space, BuildLoose preview must not apply MSLTSCALE.
            Run(session, "TILEMODE", "0");
            DisplayItem2 paperPreview = Assert.Single(document.BuildLoose(looseLine));
            Assert.Equal(12.7, paperPreview.Style.Dashes[0], 6);

            // Back in Model Space with MSLTSCALE = 0, BuildLoose returns unscaled dashes.
            Run(session, "TILEMODE", "1");
            Run(session, "MSLTSCALE", "0");
            DisplayItem2 offPreview = Assert.Single(document.BuildLoose(looseLine));
            Assert.Equal(12.7, offPreview.Style.Dashes[0], 6);
        }

        // Round 2 Finding 3: CHPROP reuses CadPropertyEditor.TryGetThickness (including heavy 2D polylines)
        // and CadProperties.EntityPlotStyleText.
        [Fact]
        public void Round2_Finding3_ChProp_OffersHeavyPolyline2dThicknessAndNamedPlotStyle()
        {
            CadDocument document = Blank();
            var poly2d = new DxfPolyline2d { Thickness = 5.0 };
            poly2d.AppendVertex(new DxfVertex2d(new GeoPoint3(0, 0, 0), 0.0, 0.0, 0.0, 0.0));
            poly2d.AppendVertex(new DxfVertex2d(new GeoPoint3(10, 0, 0), 0.0, 0.0, 0.0, 0.0));
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, poly2d));

            CadCommandSession session = Session(document);
            Run(session, "CHPROP", new[] { poly2d.Handle }, Enter, "Thickness");
            Assert.Equal("Specify new thickness <5.0000>:", session.PromptText);
            Run(session, Enter, Enter);
            Assert.Equal(5.0, Entity<DxfPolyline2d>(document, poly2d.Handle).Thickness);

            // STB drawing: CHPROP PLotstyle offers the entity's named plot style (or <varies>) via CadProperties.EntityPlotStyleText.
            var stbDb = new DxfDatabase("AC1027");
            stbDb.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            var stb1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var stb2 = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            stbDb.ModelSpace.AppendEntity(stb1);
            stbDb.ModelSpace.AppendEntity(stb2);
            CadDocument stbDoc = CadDocument.From(stbDb, "stb-chprop.dxf");
            CadCommandSession stbSession = Session(stbDoc);
            Run(stbSession, "CHPROP", new[] { stb1.Handle }, Enter, "PLotstyle", "Normal", "PLotstyle");
            Assert.Equal("Enter Plot Style or [?] <Normal>:", stbSession.PromptText);
            Run(stbSession, Enter, Enter);
            Run(stbSession, "CHPROP", new[] { stb1.Handle, stb2.Handle }, Enter, "PLotstyle");
            Assert.Equal("Enter Plot Style or [?] <varies>:", stbSession.PromptText);
            Run(stbSession, Enter, Enter);
        }

        // Round 2 Finding 4: TryGetElevation covers MTEXT, ELLIPSE, SPLINE and other planar entities,
        // and returns <varies> for mixed elevations or entities without a single elevation.
        [Fact]
        public void Round2_Finding4_ChangeElev_ReadsMTextEllipseSpline_AndReturnsVariesOnMixedOrUnsupported()
        {
            CadDocument document = Blank();
            var lineZ0 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var mtextZ5 = new DxfMText
            {
                Location = new GeoPoint3(0, 10, 5),
                TextHeight = 2.5,
                Contents = "HELLO",
            };
            var ellipseZ5 = new DxfEllipse(
                new GeoPoint3(20, 0, 5),
                new GeoVector3(0, 0, 1),
                new GeoVector3(10, 0, 0),
                0.5,
                0.0,
                2.0 * Math.PI
            );
            var splineZ5 = new DxfSpline(
                2,
                true,
                false,
                false,
                new[] { new GeoPoint3(0, 20, 5), new GeoPoint3(5, 25, 5), new GeoPoint3(10, 20, 5) },
                new[] { 0.0, 0.0, 0.0, 1.0, 1.0, 1.0 },
                new[] { 1.0, 1.0, 1.0 },
                1E-10,
                1E-9
            );
            var poly3d = new DxfPolyline3d(
                DxfPoly3dType.SimplePoly,
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 5) },
                false
            );

            document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, lineZ0);
                s.Append(document.ModelSpace, mtextZ5);
                s.Append(document.ModelSpace, ellipseZ5);
                s.Append(document.ModelSpace, splineZ5);
                s.Append(document.ModelSpace, poly3d);
            });

            CadCommandSession session = Session(document);

            // LINE at Z=0 + MTEXT at Z=5 must offer <varies>, not <0.0000>.
            Run(session, "CHANGE", new[] { lineZ0.Handle, mtextZ5.Handle }, Enter, "Properties", "Elev");
            Assert.Equal("Specify new elevation <varies>:", session.PromptText);
            Run(session, Enter, Enter);

            // MTEXT alone at Z=5 offers <5.0000> and setting 8 moves it to Z=8 (measured in AutoCAD 2021).
            Run(session, "CHANGE", new[] { mtextZ5.Handle }, Enter, "Properties", "Elev");
            Assert.Equal("Specify new elevation <5.0000>:", session.PromptText);
            Run(session, "8", Enter);
            Assert.Equal(8.0, Entity<DxfMText>(document, mtextZ5.Handle).Location.Z, 6);

            // ELLIPSE alone at Z=5 offers <5.0000>; mixed with LINE at Z=0 offers <varies>.
            Run(session, "CHANGE", new[] { ellipseZ5.Handle }, Enter, "Properties", "Elev");
            Assert.Equal("Specify new elevation <5.0000>:", session.PromptText);
            Run(session, Enter, Enter);
            Run(session, "CHANGE", new[] { lineZ0.Handle, ellipseZ5.Handle }, Enter, "Properties", "Elev");
            Assert.Equal("Specify new elevation <varies>:", session.PromptText);
            Run(session, Enter, Enter);

            // SPLINE alone at Z=5 offers <5.0000>; mixed with LINE at Z=0 offers <varies>.
            Run(session, "CHANGE", new[] { splineZ5.Handle }, Enter, "Properties", "Elev");
            Assert.Equal("Specify new elevation <5.0000>:", session.PromptText);
            Run(session, Enter, Enter);
            Run(session, "CHANGE", new[] { lineZ0.Handle, splineZ5.Handle }, Enter, "Properties", "Elev");
            Assert.Equal("Specify new elevation <varies>:", session.PromptText);
            Run(session, Enter, Enter);

            // Non-planar / unsupported entity offers <varies>, never a false <0.0000>.
            Run(session, "CHANGE", new[] { poly3d.Handle }, Enter, "Properties", "Elev");
            Assert.Equal("Specify new elevation <varies>:", session.PromptText);
            Run(session, Enter, Enter);
        }

        // Round 2 Finding 5: SkiaCanvasRenderer viewport dash division keeps viewport dashes identical
        // between MSLTSCALE = 0 and MSLTSCALE = 1 at CANNOSCALE 1:50 (for both PSLTSCALE = 1 and 0).
        [Theory]
        [InlineData(1)]
        [InlineData(0)]
        public void Round2_Finding5_ViewportDashDivisionInSkiaRenderer_MatchesMsLtScaleZero(int psltscale)
        {
            CadDocument document = Blank();
            CadLinetypes.Load(
                document,
                CadLinetypeFile.BuiltIn.Where(l => l.Name == "DASHED"),
                CadLinetypeFile.BuiltInName
            );
            CadAnnotationScale.EnsureList(document.Database);
            CadSpace layout = document.Spaces.First(s => !s.IsModel);

            // 107.95 is five patterns and a dash (12.7): AutoCAD lays the pattern of a line of that length out from its start, as a
            // viewport draws it where it scales the pattern, so that both ways of drawing give the same dashes.
            var modelLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(107.95, 0, 0))
            {
                Linetype = "DASHED",
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
            };
            var vp = new DxfViewport();

            document.ApplyEdit("setup", null, s =>
            {
                s.Append(document.ModelSpace, modelLine);
                if (!layout.Block.OfType<DxfViewport>().Any())
                {
                    s.Append(layout, new DxfViewport { Width = 297, Height = 210 });
                }

                vp.SetDatabaseDefaults(s.Database);
                s.Append(layout, vp);
                vp.CenterPoint = new GeoPoint3(50, 50, 0);
                vp.Width = 100;
                vp.Height = 100;
                vp.ViewCenter = new GeoPoint2(50, 0);
                vp.ViewHeight = 100;
                vp.On = true;
            });

            CadCommandSession session = Session(document);
            Run(session, "CANNOSCALE", "1:50");
            Run(session, "TILEMODE", "0");
            Run(session, "PSLTSCALE", psltscale.ToString());

            SKBitmap RenderLayout(out int lineY)
            {
                var bitmap = new SKBitmap(200, 200, SKColorType.Rgba8888, SKAlphaType.Premul);
                var view = new CadView(200, 200);
                view.ZoomTo(new DisplayBox(0.0, 0.0, 100.0, 100.0), 0.0);
                DisplayList2 list = document.GetDisplay(layout);
                DisplayViewport2 drawnVp = Assert.Single(list.Items.OfType<DisplayViewport2>(), v =>
                    v.Handle == vp.Handle
                );
                Assert.True(drawnVp.Model.Count > 0);
                Assert.Equal(psltscale == 1, drawnVp.PaperSpaceLinetypeScale);
                lineY = (int)Math.Round(drawnVp.ModelToPaper.Then(view.DrawingToScreen).Y(50.0, 0.0));

                using (var canvas = new SKCanvas(bitmap))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    canvas.Clear(SKColors.Black);
                    renderer.Render(
                        canvas,
                        document,
                        layout,
                        view,
                        new CanvasOptions { Background = 0x000000, Paper = 0x000000 }
                    );
                }

                return bitmap;
            }

            Run(session, "MSLTSCALE", "0");
            using (SKBitmap atZero = RenderLayout(out int lineY))
            {
                Run(session, "MSLTSCALE", "1");
                Assert.Equal(50.0, document.GetDisplay(document.ModelSpace).ModelSpaceLinetypeScale, 6);

                using (SKBitmap atOne = RenderLayout(out _))
                {
                    // Verify the line inside the viewport actually drew red dashes AND dark gaps (not blank or solid).
                    int lit = 0;
                    int dark = 0;

                    for (int x = 10; x < 190; x++)
                    {
                        bool colLit = false;

                        for (int y = Math.Max(0, lineY - 2); y <= Math.Min(199, lineY + 2); y++)
                        {
                            SKColor c = atZero.GetPixel(x, y);
                            if (c.Red >= 64 && c.Green < 32 && c.Blue < 32)
                            {
                                colLit = true;
                                break;
                            }
                        }

                        if (colLit)
                        {
                            lit++;
                        }
                        else
                        {
                            dark++;
                        }
                    }

                    Assert.True(
                        lit > 20,
                        $"Expected dashed red pixels inside viewport (lineY={lineY}), got lit={lit}."
                    );
                    Assert.True(
                        dark > 20,
                        $"Expected gaps between dashes inside viewport (lineY={lineY}), got dark={dark}."
                    );

                    // Every pixel rendered at MSLTSCALE = 1 must match MSLTSCALE = 0 identically.
                    Assert.Equal(atZero.Bytes, atOne.Bytes);
                }
            }
        }
    }
}
