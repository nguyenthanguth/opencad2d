using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit 44 rows 1, 4, 12, 13 and 19 (block units, INSUNITSDEFSOURCE/INSUNITSDEFTARGET,
    /// -BLOCK Annotative uniform scaling, -WBLOCK mOde, and redefine prompts/messages), matching AutoCAD 2021.
    /// </summary>
    public sealed class Audit44BlockUnitsAndCommandsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-a44b44a-" + Guid.NewGuid().ToString("N")
        );

        public Audit44BlockUnitsAndCommandsTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_folder))
                {
                    Directory.Delete(_folder, true);
                }
            }
            catch (IOException) { }
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadDocument MetricDoc() => CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");

        private static DxfBlockTableRecord AddUnitBlock(CadDocument document, string name, DxfUnits units)
        {
            var record = new DxfBlockTableRecord { Name = name, Units = units };
            document.Database.BlockTable.Add(record);
            record.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(1.0, 0.0, 0.0)));
            return record;
        }

        [Fact]
        public void Row01_InsunitsDefSourceAndTarget_RegisteredWithDefaultsBoundsAndLisp()
        {
            CadDocument document = MetricDoc();
            CadCommandSession session = Start(document);

            // AutoCAD 2021 defaults: INSUNITSDEFSOURCE = 1 (Inches), INSUNITSDEFTARGET = 1 (Inches), range 0..24.
            foreach (string name in new[] { "INSUNITSDEFSOURCE", "INSUNITSDEFTARGET" })
            {
                Assert.NotNull(session.Registry.FindVariable(name));
                Assert.False(string.IsNullOrWhiteSpace(CadVariableDescriptions.Of(name)));

                Run(session, name);
                Assert.Equal("Enter new value for " + name + " <1>:", session.PromptText);
                Run(session, "25");
                Assert.Contains("Requires an integer between 0 and 24.", session.History);
                Assert.Equal("Enter new value for " + name + " <1>:", session.PromptText);
                Run(session, "-1");
                Assert.Equal("Enter new value for " + name + " <1>:", session.PromptText);
                Run(session, "24");
                Assert.False(session.IsRunning);

                Run(session, "(getvar \"" + name + "\")");
                Assert.Equal("24", session.History.Last());

                Run(session, "(setvar \"" + name + "\" 0)");
                Run(session, "(getvar \"" + name + "\")");
                Assert.Equal("0", session.History.Last());

                Run(session, "(setvar \"" + name + "\" 4)");
                Run(session, "(getvar \"" + name + "\")");
                Assert.Equal("4", session.History.Last());
            }
        }

        [Fact]
        public void Row01_InsertAndMinsert_UseInsunitsDefSourceAndTarget_MatchingAutoCad2021()
        {
            CadDocument document = MetricDoc();
            AddUnitBlock(document, "BLK_IN", DxfUnits.Inches);
            AddUnitBlock(document, "BLK_UL", DxfUnits.Undefined);
            CadCommandSession session = Start(document);

            // Case A (AutoCAD 2021): INSUNITS=4 (mm), BLK_UL(0), defsrc=1 (in), deftgt=6 (m) -> 25.4
            Run(session, "INSUNITS", "4", "INSUNITSDEFSOURCE", "1", "INSUNITSDEFTARGET", "6");
            int before = session.History.Count;
            Run(session, "-INSERT", "BLK_UL", P(0, 0), "1", "1", "0");
            Assert.Contains("Units: Unitless   Conversion:   25.4000", session.History.Skip(before));
            DxfBlockReference caseA = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(25.4, caseA.ScaleFactors.X, 9);
            Assert.Equal(25.4, caseA.ScaleFactors.Y, 9);
            Assert.Equal(25.4, caseA.ScaleFactors.Z, 9);

            // Case B (AutoCAD 2021): INSUNITS=0 (ul), BLK_IN(1), defsrc=6 (m), deftgt=4 (mm) -> 25.4
            Run(session, "INSUNITS", "0", "INSUNITSDEFSOURCE", "6", "INSUNITSDEFTARGET", "4");
            before = session.History.Count;
            Run(session, "-INSERT", "BLK_IN", P(10, 0), "1", "1", "0");
            Assert.Contains("Units: Inches   Conversion:   25.4000", session.History.Skip(before));
            DxfBlockReference caseB = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(25.4, caseB.ScaleFactors.X, 9);

            // Unitless block into unitless drawing with defsrc=1 (in), deftgt=4 (mm) -> 25.4
            Run(session, "INSUNITS", "0", "INSUNITSDEFSOURCE", "1", "INSUNITSDEFTARGET", "4");
            before = session.History.Count;
            Run(session, "-INSERT", "BLK_UL", P(20, 0), "1", "1", "0");
            Assert.Contains("Units: Unitless   Conversion:   25.4000", session.History.Skip(before));
            DxfBlockReference ulIntoUl = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(25.4, ulIntoUl.ScaleFactors.X, 9);

            // Case C (AutoCAD 2021): INSUNITS=4, BLK_UL(0), defsrc=0, deftgt=4 -> 1.0
            Run(session, "INSUNITS", "4", "INSUNITSDEFSOURCE", "0", "INSUNITSDEFTARGET", "4");
            Run(session, "-INSERT", "BLK_UL", P(30, 0), "1", "1", "0");
            DxfBlockReference caseC = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(1.0, caseC.ScaleFactors.X, 9);

            // Case D (AutoCAD 2021): INSUNITS=0, BLK_IN(1), defsrc=1, deftgt=0 -> 1.0
            Run(session, "INSUNITS", "0", "INSUNITSDEFSOURCE", "1", "INSUNITSDEFTARGET", "0");
            Run(session, "-INSERT", "BLK_IN", P(40, 0), "1", "1", "0");
            DxfBlockReference caseD = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(1.0, caseD.ScaleFactors.X, 9);

            // Case E (AutoCAD 2021): MINSERT with INSUNITS=4, BLK_UL(0), defsrc=1, deftgt=6 -> 25.4
            Run(session, "INSUNITS", "4", "INSUNITSDEFSOURCE", "1", "INSUNITSDEFTARGET", "6");
            Run(session, "MINSERT", "BLK_UL", P(50, 0), "1", "1", "0", "2", "2", "10", "10");
            DxfMInsertBlock caseE = All<DxfBlockReference>(document.ModelSpace).OfType<DxfMInsertBlock>().Single();
            Assert.Equal(25.4, caseE.ScaleFactors.X, 9);

            // INSERT dialog path also uses INSUNITSDEFSOURCE/INSUNITSDEFTARGET.
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "INSERT" && e.Payload is CadInsertRequest req)
                {
                    req.Name = "BLK_UL";
                    req.SpecifyPointOnScreen = false;
                    req.Point = new GeoPoint3(60, 0, 0);
                    req.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };
            Run(session, "INSERT");
            DxfBlockReference dialogInsert = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(25.4, dialogInsert.ScaleFactors.X, 9);
        }

        [Fact]
        public void Row01_XrefAttachAndXattach_UseInsunitsDefSourceAndTarget_MatchingAutoCad2021()
        {
            string ulPath = Path.Combine(_folder, "xref_ul.dxf");
            DxfDatabase ulDb = CadTemplate.CreateMetric();
            ulDb.Insunits = DxfUnits.Undefined;
            ulDb.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(1, 0, 0)));
            ulDb.Save(ulPath);

            string inPath = Path.Combine(_folder, "xref_in.dxf");
            DxfDatabase inDb = CadTemplate.CreateMetric();
            inDb.Insunits = DxfUnits.Inches;
            inDb.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(1, 0, 0)));
            inDb.Save(inPath);

            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host.dxf"));
            CadCommandSession session = Start(document);

            // Case F2 (AutoCAD 2021): -XREF Attach unitless xref into INSUNITS=4, defsrc=1, deftgt=6 -> 25.4
            Run(session, "INSUNITS", "4", "INSUNITSDEFSOURCE", "1", "INSUNITSDEFTARGET", "6");
            Run(session, "-XREF", "A", ulPath, P(0, 0), "1", "1", "0");
            DxfBlockReference xrefUl = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(25.4, xrefUl.ScaleFactors.X, 9);

            // Case G (AutoCAD 2021): -XREF Attach inches xref into INSUNITS=0, defsrc=6, deftgt=4 -> 25.4
            Run(session, "INSUNITS", "0", "INSUNITSDEFSOURCE", "6", "INSUNITSDEFTARGET", "4");
            Run(session, "-XREF", "A", inPath, P(10, 0), "1", "1", "0");
            DxfBlockReference xrefIn = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(25.4, xrefIn.ScaleFactors.X, 9);

            // XATTACH dialog path exposes the converted UnitFactor on CadAttachRequest.
            Run(session, "INSUNITS", "4", "INSUNITSDEFSOURCE", "1", "INSUNITSDEFTARGET", "6");
            double observedFactor = 0.0;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "XATTACH" && e.Payload is CadAttachRequest req)
                {
                    req.FileName = ulPath;
                    observedFactor = req.UnitFactor;
                    req.Action = CadDialogAction.Cancel;
                    e.Handled = true;
                }
            };
            Run(session, "XATTACH");
            Assert.Equal(25.4, observedFactor, 9);
        }

        [Fact]
        public void Row04_BlockAndWblock_KeepUnitlessWhenInsunitsIsZero()
        {
            CadDocument document = MetricDoc();
            document.Database.Insunits = DxfUnits.Undefined;
            document.Database.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(5, 0, 0)));

            // Dialog requests keep Undefined (Unitless) instead of turning it into Millimeters.
            Assert.Equal(DxfUnits.Undefined, new CadBlockDefinitionRequest(document).Units);
            Assert.Equal(DxfUnits.Undefined, new CadWriteBlockRequest(document).Units);

            // -BLOCK with INSUNITS = 0 writes Units = Undefined (0) on BLOCK_RECORD.
            string lineHandle = document.ModelSpace.Block.Single().Handle;
            CadCommandSession session = Start(document, "-BLOCK", "BLK_UL", P(0, 0), new[] { lineHandle }, Enter);
            Assert.Equal(DxfUnits.Undefined, document.Database.BlockTable["BLK_UL"].Units);

            // -WBLOCK objects with INSUNITS = 0 writes $INSUNITS = 0.
            var line2 = new DxfLine(GeoPoint3.Origin, new GeoPoint3(3, 0, 0));
            document.Database.ModelSpace.AppendEntity(line2);
            string objPath = Path.Combine(_folder, "wb_ul_obj.dxf");
            Run(session, "-WBLOCK", objPath, Enter, P(0, 0), new[] { line2.Handle }, Enter);
            Assert.Equal(DxfUnits.Undefined, DxfDatabase.Open(objPath).Insunits);

            // -WBLOCK * (entire drawing) with INSUNITS = 0 writes $INSUNITS = 0.
            document.Database.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(2, 0, 0)));
            string allPath = Path.Combine(_folder, "wb_ul_all.dxf");
            Run(session, "-WBLOCK", allPath, "*");
            Assert.Equal(DxfUnits.Undefined, DxfDatabase.Open(allPath).Insunits);

            // -WBLOCK of a unitless block while INSUNITS = 0 writes $INSUNITS = 0.
            string blkPath = Path.Combine(_folder, "wb_ul_blk.dxf");
            Run(session, "-WBLOCK", blkPath, "BLK_UL");
            Assert.Equal(DxfUnits.Undefined, DxfDatabase.Open(blkPath).Insunits);

            // Matching AutoCAD 2021: -WBLOCK of an Inches block while INSUNITS = 4 writes Inches (1),
            // and -WBLOCK of a unitless block while INSUNITS = 4 writes Millimeters (4).
            AddUnitBlock(document, "BLK_IN", DxfUnits.Inches);
            document.Database.Insunits = DxfUnits.Millimeters;
            string inBlkPath = Path.Combine(_folder, "wb_in_blk.dxf");
            Run(session, "-WBLOCK", inBlkPath, "BLK_IN");
            Assert.Equal(DxfUnits.Inches, DxfDatabase.Open(inBlkPath).Insunits);

            string ulInMmPath = Path.Combine(_folder, "wb_ul_in_mm.dxf");
            Run(session, "-WBLOCK", ulInMmPath, "BLK_UL");
            Assert.Equal(DxfUnits.Millimeters, DxfDatabase.Open(ulInMmPath).Insunits);
        }

        [Fact]
        public void Row12_DashBlockAnnotativeYes_SetsUniformBlockScaling()
        {
            CadDocument document = MetricDoc();
            var line1 = new DxfLine(GeoPoint3.Origin, new GeoPoint3(5, 0, 0));
            var line2 = new DxfLine(GeoPoint3.Origin, new GeoPoint3(6, 0, 0));
            document.Database.ModelSpace.AppendEntity(line1);
            document.Database.ModelSpace.AppendEntity(line2);

            // -BLOCK with Annotative = Yes sets 281 = 1 (DxfBlockScaling.Uniform).
            CadCommandSession session = Start(
                document,
                "-BLOCK",
                "BLK_ANN",
                "A",
                "Y",
                "N",
                P(0, 0),
                new[] { line1.Handle },
                Enter
            );
            DxfBlockTableRecord ann = document.Database.BlockTable["BLK_ANN"];
            Assert.Equal(DxfAnnotativeStates.True, ann.Annotative);
            Assert.Equal(DxfBlockScaling.Uniform, ann.BlockScaling);

            // -INSERT on an annotative block therefore asks for a uniform XYZ scale factor, not separate X/Y.
            Run(session, "-INSERT", "BLK_ANN", P(10, 0));
            Assert.Equal("Specify scale factor for XYZ axes <1.0000>:", session.PromptText);
            Run(session, "2", "0");
            DxfBlockReference insert = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(new GeoVector3(2, 2, 2), insert.ScaleFactors);

            // -BLOCK with Annotative = No on a new block keeps 281 = 0 (DxfBlockScaling.Any).
            Run(session, "-BLOCK", "BLK_PLAIN", "A", "N", "N", P(0, 0), new[] { line2.Handle }, Enter);
            DxfBlockTableRecord plain = document.Database.BlockTable["BLK_PLAIN"];
            Assert.Equal(DxfBlockScaling.Any, plain.BlockScaling);
        }

        [Fact]
        public void Row13_DashWblockNewDrawing_OffersModeRetainConvertToBlockAndDelete()
        {
            CadDocument document = MetricDoc();
            var line1 = new DxfLine(GeoPoint3.Origin, new GeoPoint3(5, 0, 0));
            var line2 = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(5, 5, 0));
            var line3 = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(5, 10, 0));
            document.Database.ModelSpace.AppendEntity(line1);
            document.Database.ModelSpace.AppendEntity(line2);
            document.Database.ModelSpace.AppendEntity(line3);

            // Retain mode keeps the original object and remembers <Retain> if mOde is entered again in the same command.
            string retainPath = Path.Combine(_folder, "wb_ret.dxf");
            CadCommandSession session = Start(document, "-WBLOCK", retainPath, Enter);
            Assert.Equal("Specify insertion base point or [mOde]:", session.PromptText);
            Run(session, "O");
            Assert.Equal(
                "Choose mode for selected object conversion [Convert to block/Retain/Delete] <Delete>:",
                session.PromptText
            );
            Run(session, "R");
            Assert.Equal("Specify insertion base point or [mOde]:", session.PromptText);
            Run(session, "O");
            Assert.Equal(
                "Choose mode for selected object conversion [Convert to block/Retain/Delete] <Retain>:",
                session.PromptText
            );
            Run(session, Enter, P(0, 0), new[] { line1.Handle }, Enter);
            Assert.False(session.IsRunning);
            Assert.NotNull(document.FindEntity(line1.Handle));
            Assert.Single(DxfDatabase.Open(retainPath).ModelSpace);

            // Convert to block replaces the selected object with an INSERT of the file stem.
            string convPath = Path.Combine(_folder, "wb_conv.dxf");
            Run(session, "-WBLOCK", convPath, Enter, "O", "C", P(0, 5), new[] { line2.Handle }, Enter);
            Assert.False(session.IsRunning);
            Assert.Null(document.FindEntity(line2.Handle));
            DxfBlockReference converted = All<DxfBlockReference>(document.ModelSpace).Single();
            Assert.Equal("wb_conv", converted.Name);
            Assert.Single(DxfDatabase.Open(convPath).ModelSpace);

            // Subsequent -WBLOCK resets default mOde back to <Delete> and deletes selected objects.
            string delPath = Path.Combine(_folder, "wb_del.dxf");
            Run(session, "-WBLOCK", delPath, Enter, "O");
            Assert.Equal(
                "Choose mode for selected object conversion [Convert to block/Retain/Delete] <Delete>:",
                session.PromptText
            );
            Run(session, Enter, P(0, 10), new[] { line3.Handle }, Enter);
            Assert.Null(document.FindEntity(line3.Handle));
            Assert.Single(DxfDatabase.Open(delPath).ModelSpace);
        }

        [Fact]
        public void Row19_BlockRedefineAndInsertNameEqualsFile_PrintRedefinedAndUseNDefaultWithRefusal()
        {
            CadDocument document = MetricDoc();
            var line1 = new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0));
            var line2 = new DxfLine(GeoPoint3.Origin, new GeoPoint3(20, 0, 0));
            document.Database.ModelSpace.AppendEntity(line1);
            document.Database.ModelSpace.AppendEntity(line2);

            // Initial -BLOCK does not print redefined.
            CadCommandSession session = Start(document, "-BLOCK", "BLK1", P(0, 0), new[] { line1.Handle }, Enter);
            Assert.DoesNotContain("Block \"BLK1\" redefined", session.History);

            // Redefining via -BLOCK prints: Block "BLK1" redefined
            int before = session.History.Count;
            Run(session, "-BLOCK", "BLK1", "Y", P(0, 0), new[] { line2.Handle }, Enter);
            Assert.Contains("Block \"BLK1\" redefined", session.History.Skip(before));

            // Prepare a file to redefine BLK1 via -INSERT BLK1=file.
            string extPath = Path.Combine(_folder, "ext_blk.dxf");
            DxfDatabase extDb = CadTemplate.CreateMetric();
            extDb.ModelSpace.AppendEntity(new DxfCircle(GeoPoint3.Origin, new GeoVector3(0, 0, 1), 3.0));
            extDb.Save(extPath);

            // -INSERT name=file asks <N>, rejects invalid text with "Yes or No, please.", and prints redefined on Yes.
            before = session.History.Count;
            Run(session, "-INSERT", "BLK1=" + extPath);
            Assert.Equal("Block \"BLK1\" already exists. Redefine it? [Yes/No] <N>:", session.PromptText);
            Run(session, "abc");
            Assert.Contains("Yes or No, please.", session.History.Skip(before));
            Assert.Equal("Block \"BLK1\" already exists. Redefine it? [Yes/No] <N>:", session.PromptText);
            Run(session, "Y", P(50, 50), "1", "1", "0");
            Assert.False(session.IsRunning);
            Assert.Contains("Block \"BLK1\" redefined", session.History.Skip(before));
            Assert.IsType<DxfCircle>(Assert.Single(document.Database.BlockTable["BLK1"]));
        }

        [Fact]
        public void Round2_F1_PublicAttachRequestKeepsBaseUnitlessFactor_AndSheetSetCommandUsesSessionDefaults()
        {
            // Resource drawing with INSUNITS = 0 (Unitless) and a model view.
            string ulPath = Path.Combine(_folder, "unitless_model.dxf");
            DxfDatabase ulDb = CadTemplate.CreateMetric();
            ulDb.Insunits = DxfUnits.Undefined;
            ulDb.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(100, 0, 0)));
            ulDb.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0)));
            ulDb.ViewTable.Add(
                new DxfViewTableRecord
                {
                    Name = "PlanView",
                    CenterPoint = new GeoPoint2(50, 25),
                    Width = 100,
                    Height = 50,
                }
            );
            ulDb.Save(ulPath);

            // 1. Public CadAttachRequest(document, kind) keeps base behaviour: 1.0 when either side is unitless.
            CadDocument host = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host_pub.dxf"));
            var publicReq = new CadAttachRequest(host, CadAttachKind.Xref) { FileName = ulPath };
            Assert.Equal(DxfUnits.Undefined, publicReq.Units);
            Assert.Equal(1.0, publicReq.UnitFactor, 9);

            // 2. Sheet-set Place on Sheet command (with session) applies INSUNITSDEFSOURCE/INSUNITSDEFTARGET.
            CadDocument sheet1 = CadDocument.From(SheetSetTestDrawings.Build("Plan"), Path.Combine(_folder, "s1.dxf"));
            sheet1.Database.Insunits = DxfUnits.Millimeters;
            sheet1.CurrentSpace = sheet1.Spaces.First(s => !s.IsModel);
            CadCommandSession session1 = Start(sheet1);
            CadPlaceOnSheetPlan plan = CadSheetSetPlacement.Plan(ulPath, "PlanView");
            CadPlaceOnSheetResult placed1 = null;
            Assert.True(session1.Start(CadSheetSetPlacement.Command(plan, "1:100", r => placed1 = r)));
            Assert.True(session1.Feed(new GeoPoint2(200, 150)));
            Assert.NotNull(placed1);
            DxfBlockReference xref1 = All<DxfBlockReference>(sheet1.ModelSpace).Single();
            Assert.Equal(25.4, xref1.ScaleFactors.X, 9);

            // With INSUNITSDEFSOURCE = 4 (mm), the same Place on Sheet command scales unitless resource by 1.0.
            CadDocument sheet2 = CadDocument.From(SheetSetTestDrawings.Build("Plan"), Path.Combine(_folder, "s2.dxf"));
            sheet2.Database.Insunits = DxfUnits.Millimeters;
            sheet2.CurrentSpace = sheet2.Spaces.First(s => !s.IsModel);
            CadCommandSession session2 = Start(sheet2, "INSUNITSDEFSOURCE", "4");
            CadPlaceOnSheetResult placed2 = null;
            Assert.True(session2.Start(CadSheetSetPlacement.Command(plan, "1:100", r => placed2 = r)));
            Assert.True(session2.Feed(new GeoPoint2(200, 150)));
            Assert.NotNull(placed2);
            DxfBlockReference xref2 = All<DxfBlockReference>(sheet2.ModelSpace).Single();
            Assert.Equal(1.0, xref2.ScaleFactors.X, 9);
        }

        [Fact]
        public void Round2_F3_BeditNewBlock_InheritsDrawingInsunits()
        {
            // Metric drawing (INSUNITS = 4): new block opened in BEDIT inherits Millimeters and inserts at 1x.
            CadDocument metric = MetricDoc();
            Assert.True(metric.OpenBlockEditor("NEW_MM").Succeeded);
            Assert.Equal(DxfUnits.Millimeters, metric.Database.BlockTable["NEW_MM"].Units);
            Assert.True(metric.CloseBlockEditor(true).Succeeded);

            CadCommandSession session = Start(metric, "-INSERT", "NEW_MM", P(0, 0), "1", "1", "0");
            DxfBlockReference inserted = All<DxfBlockReference>(metric.ModelSpace).Single();
            Assert.Equal(1.0, inserted.ScaleFactors.X, 9);

            // Unitless drawing (INSUNITS = 0): new block opened in BEDIT stays Undefined (Row 4).
            CadDocument unitless = MetricDoc();
            unitless.Database.Insunits = DxfUnits.Undefined;
            Assert.True(unitless.OpenBlockEditor("NEW_UL").Succeeded);
            Assert.Equal(DxfUnits.Undefined, unitless.Database.BlockTable["NEW_UL"].Units);
            Assert.True(unitless.CloseBlockEditor(false).Succeeded);
        }

        [Fact]
        public void Round3_R2_2_XbindBlock_PreservesSourceBlockUnits()
        {
            string xrefPath = Path.Combine(_folder, "grid.dxf");
            DxfDatabase xrefDb = CadTemplate.CreateMetric();
            var tag = new DxfBlockTableRecord { Name = "TAG", Units = DxfUnits.Millimeters };
            xrefDb.BlockTable.Add(tag);
            tag.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0)));
            xrefDb.ModelSpace.AppendEntity(new DxfBlockReference(GeoPoint3.Origin, tag));
            xrefDb.Save(xrefPath);

            CadDocument host = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host_xbind.dxf"));
            CadCommandSession session = Start(host, "-XREF", "A", xrefPath, P(0, 0), "1", "1", "0");
            Run(session, "-XBIND", "B", "grid|TAG", Enter);

            Assert.True(host.Database.BlockTable.Has("grid$0$TAG"));
            Assert.Equal(DxfUnits.Millimeters, host.Database.BlockTable["grid$0$TAG"].Units);

            // Inserting the bound mm block into a mm host must scale 1.0 (not 25.4).
            Run(session, "-INSERT", "grid$0$TAG", P(50, 0), "1", "1", "0");
            DxfBlockReference inserted = All<DxfBlockReference>(host.ModelSpace).Last();
            Assert.Equal("grid$0$TAG", inserted.Name);
            Assert.Equal(1.0, inserted.ScaleFactors.X, 9);
        }

        [Fact]
        public void Round3_Sweep_SymbolCopyBlockDefinition_PreservesSourceBlockUnits()
        {
            DxfDatabase source = CadTemplate.CreateMetric();
            var sym = new DxfBlockTableRecord
            {
                Name = "SYM_MM",
                Units = DxfUnits.Millimeters,
                Explodable = false,
                BlockScaling = DxfBlockScaling.Uniform,
                Comments = "Metric symbol",
            };
            source.BlockTable.Add(sym);
            sym.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0)));

            CadDocument target = MetricDoc();
            Assert.True(CadSymbolCopy.BlockDefinition(target.Database, source, "SYM_MM"));

            DxfBlockTableRecord copied = target.Database.BlockTable["SYM_MM"];
            Assert.Equal(DxfUnits.Millimeters, copied.Units);
            Assert.False(copied.Explodable);
            Assert.Equal(DxfBlockScaling.Uniform, copied.BlockScaling);
            Assert.Equal("Metric symbol", copied.Comments);

            CadCommandSession session = Start(target, "-INSERT", "SYM_MM", P(0, 0), "1", "0");
            DxfBlockReference inserted = All<DxfBlockReference>(target.ModelSpace).Single();
            Assert.Equal(1.0, inserted.ScaleFactors.X, 9);
        }

        [Fact]
        public void Round3_Sweep_SheetSetSampleTitleBlock_HasMillimetersUnits()
        {
            DxfDatabase template = CadSheetSetExamples.CreateTemplate();
            Assert.Equal(DxfUnits.Millimeters, template.Insunits);
            Assert.Equal(DxfUnits.Millimeters, template.BlockTable["OpenCAD2D Title Block"].Units);
        }
    }
}
