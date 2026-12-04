using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Window-free tests for U-B leftovers: closing the Block Authoring Palettes when the Block Editor closes or the last
    /// drawing closes, and hiding the Table Cell tab when a closed drawing hands over to another open drawing via Show().
    /// </summary>
    public sealed class BlockAuthoringAndTableCellCloseTests
    {
        private static CadDocument DrawingWithBlock(string title)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var panel = new DxfBlockTableRecord { Name = "PANEL", Origin = GeoPoint3.Origin };
            database.BlockTable.Add(panel);
            panel.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(100, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(200, 0, 0), panel));
            return CadDocument.From(database, title);
        }

        private static string InsertTable(MainViewModel model)
        {
            model.ShowInsertTable = dialog =>
            {
                dialog.Columns = "3";
                dialog.ColumnWidth = "40";
                dialog.DataRows = "2";
                dialog.Ok();
                return true;
            };
            model.Execute("TABLE");
            model.Execute("0,0");
            model.Escape();
            return model.Document.ModelSpace.Block.OfType<DxfTable>().Single().Handle;
        }

        [Fact]
        public void Bclose_ClosesTheAuthoringPalettes()
        {
            var model = new MainViewModel { AskSaveChanges = _ => CadSaveChoice.DontSave };
            model.OpenDocument(DrawingWithBlock("a.dxf"));
            model.Execute("-BEDIT");
            model.Execute("PANEL");
            Assert.True(model.IsBlockEditing);

            AuthoringPaletteViewModel palette = null;
            int closeCalls = 0;
            model.ShowAuthoringPalette = shown =>
            {
                palette = shown;

                if (shown == null)
                {
                    closeCalls++;
                }
            };

            model.StartCommand("BAUTHORPALETTE");
            Assert.NotNull(palette);

            model.StartCommand("BCLOSE");

            Assert.False(model.IsBlockEditing);
            Assert.Null(palette);
            Assert.Equal(1, closeCalls);
        }

        [Fact]
        public void ClosingTheLastDrawingInBlockEditor_ClosesTheAuthoringPalettes()
        {
            var model = new MainViewModel { AskSaveChanges = _ => CadSaveChoice.DontSave };
            model.OpenDocument(DrawingWithBlock("last.dxf"));
            model.Execute("-BEDIT");
            model.Execute("PANEL");

            AuthoringPaletteViewModel palette = null;
            int closeCalls = 0;
            model.ShowAuthoringPalette = shown =>
            {
                palette = shown;

                if (shown == null)
                {
                    closeCalls++;
                }
            };

            model.StartCommand("BAUTHORPALETTE");
            Assert.NotNull(palette);

            Assert.True(model.CloseDocument());

            Assert.False(model.HasDocument);
            Assert.False(model.IsBlockEditing);
            Assert.Null(palette);
            Assert.Equal(1, closeCalls);
        }

        [Fact]
        public void SwitchingToAnotherDrawingTab_DoesNotCloseAuthoringPalettes_UntilLastDrawingCloses()
        {
            var model = new MainViewModel { AskSaveChanges = _ => CadSaveChoice.DontSave };
            CadDocument first = DrawingWithBlock("a.dxf");
            CadDocument second = CadDocument.From(CadTemplate.CreateMetric(), "b.dxf");
            model.OpenDocument(first);
            model.Execute("-BEDIT");
            model.Execute("PANEL");

            AuthoringPaletteViewModel palette = null;
            int closeCalls = 0;
            model.ShowAuthoringPalette = shown =>
            {
                palette = shown;

                if (shown == null)
                {
                    closeCalls++;
                }
            };

            model.StartCommand("BAUTHORPALETTE");
            Assert.NotNull(palette);

            // Opening / switching to another drawing tab keeps the palette open.
            model.OpenDocument(second);
            Assert.Same(second, model.Document);
            Assert.NotNull(palette);
            Assert.Equal(0, closeCalls);

            // Closing both drawings (reaching the start screen) closes the palette once.
            Assert.True(model.CloseDocument());
            Assert.True(model.CloseDocument());
            Assert.False(model.HasDocument);
            Assert.Null(palette);
            Assert.Equal(1, closeCalls);
        }

        [Fact]
        public void ClosingDrawingWithTableCellSelected_HandingOverToAnotherOpenDrawing_HidesTheTableCellTab()
        {
            var model = new MainViewModel { AskSaveChanges = _ => CadSaveChoice.DontSave };
            CadDocument first = CadDocument.From(CadTemplate.CreateMetric(), "first.dxf");
            CadDocument second = CadDocument.From(CadTemplate.CreateMetric(), "second.dxf");

            model.OpenDocument(second);
            model.OpenDocument(first);
            string handle = InsertTable(model);
            model.ShowTableCell(new TableCellViewModel(model, handle, 0, 0));
            Assert.True(model.TableCellTab.IsTabVisible);
            Assert.Same(model.TableCellTab, model.SelectedTab);

            Assert.True(model.CloseDocument());

            Assert.Same(second, model.Document);
            Assert.False(model.TableCellTab.IsTabVisible);
            Assert.Null(model.TableCellTab.TabContent);
            Assert.Null(model.TableCell);
            Assert.Null(model.SelectedTab);
        }

        [Fact]
        public void ClosingDrawingWithTableCellSelected_WhenNextOpenDrawingHasATableWithSameHandle_StillHidesTableCellTab()
        {
            var model = new MainViewModel { AskSaveChanges = _ => CadSaveChoice.DontSave };
            CadDocument first = CadDocument.From(CadTemplate.CreateMetric(), "first.dxf");
            CadDocument second = CadDocument.From(CadTemplate.CreateMetric(), "second.dxf");

            model.OpenDocument(second);
            string secondHandle = InsertTable(model);
            model.OpenDocument(first);
            string firstHandle = InsertTable(model);
            Assert.Equal(firstHandle, secondHandle);

            model.ShowTableCell(new TableCellViewModel(model, firstHandle, 0, 0));
            Assert.True(model.TableCellTab.IsTabVisible);

            Assert.True(model.CloseDocument());

            Assert.Same(second, model.Document);
            Assert.False(model.TableCellTab.IsTabVisible);
            Assert.Null(model.TableCellTab.TabContent);
            Assert.Null(model.TableCell);
        }
    }
}
