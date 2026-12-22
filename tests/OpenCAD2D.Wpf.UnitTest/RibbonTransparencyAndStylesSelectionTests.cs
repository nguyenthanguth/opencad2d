using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Properties transparency (U12-05) and the four annotation style boxes (U12-06: text, dimension, multileader and table)
    /// follow the selection through <see cref="MainViewModel"/> alone (no window, no clipboard, isolated settings).
    /// </summary>
    public sealed class RibbonTransparencyAndStylesSelectionTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Opened(DxfDatabase db, string name = "u12c.dxf")
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(_folder.Write(name, db)));
            return model;
        }

        private static void Run(MainViewModel model, params string[] lines)
        {
            foreach (string line in lines)
            {
                model.Execute(line);
            }
        }

        private static string TransparencyOf(MainViewModel model, string handle) =>
            CadProperties.TransparencyText(model.Document.FindEntity(handle).Transparency);

        private static string StyleOf(MainViewModel model, string handle)
        {
            DxfEntity entity = model.Document.FindEntity(handle);

            switch (entity)
            {
                case DxfDBText text:
                    return text.TextStyleName;
                case DxfMText mtext:
                    return mtext.TextStyleName;
                case DxfDimension dim:
                    return dim.DimensionStyleName;
                case DxfLeader leader:
                    return leader.DimensionStyleName;
                case DxfTolerance tolerance:
                    return tolerance.DimensionStyleName;
                case DxfMLeader mleader:
                    return mleader.MLeaderStyle;
                case DxfTable table:
                    return table.TableStyleName;
                default:
                    throw new InvalidOperationException("Unexpected entity kind: " + entity.GetType().Name);
            }
        }

        // ---- U12-05: Properties transparency follows the selection ----

        [Fact]
        public void TheDimensionStyleBox_ShowsTheChildASelectedDimensionIsDrawnIn()
        {
            var db = new DxfDatabase("AC1027");
            db.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "Arch" });
            db.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "Arch$0" });
            var dimension = new DxfRotatedDimension
            {
                XLine1Point = new GeoPoint3(0, 0, 0),
                XLine2Point = new GeoPoint3(100, 0, 0),
                DimLinePoint = new GeoPoint3(100, 20, 0),
                DimensionStyleName = "Arch$0",
            };
            var block = new DxfBlockTableRecord { Name = "*D" };
            db.BlockTable.Add(block);
            dimension.DimBlock = block;
            db.ModelSpace.AppendEntity(dimension);

            MainViewModel model = Opened(db, "dim-style-child.dxf");
            Assert.DoesNotContain("Arch$0", model.DimStyleNames);
            string handle = model.Document.ModelSpace.Block.OfType<DxfRotatedDimension>().Single().Handle;
            model.Document.Selection.Set(new[] { handle });

            Assert.Equal("Arch$0", model.CurrentDimStyle);
            Assert.Contains("Arch$0", model.DimStyleNames);
            Assert.Contains(model.DimStyleItems, i => i.Name == "Arch$0");
        }

        [Fact]
        public void Transparency_WithSelection_ShowsSharedOrBlank_AppliesInOneUndoStep_AndLeavesCetransparencyAlone()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
            var first = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0))
            {
                Transparency = new DxfTransparency((byte)Math.Floor(255.0 * 65 / 100.0)), // 35%
            };
            var second = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(100, 20, 0))
            {
                Transparency = new DxfTransparency((byte)Math.Floor(255.0 * 30 / 100.0)), // 70%
            };
            var locked = new DxfLine(new GeoPoint3(0, 40, 0), new GeoPoint3(100, 40, 0))
            {
                Layer = "LOCKED",
                Transparency = DxfTransparency.ByLayer,
            };
            db.ModelSpace.AppendEntity(first);
            db.ModelSpace.AppendEntity(second);
            db.ModelSpace.AppendEntity(locked);
            MainViewModel model = Opened(db, "transparency-selection.dxf");
            string h1 = first.Handle;
            string h2 = second.Handle;
            string hLocked = locked.Handle;

            // Nothing selected: shows and sets CETRANSPARENCY, leaving objects untouched.
            model.CurrentTransparency = "20";
            Assert.Equal("20", model.CurrentTransparency);
            Assert.Equal("20", CadProperties.TransparencyText(model.Document.Database.Cetransparency));
            Assert.Equal("35", TransparencyOf(model, h1));
            Assert.Equal("70", TransparencyOf(model, h2));

            // One object selected with a non-multiple-of-10 value (35): box shows it and options list includes it.
            var raised = new List<string>();
            model.PropertyChanged += (s, e) => raised.Add(e.PropertyName);
            model.Document.Selection.Set(new[] { h1 });

            Assert.Contains(nameof(MainViewModel.CurrentTransparencyOptions), raised);
            Assert.Contains(nameof(MainViewModel.CurrentTransparency), raised);
            Assert.Equal("35", model.CurrentTransparency);
            Assert.Contains("35", model.CurrentTransparencyOptions);

            // Pick applies to the selected object only, in one undo step; CETRANSPARENCY stays 20.
            model.CurrentTransparency = "50";
            Assert.Equal("50", model.CurrentTransparency);
            Assert.Equal("50", TransparencyOf(model, h1));
            Assert.Equal("70", TransparencyOf(model, h2));
            Assert.Equal("20", CadProperties.TransparencyText(model.Document.Database.Cetransparency));

            Assert.True(model.Document.Undo());
            Assert.Equal("35", TransparencyOf(model, h1));
            Assert.Equal("35", model.CurrentTransparency);
            Assert.Equal("20", CadProperties.TransparencyText(model.Document.Database.Cetransparency));

            // Mixed selection: box is blank (null), options do not throw, pick applies to all in one undo step.
            model.Document.Selection.Set(new[] { h1, h2 });
            Assert.Null(model.CurrentTransparency);
            Assert.NotEmpty(model.CurrentTransparencyOptions);

            model.CurrentTransparency = "40";
            Assert.Equal("40", model.CurrentTransparency);
            Assert.Equal("40", TransparencyOf(model, h1));
            Assert.Equal("40", TransparencyOf(model, h2));
            Assert.Equal("20", CadProperties.TransparencyText(model.Document.Database.Cetransparency));

            Assert.True(model.Document.Undo());
            Assert.Equal("35", TransparencyOf(model, h1));
            Assert.Equal("70", TransparencyOf(model, h2));
            Assert.Null(model.CurrentTransparency);

            // Agreeing selection shows the shared transparency.
            Assert.True(CadPropertyEditor.Set(model.Document, new[] { h2 }, "Transparency", "35").Succeeded);
            model.Document.Selection.Set(new[] { h1, h2 });
            Assert.Equal("35", model.CurrentTransparency);

            // Locked layer refuses on the command line and keeps the value.
            model.Document.Selection.Set(new[] { hLocked });
            model.CurrentTransparency = "60";
            Assert.Equal("ByLayer", model.CurrentTransparency);
            Assert.Equal("ByLayer", TransparencyOf(model, hLocked));
            Assert.Contains("locked", model.History.Last());

            // Escape clears selection and brings CETRANSPARENCY back.
            model.Escape();
            Assert.Empty(model.Document.Selection.Handles);
            Assert.Equal("20", model.CurrentTransparency);
        }

        // ---- U12-06: The four style boxes follow the selection ----

        [Fact]
        public void TextStyleBox_FollowsTextMTextAndAttdefSelection_IgnoresOtherKinds_AndRestylesInOneUndoStep()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Notes", FileName = "txt" });
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Title", FileName = "txt" });
            db.Textstyle = "Standard";

            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Layer = "LOCKED" };
            var text = new DxfDBText
            {
                TextString = "A",
                Height = 2.5,
                TextStyleName = "Notes",
                Position = new GeoPoint3(0, 10, 0),
            };
            var mtext = new DxfMText
            {
                Contents = "B",
                TextHeight = 2.5,
                TextStyleName = "Title",
                Location = new GeoPoint3(0, 20, 0),
            };
            var attdef = new DxfAttributeDefinition
            {
                Tag = "ID",
                Prompt = "ID",
                TextString = "1",
                Height = 2.5,
                TextStyleName = "Notes",
                Position = new GeoPoint3(0, 30, 0),
            };
            var lockedText = new DxfDBText
            {
                TextString = "L",
                Height = 2.5,
                TextStyleName = "Notes",
                Layer = "LOCKED",
                Position = new GeoPoint3(0, 40, 0),
            };
            db.ModelSpace.AppendEntity(line);
            db.ModelSpace.AppendEntity(text);
            db.ModelSpace.AppendEntity(mtext);
            db.ModelSpace.AppendEntity(attdef);
            db.ModelSpace.AppendEntity(lockedText);

            MainViewModel model = Opened(db, "text-style-selection.dxf");
            string hLine = line.Handle;
            string hText = text.Handle;
            string hMText = mtext.Handle;
            string hAttdef = attdef.Handle;
            string hLocked = lockedText.Handle;

            // Nothing selected: shows current text style.
            Assert.Equal("Standard", model.CurrentTextStyle);

            // Selection of another kind only (Line): falls back to current style and picking sets current style.
            model.Document.Selection.Set(new[] { hLine });
            Assert.Equal("Standard", model.CurrentTextStyle);
            model.CurrentTextStyle = "Title";
            Assert.Equal("Title", model.CurrentTextStyle);
            Assert.Equal("Title", CadTextStyleEditor.Current(model.Document.Database));
            Assert.True(model.Document.Undo());
            Assert.Equal("Standard", CadTextStyleEditor.Current(model.Document.Database));

            // Agreeing Text + Attdef + Line (even with Line on a locked layer): shows Notes, restyles only texts.
            var raised = new List<string>();
            model.PropertyChanged += (s, e) => raised.Add(e.PropertyName);
            model.Document.Selection.Set(new[] { hLine, hText, hAttdef });

            Assert.Contains(nameof(MainViewModel.TextStyleItems), raised);
            Assert.Contains(nameof(MainViewModel.CurrentTextStyle), raised);
            Assert.Equal("Notes", model.CurrentTextStyle);
            Assert.Equal("Notes", Assert.Single(model.TextStyleItems, i => i.IsCurrent).Name);

            model.CurrentTextStyle = "Title";
            Assert.Equal("Title", model.CurrentTextStyle);
            Assert.Equal("Title", StyleOf(model, hText));
            Assert.Equal("Title", StyleOf(model, hAttdef));
            Assert.Equal("Standard", CadTextStyleEditor.Current(model.Document.Database));

            Assert.True(model.Document.Undo());
            Assert.Equal("Notes", StyleOf(model, hText));
            Assert.Equal("Notes", StyleOf(model, hAttdef));
            Assert.Equal("Notes", model.CurrentTextStyle);

            // Mixed Text (Notes) + MText (Title) while $TEXTSTYLE is Standard: blank box, no ticked item, pick Notes
            // restyles both in one undo step and leaves $TEXTSTYLE on Standard (different from the picked style).
            model.Document.Selection.Set(new[] { hText, hMText });
            Assert.Null(model.CurrentTextStyle);
            Assert.DoesNotContain(model.TextStyleItems, i => i.IsCurrent);

            model.CurrentTextStyle = "Notes";
            Assert.Equal("Notes", model.CurrentTextStyle);
            Assert.Equal("Notes", StyleOf(model, hText));
            Assert.Equal("Notes", StyleOf(model, hMText));
            Assert.Equal("Standard", CadTextStyleEditor.Current(model.Document.Database));

            Assert.True(model.Document.Undo());
            Assert.Equal("Notes", StyleOf(model, hText));
            Assert.Equal("Title", StyleOf(model, hMText));
            Assert.Null(model.CurrentTextStyle);

            // Manage item with selection requests STYLE dialog without restyling.
            string requested = null;
            model.StyleDialogRequested += (s, name) => requested = name;
            model.Document.Selection.Set(new[] { hText });
            model.CurrentTextStyle = MainViewModel.ManageTextStyles;
            Assert.Equal("STYLE", requested);
            Assert.Equal("Notes", StyleOf(model, hText));
            Assert.Equal("Notes", model.CurrentTextStyle);

            // Locked text refuses on command line and keeps its style.
            model.Document.Selection.Set(new[] { hLocked });
            model.CurrentTextStyle = "Title";
            Assert.Equal("Notes", StyleOf(model, hLocked));
            Assert.Equal("Notes", model.CurrentTextStyle);
            Assert.Contains("locked", model.History.Last());

            // Escape restores current text style.
            model.Escape();
            Assert.Equal("Standard", model.CurrentTextStyle);
        }

        [Fact]
        public void DimStyleBox_FollowsDimensionLeaderAndToleranceSelection_IgnoresOtherKinds_AndRestylesInOneUndoStep()
        {
            var db = new DxfDatabase("AC1027");
            if (!db.DimStyleTable.Has("ISO-25"))
            {
                db.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "ISO-25" });
            }

            db.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "Arch" });
            db.Dimstyle = "Standard";

            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var leader = new DxfLeader { DimensionStyleName = "Arch" };
            leader.AppendVertex(new GeoPoint3(0, 40, 0));
            leader.AppendVertex(new GeoPoint3(20, 60, 0));
            var tolerance = new DxfTolerance
            {
                Location = new GeoPoint3(0, 80, 0),
                DimensionStyleName = "ISO-25",
                Text = "{\\Fgdt;j}%%v0.1",
            };
            db.ModelSpace.AppendEntity(line);
            db.ModelSpace.AppendEntity(leader);
            db.ModelSpace.AppendEntity(tolerance);

            MainViewModel model = Opened(db, "dim-style-selection.dxf");
            Run(model, "DLI", "0,0", "100,0", "50,20");
            string hDim = model.Document.ModelSpace.Block.OfType<DxfRotatedDimension>().Single().Handle;
            Assert.True(CadPropertyEditor.Set(model.Document, new[] { hDim }, "Dim style", "ISO-25").Succeeded);
            string hLine = line.Handle;
            string hLeader = leader.Handle;
            string hTol = tolerance.Handle;

            Assert.Equal("Standard", model.CurrentDimStyle);

            // Agreeing Dimension + Tolerance + unrelated Line: shows ISO-25.
            model.Document.Selection.Set(new[] { hLine, hDim, hTol });
            Assert.Equal("ISO-25", model.CurrentDimStyle);

            // Mixed Dimension (ISO-25) + Leader (Arch) + Line: blank box, pick restyles all three in one undo step.
            model.Document.Selection.Set(new[] { hLine, hDim, hLeader, hTol });
            Assert.Null(model.CurrentDimStyle);

            // Manage item while mixed requests DIMSTYLE without restyling and keeps the blank box.
            string requested = null;
            model.StyleDialogRequested += (s, name) => requested = name;
            model.CurrentDimStyle = MainViewModel.ManageDimensionStyles;
            Assert.Equal("DIMSTYLE", requested);
            Assert.Null(model.CurrentDimStyle);
            Assert.Equal("ISO-25", StyleOf(model, hDim));

            model.CurrentDimStyle = "Arch";
            Assert.Equal("Arch", model.CurrentDimStyle);
            Assert.Equal("Arch", StyleOf(model, hDim));
            Assert.Equal("Arch", StyleOf(model, hLeader));
            Assert.Equal("Arch", StyleOf(model, hTol));
            Assert.Equal("Standard", CadDimStyleEditor.Current(model.Document.Database));

            Assert.True(model.Document.Undo());
            Assert.Equal("ISO-25", StyleOf(model, hDim));
            Assert.Equal("Arch", StyleOf(model, hLeader));
            Assert.Equal("ISO-25", StyleOf(model, hTol));
            Assert.Null(model.CurrentDimStyle);

            // Line alone falls back to current dim style and picking sets current dim style.
            model.Document.Selection.Set(new[] { hLine });
            Assert.Equal("Standard", model.CurrentDimStyle);
            model.CurrentDimStyle = "Arch";
            Assert.Equal("Arch", CadDimStyleEditor.Current(model.Document.Database));
            Assert.Equal("ISO-25", StyleOf(model, hDim));

            // Escape keeps current dim style.
            model.Escape();
            Assert.Equal("Arch", model.CurrentDimStyle);
        }

        [Fact]
        public void SearchContentDimStyle_WithDimensionsSelected_SetsCurrentDimStyle_AndLeavesSelectedDimensionsAlone()
        {
            var db = new DxfDatabase("AC1027");
            db.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "Arch" });
            db.Dimstyle = "Standard";

            MainViewModel model = Opened(db, "search-content-dimstyle.dxf");

            if (model.DynamicInput.IsOn)
            {
                model.RunKey("F12");
            }

            Run(model, "DLI", "0,0", "100,0", "50,20");
            string hDim = model.Document.ModelSpace.Block.OfType<DxfRotatedDimension>().Single().Handle;
            Assert.Equal("Standard", StyleOf(model, hDim));
            Assert.Equal("Standard", CadDimStyleEditor.Current(model.Document.Database));

            // Dimension on Standard is selected; Search Content "Dim Style" -> Arch sets $DIMSTYLE without restyling it.
            model.Document.Selection.Set(new[] { hDim });
            model.CommandText = "Arch";
            model.ShowSuggestions();
            CommandSuggestionViewModel arch = model.Suggestions.Single(r =>
                r.ContentType == "Dim Style" && r.Name == "Arch"
            );
            Assert.True(model.RunSuggestion(arch));

            Assert.Equal("Arch", CadDimStyleEditor.Current(model.Document.Database));
            Assert.Equal("Standard", StyleOf(model, hDim));
            Assert.Equal("Standard", model.CurrentDimStyle);

            // Even when the selected dimension is already on Arch while $DIMSTYLE is Standard, Search Content still sets $DIMSTYLE.
            Assert.True(CadDimStyleEditor.SetCurrent(model.Document, "Standard").Succeeded);
            Assert.True(CadPropertyEditor.Set(model.Document, new[] { hDim }, "Dim style", "Arch").Succeeded);
            model.Document.Selection.Set(new[] { hDim });
            Assert.Equal("Arch", model.CurrentDimStyle);
            Assert.Equal("Standard", CadDimStyleEditor.Current(model.Document.Database));

            model.CommandText = "Arch";
            model.ShowSuggestions();
            arch = model.Suggestions.Single(r => r.ContentType == "Dim Style" && r.Name == "Arch");
            Assert.True(model.RunSuggestion(arch));

            Assert.Equal("Arch", CadDimStyleEditor.Current(model.Document.Database));
            Assert.Equal("Arch", StyleOf(model, hDim));
        }

        [Fact]
        public void MLeaderStyleBox_FollowsMLeaderSelection_IgnoresOtherKinds_AndRestylesInOneUndoStep()
        {
            var db = new DxfDatabase("AC1027");
            MainViewModel model = Opened(db, "mleader-style-selection.dxf");

            // Create two multileader styles and two multileaders + a line.
            CadMLeaderStyleEditor.AddStandard(model.Document);
            Assert.True(CadMLeaderStyleEditor.Add(model.Document, "Callout", "Standard").Succeeded);
            Assert.True(CadMLeaderStyleEditor.Add(model.Document, "Detail", "Standard").Succeeded);
            Assert.True(CadMLeaderStyleEditor.SetCurrent(model.Document, "Standard").Succeeded);

            Run(model, "LINE", "0,0", "100,0", "");
            Run(model, "MLEADER", "0,20", "30,40", "One");
            Run(model, "MLEADER", "0,60", "30,80", "Two");

            string hLine = model.Document.ModelSpace.Block.OfType<DxfLine>().Single().Handle;
            List<string> mleaders = model.Document.ModelSpace.Block.OfType<DxfMLeader>().Select(m => m.Handle).ToList();
            Assert.Equal(2, mleaders.Count);
            string h1 = mleaders[0];
            string h2 = mleaders[1];
            Assert.True(CadPropertyEditor.Set(model.Document, new[] { h1 }, "Multileader style", "Callout").Succeeded);
            Assert.True(CadPropertyEditor.Set(model.Document, new[] { h2 }, "Multileader style", "Detail").Succeeded);
            Assert.Equal("Standard", model.CurrentMLeaderStyle);

            // Single mleader + line: shows Callout.
            model.Document.Selection.Set(new[] { hLine, h1 });
            Assert.Equal("Callout", model.CurrentMLeaderStyle);

            // Mixed mleaders: blank, pick restyles both in one undo step, CMLEADERSTYLE stays Standard.
            model.Document.Selection.Set(new[] { h1, h2 });
            Assert.Null(model.CurrentMLeaderStyle);

            model.CurrentMLeaderStyle = "Detail";
            Assert.Equal("Detail", model.CurrentMLeaderStyle);
            Assert.Equal("Detail", StyleOf(model, h1));
            Assert.Equal("Detail", StyleOf(model, h2));
            Assert.Equal("Standard", CadMLeaderStyleEditor.Current(model.Document.Database));

            Assert.True(model.Document.Undo());
            Assert.Equal("Callout", StyleOf(model, h1));
            Assert.Equal("Detail", StyleOf(model, h2));
            Assert.Null(model.CurrentMLeaderStyle);

            // Escape restores CMLEADERSTYLE.
            model.Escape();
            Assert.Equal("Standard", model.CurrentMLeaderStyle);
        }

        [Fact]
        public void TableStyleBox_FollowsTableSelection_IgnoresOtherKinds_AndRestylesInOneUndoStep()
        {
            var db = new DxfDatabase("AC1027");
            MainViewModel model = Opened(db, "table-style-selection.dxf");

            // Create two table styles, a line, and two tables.
            CadTableStyleEditor.AddStandard(model.Document);
            Assert.True(CadTableStyleEditor.Add(model.Document, "Schedule", "Standard").Succeeded);
            Assert.True(CadTableStyleEditor.Add(model.Document, "Legend", "Standard").Succeeded);
            Assert.True(CadTableStyleEditor.SetCurrent(model.Document, "Standard").Succeeded);

            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var t1 = new DxfTable(new GeoPoint3(0, 20, 0), 2, 2, 9.0, 30.0);
            var t2 = new DxfTable(new GeoPoint3(100, 20, 0), 2, 2, 9.0, 30.0);
            model.Document.ApplyEdit("AddTables", Array.Empty<CadEditRecord>(), s =>
            {
                s.Database.ModelSpace.AppendEntity(line);
                s.Database.ModelSpace.AppendEntity(t1);
                s.Database.ModelSpace.AppendEntity(t2);
            });

            string hLine = model.Document.ModelSpace.Block.OfType<DxfLine>().Single().Handle;
            List<string> tables = model.Document.ModelSpace.Block.OfType<DxfTable>().Select(t => t.Handle).ToList();
            Assert.Equal(2, tables.Count);
            string h1 = tables[0];
            string h2 = tables[1];
            Assert.True(CadPropertyEditor.Set(model.Document, new[] { h1 }, "Table style", "Schedule").Succeeded);
            Assert.True(CadPropertyEditor.Set(model.Document, new[] { h2 }, "Table style", "Legend").Succeeded);
            Assert.Equal("Standard", model.CurrentTableStyle);

            // Single table + line: shows Schedule.
            model.Document.Selection.Set(new[] { hLine, h1 });
            Assert.Equal("Schedule", model.CurrentTableStyle);

            // Mixed tables: blank, pick restyles both in one undo step, CTABLESTYLE stays Standard.
            model.Document.Selection.Set(new[] { h1, h2 });
            Assert.Null(model.CurrentTableStyle);

            model.CurrentTableStyle = "Legend";
            Assert.Equal("Legend", model.CurrentTableStyle);
            Assert.Equal("Legend", StyleOf(model, h1));
            Assert.Equal("Legend", StyleOf(model, h2));
            Assert.Equal("Standard", CadTableStyleEditor.Current(model.Document.Database));

            Assert.True(model.Document.Undo());
            Assert.Equal("Schedule", StyleOf(model, h1));
            Assert.Equal("Legend", StyleOf(model, h2));
            Assert.Null(model.CurrentTableStyle);

            // Escape restores CTABLESTYLE.
            model.Escape();
            Assert.Equal("Standard", model.CurrentTableStyle);
        }
    }
}
