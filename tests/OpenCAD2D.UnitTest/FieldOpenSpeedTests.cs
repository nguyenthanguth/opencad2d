using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Timing and work-count guards for opening a drawing with 4 000 mixed TEXT, MTEXT and attribute fields
    /// (<c>AcVar CLAYER</c>, date/time variables, <c>AcObjProp</c> and <c>AcDiesel</c>).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class FieldOpenSpeedTests
    {
        private const string FixedTdCreate = "2460842.52083333";
        private const string FixedTdUpdate = "2460843.25000000";

        private readonly ITestOutputHelper _output;

        public FieldOpenSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        internal static void WriteMixedFieldDrawing(string dxfPath, int fieldCount, string layerName = "L_FIELDS")
        {
            var db = new DxfDatabase("AC1032");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = layerName });
            db.Clayer = layerName;
            db.Ltscale = 1.5;
            db.SetHeader("$TDCREATE", new DxfTypedValue(40, FixedTdCreate));
            db.SetHeader("$TDUPDATE", new DxfTypedValue(40, FixedTdUpdate));

            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 10.0) { Layer = layerName };
            db.ModelSpace.AppendEntity(circle);
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30.0, 40.0, 0)) { Layer = layerName };
            db.ModelSpace.AppendEntity(line);

            var block = new DxfBlockTableRecord { Name = "BLK_FLD" };
            db.BlockTable.Add(block);
            var def = new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "x", "TAG1", "Tag 1", null);
            block.AppendEntity(def);

            CadDocument doc = CadDocument.From(db, Path.GetFileName(dxfPath));
            CadCommandSession session = Session(doc);
            CadFieldContext context = CadCommands.FieldContext(session, CadFieldContexts.Demand);

            string circleDec = ulong.Parse(circle.Handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                .ToString(CultureInfo.InvariantCulture);
            string lineDec = ulong.Parse(line.Handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                .ToString(CultureInfo.InvariantCulture);

            string[] codes =
            {
                "%<\\AcVar CLAYER>%",
                "%<\\AcVar CreateDate \\f \"yyyy-MM-dd\">%",
                "%<\\AcVar SaveDate \\f \"yyyy-MM-dd\">%",
                "%<\\AcVar TDCREATE>%",
                "%<\\AcVar Date \\f \"yyyy-MM-dd\">%",
                "%<\\AcObjProp Object(%<\\_ObjId " + circleDec + ">%).Area \\f \"%lu2%pr2\">%",
                "%<\\AcObjProp Object(%<\\_ObjId " + lineDec + ">%).Length \\f \"%lu2%pr2\">%",
                "%<\\AcObjProp Object(%<\\_ObjId " + lineDec + ">%).Layer>%",
                "%<\\AcDiesel $(getvar,clayer)>%",
                "%<\\AcDiesel $(upper,$(getvar,clayer))-$(+,10,25)>%",
            };

            for (int i = 0; i < fieldCount; i++)
            {
                double x = (i % 100) * 20.0;
                double y = (i / 100) * 10.0;
                string code = codes[i % codes.Length];
                DxfEntity target;
                int entityKind = i % 3;

                if (entityKind == 0)
                {
                    var text = new DxfDBText
                    {
                        TextString = "x",
                        Position = new GeoPoint3(x, y, 0),
                        Height = 2.5,
                    };
                    db.ModelSpace.AppendEntity(text);
                    target = text;
                }
                else if (entityKind == 1)
                {
                    var mtext = new DxfMText
                    {
                        Contents = "x",
                        Location = new GeoPoint3(x, y, 0),
                        TextHeight = 2.5,
                    };
                    db.ModelSpace.AppendEntity(mtext);
                    target = mtext;
                }
                else
                {
                    var insert = new DxfBlockReference(new GeoPoint3(x, y, 0), block);
                    db.ModelSpace.AppendEntity(insert);
                    var attr = new DxfAttributeReference();
                    attr.SetAttributeFromBlock(def, insert.BlockTransform);
                    insert.AttributeCollection.AppendAttribute(attr);
                    target = attr;
                }

                Assert.True(CadFields.Set(target, code, context));
            }

            db.Save(dxfPath);
        }

        private static List<(string Kind, string Handle, string Words, string RootFieldHandle)> CollectFields(
            DxfDatabase db
        )
        {
            var items = new List<(string, string, string, string)>();

            foreach (DxfEntity entity in db.ModelSpace)
            {
                if (entity is DxfDBText text && text.GetField() is DxfField textField)
                {
                    items.Add(("TEXT", text.Handle, text.TextString, textField.Handle));
                }
                else if (entity is DxfMText mtext && mtext.GetField() is DxfField mtextField)
                {
                    items.Add(("MTEXT", mtext.Handle, mtext.Contents, mtextField.Handle));
                }
                else if (entity is DxfBlockReference insert)
                {
                    foreach (DxfAttributeReference attr in insert.AttributeCollection)
                    {
                        if (attr.GetField() is DxfField attrField)
                        {
                            items.Add(("ATTRIB", attr.Handle, attr.TextString, attrField.Handle));
                        }
                    }
                }
            }

            return items;
        }

        private static void AssertFieldValues(
            List<(string Kind, string Handle, string Words, string RootFieldHandle)> items,
            int expectedCount,
            string expectedClayer,
            string expectedLineLayer,
            string expectedDate,
            string expectedCreateDate,
            string expectedSaveDate
        )
        {
            Assert.Equal(expectedCount, items.Count);
            string expectedTdCreate = double.Parse(FixedTdCreate, CultureInfo.InvariantCulture)
                .ToString("F6", CultureInfo.InvariantCulture);

            for (int i = 0; i < items.Count; i++)
            {
                string expected;

                switch (i % 10)
                {
                    case 0:
                    case 8:
                        expected = expectedClayer;
                        break;
                    case 1:
                        expected = expectedCreateDate;
                        break;
                    case 2:
                        expected = expectedSaveDate;
                        break;
                    case 3:
                        expected = expectedTdCreate;
                        break;
                    case 4:
                        expected = expectedDate;
                        break;
                    case 5:
                        expected = "314.16";
                        break;
                    case 6:
                        expected = "50.00";
                        break;
                    case 7:
                        expected = expectedLineLayer;
                        break;
                    default:
                        expected = expectedClayer.ToUpperInvariant() + "-35";
                        break;
                }

                Assert.Equal(expected, items[i].Words);
            }
        }

        [Fact]
        public void OpeningADrawingWithMixedFields_UpdatesExistingFieldsInPlaceWithoutRebuildingFieldHandles()
        {
            const int fieldCount = 120;
            string folder = Path.Combine(Path.GetTempPath(), "oc2d-fld2-inplace-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "mixed-120.dxf");
                WriteMixedFieldDrawing(path, fieldCount, "L_FIELDS");

                DxfDatabase rawBefore = DxfDatabase.Open(path);
                List<(string Kind, string Handle, string Words, string RootFieldHandle)> before = CollectFields(
                    rawBefore
                );
                string expectedCreateDate = rawBefore.Tdcreate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string expectedSaveDate = rawBefore.Tdupdate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string expectedDate = before[4].Words;

                // Open unchanged: all FIELD handles remain intact in place with zero full rebuilds and one record read per FIELD.
                CadDocument openedUnchanged = CadDocument.Open(path);
                Assert.Equal(0, CadFields.LastUpdateFullRebuilds);
                Assert.Equal(fieldCount * 2, CadFields.LastUpdateRecordReads);
                List<(string Kind, string Handle, string Words, string RootFieldHandle)> afterUnchanged = CollectFields(
                    openedUnchanged.Database
                );
                AssertFieldValues(
                    afterUnchanged,
                    fieldCount,
                    "L_FIELDS",
                    "L_FIELDS",
                    expectedDate,
                    expectedCreateDate,
                    expectedSaveDate
                );
                Assert.Equal(
                    before.Select(b => b.RootFieldHandle).ToArray(),
                    afterUnchanged.Select(a => a.RootFieldHandle).ToArray()
                );

                // Change $CLAYER on disk and reopen: every CLAYER and DIESEL field updates its text AND keeps its FIELD handle.
                string changedPath = Path.Combine(folder, "mixed-120-changed.dxf");
                rawBefore.LayerTable.Add(new DxfLayerTableRecord { Name = "L_OPENED" });
                rawBefore.Clayer = "L_OPENED";
                rawBefore.Save(changedPath);

                CadDocument openedChanged = CadDocument.Open(changedPath);
                Assert.Equal(0, CadFields.LastUpdateFullRebuilds);
                Assert.Equal(fieldCount * 2, CadFields.LastUpdateRecordReads);
                List<(string Kind, string Handle, string Words, string RootFieldHandle)> afterChanged = CollectFields(
                    openedChanged.Database
                );
                AssertFieldValues(
                    afterChanged,
                    fieldCount,
                    "L_OPENED",
                    "L_FIELDS",
                    expectedDate,
                    expectedCreateDate,
                    expectedSaveDate
                );
                Assert.Equal(
                    before.Select(b => b.RootFieldHandle).ToArray(),
                    afterChanged.Select(a => a.RootFieldHandle).ToArray()
                );
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void UpdatingFieldsInPlaceOnR2004AndWithUndo_PreservesHandlesAndRestoresPriorValues()
        {
            string folder = Path.Combine(Path.GetTempPath(), "oc2d-fld2-r2004-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                var db = new DxfDatabase("AC1018");
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_ONE" });
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_TWO" });
                db.Clayer = "L_ONE";
                var text = new DxfDBText
                {
                    TextString = "x",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 2.5,
                };
                db.ModelSpace.AppendEntity(text);
                CadDocument doc = CadDocument.From(db, "r2004.dxf");
                CadCommandSession session = Session(doc);
                Assert.True(
                    CadFields.Set(
                        text,
                        "%<\\AcVar CLAYER \\f \"%tc1\">%",
                        CadCommands.FieldContext(session, CadFieldContexts.Demand)
                    )
                );

                string fieldHandle = text.GetField().Handle;
                string childHandle = text.GetField().GetChildren()[0].Handle;
                string path = Path.Combine(folder, "r2004.dxf");
                db.Clayer = "L_TWO";
                db.Save(path);

                CadDocument opened = CadDocument.Open(path);
                Assert.Equal(0, CadFields.LastUpdateFullRebuilds);
                DxfDBText reopenedText = Entity<DxfDBText>(opened, text.Handle);
                Assert.Equal("L_TWO", reopenedText.TextString);
                Assert.Equal(fieldHandle, reopenedText.GetField().Handle);
                Assert.Equal(childHandle, reopenedText.GetField().GetChildren()[0].Handle);
                Assert.Equal("L_TWO", reopenedText.GetField().GetChildren()[0].GetStringValue());

                // Save rollback via undo list restores both text and cached FIELD value in place.
                opened.Database.Clayer = "L_ONE";
                var undo = new List<Action>();
                int changed = CadFields.UpdateAll(
                    opened,
                    CadFieldContexts.Save,
                    CadCommands.VariableLookup(opened),
                    undo
                );
                Assert.Equal(1, changed);
                Assert.Equal(0, CadFields.LastUpdateFullRebuilds);
                Assert.Equal("L_ONE", reopenedText.TextString);
                Assert.Equal("L_ONE", reopenedText.GetField().GetChildren()[0].GetStringValue());

                foreach (Action revert in undo)
                {
                    revert();
                }

                Assert.Equal("L_TWO", reopenedText.TextString);
                Assert.Equal("L_TWO", reopenedText.GetField().GetChildren()[0].GetStringValue());
                Assert.Equal(fieldHandle, reopenedText.GetField().Handle);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void UpdateAll_DoesNotAddFieldClassWhenNoFieldHoldsEvaluationReason()
        {
            var db = new DxfDatabase("AC1032");
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
                TextString = "date",
            };
            db.ModelSpace.AppendEntity(text);
            CadDocument doc = CadDocument.From(db, "date-field.dxf");
            CadCommandSession session = Session(doc);
            Assert.True(
                CadFields.Set(
                    text,
                    "%<\\AcVar Date \\f \"yyyy-MM-dd\">%",
                    CadCommands.FieldContext(session, CadFieldContexts.Demand)
                )
            );

            // Strip the FIELD class entry from CLASSES to simulate a drawing that lacks it.
            string dxf = db.ToText();
            int fieldClass = dxf.IndexOf("  0\nCLASS\n  1\nFIELD\n", StringComparison.Ordinal);
            Assert.True(fieldClass >= 0);
            int nextEntry = dxf.IndexOf("  0\n", fieldClass + 10, StringComparison.Ordinal);
            Assert.True(nextEntry > fieldClass);
            string withoutClass = dxf.Substring(0, fieldClass) + dxf.Substring(nextEntry);
            Assert.DoesNotContain("\n  1\nFIELD\n", withoutClass);

            CadDocument stripped = CadDocument.From(DxfDatabase.Parse(withoutClass), "date-field.dxf");
            int changed = CadFields.UpdateAll(stripped, CadFieldContexts.Open);
            Assert.Equal(0, changed);
            Assert.DoesNotContain("\n  1\nFIELD\n", stripped.Database.ToText());
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void OpeningADrawingWithFourThousandMixedFields_FinishesWellUnderFiveSeconds()
        {
            const int fieldCount = 4000;
            string folder = Path.Combine(Path.GetTempPath(), "oc2d-fld2-speed-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "mixed-4000.dxf");
                WriteMixedFieldDrawing(path, fieldCount, "L_FIELDS");

                DxfDatabase raw = DxfDatabase.Open(path);
                List<(string Kind, string Handle, string Words, string RootFieldHandle)> before = CollectFields(raw);
                string expectedCreateDate = raw.Tdcreate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string expectedSaveDate = raw.Tdupdate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string expectedDate = before[4].Words;

                string changedPath = Path.Combine(folder, "mixed-4000-changed.dxf");
                raw.LayerTable.Add(new DxfLayerTableRecord { Name = "L_OPENED" });
                raw.Clayer = "L_OPENED";
                raw.Save(changedPath);

                CadDocument openedUnchanged = null;
                TimeSpan unchangedBest = SpeedGuard.AssertWithin(
                    5.0,
                    () => openedUnchanged = CadDocument.Open(path),
                    attempts: 3
                );
                _output.WriteLine(
                    "4 000 mixed fields open (unchanged): "
                        + unchangedBest.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture)
                        + " s"
                );
                AssertFieldValues(
                    CollectFields(openedUnchanged.Database),
                    fieldCount,
                    "L_FIELDS",
                    "L_FIELDS",
                    expectedDate,
                    expectedCreateDate,
                    expectedSaveDate
                );

                CadDocument openedChanged = null;
                TimeSpan changedBest = SpeedGuard.AssertWithin(
                    5.0,
                    () => openedChanged = CadDocument.Open(changedPath),
                    attempts: 3
                );
                _output.WriteLine(
                    "4 000 mixed fields open (CLAYER changed): "
                        + changedBest.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture)
                        + " s"
                );
                AssertFieldValues(
                    CollectFields(openedChanged.Database),
                    fieldCount,
                    "L_OPENED",
                    "L_FIELDS",
                    expectedDate,
                    expectedCreateDate,
                    expectedSaveDate
                );
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
