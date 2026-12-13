using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The layers of the viewports of a layout, as AutoCAD 2021's Layer manager, VPLAYER and LAYVPI set them: frozen in one
    /// viewport or in all, frozen in new viewports, and drawn in another colour in one viewport; each change one undo step.
    /// </summary>
    public class ViewportLayerTests
    {
        /// <summary>
        /// A line from (0, 0) to (2 000, 1 000) on the layer DIM and a rectangle around it on 0, in model space; on Layout1 two
        /// viewports 200 by 100 showing them, the first about (110, 60), the second about (110, 200).
        /// </summary>
        private static CadDocument TwoViewports(out CadCommandSession session, out string first, out string second)
        {
            CadDocument document = Blank();
            session = Session(document);
            Assert.True(CadLayerEditor.Add(document, "DIM").Succeeded);
            Assert.True(CadLayerEditor.SetCurrent(document, "DIM").Succeeded);
            Run(session, "LINE", P(0, 0), P(2000, 1000), Enter);
            Assert.True(CadLayerEditor.SetCurrent(document, "0").Succeeded);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "MV", P(10, 150), P(210, 250));
            var viewports = All<DxfViewport>(document.CurrentSpace).Where(v => v.Number != 1).ToList();
            first = viewports[0].Handle;
            second = viewports[1].Handle;
            return document;
        }

        private static DxfLayerTableRecord Dim(CadDocument document) => document.Database.LayerTable["DIM"];

        private static bool FrozenIn(CadDocument document, string viewport) =>
            Entity<DxfViewport>(document, viewport).IsLayerFrozenInViewport(Dim(document));

        /// <summary>The viewport the layout's display list draws for a viewport entity.</summary>
        private static DisplayViewport2 Drawn(CadDocument document, string viewport) =>
            document.GetDisplay(document.Spaces[1]).Items.OfType<DisplayViewport2>().Single(v => v.Handle == viewport);

        [Fact]
        public void AFreezeInTheViewportWorkedThrough_HidesTheLayerThereOnly_AndIsOneUndoStep()
        {
            CadDocument document = TwoViewports(out _, out string first, out string second);
            Assert.True(document.EnterViewport(first));
            Assert.Equal(first, CadViewportLayerEditor.TargetViewport(document).Handle);

            CadEditResult result = CadViewportLayerEditor.SetFrozen(
                document,
                new[] { CadViewportLayerEditor.TargetViewport(document).Handle },
                new[] { "dim" },
                true
            );

            Assert.True(result.Succeeded);
            Assert.True(FrozenIn(document, first));
            Assert.False(FrozenIn(document, second));
            Assert.Contains("DIM", Drawn(document, first).FrozenLayers);
            Assert.DoesNotContain("DIM", Drawn(document, second).FrozenLayers);
            Assert.Equal("LAYER", document.NextUndo.Name);

            Assert.True(document.Undo());
            Assert.False(FrozenIn(document, first));
            Assert.Empty(Drawn(document, first).FrozenLayers);
        }

        [Fact]
        public void OnThePaper_TheViewportSelectedAlone_IsTheOneTheColumnsActOn()
        {
            CadDocument document = TwoViewports(out _, out string first, out _);
            Assert.Null(CadViewportLayerEditor.TargetViewport(document));

            document.Selection.Set(new[] { first });
            Assert.Equal(first, CadViewportLayerEditor.TargetViewport(document).Handle);

            document.CurrentSpace = document.ModelSpace;
            Assert.Null(CadViewportLayerEditor.TargetViewport(document));
        }

        [Fact]
        public void FreezeAndThawInAllViewports_ActOnEveryViewportOfEveryLayout()
        {
            CadDocument document = TwoViewports(out _, out string first, out string second);

            Assert.True(CadViewportLayerEditor.SetFrozenInAllViewports(document, new[] { "DIM" }, true).Succeeded);
            Assert.True(FrozenIn(document, first) && FrozenIn(document, second));
            Assert.Equal(2, document.NextUndo.Records.Count);

            Assert.True(CadViewportLayerEditor.SetFrozenInAllViewports(document, new[] { "DIM" }, false).Succeeded);
            Assert.False(FrozenIn(document, first) || FrozenIn(document, second));
        }

        [Fact]
        public void ALayerFrozenInNewViewports_IsFrozenInTheNextMview_NotInThoseThere()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out _);

            Assert.True(CadViewportLayerEditor.SetFrozenInNewViewports(document, "DIM", true).Succeeded);
            Assert.True(Dim(document).ViewportVisibilityDefault);
            Assert.False(FrozenIn(document, first));

            Run(session, "MV", P(250, 10), P(350, 110));
            string third = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            Assert.True(FrozenIn(document, third));
        }

        [Fact]
        public void ANewLayerVpFrozenInAllViewports_IsAddedFrozenInEach_OneUndoStep()
        {
            CadDocument document = TwoViewports(out _, out string first, out string second);

            Assert.True(CadViewportLayerEditor.AddFrozenInAllViewports(document, "TITLE").Succeeded);

            DxfLayerTableRecord title = document.Database.LayerTable["TITLE"];
            Assert.True(Entity<DxfViewport>(document, first).IsLayerFrozenInViewport(title));
            Assert.True(Entity<DxfViewport>(document, second).IsLayerFrozenInViewport(title));
            Assert.True(document.Undo());
            Assert.False(document.Database.LayerTable.Has("TITLE"));
            Assert.False(CadViewportLayerEditor.AddFrozenInAllViewports(document, "dim").Succeeded);
        }

        [Fact]
        public void AColourOverriddenInOneViewport_DrawsTheLayerInItThere_AndTheLayersOwnElsewhere()
        {
            CadDocument document = TwoViewports(out _, out string first, out string second);
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;

            Assert.True(
                CadViewportLayerEditor
                    .SetColor(document, first, "DIM", DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1))
                    .Succeeded
            );
            Assert.True(
                CadViewportLayerEditor.SetLineWeight(document, first, "DIM", DxfLineWeight.LineWeight050).Succeeded
            );

            DxfLayerViewportProperties look = Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, first));
            Assert.Equal(1, look.Color.ColorIndex);
            Assert.Equal(DxfLineWeight.LineWeight050, look.LineWeight);
            DisplayItem2 red = Drawn(document, first).Model.Items.Single(i => i.Handle == line);
            DisplayItem2 white = Drawn(document, second).Model.Items.Single(i => i.Handle == line);
            Assert.Equal(0xFF0000, red.Style.Rgb);
            Assert.Equal(0.5, red.Style.LineWeight);
            Assert.Equal(0xFFFFFF, white.Style.Rgb);
            Assert.Same(document.GetDisplay(document.ModelSpace), Drawn(document, second).Model);

            // Taken out in the first viewport only, then nothing is left to take out.
            Assert.True(CadViewportLayerEditor.RemoveOverrides(document, new[] { "DIM" }, first).Succeeded);
            Assert.False(Dim(document).HasOverrides);
            Assert.Equal(0xFFFFFF, Drawn(document, first).Model.Items.Single(i => i.Handle == line).Style.Rgb);
            Assert.True(document.Undo());
            Assert.True(Dim(document).HasViewportOverrides(Entity<DxfViewport>(document, first)));
        }

        [Fact]
        public void APlotStyleInADrawingPlottedByColour_AndAColourByLayer_AreRefused()
        {
            CadDocument document = TwoViewports(out _, out string first, out _);

            Assert.False(CadViewportLayerEditor.SetPlotStyle(document, first, "DIM", "Normal").Succeeded);
            Assert.False(CadViewportLayerEditor.SetColor(document, first, "DIM", DxfColor.ByLayer).Succeeded);
            Assert.False(CadViewportLayerEditor.SetLinetype(document, first, "DIM", "NOSUCH").Succeeded);
            Assert.False(Dim(document).HasOverrides);
        }

        [Fact]
        public void Vplayer_FreezesInAll_ThawsInTheCurrent_ResetsAndLists_AsOneUndoStep()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out string second);
            Assert.True(document.EnterViewport(first));

            Run(session, "VPLAYER", "F", "D*", "A", "T", "DIM", "C", "?", P(10, 10), Enter);

            Assert.False(FrozenIn(document, first));
            Assert.True(FrozenIn(document, second));
            Assert.Contains(
                "Layers currently frozen in viewport " + Entity<DxfViewport>(document, first).Number + ":",
                session.History
            );
            Assert.Equal("VPLAYER", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.False(FrozenIn(document, first) || FrozenIn(document, second));

            // Vpvisdflt Frozen, then Reset in all: each viewport takes the layer's default.
            Run(session, "VPLAYER", "V", "DIM", "F", "R", "DIM", "A", Enter);
            Assert.True(FrozenIn(document, first) && FrozenIn(document, second));

            Run(session, "VPLAYER", "N", "TITLE,NOTES", Enter);
            Assert.True(
                Entity<DxfViewport>(document, second).IsLayerFrozenInViewport(document.Database.LayerTable["NOTES"])
            );

            Run(session, "VPLAYER", "F", "NOSUCH", Enter);
            Assert.Contains("No matching layer names found for \"NOSUCH\".", session.History);
        }

        [Fact]
        public void Vplayer_OnModelTab_OffersOnlyNewfrzAndVpvisdflt_AndRefusesLayoutOptions()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out _);

            // Layout tab prompt lists all AutoCAD 2021 options.
            Run(session, "VPLAYER");
            Assert.Equal(
                "Enter an option [?/Color/Ltype/LWeight/TRansparency/Freeze/Thaw/Reset/reMoveoverrides/Newfrz/Vpvisdflt]:",
                session.PromptText
            );
            Run(session, Enter);
            Assert.False(session.IsRunning);

            // Model tab offers only Newfrz and Vpvisdflt, refusing layout-only options.
            document.CurrentSpace = document.ModelSpace;
            Run(session, "VPLAYER");
            Assert.Equal("Enter an option [Newfrz/Vpvisdflt]:", session.PromptText);

            foreach (string refused in new[] { "F", "?", "T", "R", "C", "L", "LW", "TR", "M" })
            {
                Run(session, refused);
                Assert.True(session.IsRunning);
                Assert.Equal("Invalid option keyword.", session.History.Last());
                Assert.Equal("Enter an option [Newfrz/Vpvisdflt]:", session.PromptText);
            }

            Run(session, "N", "MODELFRZ", "V", "DIM", "F", Enter);
            Assert.False(session.IsRunning);
            Assert.True(document.Database.LayerTable.Has("MODELFRZ"));
            Assert.True(
                Entity<DxfViewport>(document, first).IsLayerFrozenInViewport(document.Database.LayerTable["MODELFRZ"])
            );
            Assert.True(Dim(document).ViewportVisibilityDefault);
            Assert.False(FrozenIn(document, first));
        }

        [Fact]
        public void Vplayer_Vpvisdflt_AsksSpecifyLayersByObjectSelection_OnModelAndLayout()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out _, out _);

            // Layout tab: Vpvisdflt, Freeze and Reset all ask AutoCAD 2021's "<specify layers by object selection>".
            Run(session, "VPLAYER", "V");
            Assert.Equal(
                "Enter layer name(s) to change viewport visibility or <specify layers by object selection>:",
                session.PromptText
            );
            Run(session, "DIM", "F", "F");
            Assert.Equal("Enter layer name(s) to freeze or <specify layers by object selection>:", session.PromptText);
            Run(session, "DIM", "A", "R");
            Assert.Equal("Enter layer name(s) to reset or <specify layers by object selection>:", session.PromptText);
            Run(session, "DIM", "A", Enter);
            Assert.False(session.IsRunning);
            Assert.True(Dim(document).ViewportVisibilityDefault);

            // Model tab: Vpvisdflt asks the same prompt, and Enter selects objects to take their layers.
            document.CurrentSpace = document.ModelSpace;
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;
            Run(session, "VPLAYER", "Vpvisdflt");
            Assert.Equal(
                "Enter layer name(s) to change viewport visibility or <specify layers by object selection>:",
                session.PromptText
            );
            Run(session, Enter);
            Assert.Equal("Select objects:", session.PromptText);
            Run(session, new[] { line }, Enter, "T", Enter);
            Assert.False(session.IsRunning);
            Assert.False(Dim(document).ViewportVisibilityDefault);
        }

        [Fact]
        public void Layvpi_FreezesThePickedLayerInEveryViewportButTheOneWorkedThrough()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out string second);
            Assert.True(document.EnterViewport(first));

            Run(session, "LAYVPI", P(1000, 500), Enter);

            Assert.False(FrozenIn(document, first));
            Assert.True(FrozenIn(document, second));
            Assert.Contains("Layer \"DIM\" has been frozen in all viewports but the current one.", session.History);

            document.LeaveViewport();
            Run(session, "LAYVPI");
            Assert.Equal("LAYVPI works in a viewport: enter one (MSPACE) first.", session.History.Last());
        }

        [Fact]
        public void Vplayer_Color_OverridesAciTrueColorAndStandardName_AndRefusesBadInputs()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out string second);
            // Add a second layout with its own viewport to verify All affects viewports across all layouts.
            Run(session, "SETVAR", "LAYOUTCREATEVIEWPORT", "0"); // LAYOUTCREATEVIEWPORT 1 gives a new layout a viewport of its own; this test adds its viewport itself, on an empty layout.
            Run(session, "LAYOUT", "N", "Layout2");
            document.CurrentSpace = document.Spaces.Single(s => s.Name == "Layout2");
            Run(session, "MV", P(10, 10), P(100, 100));
            string otherLayoutVp = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number != 1).Handle;
            document.CurrentSpace = document.Spaces[1];
            Assert.True(document.EnterViewport(first));

            Run(session, "VPLAYER", "C");
            Assert.Equal("New color [Truecolor/COlorbook] :", session.PromptText);

            Run(session, "0");
            Assert.Equal("Invalid color number.", session.History.Last());
            Assert.Equal("New color [Truecolor/COlorbook] :", session.PromptText);

            Run(session, "256");
            Assert.Equal("Invalid color number.", session.History.Last());

            Run(session, "abc");
            Assert.Equal("A color number or standard color name is required.", session.History.Last());

            Run(session, "bylayer");
            Assert.Equal("Invalid color.", session.History.Last());

            Run(session, "T");
            Assert.Equal("Red,Green,Blue:", session.PromptText);
            Run(session, "999,0,0");
            Assert.Equal("Invalid color.  Type three comma separated values from 0 to 255.", session.History.Last());
            Assert.Equal("Red,Green,Blue:", session.PromptText);

            Run(session, "10,20,30");
            Assert.Equal(
                "Enter layer name(s) to receive VP property override or <specify layers by object selection>:",
                session.PromptText
            );
            Run(session, "DIM");
            Assert.Equal("Specify viewport(s) [All/Select/Current/eXcept current] <Current>:", session.PromptText);
            Run(session, "C");

            DxfLayerViewportProperties inFirst = Dim(document)
                .GetViewportOverrides(Entity<DxfViewport>(document, first));
            Assert.True(inFirst.IsColorOverridden);
            Assert.True(inFirst.Color.IsByColor);
            Assert.Equal(10, inFirst.Color.Red);
            Assert.Equal(20, inFirst.Color.Green);
            Assert.Equal(30, inFirst.Color.Blue);
            Assert.False(Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, second)).IsColorOverridden);

            // Standard color name on All viewports across all layouts (including Layout2).
            Run(session, "C", "red", "DIM", "A");
            Assert.Equal(1, Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, first)).Color.ColorIndex);
            Assert.Equal(1, Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, second)).Color.ColorIndex);
            Assert.Equal(
                1,
                Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, otherLayoutVp)).Color.ColorIndex
            );

            // Object selection on Enter at layer prompt, plus Colorbook refusal and Enter on New color.
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;
            Run(session, "C", "5", Enter);
            Assert.Equal("Select objects:", session.PromptText);
            Run(session, new[] { line }, Enter, "C");
            Assert.Equal(5, Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, first)).Color.ColorIndex);

            Run(session, "C", "CO");
            Assert.Contains("Color books are not available here.", session.History);
            Run(session, "C", Enter, Enter);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Vplayer_Ltype_OverridesLoadedAndBuiltInLinetypes_ListsWithQuestionMark_AndIgnoresUnknown()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out string second);
            CadLinetypeDefinition dashed = CadLinetypeFile.BuiltIn.First(l => l.Name == "DASHED");
            Assert.True(
                CadLinetypes.Load(document, new[] { dashed }, CadLinetypeFile.BuiltInName, "LINETYPE").Result.Succeeded
            );
            Assert.True(document.EnterViewport(first));

            Run(session, "VPLAYER", "L");
            Assert.Equal("Enter loaded linetype name or [?] <Continuous>:", session.PromptText);

            // ? lists loaded linetypes and returns to the main VPLAYER prompt.
            Run(session, "?");
            Assert.Equal("Enter linetype name(s) to list <*>:", session.PromptText);
            Run(session, Enter);
            Assert.Contains("Loaded linetypes:", session.History);
            Assert.Contains(session.History, l => l.StartsWith("\"DASHED\""));
            Assert.Equal(
                "Enter an option [?/Color/Ltype/LWeight/TRansparency/Freeze/Thaw/Reset/reMoveoverrides/Newfrz/Vpvisdflt]:",
                session.PromptText
            );

            // ByLayer / ByBlock refused and re-asked.
            Run(session, "L", "bylayer");
            Assert.Equal("Invalid linetype name.", session.History.Last());
            Assert.Equal("Enter loaded linetype name or [?] <Continuous>:", session.PromptText);
            Run(session, "byblock");
            Assert.Equal("Invalid linetype name.", session.History.Last());

            // Unknown linetype in neither the drawing nor acad.lin returns silently to the main prompt without overriding.
            int historyBeforeUnknown = session.History.Count;
            Run(session, "NOSUCH");
            Assert.Equal(historyBeforeUnknown + 1, session.History.Count);
            Assert.EndsWith("NOSUCH", session.History.Last());
            Assert.Equal(
                "Enter an option [?/Color/Ltype/LWeight/TRansparency/Freeze/Thaw/Reset/reMoveoverrides/Newfrz/Vpvisdflt]:",
                session.PromptText
            );
            Assert.False(document.Database.LinetypeTable.Has("NOSUCH"));
            Assert.False(Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, first)).IsLinetypeOverridden);

            // Built-in linetype not yet in the drawing is loaded from acad.lin and applied as override.
            Assert.False(document.Database.LinetypeTable.Has("CENTER"));
            Run(session, "L", "CENTER");
            Assert.Equal(
                "Enter layer name(s) to receive VP property override or <specify layers by object selection>:",
                session.PromptText
            );
            Run(session, "DIM", "C");
            Assert.True(document.Database.LinetypeTable.Has("CENTER"));
            DxfLayerViewportProperties inFirst = Dim(document)
                .GetViewportOverrides(Entity<DxfViewport>(document, first));
            Assert.True(inFirst.IsLinetypeOverridden);
            Assert.Equal("CENTER", inFirst.Linetype);

            // Loaded linetype on Current, Continuous on eXcept current (X), DASHED on Select (S).
            Run(session, "L", "dashed", "DIM", "C");
            inFirst = Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, first));
            Assert.True(inFirst.IsLinetypeOverridden);
            Assert.Equal("DASHED", inFirst.Linetype);

            Run(session, "L", Enter, "DIM", "X");
            DxfLayerViewportProperties inSecond = Dim(document)
                .GetViewportOverrides(Entity<DxfViewport>(document, second));
            Assert.True(inSecond.IsLinetypeOverridden);
            Assert.Equal("Continuous", inSecond.Linetype);
            Assert.Equal("DASHED", inFirst.Linetype);

            Run(session, "L", "DASHED", "DIM", "S");
            Assert.Equal("Select objects:", session.PromptText);
            Run(session, new[] { second }, Enter, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("DASHED", Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, second)).Linetype);
        }

        [Fact]
        public void Vplayer_LWeight_OverridesExactDefaultAndRoundedWidths_AndRefusesBadInputs()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out string second);
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;
            Assert.True(document.EnterViewport(first));

            Run(session, "VPLAYER", "LW");
            Assert.Equal("Enter lineweight (0.0mm - 2.11mm):", session.PromptText);

            Run(session, "bylayer");
            Assert.Equal("Invalid weight.", session.History.Last());
            Run(session, "byblock");
            Assert.Equal("Invalid weight.", session.History.Last());
            Run(session, "abc");
            Assert.Equal("A weight in lineweight units is required.", session.History.Last());
            Run(session, "0.50mm");
            Assert.Equal("A weight in lineweight units is required.", session.History.Last());
            Run(session, "-1");
            Assert.Equal("Invalid lweight number.", session.History.Last());

            // Non-standard positive width rounds to nearest valid value.
            Run(session, "0.99");
            Assert.Equal("Lineweight rounded to nearest valid value of 1.00 mm", session.History.Last());
            Run(session, "DIM", "C");
            Assert.Equal(
                DxfLineWeight.LineWeight100,
                Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, first)).LineWeight
            );

            // Default width override on second viewport.
            Run(session, "LW", "Default", "DIM", "X");
            DxfLayerViewportProperties inSecond = Dim(document)
                .GetViewportOverrides(Entity<DxfViewport>(document, second));
            Assert.True(inSecond.IsLineWeightOverridden);
            Assert.Equal(DxfLineWeight.ByLineWeightDefault, inSecond.LineWeight);

            // Exact 0.50 width updates display list.
            Run(session, "LW", "0.50", "DIM", "C", "LW", Enter, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(
                DxfLineWeight.LineWeight050,
                Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, first)).LineWeight
            );
            Assert.Equal(0.5, Drawn(document, first).Model.Items.Single(i => i.Handle == line).Style.LineWeight);
        }

        [Fact]
        public void Vplayer_Transparency_OverridesAlpha_AndRefusesOutOfRange()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out string second);
            Assert.True(document.EnterViewport(first));

            Run(session, "VPLAYER", "TR");
            Assert.Equal("Enter transparency value (0-90):", session.PromptText);

            Run(session, "-1");
            Assert.Equal("Requires an integer between 0 and 90.", session.History.Last());
            Run(session, "91");
            Assert.Equal("Requires an integer between 0 and 90.", session.History.Last());
            Run(session, "abc");
            Assert.Equal("Requires an integer between 0 and 90.", session.History.Last());

            Run(session, "40", "DIM", "C", "TR", Enter, Enter);
            Assert.False(session.IsRunning);

            DxfLayerViewportProperties inFirst = Dim(document)
                .GetViewportOverrides(Entity<DxfViewport>(document, first));
            Assert.True(inFirst.IsTransparencyOverridden);
            // 40% transparency => alpha 153 => DXF 440 value 33554585, matching AutoCAD 2021.
            Assert.Equal((byte)153, inFirst.Transparency.Alpha);
            var alphaXrec = (DxfXrecord)Dim(document).ExtensionDictionary.GetAt("ADSK_XREC_LAYER_ALPHA_OVR");
            Assert.Contains(alphaXrec.Data, tv => tv.TypeCode == 440 && tv.Value == "33554585");
            Assert.False(
                Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, second)).IsTransparencyOverridden
            );
        }

        [Fact]
        public void Vplayer_RemoveOverrides_ClearsOnePropertyOrAll_PerLayerAndViewport_WithoutThawingFrozen()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out string second);
            CadLinetypeDefinition dashed = CadLinetypeFile.BuiltIn.First(l => l.Name == "DASHED");
            Assert.True(
                CadLinetypes.Load(document, new[] { dashed }, CadLinetypeFile.BuiltInName, "LINETYPE").Result.Succeeded
            );
            Assert.True(document.EnterViewport(first));

            Run(
                session,
                "VPLAYER",
                "C",
                "1",
                "0,DIM",
                "A",
                "L",
                "DASHED",
                "DIM",
                "A",
                "LW",
                "0.50",
                "DIM",
                "A",
                "TR",
                "40",
                "DIM",
                "A",
                "F",
                "DIM",
                "A",
                Enter
            );

            // Check reMoveoverrides prompt, invalid keyword & Enter refusal.
            Run(session, "VPLAYER", "M");
            Assert.Equal("Enter an option [Color/Ltype/LWeight/PStyle/TRansparency/All]:", session.PromptText);
            Run(session, "XYZ");
            Assert.Equal("Invalid option keyword.", session.History.Last());
            Run(session, Enter);
            Assert.Equal("Invalid option keyword.", session.History.Last());

            // PStyle on CTB drawing succeeds silently without touching other overrides.
            Run(session, "P", "DIM", "C");
            DxfLayerViewportProperties dimFirst = Dim(document)
                .GetViewportOverrides(Entity<DxfViewport>(document, first));
            DxfLayerViewportProperties dimSecond = Dim(document)
                .GetViewportOverrides(Entity<DxfViewport>(document, second));
            DxfLayerViewportProperties zeroFirst = document
                .Database.LayerTable["0"]
                .GetViewportOverrides(Entity<DxfViewport>(document, first));
            Assert.True(dimFirst.IsColorOverridden);

            // Removing Color on DIM in Current leaves Ltype/LWeight/TRansparency in Current, Color in second, and Color on 0.
            Run(session, "M", "C", "DIM", "C");
            Assert.False(dimFirst.IsColorOverridden);
            Assert.True(dimFirst.IsLinetypeOverridden);
            Assert.True(dimFirst.IsLineWeightOverridden);
            Assert.True(dimFirst.IsTransparencyOverridden);
            Assert.True(dimSecond.IsColorOverridden);
            Assert.True(zeroFirst.IsColorOverridden);

            // Remove Ltype, LWeight, TRansparency individually in Current; VP Freeze stays frozen.
            Run(session, "M", "L", "DIM", "C", "M", "LW", "DIM", "C", "M", "TR", "DIM", "C");
            Assert.False(Dim(document).HasViewportOverrides(Entity<DxfViewport>(document, first)));
            Assert.True(FrozenIn(document, first));

            // Remove All on DIM in eXcept current (second); second is cleared while VP Freeze stays frozen.
            Run(session, "M", "A", "DIM", "X");
            Assert.False(Dim(document).HasViewportOverrides(Entity<DxfViewport>(document, second)));
            Assert.True(FrozenIn(document, second));
            Assert.True(zeroFirst.IsColorOverridden);

            // Remove All on 0 in All viewports.
            Run(session, "M", "A", "0", "A", Enter);
            Assert.False(session.IsRunning);
            Assert.False(document.Database.LayerTable["0"].HasOverrides);
        }

        [Fact]
        public void Vplayer_MultipleOverrideAndRemoveOptions_AreOneUndoStep()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out string second);
            CadLinetypeDefinition dashed = CadLinetypeFile.BuiltIn.First(l => l.Name == "DASHED");
            Assert.True(
                CadLinetypes.Load(document, new[] { dashed }, CadLinetypeFile.BuiltInName, "LINETYPE").Result.Succeeded
            );
            Assert.True(document.EnterViewport(first));

            Run(
                session,
                "VPLAYER",
                "C",
                "3",
                "DIM",
                "A",
                "L",
                "DASHED",
                "DIM",
                "C",
                "LW",
                "0.35",
                "DIM",
                "C",
                "TR",
                "50",
                "DIM",
                "C",
                "M",
                "C",
                "DIM",
                "C",
                Enter
            );

            Assert.Equal("VPLAYER", document.NextUndo.Name);
            DxfLayerViewportProperties dimFirst = Dim(document)
                .GetViewportOverrides(Entity<DxfViewport>(document, first));
            DxfLayerViewportProperties dimSecond = Dim(document)
                .GetViewportOverrides(Entity<DxfViewport>(document, second));
            Assert.False(dimFirst.IsColorOverridden);
            Assert.True(dimFirst.IsLinetypeOverridden);
            Assert.True(dimFirst.IsLineWeightOverridden);
            Assert.True(dimFirst.IsTransparencyOverridden);
            Assert.True(dimSecond.IsColorOverridden);

            // One Undo clears the entire VPLAYER run.
            Assert.True(document.Undo());
            Assert.False(Dim(document).HasOverrides);

            // One Redo restores it.
            Assert.True(document.Redo());
            Assert.False(Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, first)).IsColorOverridden);
            Assert.True(Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, first)).IsLinetypeOverridden);
            Assert.True(
                Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, first)).IsLineWeightOverridden
            );
            Assert.True(
                Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, first)).IsTransparencyOverridden
            );
            Assert.Equal(3, Dim(document).GetViewportOverrides(Entity<DxfViewport>(document, second)).Color.ColorIndex);
        }

        [Fact]
        public void Vplayer_Overrides_RoundTripThroughDxfAndDwg()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out string second);
            CadLinetypeDefinition dashed = CadLinetypeFile.BuiltIn.First(l => l.Name == "DASHED");
            Assert.True(
                CadLinetypes.Load(document, new[] { dashed }, CadLinetypeFile.BuiltInName, "LINETYPE").Result.Succeeded
            );
            Assert.True(document.EnterViewport(first));

            Run(
                session,
                "VPLAYER",
                "C",
                "1",
                "DIM",
                "C",
                "C",
                "T",
                "10,20,30",
                "DIM",
                "X",
                "L",
                "DASHED",
                "DIM",
                "C",
                "LW",
                "0.50",
                "DIM",
                "C",
                "TR",
                "40",
                "DIM",
                "C",
                "C",
                "2",
                "0",
                "C",
                "M",
                "C",
                "0",
                "C",
                Enter
            );

            string stem = Path.Combine(Path.GetTempPath(), "vpl2-" + Guid.NewGuid().ToString("N"));
            string dxfPath = stem + ".dxf";
            string dwgPath = stem + ".dwg";

            try
            {
                document.SaveAs(dxfPath);
                document.SaveAs(dwgPath);

                foreach (string path in new[] { dxfPath, dwgPath })
                {
                    CadDocument reopened = CadDocument.Open(path);
                    DxfLayerTableRecord dim = reopened.Database.LayerTable["DIM"];
                    DxfLayerTableRecord zero = reopened.Database.LayerTable["0"];
                    DxfViewport vp1 = Entity<DxfViewport>(reopened, first);
                    DxfViewport vp2 = Entity<DxfViewport>(reopened, second);

                    DxfLayerViewportProperties ov1 = dim.GetViewportOverrides(vp1);
                    Assert.True(ov1.IsColorOverridden);
                    Assert.Equal(1, ov1.Color.ColorIndex);
                    Assert.True(ov1.IsLinetypeOverridden);
                    Assert.Equal("DASHED", ov1.Linetype);
                    Assert.True(ov1.IsLineWeightOverridden);
                    Assert.Equal(DxfLineWeight.LineWeight050, ov1.LineWeight);
                    Assert.True(ov1.IsTransparencyOverridden);
                    Assert.Equal((byte)153, ov1.Transparency.Alpha);

                    DxfLayerViewportProperties ov2 = dim.GetViewportOverrides(vp2);
                    Assert.True(ov2.IsColorOverridden);
                    Assert.True(ov2.Color.IsByColor);
                    Assert.Equal(10, ov2.Color.Red);
                    Assert.Equal(20, ov2.Color.Green);
                    Assert.Equal(30, ov2.Color.Blue);
                    Assert.False(ov2.IsLinetypeOverridden);
                    Assert.False(ov2.IsLineWeightOverridden);
                    Assert.False(ov2.IsTransparencyOverridden);

                    Assert.False(zero.HasOverrides);
                }
            }
            finally
            {
                if (File.Exists(dxfPath))
                {
                    File.Delete(dxfPath);
                }

                if (File.Exists(dwgPath))
                {
                    File.Delete(dwgPath);
                }
            }
        }
    }
}
