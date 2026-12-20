using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.Pds1DimStyleDisplayTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A style modified while the Block Editor is open on a block that draws in it (a text style by STYLE, a dimension style
    /// by DIMSTYLE, a table or multileader style) or a layer's colour changed draws the INSERTs of the block in model space
    /// and in a layout as a regeneration draws them, at once and not when the editor is closed; undo and redo do too, and so
    /// does closing the editor with or without saving. Each test checks every space against a drawing that gets the same
    /// edits and is regenerated after each of them.
    /// </summary>
    public sealed class Bes1StyleModifyWithBlockEditorTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>
        /// A drawing with the block BLK (a box and a dimension of Standard) placed twice in model space and once in the first
        /// layout, next to a line; the Block Editor open on BLK where asked. Everything is written before the first edit, so
        /// that undo has the drawing to go back to.
        /// </summary>
        private static CadDocument OpenDimensions(bool editor)
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            var box = new DxfBlockTableRecord { Name = "BLK" };
            db.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0)));
            box.AppendEntity(new DxfLine(new GeoPoint3(30, 0, 0), new GeoPoint3(30, 20, 0)));
            box.AppendEntity(Dimension(db, 0, -15, "Standard"));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 100, 0), box));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(100, 100, 0), box));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(80, 50, 0)));
            Layout(document, 0).Block.AppendEntity(new DxfBlockReference(new GeoPoint3(20, 20, 0), box));
            document.Regen();
            Frames(document);

            if (editor)
            {
                Assert.True(document.OpenBlockEditor("BLK").Succeeded);
                Frames(document);
            }

            return document;
        }

        /// <summary>
        /// A drawing with a text style S and the block TAG (a TEXT in S and a line) placed twice in model space and once in the
        /// first layout, the Block Editor open on TAG where asked.
        /// </summary>
        private static CadDocument OpenTexts(bool editor)
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "S", FileName = "txt" });
            var tag = new DxfBlockTableRecord { Name = "TAG" };
            db.BlockTable.Add(tag);
            tag.AppendEntity(
                new DxfDBText
                {
                    TextString = "WALL",
                    Position = GeoPoint3.Origin,
                    Height = 5.0,
                    TextStyleName = "S",
                }
            );
            tag.AppendEntity(new DxfLine(new GeoPoint3(0, -3, 0), new GeoPoint3(40, -3, 0)));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), tag));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(100, 0, 0), tag));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(80, 50, 0)));
            Layout(document, 0).Block.AppendEntity(new DxfBlockReference(new GeoPoint3(20, 20, 0), tag));
            document.Regen();
            Frames(document);

            if (editor)
            {
                Assert.True(document.OpenBlockEditor("TAG").Succeeded);
                Frames(document);
            }

            return document;
        }

        /// <summary>The drawing of the table and multileader style tests, the block PACK holding a table and a multileader, the editor open on it.</summary>
        private static CadDocument OpenPack(bool editor)
        {
            CadDocument document = Tsb1StyleModifyInBlockTests.Open(true);

            if (editor)
            {
                Assert.True(document.OpenBlockEditor("PACK").Succeeded);
                Frames(document);
            }

            return document;
        }

        /// <summary>The drawing of the table and multileader style tests (a table and a multileader in model space), the editor open on &lt;Current Drawing&gt;.</summary>
        private static CadDocument OpenCurrent(bool editor)
        {
            CadDocument document = Tsb1StyleModifyInBlockTests.Open(false);

            if (editor)
            {
                Assert.True(document.OpenBlockEditor(CadBlockEditor.CurrentDrawing).Succeeded);
                Frames(document);
            }

            return document;
        }

        private static CadEditResult Wider(CadDocument document)
        {
            CadTextStyleSettings settings = CadTextStyleSettings.Of(
                document.Database.TextStyleTable.First(s => s.Name == "S")
            );
            settings.FileName = "romans.shx";
            return CadTextStyleEditor.Apply(document, "S", settings);
        }

        private static CadEditResult Recoloured(CadDocument document) => CadLayerEditor.SetColor(document, "0", 1);

        private static CadEditResult Larger(CadDocument document)
        {
            SortedDictionary<string, object> values = CadDimStyleEditor.Read(
                document.Database.DimStyleTable["Standard"]
            );
            values["Dimtxt"] = Convert.ToDouble(values["Dimtxt"]) * 2.0;
            values["Dimasz"] = Convert.ToDouble(values["Dimasz"]) * 2.0;
            return CadDimStyleEditor.Apply(document, "Standard", values);
        }

        /// <summary>Every space of the tabs as a regeneration draws it, and the Block Editor's space too while it is open.</summary>
        private static void AssertAsRegen(CadDocument shown, CadDocument whole, string step)
        {
            AssertEverySpaceAsRegen(shown, whole, step);

            if (shown.BlockEditor != null)
            {
                Assert.NotNull(whole.BlockEditor);
                Assert.Equal(
                    DisplayPatchTests.Describe(whole.GetDisplay(whole.BlockEditor.Space)),
                    DisplayPatchTests.Describe(shown.GetDisplay(shown.BlockEditor.Space))
                );
            }
        }

        private static void ModifyUndoRedoClose(
            Func<bool, CadDocument> open,
            Func<CadDocument, CadEditResult> modify,
            bool save
        )
        {
            CadDocument shown = open(true);
            CadDocument whole = open(true);
            List<string> before = DisplayPatchTests.Describe(shown.GetDisplay(shown.ModelSpace));

            foreach (CadDocument document in new[] { shown, whole })
            {
                CadEditResult result = modify(document);
                Assert.True(result.Succeeded, result.Message);
            }

            AssertAsRegen(shown, whole, "modified");
            List<string> after = DisplayPatchTests.Describe(shown.GetDisplay(shown.ModelSpace));
            Assert.NotEqual(before, after);

            Assert.True(shown.Undo());
            Assert.True(whole.Undo());
            AssertAsRegen(shown, whole, "undone");
            Assert.Equal(before, DisplayPatchTests.Describe(shown.GetDisplay(shown.ModelSpace)));

            Assert.True(shown.Redo());
            Assert.True(whole.Redo());
            AssertAsRegen(shown, whole, "redone");
            Assert.Equal(after, DisplayPatchTests.Describe(shown.GetDisplay(shown.ModelSpace)));

            foreach (CadDocument document in new[] { shown, whole })
            {
                Assert.True(document.CloseBlockEditor(save).Succeeded);
            }

            AssertAsRegen(shown, whole, "closed");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TextStyleModified_WithTheBlockEditorOpenOnTheBlock_DrawsItsInsertsAsARegenerationDoes(bool save) =>
            ModifyUndoRedoClose(OpenTexts, Wider, save);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DimensionStyleModified_WithTheBlockEditorOpenOnTheBlock_DrawsItsInsertsAsARegenerationDoes(
            bool save
        ) => ModifyUndoRedoClose(OpenDimensions, Larger, save);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TableStyleModified_WithTheBlockEditorOpenOnTheBlock_DrawsItsInsertsAsARegenerationDoes(bool save) =>
            ModifyUndoRedoClose(OpenPack, Tsb1StyleModifyInBlockTests.Taller, save);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MultileaderStyleModified_WithTheBlockEditorOpenOnTheBlock_DrawsItsInsertsAsARegenerationDoes(
            bool save
        ) => ModifyUndoRedoClose(OpenPack, Tsb1StyleModifyInBlockTests.Bigger, save);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LayerColourChanged_WithTheBlockEditorOpenOnTheBlock_DrawsItsInsertsAsARegenerationDoes(bool save) =>
            ModifyUndoRedoClose(OpenTexts, Recoloured, save);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TableStyleModified_WithTheBlockEditorOpenOnTheCurrentDrawing_DrawsTheTablesAsARegenerationDoes(
            bool save
        ) => ModifyUndoRedoClose(OpenCurrent, Tsb1StyleModifyInBlockTests.Taller, save);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MultileaderStyleModified_WithTheBlockEditorOpenOnTheCurrentDrawing_DrawsTheLeadersAsARegenerationDoes(
            bool save
        ) => ModifyUndoRedoClose(OpenCurrent, Tsb1StyleModifyInBlockTests.Bigger, save);
    }
}
