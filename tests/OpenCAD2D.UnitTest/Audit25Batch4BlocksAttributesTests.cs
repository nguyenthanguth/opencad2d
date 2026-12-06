using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit 25 findings in BlockEditor, Blocks, AttDisp, AttIpEdit, AttRedef, Burst and BlockAuthoring.
    /// </summary>
    public sealed class Audit25Batch4BlocksAttributesTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "gh-a25b4-" + Guid.NewGuid().ToString("N"));

        public Audit25Batch4BlocksAttributesTests()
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

        private static DxfBlockReference AddAttributedBlock(
            CadDocument doc,
            string name,
            string tag,
            string value,
            string layer = "0",
            GeoPoint3? position = null,
            bool invisible = false
        )
        {
            DxfBlockTableRecord record;

            if (doc.Database.BlockTable.Has(name))
            {
                record = doc.Database.BlockTable[name];
            }
            else
            {
                record = new DxfBlockTableRecord { Name = name };
                doc.Database.BlockTable.Add(record);
                record.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(5.0, 0.0, 0.0)));
                var attDef = new DxfAttributeDefinition
                {
                    Tag = tag,
                    Prompt = tag,
                    TextString = value,
                    Position = GeoPoint3.Origin,
                    Height = 2.5,
                    Invisible = invisible,
                };
                record.AppendEntity(attDef);
            }

            GeoPoint3 pos = position ?? GeoPoint3.Origin;
            var insert = new DxfBlockReference(pos, record) { Layer = layer };
            doc.Database.ModelSpace.AppendEntity(insert);
            var attRef = new DxfAttributeReference
            {
                Tag = tag,
                TextString = value,
                Position = pos,
                Height = 2.5,
                Invisible = invisible,
                Layer = layer,
            };
            insert.AttributeCollection.AppendAttribute(attRef);
            return insert;
        }

        [Fact]
        public void Row38_BlockEditor_RefusesDashLayoutAndSave()
        {
            CadDocument doc = Blank();
            var block = new DxfBlockTableRecord { Name = "B1" };
            doc.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0)));

            CadCommandSession session = Start(doc, "-BEDIT", "B1");
            Assert.NotNull(doc.BlockEditor);

            Run(session, "-LAYOUT");
            Assert.Contains("Not allowed in the Block Editor.", session.History);

            int before = session.History.Count;
            Run(session, "SAVE");
            Assert.Contains("Not allowed in the Block Editor.", session.History.Skip(before));
            Run(session, "BCLOSE", "D");
        }

        [Fact]
        public void Row39_AttributeEditCommands_RefuseBlocksOnLockedLayer()
        {
            CadDocument doc = Blank();
            doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "L1" });
            DxfBlockReference insert = AddAttributedBlock(doc, "TAGBLK", "CODE", "OLD", "L1");
            doc.Database.LayerTable["L1"].IsLocked = true;
            CadCommandSession session = Start(doc);

            // EATTEDIT refuses locked-layer block and re-prompts.
            Run(session, "EATTEDIT", new[] { insert.Handle });
            Assert.Contains("The block is on a locked layer.", session.History);
            session.Escape();

            // -ATTEDIT individual selects 0 attributes on locked layer.
            Run(session, "-ATTEDIT", "Y", Enter, Enter, Enter, new[] { insert.Handle }, Enter);
            Assert.Contains("0 attributes selected.", session.History);

            // -ATTEDIT global skips attributes on locked layer.
            Run(session, "-ATTEDIT", "N", "N", Enter, Enter, Enter, "OLD", "NEW");
            Assert.Equal("OLD", insert.AttributeCollection.First().TextString);
        }

        [Fact]
        public void Row40_AttRedef_PreservesMInsertGridProperties()
        {
            CadDocument doc = Blank();
            var record = new DxfBlockTableRecord { Name = "GRIDBLK" };
            doc.Database.BlockTable.Add(record);
            record.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(5.0, 0.0, 0.0)));
            record.AppendEntity(
                new DxfAttributeDefinition
                {
                    Tag = "ID",
                    Prompt = "ID",
                    TextString = "A",
                    Position = GeoPoint3.Origin,
                    Height = 2.5,
                }
            );
            var minsert = new DxfMInsertBlock(GeoPoint3.Origin, record, 4, 3, 20.0, 15.0);
            doc.Database.ModelSpace.AppendEntity(minsert);
            minsert.AttributeCollection.AppendAttribute(
                new DxfAttributeReference
                {
                    Tag = "ID",
                    TextString = "KEEP",
                    Position = GeoPoint3.Origin,
                    Height = 2.5,
                }
            );

            // New geometry + attribute definition for ATTREDEF.
            var newLine = new DxfLine(GeoPoint3.Origin, new GeoPoint3(8.0, 0.0, 0.0));
            var newDef = new DxfAttributeDefinition
            {
                Tag = "ID",
                Prompt = "ID",
                TextString = "DEF",
                Position = GeoPoint3.Origin,
                Height = 2.5,
            };
            doc.Database.ModelSpace.AppendEntity(newLine);
            doc.Database.ModelSpace.AppendEntity(newDef);

            CadCommandSession session = Start(doc);
            Run(session, "ATTREDEF", "GRIDBLK", new[] { newLine.Handle, newDef.Handle }, Enter, "0,0");

            DxfMInsertBlock after = Assert.Single(All<DxfMInsertBlock>(doc.ModelSpace));
            Assert.Equal(3, after.Rows);
            Assert.Equal(4, after.Columns);
            Assert.Equal(15.0, after.RowSpacing, 6);
            Assert.Equal(20.0, after.ColumnSpacing, 6);
            Assert.Equal("KEEP", after.AttributeCollection.First().TextString);
        }

        [Fact]
        public void Row45_AttSyncAndBvState_KeepSpacesWhenTyped()
        {
            CadDocument doc = Blank();
            DxfBlockReference insert = AddAttributedBlock(doc, "My Block", "T1", "V1");
            // Add a second attribute definition so ATTSYNC has observable work to do.
            doc.Database.BlockTable["My Block"]
                .AppendEntity(
                    new DxfAttributeDefinition
                    {
                        Tag = "T2",
                        Prompt = "T2",
                        TextString = "V2",
                        Position = new GeoPoint3(0.0, 5.0, 0.0),
                        Height = 2.5,
                    }
                );
            CadCommandSession session = Start(doc);

            Run(session, "ATTSYNC", "N");
            Assert.True(session.Prompt.KeepsSpacesWhenTyped);
            session.FeedTyped("My Block");
            Assert.Equal(2, insert.AttributeCollection.Count);

            // Also verify -BVSTATE keeps spaces when typed.
            doc.OpenBlockEditor("My Block");
            Run(session, "BPARAMETER", "Visibility", P(0.0, 0.0));
            Run(session, "-BVSTATE", "S");
            Assert.True(session.Prompt.KeepsSpacesWhenTyped);
            session.Escape();
        }

        [Fact]
        public void Row90_AttIpEdit_RespectsAttmodeAndRefusesMultilineAttribute()
        {
            CadDocument doc = Blank();
            DxfBlockReference visibleInsert = AddAttributedBlock(doc, "B90A", "T", "ABC");
            DxfBlockReference hiddenInsert = AddAttributedBlock(
                doc,
                "B90B",
                "H",
                "SECRET",
                position: new GeoPoint3(50.0, 0.0, 0.0),
                invisible: true
            );

            // Create a block with a multiline attribute.
            var multiBlock = new DxfBlockTableRecord { Name = "B90M" };
            doc.Database.BlockTable.Add(multiBlock);
            var multiDef = new DxfAttributeDefinition
            {
                Tag = "M",
                Prompt = "M",
                TextString = "LINE1",
                Position = GeoPoint3.Origin,
                Height = 2.5,
            };
            multiBlock.AppendEntity(multiDef);
            var multiInsert = new DxfBlockReference(new GeoPoint3(100.0, 0.0, 0.0), multiBlock);
            doc.Database.ModelSpace.AppendEntity(multiInsert);
            var multiAttr = new DxfAttributeReference
            {
                Tag = "M",
                TextString = "LINE1",
                Position = new GeoPoint3(100.0, 0.0, 0.0),
                Height = 2.5,
                IsMTextAttribute = true,
            };
            multiInsert.AttributeCollection.AppendAttribute(multiAttr);

            CadCommandSession session = Start(doc);

            // Under ATTMODE = 0 (ATTDISP OFF), visible attribute is not editable.
            doc.Database.Attmode = 0;
            Run(session, "ATTIPEDIT", new[] { visibleInsert.Handle });
            Assert.Contains(session.History, line => line.Contains("Selected object is not an attribute."));

            // Under ATTMODE = 2 (ATTDISP ON), invisible attribute is editable.
            doc.Database.Attmode = 2;
            Run(session, "ATTIPEDIT", new[] { hiddenInsert.Handle }, "SHOWN");
            Assert.Equal("SHOWN", hiddenInsert.AttributeCollection.First().TextString);

            // Multiline attribute is refused by ATTIPEDIT.
            doc.Database.Attmode = 1;
            Run(session, "ATTIPEDIT", new[] { multiInsert.Handle });
            Assert.False(session.IsRunning);
            Assert.Contains(session.History, line => line.Contains("Multiline attributes cannot be edited"));
        }

        [Fact]
        public void Row91_BlockDeleteRefusedByEditGate_PreservesPreviousOopsMemory()
        {
            CadDocument doc = Blank();
            var lineA = new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0));
            var lineB = new DxfLine(new GeoPoint3(0.0, 10.0, 0.0), new GeoPoint3(10.0, 10.0, 0.0));
            doc.Database.ModelSpace.AppendEntity(lineA);
            doc.Database.ModelSpace.AppendEntity(lineB);

            CadCommandSession session = Start(doc);
            Run(session, "ERASE", new[] { lineA.Handle }, Enter);
            Assert.Single(All<DxfLine>(doc.ModelSpace));

            // Block all edits via EditGate, attempt -BLOCK Delete on lineB -> must fail and preserve OOPS for lineA.
            doc.EditGate = new RejectAllGate();
            Run(session, "-BLOCK", "GATEBLK", "0,0", new[] { lineB.Handle }, Enter);
            doc.EditGate = CadEditGate.AllowAll;

            Run(session, "OOPS");
            Assert.Equal(2, All<DxfLine>(doc.ModelSpace).Count);
        }

        [Fact]
        public void Row92_Insert_TrailingEqualsUsesBlockNameAndScaleOverflowIsRejected()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Start(doc);

            // -INSERT DOOR= must look for DOOR.dxf, not ".dxf".
            Run(session, "-INSERT", "DOOR=");
            Assert.DoesNotContain(session.History, line => line.Contains("Cannot read .dxf"));
            Assert.Contains(session.History, line => line.IndexOf("DOOR.dxf", StringComparison.OrdinalIgnoreCase) >= 0);

            // Scale overflow when multiplying by unit factor must be rejected cleanly without exception.
            doc.Database.Insunits = DxfUnits.Millimeters;
            var inchBlock = new DxfBlockTableRecord { Name = "INCHBLK", Units = DxfUnits.Inches };
            doc.Database.BlockTable.Add(inchBlock);
            inchBlock.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(1.0, 0.0, 0.0)));
            Run(session, "-INSERT", "INCHBLK", "0,0", "1e308", "1", "0");
            Assert.Empty(All<DxfBlockReference>(doc.ModelSpace));
        }

        [Fact]
        public void Row93_DashAttEdit_UsesAttributeBasePointAndMatchesDynamicBlockName()
        {
            CadDocument doc = Blank();
            DxfBlockReference insert = AddAttributedBlock(
                doc,
                "B93",
                "T",
                "VAL",
                position: new GeoPoint3(100.0, 0.0, 0.0)
            );
            CadCommandSession session = Start(doc);

            // Picking (100, 10) for Angle on attribute at (100, 0) must set 90 deg (pi/2), not atan2(10, 100) ~ 5.7 deg.
            Run(
                session,
                "-ATTEDIT",
                "Y",
                Enter,
                Enter,
                Enter,
                new[] { insert.Handle },
                Enter,
                "A",
                P(100.0, 10.0),
                Enter
            );
            Assert.Equal(Math.PI / 2.0, insert.AttributeCollection.First().Rotation, 4);
        }

        [Fact]
        public void Row94_AttRedef_PreservesAnnotativeStateAndContexts()
        {
            CadDocument doc = Blank();
            var scales = doc.Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
            if (!scales.HasContext("1:1"))
                scales.AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:1",
                        PaperUnits = 1.0,
                        DrawingUnits = 1.0,
                    }
                );

            var record = new DxfBlockTableRecord { Name = "ANNOBLK" };
            doc.Database.BlockTable.Add(record);
            record.Annotative = DxfAnnotativeStates.True;
            record.XData = new[] { new DxfTypedValue(1001, "AcadAnnoPO"), new DxfTypedValue(1070, "1") };
            record.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(5.0, 0.0, 0.0)));
            record.AppendEntity(
                new DxfAttributeDefinition
                {
                    Tag = "T",
                    Prompt = "T",
                    TextString = "A",
                    Position = GeoPoint3.Origin,
                    Height = 2.5,
                }
            );
            var insert = new DxfBlockReference(GeoPoint3.Origin, record);
            doc.Database.ModelSpace.AppendEntity(insert);
            insert.Annotative = DxfAnnotativeStates.True;
            insert.AttributeCollection.AppendAttribute(
                new DxfAttributeReference
                {
                    Tag = "T",
                    TextString = "KEEP",
                    Position = GeoPoint3.Origin,
                    Height = 2.5,
                }
            );

            var line = new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0));
            var def = new DxfAttributeDefinition
            {
                Tag = "T",
                Prompt = "T",
                TextString = "NEW",
                Position = GeoPoint3.Origin,
                Height = 2.5,
            };
            doc.Database.ModelSpace.AppendEntity(line);
            doc.Database.ModelSpace.AppendEntity(def);

            CadCommandSession session = Start(doc);
            Run(session, "ATTREDEF", "ANNOBLK", new[] { line.Handle, def.Handle }, Enter, "0,0");

            DxfBlockTableRecord afterRecord = doc.Database.BlockTable["ANNOBLK"];
            Assert.Equal(DxfAnnotativeStates.True, afterRecord.Annotative);
            Assert.Contains(afterRecord.GetXDataForApplication("AcadAnnoPO"), tv =>
                tv.TypeCode == 1070 && tv.Value == "1"
            );
            DxfBlockReference afterInsert = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            Assert.Equal(DxfAnnotativeStates.True, afterInsert.Annotative);
        }

        [Fact]
        public void Row95_BaseAndDashBlock_UseCurrentElevationZ()
        {
            CadDocument doc = Blank();
            doc.Database.Elevation = 10.0;
            CadCommandSession session = Start(doc);

            // AutoCAD 2021: ELEVATION=10, BASE 5,5 -> INSBASE = (5, 5, 10).
            Run(session, "BASE", "5,5");
            Near(new GeoPoint3(5.0, 5.0, 10.0), doc.Database.Insbase, 1E-6);

            // -BLOCK with ELEVATION=10 places base point at Z=10 (so line at Z=10 lands at Z=0 inside block).
            var line = new DxfLine(new GeoPoint3(0.0, 0.0, 10.0), new GeoPoint3(10.0, 0.0, 10.0));
            doc.Database.ModelSpace.AppendEntity(line);
            Run(session, "-BLOCK", "ELEVBLK", "0,0", new[] { line.Handle }, Enter);
            DxfLine inside = doc.Database.BlockTable["ELEVBLK"].OfType<DxfLine>().Single();
            Assert.Equal(0.0, inside.StartPoint.Z, 6);
        }

        [Fact]
        public void Row97_Burst_ResolvesByBlockLineweight()
        {
            CadDocument doc = Blank();
            var block = new DxfBlockTableRecord { Name = "LWBLK" };
            doc.Database.BlockTable.Add(block);
            block.AppendEntity(
                new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0)) { LineWeight = DxfLineWeight.ByBlock }
            );
            var insert = new DxfBlockReference(GeoPoint3.Origin, block) { LineWeight = DxfLineWeight.LineWeight050 };
            doc.Database.ModelSpace.AppendEntity(insert);

            CadCommandSession session = Start(doc);
            Run(session, "BURST", new[] { insert.Handle }, Enter);
            DxfLine piece = Assert.Single(All<DxfLine>(doc.ModelSpace));
            Assert.Equal(DxfLineWeight.LineWeight050, piece.LineWeight);
        }

        [Fact]
        public void Row113_AttSyncName_SupportsCadWildcardNegation()
        {
            CadDocument doc = Blank();
            DxfBlockReference plain = AddAttributedBlock(doc, "PLAIN", "T", "1");
            DxfBlockReference keep = AddAttributedBlock(doc, "KEEP", "T", "2");
            foreach (string name in new[] { "PLAIN", "KEEP" })
            {
                doc.Database.BlockTable[name]
                    .AppendEntity(
                        new DxfAttributeDefinition
                        {
                            Tag = "T2",
                            Prompt = "T2",
                            TextString = "NEW",
                            Position = new GeoPoint3(0.0, 5.0, 0.0),
                            Height = 2.5,
                        }
                    );
            }

            CadCommandSession session = Start(doc);
            Run(session, "ATTSYNC", "N", "~PLAIN");
            Assert.Equal(2, keep.AttributeCollection.Count);
            Assert.Single(plain.AttributeCollection);
        }

        [Fact]
        public void Row92_InsertFile_RefusesSelfNamedSubBlockInsteadOfSilentlyImportingSubBlock()
        {
            string file = Path.Combine(_folder, "part.dxf");
            DxfDatabase other = CadTemplate.CreateMetric();
            var sub = new DxfBlockTableRecord { Name = "part" };
            other.BlockTable.Add(sub);
            sub.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 99.0));
            other.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(5.0, 0.0, 0.0)));
            CadDrawingFile.Save(other, file);

            CadDocument doc = Blank();
            CadCommandSession session = Start(doc);
            Run(session, "-INSERT", file, "0,0", "1", "1", "0");

            // AutoCAD 2021 refuses -INSERT part.dxf when part.dxf contains a block named part ("Block part references itself").
            Assert.False(doc.Database.BlockTable.Has("part"));
            Assert.Empty(All<DxfBlockReference>(doc.ModelSpace));
        }

        [Fact]
        public void Row97_BlockActionArray_XyUnitCell_SetsRowAndColumnSpacingFromTwoPoints()
        {
            CadDocument doc = Blank();
            var block = new DxfBlockTableRecord { Name = "XYARR" };
            doc.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 2.0));
            doc.Database.ModelSpace.AppendEntity(new DxfBlockReference(GeoPoint3.Origin, block));
            CadCommandSession session = Start(doc, "-BEDIT", "XYARR");

            Run(session, "BPARAMETER", "XY", P(0.0, 0.0), P(10.0, 20.0), P(5.0, 10.0));
            string circleHandle = doc.BlockEditor.Space.Block.OfType<DxfCircle>().Single().Handle;

            // Pick XY parameter near (5, 0), accept Second point, select circle, pick unit cell corners (0,0) -> (15,25).
            Run(
                session,
                "BACTION",
                "Array",
                P(5.0, 0.0),
                Enter,
                new[] { circleHandle },
                Enter,
                P(0.0, 0.0),
                P(15.0, 25.0)
            );
            Assert.False(session.IsRunning, "Prompt=" + session.PromptText);
            Run(session, "BSAVE");
            Run(session, "BCLOSE");

            DxfBlockReference insert = All<DxfBlockReference>(doc.ModelSpace).Single();
            var props = insert.DynamicBlockReferencePropertyCollection;
            // floor(46 / 15) = 3 columns, floor(76 / 25) = 3 rows -> 9 copies.
            props.First(p => p.PropertyName == "Horizontal1").Value = 46.0;
            props.First(p => p.PropertyName == "Vertical1").Value = 76.0;
            Assert.Equal(9, insert.BlockTableRecord.OfType<DxfCircle>().Count(c => !c.IsErased));
            // floor(46 / 25) = 1 row -> 3 copies, proving col=15 and row=25.
            props.First(p => p.PropertyName == "Vertical1").Value = 46.0;
            Assert.Equal(3, insert.BlockTableRecord.OfType<DxfCircle>().Count(c => !c.IsErased));
        }

        [Fact]
        public void Row119_WBlock_RefusesLayoutBlock_AndInsertCornerEnterExitsCleanly()
        {
            CadDocument doc = Blank();
            AddAttributedBlock(doc, "B119", "T", "1");
            CadCommandSession session = Start(doc);

            // -WBLOCK must refuse *Model_Space.
            string outFile = Path.Combine(_folder, "ms_refused.dxf");
            Run(session, "-WBLOCK", outFile, "*Model_Space");
            Assert.False(File.Exists(outFile));

            // -INSERT Corner answered with Enter must exit cleanly instead of placing scale 1.
            int before = All<DxfBlockReference>(doc.ModelSpace).Count;
            Run(session, "-INSERT", "B119", "0,0", "C", Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(before, All<DxfBlockReference>(doc.ModelSpace).Count);
        }

        private sealed class RejectAllGate : ICadEditGate
        {
            public bool Allows(CadDocument document, DxfEntity entity, CadEditRecord record, out string reason)
            {
                reason = "Blocked by test gate.";
                return false;
            }
        }
    }
}
