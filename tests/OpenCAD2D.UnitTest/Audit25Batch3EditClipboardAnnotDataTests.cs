using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit 25 findings in Edit, Change, ChangeSpace, Clipboard, Annotative and DataLinks commands.
    /// </summary>
    public sealed class Audit25Batch3EditClipboardAnnotDataTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "gh-a25b3-" + Guid.NewGuid().ToString("N"));

        public Audit25Batch3EditClipboardAnnotDataTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfLine AddLine(CadDocument doc, double x1, double y1, double x2, double y2, string layer = "0")
        {
            var line = new DxfLine(new GeoPoint3(x1, y1, 0.0), new GeoPoint3(x2, y2, 0.0)) { Layer = layer };
            doc.Database.ModelSpace.AppendEntity(line);
            return line;
        }

        [Fact]
        public void Row44_ObjectScaleAndAiScale_IgnoreObjectsOnLockedLayer()
        {
            CadDocument doc = Blank();
            doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "L1", IsLocked = true });
            var collection = doc.Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
            if (!collection.HasContext("1:1"))
                collection.AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:1",
                        PaperUnits = 1.0,
                        DrawingUnits = 1.0,
                    }
                );
            var scale100 = new DxfAnnotationScale
            {
                Name = "1:100",
                PaperUnits = 1.0,
                DrawingUnits = 100.0,
            };
            var scale50 = new DxfAnnotationScale
            {
                Name = "1:50",
                PaperUnits = 1.0,
                DrawingUnits = 50.0,
            };
            if (!collection.HasContext("1:100"))
                collection.AddContext(scale100);
            else
                scale100 = collection.OfType<DxfAnnotationScale>().First(s => s.Name == "1:100");
            if (!collection.HasContext("1:50"))
                collection.AddContext(scale50);
            else
                scale50 = collection.OfType<DxfAnnotationScale>().First(s => s.Name == "1:50");
            var text = new DxfDBText
            {
                Layer = "L1",
                TextString = "LOCKED",
                Position = GeoPoint3.Origin,
                Height = 2.5,
            };
            doc.Database.ModelSpace.AppendEntity(text);
            text.Annotative = DxfAnnotativeStates.True;
            text.AddContext(scale100);
            doc.Database.Cannoscale = "1:50";

            CadCommandSession session = Start(doc);
            Run(session, "-OBJECTSCALE", new[] { text.Handle }, Enter, "A", "1:50", Enter);
            Assert.False(text.HasContext(scale50));

            Run(session, "AIOBJECTSCALEADD", new[] { text.Handle }, Enter);
            Assert.False(text.HasContext(scale50));
        }

        [Fact]
        public void Row45_ObjectScale_NamedScaleWithSpaces_IsAcceptedWhenTyped()
        {
            CadDocument doc = Blank();
            var collection = doc.Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
            var imperial = new DxfAnnotationScale
            {
                Name = "1/4\" = 1'-0\"",
                PaperUnits = 0.25,
                DrawingUnits = 12.0,
            };
            collection.AddContext(imperial);
            var scale1 = new DxfAnnotationScale
            {
                Name = "1:1",
                PaperUnits = 1.0,
                DrawingUnits = 1.0,
            };
            if (!collection.HasContext("1:1"))
                collection.AddContext(scale1);
            else
                scale1 = collection.OfType<DxfAnnotationScale>().First(s => s.Name == "1:1");
            var text = new DxfDBText
            {
                TextString = "IMP",
                Position = GeoPoint3.Origin,
                Height = 2.5,
            };
            doc.Database.ModelSpace.AppendEntity(text);
            text.Annotative = DxfAnnotativeStates.True;
            text.AddContext(scale1);

            CadCommandSession session = Start(doc);
            Run(session, "-OBJECTSCALE", new[] { text.Handle }, Enter, "A");
            Assert.True(session.Prompt.KeepsSpacesWhenTyped);
            session.FeedTyped("1/4\" = 1'-0\"");
            session.Enter();
            Assert.True(text.HasContext(imperial));
        }

        [Fact]
        public void Row50_DataExtraction_OnR12Drawing_ReportsNoTablesWithoutNullStyleCrashOrFalseInsertMessage()
        {
            DxfDatabase r12 = DxfDatabase.Parse(
                "  0\nSECTION\n  2\nHEADER\n  9\n$ACADVER\n  1\nAC1009\n  0\nENDSEC\n  0\nSECTION\n  2\nENTITIES\n  0\nENDSEC\n  0\nEOF\n"
            );
            CadDocument doc = CadDocument.From(r12, Path.Combine(_folder, "r12.dxf"));
            AddLine(doc, 0.0, 0.0, 10.0, 0.0);
            CadCommandSession session = Start(doc);

            // The document has no file of its own, so the .dxe offered is in the user's Documents: name one in the test's folder.
            string dxe = Path.Combine(_folder, "r12.dxe");

            // -DATAEXTRACTION table insertion on R12 (NamedObjectsDictionary == null, AC1009 has no tables).
            Run(
                session,
                "-DATAEXTRACTION",
                Enter,
                Enter,
                "Line",
                "Length",
                Enter,
                Enter,
                Enter,
                Enter,
                "Y",
                "Parts",
                Enter,
                dxe,
                P(0.0, 0.0)
            );
            Assert.True(File.Exists(dxe));
            Assert.Empty(All<DxfTable>(doc.ModelSpace));
            Assert.Contains(session.History, line =>
                line.IndexOf("has no tables", StringComparison.OrdinalIgnoreCase) >= 0
            );
            Assert.DoesNotContain(session.History, line =>
                line.IndexOf("Object reference not set", StringComparison.OrdinalIgnoreCase) >= 0
            );
            Assert.DoesNotContain(session.History, line =>
                line.IndexOf("the table was inserted without one", StringComparison.OrdinalIgnoreCase) >= 0
            );
        }

        [Fact]
        public void Row54_ChangeLine_OrthoWithHalfDegreeSnapAng_RespectsSnapAng()
        {
            CadDocument doc = Blank();
            DxfLine line = AddLine(doc, 0.0, 0.0, 100.0, 0.0);
            doc.Database.Orthomode = true;
            CadCommandSession session = Start(doc);
            session.Registry.AddVariable(CadSystemVariable.Angle("SNAPANG", () => 0.5 * Math.PI / 180.0, v => { }));

            Run(session, "CHANGE", new[] { line.Handle }, Enter, P(100.0, 10.0));
            double angle = Math.Atan2(line.EndPoint.Y, line.EndPoint.X) * 180.0 / Math.PI;
            Assert.Equal(0.5, angle, 3);
        }

        [Fact]
        public void Row75_LayerTyped_Description_PromptsBeforeReplacingExistingDescription()
        {
            CadDocument doc = Blank();
            doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });
            doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "B" });
            CadLayerEditor.SetDescription(doc, "A", "Walls");
            CadCommandSession session = Start(doc);

            // AutoCAD 2021: existing description asks "Replace existing description(s)? [Yes/No] <N>:" and Enter keeps it.
            Run(session, "-LAYER", "D", Enter, "A");
            Assert.Equal("Replace existing description(s)? [Yes/No] <N>:", session.PromptText);
            Run(session, Enter, Enter);
            Assert.Equal("Walls", doc.Database.LayerTable["A"].Description);

            // Mixed list (A has "Walls", B has none): answering N leaves BOTH unchanged (matches AutoCAD 2021).
            Run(session, "-LAYER", "D", "Doors", "A,B");
            Assert.Equal("Replace existing description(s)? [Yes/No] <N>:", session.PromptText);
            Run(session, "N", Enter);
            Assert.Equal("Walls", doc.Database.LayerTable["A"].Description);
            Assert.Equal(string.Empty, doc.Database.LayerTable["B"].Description ?? string.Empty);

            // Mixed list with Y replaces both A and B.
            Run(session, "-LAYER", "D", "Roof", "A,B", "Y", Enter);
            Assert.Equal("Roof", doc.Database.LayerTable["A"].Description);
            Assert.Equal("Roof", doc.Database.LayerTable["B"].Description);

            // Answering Yes with empty description clears it.
            Run(session, "-LAYER", "D", Enter, "A", "Y", Enter);
            Assert.Equal(string.Empty, doc.Database.LayerTable["A"].Description ?? string.Empty);

            // Layer with no existing description is updated directly without a Replace prompt.
            doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "C" });
            Run(session, "-LAYER", "D", "Floor", "C", Enter);
            Assert.Equal("Floor", doc.Database.LayerTable["C"].Description);
        }

        [Fact]
        public void Row76_Change_TinyCircleRadiusAndTextHeight_AreRejected()
        {
            CadDocument doc = Blank();
            var circle = new DxfCircle(GeoPoint3.Origin, new GeoVector3(0.0, 0.0, 1.0), 10.0);
            doc.Database.ModelSpace.AppendEntity(circle);
            CadCommandSession session = Start(doc);

            Run(session, "CHANGE", new[] { circle.Handle }, Enter, Enter, "1e-12", Esc);
            Assert.Equal(10.0, circle.Radius, 6);
            Assert.Contains("Value must be positive and nonzero.", session.History);
        }

        [Fact]
        public void Row77_MatchProp_InsideRefEdit_SkipsEntityOutsideWorkingSet()
        {
            CadDocument doc = Blank();
            doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel", ColorIndex = 1 });
            var block = new DxfBlockTableRecord { Name = "BLK" };
            doc.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0)) { Layer = "Steel" });
            block.AppendEntity(
                new DxfLine(new GeoPoint3(0.0, 5.0, 0.0), new GeoPoint3(10.0, 5.0, 0.0)) { Layer = "0" }
            );
            var insert = new DxfBlockReference(GeoPoint3.Origin, block);
            doc.Database.ModelSpace.AppendEntity(insert);
            DxfLine outside = AddLine(doc, 50.0, 0.0, 60.0, 0.0, "0");

            CadCommandSession session = Start(doc);
            Assert.True(doc.OpenRefEdit(new[] { insert.Handle }, null).Succeeded);
            List<DxfLine> inside = All<DxfLine>(doc.ModelSpace).Where(l => l.Handle != outside.Handle).ToList();
            DxfLine src = inside.First(l => l.Layer == "Steel");
            DxfLine dstInside = inside.First(l => l.Layer == "0");

            // Mixed selection of inside working-set destination + outside entity: outside is filtered out, inside is updated.
            Run(session, "MATCHPROP", new[] { src.Handle }, new[] { dstInside.Handle, outside.Handle }, Enter);
            Assert.Equal("Steel", dstInside.Layer);
            Assert.Equal("0", outside.Layer);
            doc.CloseRefEdit(false);
        }

        [Fact]
        public void Row79_Chprop_MixedOwnerHandledAndFree_DoesNotOverwriteOwnerHandledEntity()
        {
            CadDocument doc = Blank();
            doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel", ColorIndex = 1 });
            DxfLine free = AddLine(doc, 0.0, 0.0, 10.0, 0.0, "0");
            DxfLine owned = AddLine(doc, 0.0, 10.0, 10.0, 10.0, "0");
            new CadOwnerTag("Test.NoOpOwner", "ID-1").WriteTo(owned);
            doc.Owners.Register(new NoOpPropertyOwner());

            CadCommandSession session = Start(doc);
            Run(session, "CHPROP", new[] { free.Handle, owned.Handle }, Enter, "LA", "Steel", Enter);

            Assert.Equal("Steel", free.Layer);
            Assert.Equal("0", owned.Layer);
        }

        [Fact]
        public void Row80_ChangeSpace_WhenNothingMoves_LeavesAStepOfNoEdits()
        {
            // A paper-space entity whose GetTransformedCopy throws NotSupportedException (3DSOLID -> DxfUnknownEntity).
            string dxf = new DxfDatabase("AC1027").ToText();
            string marker = "  0\nENDSEC\n  0\nSECTION\n  2\nOBJECTS\n";
            int at = dxf.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(at > 0);
            string solid = "  0\n3DSOLID\n  5\nF999\n100\nAcDbEntity\n 67\n1\n410\nLayout1\n  8\n0\n";
            dxf = dxf.Substring(0, at) + solid + dxf.Substring(at);
            CadDocument doc = CadDocument.From(DxfDatabase.Parse(dxf), "chspace.dxf");
            CadCommandSession session = Start(doc, "CTAB", "Layout1", "MVIEW", P(10, 10), P(90, 70));
            CadSpace layout = doc.CurrentSpace;
            DxfUnknownEntity unknown = layout.Block.OfType<DxfUnknownEntity>().Single();

            string undoBefore = doc.NextUndo?.Name;
            Run(session, "CHSPACE", new[] { unknown.Handle }, Enter);
            Assert.NotNull(doc.FindEntity(unknown.Handle));

            // A step of no edits (AutoCAD 2021 makes one of every command), on the step before.
            Assert.Equal("CHSPACE", doc.NextUndo.Name);
            Assert.True(doc.NextUndo.IsEmpty);
            Assert.True(doc.Undo());
            Assert.Equal(undoBefore, doc.NextUndo?.Name);
        }

        [Fact]
        public void Row95_And_Row96_Clipboard_UnitScalingElevationAndComExceptionSafety()
        {
            // (1) Copy 10-inch line at (10, 5)-(20, 5) from Inches drawing and paste at (50, 20) into Millimeters drawing.
            CadDocument inchDoc = Blank();
            inchDoc.Database.Insunits = DxfUnits.Inches;
            DxfLine inchLine = AddLine(inchDoc, 10.0, 5.0, 20.0, 5.0);

            CadDocument mmDoc = Blank();
            mmDoc.Database.Insunits = DxfUnits.Millimeters;
            mmDoc.Database.Elevation = 10.0;

            var clipboard = new CadMemoryClipboard();
            CadCommandSession sIn = Start(inchDoc);
            sIn.Clipboard = clipboard;
            Run(sIn, "COPYCLIP", new[] { inchLine.Handle }, Enter);

            CadCommandSession sMm = Start(mmDoc);
            sMm.Clipboard = clipboard;
            Run(sMm, "PASTECLIP", P(50.0, 20.0));
            DxfLine pasted = Assert.Single(All<DxfLine>(mmDoc.ModelSpace));
            Assert.Equal(254.0, pasted.Length, 4);
            // At a 2D point the base point goes to ELEVATION, as -INSERT puts a block in AutoCAD 2021.
            Near(new GeoPoint3(50.0, 20.0, 10.0), pasted.StartPoint, 1E-6);
            Near(new GeoPoint3(304.0, 20.0, 10.0), pasted.EndPoint, 1E-6);

            // PASTEBLOCK scales by 25.4 and honours current ELEVATION.
            Run(sMm, "PASTEBLOCK", P(50.0, 100.0));
            DxfBlockReference blkRef = Assert.Single(All<DxfBlockReference>(mmDoc.ModelSpace));
            Assert.Equal(25.4, blkRef.ScaleFactors.X, 4);
            Near(new GeoPoint3(50.0, 100.0, 10.0), blkRef.Position, 1E-6);

            // PASTEORIG keeps original coordinates unscaled (cross-INSUNITS PASTEORIG left unmeasured headless).
            CadDocument mmOrig = Blank();
            mmOrig.Database.Insunits = DxfUnits.Millimeters;
            CadCommandSession sOrig = Start(mmOrig);
            sOrig.Clipboard = clipboard;
            Run(sOrig, "PASTEORIG");
            DxfLine pastedOrig = Assert.Single(All<DxfLine>(mmOrig.ModelSpace));
            Near(new GeoPoint3(10.0, 5.0, 0.0), pastedOrig.StartPoint, 1E-6);
            Near(new GeoPoint3(20.0, 5.0, 0.0), pastedOrig.EndPoint, 1E-6);

            // (2) Clipboard throwing COMException must make CameFrom return false without throwing.
            Assert.False(CadCommands.CameFrom(new ThrowingClipboard(), mmDoc));
        }

        [Fact]
        public void Row107_DataLinkUpdate_SkipsTableOnLockedLayer()
        {
            var database = new DxfDatabase("AC1032");
            database.NamedObjectsDictionary.SetAt("ACAD_TABLESTYLE", new DxfDBDictionary());
            database.TableStyleDictionary.SetAt("Standard", new DxfTableStyle());
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "L1" });
            var table = new DxfTable(GeoPoint3.Origin, 2, 2, 9.0, 30.0) { Layer = "L1" };
            database.ModelSpace.AppendEntity(table);
            string dxfPath = Path.Combine(_folder, "dl.dxf");
            database.Save(dxfPath);
            string csvPath = Path.Combine(_folder, "data.csv");
            File.WriteAllText(csvPath, "A,B\r\n1,2\r\n");

            CadDocument doc = CadDocument.Open(dxfPath);
            DxfTable opened = doc.Database.ModelSpace.OfType<DxfTable>().Single();
            Assert.True(CadDataLinks.Create(doc, new CadDataLinkSettings { Name = "L", File = csvPath }).Succeeded);
            Assert.True(CadDataLinks.LinkCells(doc, opened.Handle, 0, 0, "L").Succeeded);

            // Update CSV and lock layer L1: DATALINKUPDATE selecting the table must skip it.
            File.WriteAllText(csvPath, "A,B\r\n99,100\r\n");
            doc.Database.LayerTable["L1"].IsLocked = true;
            CadCommandSession session = Start(doc);
            Run(session, "DATALINKUPDATE", "U", new[] { opened.Handle }, Enter);
            Assert.Equal("1", opened.GetTextString(1, 0, 0));
        }

        private sealed class NoOpPropertyOwner : ICadEntityOwner
        {
            public string Name => "Test.NoOpOwner";

            public CadEditRule GetEditRule(DxfEntity entity) => CadEditRule.Edit;

            public bool TryApply(CadDocument document, CadEdit edit) => true;
        }

        private sealed class ThrowingClipboard : ICadClipboard, ICadClipboardSourceProbe
        {
            public CadClipboardData GetData() => throw new COMException("Clipboard busy");

            public void SetData(CadClipboardData data) => throw new COMException("Clipboard busy");

            public string GetObjectsSource() => throw new COMException("Clipboard busy");
        }
    }
}
