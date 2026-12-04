using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Setting Transparency on selected entities through <see cref="CadPropertyEditor.Set"/>, leaving CETRANSPARENCY
    /// untouched, as one undo step (U12-05).
    /// </summary>
    public class SelectionTransparencyAndStylesTests
    {
        private static string TransparencyOf(CadDocument document, string handle) =>
            CadProperties.TransparencyText(document.FindEntity(handle).Transparency);

        [Fact]
        public void PropertyEditor_SetTransparencyOnEntities_ChangesThemInOneUndoStep_AndLeavesCetransparencyAlone()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            var line1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var line2 = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(100, 20, 0));
            db.ModelSpace.AppendEntity(line1);
            db.ModelSpace.AppendEntity(line2);
            document = CadDocument.From(db, "transparency.dxf");
            string h1 = line1.Handle;
            string h2 = line2.Handle;

            Assert.True(CadPropertyEditor.Set(document, null, "Transparency", "20").Succeeded);
            Assert.Equal("20", CadProperties.TransparencyText(document.Database.Cetransparency));

            CadEditResult result = CadPropertyEditor.Set(document, new[] { h1, h2 }, "Transparency", "50");

            Assert.True(result.Succeeded, result.Message);
            Assert.Equal("50", TransparencyOf(document, h1));
            Assert.Equal("50", TransparencyOf(document, h2));
            Assert.Equal("20", CadProperties.TransparencyText(document.Database.Cetransparency));
            Assert.Equal("Properties", document.NextUndo.Name);

            Assert.True(document.Undo());

            Assert.Equal("ByLayer", TransparencyOf(document, h1));
            Assert.Equal("ByLayer", TransparencyOf(document, h2));
            Assert.Equal("20", CadProperties.TransparencyText(document.Database.Cetransparency));
        }

        [Fact]
        public void PropertyEditor_SetTransparencyOnEntities_SupportsByLayerByBlockAndRefusesOutOfRangeOrLockedLayer()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
            var unlocked = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0));
            var locked = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(50, 10, 0)) { Layer = "LOCKED" };
            db.ModelSpace.AppendEntity(unlocked);
            db.ModelSpace.AppendEntity(locked);
            document = CadDocument.From(db, "transparency-rules.dxf");

            Assert.True(
                CadPropertyEditor.Set(document, new[] { unlocked.Handle }, "Transparency", "ByBlock").Succeeded
            );
            Assert.Equal("ByBlock", TransparencyOf(document, unlocked.Handle));

            Assert.True(
                CadPropertyEditor.Set(document, new[] { unlocked.Handle }, "Transparency", "ByLayer").Succeeded
            );
            Assert.Equal("ByLayer", TransparencyOf(document, unlocked.Handle));

            Assert.True(CadPropertyEditor.Set(document, new[] { unlocked.Handle }, "Transparency", "91").Refused);
            Assert.True(CadPropertyEditor.Set(document, new[] { unlocked.Handle }, "Transparency", "clear").Refused);

            CadEditResult lockedResult = CadPropertyEditor.Set(document, new[] { locked.Handle }, "Transparency", "40");
            Assert.True(lockedResult.Refused);
            Assert.Contains("locked", lockedResult.Message);
            Assert.Equal("ByLayer", TransparencyOf(document, locked.Handle));
        }

        [Fact]
        public void SharedGeneral_ReadsTransparencyAndFourStylesWithFilteredHandlesAndCaseCanonicalization()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Notes", FileName = "txt" });
            db.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "Arch" });

            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0))
            {
                Transparency = new DxfTransparency((byte)Math.Floor(255.0 * 70 / 100.0)), // 30%
            };
            var text = new DxfDBText
            {
                TextString = "A",
                Height = 2.5,
                TextStyleName = "NOTES", // uppercase; table holds "Notes"
                Position = new GeoPoint3(0, 10, 0),
                Transparency = new DxfTransparency((byte)Math.Floor(255.0 * 70 / 100.0)),
            };
            var mtext = new DxfMText
            {
                Contents = "B",
                TextHeight = 2.5,
                TextStyleName = "Notes",
                Location = new GeoPoint3(0, 20, 0),
                Transparency = DxfTransparency.ByLayer,
            };
            var leader = new DxfLeader
            {
                DimensionStyleName = "ARCH",
                Transparency = new DxfTransparency((byte)Math.Floor(255.0 * 70 / 100.0)),
            };
            leader.AppendVertex(new GeoPoint3(0, 30, 0));
            leader.AppendVertex(new GeoPoint3(10, 40, 0));
            db.ModelSpace.AppendEntity(line);
            db.ModelSpace.AppendEntity(text);
            db.ModelSpace.AppendEntity(mtext);
            db.ModelSpace.AppendEntity(leader);
            document = CadDocument.From(db, "shared.dxf");

            // Agreeing transparency (30%), agreeing text style canonicalized to "Notes", dim style canonicalized to "Arch", no mleader/table.
            CadSharedGeneral agreed = CadProperties.SharedGeneral(
                document,
                new[] { line.Handle, text.Handle, leader.Handle }
            );
            Assert.Equal("30", agreed.Transparency);
            Assert.Equal("Notes", agreed.TextStyle);
            Assert.Equal(new[] { text.Handle }, agreed.TextStyleHandles);
            Assert.Equal("Arch", agreed.DimStyle);
            Assert.Equal(new[] { leader.Handle }, agreed.DimStyleHandles);
            Assert.Null(agreed.MLeaderStyle);
            Assert.Empty(agreed.MLeaderStyleHandles);
            Assert.Null(agreed.TableStyle);
            Assert.Empty(agreed.TableStyleHandles);

            // Adding mtext with different transparency makes transparency *Varies*, while TextStyle still agrees on "Notes".
            CadSharedGeneral mixedTrans = CadProperties.SharedGeneral(document, new[] { text.Handle, mtext.Handle });
            Assert.Equal(CadPropertyRow.VariesText, mixedTrans.Transparency);
            Assert.Equal("Notes", mixedTrans.TextStyle);
            Assert.Equal(2, mixedTrans.TextStyleHandles.Count);

            // Changing mtext to Standard makes TextStyle *Varies*.
            Assert.True(CadPropertyEditor.Set(document, new[] { mtext.Handle }, "Style", "Standard").Succeeded);
            CadSharedGeneral mixedStyle = CadProperties.SharedGeneral(document, new[] { text.Handle, mtext.Handle });
            Assert.Equal(CadPropertyRow.VariesText, mixedStyle.TextStyle);
        }
    }
}
