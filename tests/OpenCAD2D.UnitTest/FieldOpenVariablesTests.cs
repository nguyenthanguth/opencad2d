using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Tests that fields evaluated when a drawing is opened or saved read system variables through the command session's
    /// system-variable table at full precision, matching AutoCAD 2021.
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

        private static string[] FourFieldValues(
            CadDocument doc,
            string textHandle,
            string mtextHandle,
            string insertHandle,
            string dimHandle
        ) =>
            new[]
            {
                Entity<DxfDBText>(doc, textHandle).TextString,
                Entity<DxfMText>(doc, mtextHandle).Contents,
                Entity<DxfBlockReference>(doc, insertHandle).AttributeCollection.Single().TextString,
                Entity<DxfDimension>(doc, dimHandle).DimensionText,
            };

        [Fact]
        public void OpenEvaluatesClayerFieldInTextMTextAttributeAndDimension_AndSaveReopenKeepsIt()
        {
            // Red before fix: a drawing made in code has default Clayer "0" without an explicit $CLAYER header entry,
            // so opening it previously turned CLAYER fields in TEXT, MTEXT, attribute and dimension into "####".
            CadDocument doc = DrawingWithFourClayerFields(
                "0",
                out string textHandle,
                out string mtextHandle,
                out string insertHandle,
                out string dimHandle
            );
            Assert.Null(doc.Database.GetHeader("$CLAYER"));
            DxfDimension dim = Entity<DxfDimension>(doc, dimHandle);
            DxfMText marker = dim.DimBlock.OfType<DxfMText>().Single();
            marker.Contents = "UNCHANGED_MARKER";
            string blockNameBefore = dim.DimBlock.Name;
            string markerHandle = marker.Handle;

            CadDocument reopened = CadDocument.From(doc.Database, "default-clayer.dxf");
            Assert.Equal(
                new[] { "0", "0", "0", "0" },
                FourFieldValues(reopened, textHandle, mtextHandle, insertHandle, dimHandle)
            );

            // Dimension text stayed "0", so its *D block must NOT be redrawn (fix3/a39txt rule preserved).
            DxfDimension afterDim = Entity<DxfDimension>(reopened, dimHandle);
            Assert.Equal(blockNameBefore, afterDim.DimBlock.Name);
            DxfMText afterMarker = afterDim.DimBlock.OfType<DxfMText>().Single();
            Assert.Equal(markerHandle, afterMarker.Handle);
            Assert.Equal("UNCHANGED_MARKER", afterMarker.Contents);

            // Saving without a command session and reopening keeps "0" in all four kinds.
            string folder = Path.Combine(Path.GetTempPath(), "oc2d-fld-def-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "default-clayer.dxf");
                reopened.SaveAs(path);

                CadDocument fromDisk = CadDocument.Open(path);
                Assert.Equal(
                    new[] { "0", "0", "0", "0" },
                    FourFieldValues(fromDisk, textHandle, mtextHandle, insertHandle, dimHandle)
                );

                fromDisk.Save();
                CadDocument savedAgain = CadDocument.Open(path);
                Assert.Equal(
                    new[] { "0", "0", "0", "0" },
                    FourFieldValues(savedAgain, textHandle, mtextHandle, insertHandle, dimHandle)
                );
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void OpenUpdatesNamedLayerClayerFieldInAllFourKindsWhenHeaderChanges()
        {
            // Regression guard: a drawing whose header holds $CLAYER keeps it on save/reopen and updates all four
            // kinds (including the dimension's *D block MTEXT) when $CLAYER changes before open.
            CadDocument doc = DrawingWithFourClayerFields(
                "Walls",
                out string textHandle,
                out string mtextHandle,
                out string insertHandle,
                out string dimHandle
            );
            doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "Doors" });

            Assert.Equal(
                new[] { "Walls", "Walls", "Walls", "Walls" },
                FourFieldValues(doc, textHandle, mtextHandle, insertHandle, dimHandle)
            );
            Assert.Equal("Walls", Entity<DxfDimension>(doc, dimHandle).DimBlock.OfType<DxfMText>().Single().Contents);

            string folder = Path.Combine(Path.GetTempPath(), "oc2d-fld-open-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "clayer-fields.dxf");
                doc.SaveAs(path);

                CadDocument opened = CadDocument.Open(path);
                Assert.Equal(
                    new[] { "Walls", "Walls", "Walls", "Walls" },
                    FourFieldValues(opened, textHandle, mtextHandle, insertHandle, dimHandle)
                );
                Assert.Equal(
                    "Walls",
                    Entity<DxfDimension>(opened, dimHandle).DimBlock.OfType<DxfMText>().Single().Contents
                );

                string patched = File.ReadAllText(path).Replace("$CLAYER\n  8\nWalls\n", "$CLAYER\n  8\nDoors\n");
                string pathDoors = Path.Combine(folder, "clayer-doors.dxf");
                File.WriteAllText(pathDoors, patched);

                CadDocument doors = CadDocument.Open(pathDoors);
                Assert.Equal(
                    new[] { "Doors", "Doors", "Doors", "Doors" },
                    FourFieldValues(doors, textHandle, mtextHandle, insertHandle, dimHandle)
                );
                Assert.Equal(
                    "Doors",
                    Entity<DxfDimension>(doors, dimHandle).DimBlock.OfType<DxfMText>().Single().Contents
                );
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void OpenEvaluatesDwgNameDwgPrefixDateVariablesLtscaleAndUnknownVarAsAutoCad2021()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_OPEN" });
            db.Clayer = "L_OPEN";
            db.Ltscale = 2.5;
            db.Dimdsep = ',';
            db.SetHeader("$TDCREATE", new DxfTypedValue(40, "2460842.52083333"));
            db.SetHeader("$TDUPDATE", new DxfTypedValue(40, "2460843.25000000"));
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
                + "%<\\AcVar ACADVER>%\\P"
                + "%<\\AcVar DIMDSEP>%\\P"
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

                DxfDatabase savedRaw = DxfDatabase.Open(renamedPath);
                IReadOnlyList<DxfTypedValue> createdHeader = savedRaw.GetHeader("$TDCREATE");
                IReadOnlyList<DxfTypedValue> updatedHeader = savedRaw.GetHeader("$TDUPDATE");
                Assert.NotNull(createdHeader);
                Assert.NotNull(updatedHeader);
                string expectedCreated = double.Parse(createdHeader[0].Value, CultureInfo.InvariantCulture)
                    .ToString("F6", CultureInfo.InvariantCulture);
                string expectedUpdated = double.Parse(updatedHeader[0].Value, CultureInfo.InvariantCulture)
                    .ToString("F6", CultureInfo.InvariantCulture);

                DateTime beforeOpen = DateTime.Now;
                CadDocument opened = CadDocument.Open(renamedPath);
                string contents = Entity<DxfMText>(opened, mtext.Handle).Contents;
                string[] lines = contents.Split(new[] { "\\P" }, StringSplitOptions.None);
                Assert.Equal(12, lines.Length);
                Assert.Equal("L_OPEN", lines[0]);
                Assert.Equal("reopen-name.dxf", lines[1]);
                Assert.Equal(folder.Replace("\\", "\\\\") + "\\\\", lines[2]);
                Assert.Contains(
                    lines[3],
                    new[]
                    {
                        beforeOpen.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        beforeOpen.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    }
                );
                Assert.Matches(@"^\d{8}\.\d{6}$", lines[4]);
                Assert.Equal(expectedCreated, lines[5]);
                Assert.Equal(expectedUpdated, lines[6]);
                Assert.Equal("2.500000", lines[7]);
                Assert.Equal("31", lines[8]);
                Assert.Equal("24.0", lines[9]);
                Assert.Equal(",", lines[10]);
                Assert.Equal("####", lines[11]);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void OpenWithFieldEvalZero_KeepsCachedSystemVariableFieldValues()
        {
            // Regression guard: FIELDEVAL 0 (no Open bit) leaves cached field text untouched on open.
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
                Assert.Equal(
                    new[] { "Walls", "Walls", "Walls", "Walls" },
                    FourFieldValues(opened, textHandle, mtextHandle, insertHandle, dimHandle)
                );
                Assert.Equal(
                    "Walls",
                    Entity<DxfDimension>(opened, dimHandle).DimBlock.OfType<DxfMText>().Single().Contents
                );
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void SessionSaveAsKeepsSessionExpertValueInAcVarAndDieselFields()
        {
            var db = new DxfDatabase("AC1032");
            var mtext = new DxfMText
            {
                Contents = "x",
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument doc = CadDocument.From(db, "expert-save.dxf");
            CadCommandSession session = Session(doc);

            Run(session, "SETVAR", "EXPERT", "3");
            Assert.True(
                CadFields.Set(
                    mtext,
                    "%<\\AcVar EXPERT>%\\P%<\\AcDiesel $(getvar,expert)>%",
                    CadCommands.FieldContext(session, CadFieldContexts.Demand)
                )
            );
            Assert.Equal("3\\P3", mtext.Contents);

            string folder = Path.Combine(Path.GetTempPath(), "oc2d-fld-expert-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "expert-save.dxf");
                doc.SaveAs(path);

                DxfDatabase saved = DxfDatabase.Open(path);
                Assert.Equal("3\\P3", saved.ModelSpace.OfType<DxfMText>().Single().Contents);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void OpenAndSessionEvaluateRealSystemVariablesAtFullSixPlacePrecision()
        {
            var db = new DxfDatabase("AC1032");
            db.Dimaltf = 0.03937007874015748;
            db.Ltscale = 0.0393700787;
            var mtext = new DxfMText
            {
                Contents = "x",
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument doc = CadDocument.From(db, "reals.dxf");
            CadCommandSession session = Session(doc);

            const string codes = "%<\\AcVar DIMALTF>%\\P%<\\AcVar LTSCALE>%\\P%<\\AcDiesel $(getvar,dimaltf)>%";
            Assert.True(CadFields.Set(mtext, codes, CadCommands.FieldContext(session, CadFieldContexts.Demand)));
            Assert.Equal("0.039370\\P0.039370\\P0.039370", mtext.Contents);

            string folder = Path.Combine(Path.GetTempPath(), "oc2d-fld-reals-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "reals.dxf");
                doc.SaveAs(path);

                CadDocument opened = CadDocument.Open(path);
                Assert.Equal("0.039370\\P0.039370\\P0.039370", Entity<DxfMText>(opened, mtext.Handle).Contents);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
