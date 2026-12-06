using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Tests that fields evaluated when a drawing is opened read system variables through the command session's
    /// system-variable table, matching AutoCAD 2021.
    /// </summary>
    public sealed class FieldOpenVariablesTests
    {
        private static CadDocument DrawingWithFourClayerFields(
            string layerName,
            out string textHandle,
            out string mtextHandle,
            out string insertHandle,
            out string dimHandle
        )
        {
            var db = new DxfDatabase("AC1032");

            if (!string.Equals(layerName, "0", StringComparison.OrdinalIgnoreCase))
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = layerName });
                db.Clayer = layerName;
            }

            var text = new DxfDBText
            {
                TextString = "x",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            db.ModelSpace.AppendEntity(text);

            var mtext = new DxfMText
            {
                Contents = "x",
                Location = new GeoPoint3(0, 10, 0),
                TextHeight = 2.5,
            };
            db.ModelSpace.AppendEntity(mtext);

            var block = new DxfBlockTableRecord { Name = "BLK_CLAYER" };
            db.BlockTable.Add(block);
            var def = new DxfAttributeDefinition(new GeoPoint3(0, 20, 0), "x", "LAY", "Layer", null);
            block.AppendEntity(def);
            var insert = new DxfBlockReference(new GeoPoint3(0, 20, 0), block);
            db.ModelSpace.AppendEntity(insert);
            var attr = new DxfAttributeReference();
            attr.SetAttributeFromBlock(def, insert.BlockTransform);
            insert.AttributeCollection.AppendAttribute(attr);

            CadDocument doc = CadDocument.From(db, "clayer-open.dxf");
            CadCommandSession session = Session(doc);
            CadFieldContext context = CadCommands.FieldContext(session, CadFieldContexts.Demand);

            Assert.True(CadFields.Set(text, "%<\\AcVar CLAYER>%", context));
            Assert.True(CadFields.Set(mtext, "%<\\AcVar CLAYER>%", context));
            Assert.True(CadFields.Set(attr, "%<\\AcVar CLAYER>%", context));

            Run(session, "DIMLINEAR", P(0, 30), P(10, 30), "T", "%<\\AcVar CLAYER>%", P(5, 35));
            DxfDimension dim = doc.Database.ModelSpace.OfType<DxfDimension>().Single();

            textHandle = text.Handle;
            mtextHandle = mtext.Handle;
            insertHandle = insert.Handle;
            dimHandle = dim.Handle;
            return doc;
        }

        [Fact]
        public void OpenEvaluatesClayerFieldInTextMTextAttributeAndDimension_AndSaveReopenKeepsIt()
        {
            CadDocument doc = DrawingWithFourClayerFields(
                "Walls",
                out string textHandle,
                out string mtextHandle,
                out string insertHandle,
                out string dimHandle
            );
            doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "Doors" });

            Assert.Equal("Walls", Entity<DxfDBText>(doc, textHandle).TextString);
            Assert.Equal("Walls", Entity<DxfMText>(doc, mtextHandle).Contents);
            Assert.Equal("Walls", Entity<DxfBlockReference>(doc, insertHandle).AttributeCollection.Single().TextString);
            DxfDimension dim = Entity<DxfDimension>(doc, dimHandle);
            Assert.Equal("Walls", dim.DimensionText);
            Assert.Equal("Walls", dim.DimBlock.OfType<DxfMText>().Single().Contents);

            string folder = Path.Combine(Path.GetTempPath(), "oc2d-fld-open-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "clayer-fields.dxf");
                doc.SaveAs(path);

                CadDocument opened = CadDocument.Open(path);
                Assert.Equal("Walls", Entity<DxfDBText>(opened, textHandle).TextString);
                Assert.Equal("Walls", Entity<DxfMText>(opened, mtextHandle).Contents);
                Assert.Equal(
                    "Walls",
                    Entity<DxfBlockReference>(opened, insertHandle).AttributeCollection.Single().TextString
                );
                DxfDimension openedDim = Entity<DxfDimension>(opened, dimHandle);
                Assert.Equal("Walls", openedDim.DimensionText);
                Assert.Equal("Walls", openedDim.DimBlock.OfType<DxfMText>().Single().Contents);

                // Save without an attached command session and reopen: all four fields keep the layer name.
                opened.Save();
                CadDocument reopened = CadDocument.Open(path);
                Assert.Equal("Walls", Entity<DxfDBText>(reopened, textHandle).TextString);
                Assert.Equal("Walls", Entity<DxfMText>(reopened, mtextHandle).Contents);
                Assert.Equal(
                    "Walls",
                    Entity<DxfBlockReference>(reopened, insertHandle).AttributeCollection.Single().TextString
                );
                DxfDimension reopenedDim = Entity<DxfDimension>(reopened, dimHandle);
                Assert.Equal("Walls", reopenedDim.DimensionText);
                Assert.Equal("Walls", reopenedDim.DimBlock.OfType<DxfMText>().Single().Contents);

                // Changing $CLAYER before reopen updates all four on open, including the dimension's *D block.
                string patched = File.ReadAllText(path).Replace("$CLAYER\n  8\nWalls\n", "$CLAYER\n  8\nDoors\n");
                string pathDoors = Path.Combine(folder, "clayer-doors.dxf");
                File.WriteAllText(pathDoors, patched);

                CadDocument doors = CadDocument.Open(pathDoors);
                Assert.Equal("Doors", Entity<DxfDBText>(doors, textHandle).TextString);
                Assert.Equal("Doors", Entity<DxfMText>(doors, mtextHandle).Contents);
                Assert.Equal(
                    "Doors",
                    Entity<DxfBlockReference>(doors, insertHandle).AttributeCollection.Single().TextString
                );
                DxfDimension doorsDim = Entity<DxfDimension>(doors, dimHandle);
                Assert.Equal("Doors", doorsDim.DimensionText);
                Assert.Equal("Doors", doorsDim.DimBlock.OfType<DxfMText>().Single().Contents);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void OpenEvaluatesClayerOnDefaultLayerWithoutHeaderEntry_AndKeepsUnchangedDimensionBlockUntouched()
        {
            // A fresh DxfDatabase has Clayer == "0" without an explicit $CLAYER header entry until written.
            CadDocument doc = DrawingWithFourClayerFields(
                "0",
                out string textHandle,
                out string mtextHandle,
                out string insertHandle,
                out string dimHandle
            );
            DxfDimension dim = Entity<DxfDimension>(doc, dimHandle);
            DxfMText marker = dim.DimBlock.OfType<DxfMText>().Single();
            marker.Contents = "UNCHANGED_MARKER";
            string blockNameBefore = dim.DimBlock.Name;
            string markerHandle = marker.Handle;

            CadDocument reopened = CadDocument.From(doc.Database, "default-clayer.dxf");
            Assert.Equal("0", Entity<DxfDBText>(reopened, textHandle).TextString);
            Assert.Equal("0", Entity<DxfMText>(reopened, mtextHandle).Contents);
            Assert.Equal(
                "0",
                Entity<DxfBlockReference>(reopened, insertHandle).AttributeCollection.Single().TextString
            );

            // Dimension text stayed "0", so its *D block must NOT be redrawn (fix3/a39txt rule preserved).
            DxfDimension afterDim = Entity<DxfDimension>(reopened, dimHandle);
            Assert.Equal("0", afterDim.DimensionText);
            Assert.Equal(blockNameBefore, afterDim.DimBlock.Name);
            DxfMText afterMarker = afterDim.DimBlock.OfType<DxfMText>().Single();
            Assert.Equal(markerHandle, afterMarker.Handle);
            Assert.Equal("UNCHANGED_MARKER", afterMarker.Contents);

            // Saving headless and reopening also keeps "0" in all four entities.
            string folder = Path.Combine(Path.GetTempPath(), "oc2d-fld-def-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "default-clayer.dxf");
                reopened.SaveAs(path);

                CadDocument fromDisk = CadDocument.Open(path);
                Assert.Equal("0", Entity<DxfDBText>(fromDisk, textHandle).TextString);
                Assert.Equal("0", Entity<DxfMText>(fromDisk, mtextHandle).Contents);
                Assert.Equal(
                    "0",
                    Entity<DxfBlockReference>(fromDisk, insertHandle).AttributeCollection.Single().TextString
                );
                Assert.Equal("0", Entity<DxfDimension>(fromDisk, dimHandle).DimensionText);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void OpenEvaluatesDwgNameDwgPrefixDateVariablesLtscaleAndUnknownVarAsAutoCad2021()
        {
            var db = new DxfDatabase("AC1032");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_OPEN" });
            db.Clayer = "L_OPEN";
            db.Ltscale = 2.5;
            var mtext = new DxfMText
            {
                Contents = "x",
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument doc = CadDocument.From(db, "initial.dxf");
            CadCommandSession session = Session(doc);

            const string codes =
                "%<\\AcVar CLAYER>%\\P"
                + "%<\\AcVar DWGNAME>%\\P"
                + "%<\\AcVar DWGPREFIX>%\\P"
                + "%<\\AcVar Date \\f \"yyyy-MM-dd\">%\\P"
                + "%<\\AcVar CDATE>%\\P"
                + "%<\\AcVar TDCREATE>%\\P"
                + "%<\\AcVar TDUPDATE>%\\P"
                + "%<\\AcVar LTSCALE>%\\P"
                + "%<\\AcVar FIELDEVAL>%\\P"
                + "%<\\AcVar NO_SUCH_VAR_XYZ>%";

            Assert.True(CadFields.Set(mtext, codes, CadCommands.FieldContext(session, CadFieldContexts.Demand)));

            string folder = Path.Combine(Path.GetTempPath(), "oc2d-fld-vars-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string savedPath = Path.Combine(folder, "saved-one.dxf");
                string renamedPath = Path.Combine(folder, "reopen-name.dxf");
                doc.SaveAs(savedPath);
                File.Copy(savedPath, renamedPath);

                CadDocument opened = CadDocument.Open(renamedPath);
                string contents = Entity<DxfMText>(opened, mtext.Handle).Contents;
                string[] lines = contents.Split(new[] { "\\P" }, StringSplitOptions.None);
                Assert.Equal(10, lines.Length);
                Assert.Equal("L_OPEN", lines[0]);
                Assert.Equal("reopen-name.dxf", lines[1]);
                Assert.Equal(folder.Replace("\\", "\\\\") + "\\\\", lines[2]);
                Assert.Equal(DateTime.Now.ToString("yyyy-MM-dd"), lines[3]);
                Assert.Matches(@"^\d{8}\.\d{6}$", lines[4]);
                Assert.Matches(@"^\d{7}\.\d{6}$", lines[5]);
                Assert.Matches(@"^\d{7}\.\d{6}$", lines[6]);
                Assert.Equal("2.500000", lines[7]);
                Assert.Equal("31", lines[8]);
                Assert.Equal("####", lines[9]);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void OpenWithFieldEvalZero_KeepsCachedSystemVariableFieldValues()
        {
            CadDocument doc = DrawingWithFourClayerFields(
                "Walls",
                out string textHandle,
                out string mtextHandle,
                out string insertHandle,
                out string dimHandle
            );
            doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "Doors" });
            CadFields.SetEval(doc.Database, 0);

            string folder = Path.Combine(Path.GetTempPath(), "oc2d-fld-fe0-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "fe0.dxf");
                doc.SaveAs(path);

                string patched = File.ReadAllText(path).Replace("$CLAYER\n  8\nWalls\n", "$CLAYER\n  8\nDoors\n");
                string pathDoors = Path.Combine(folder, "fe0-doors.dxf");
                File.WriteAllText(pathDoors, patched);

                CadDocument opened = CadDocument.Open(pathDoors);
                Assert.Equal("Walls", Entity<DxfDBText>(opened, textHandle).TextString);
                Assert.Equal("Walls", Entity<DxfMText>(opened, mtextHandle).Contents);
                Assert.Equal(
                    "Walls",
                    Entity<DxfBlockReference>(opened, insertHandle).AttributeCollection.Single().TextString
                );
                DxfDimension openedDim = Entity<DxfDimension>(opened, dimHandle);
                Assert.Equal("Walls", openedDim.DimensionText);
                Assert.Equal("Walls", openedDim.DimBlock.OfType<DxfMText>().Single().Contents);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
