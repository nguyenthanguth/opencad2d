using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A table of model space, seen through a viewport of a layout that is worked through (MSPACE), takes a click on a cell and a
    /// double click into it, the point being in model units as the canvas gives it.
    /// </summary>
    public sealed class TableCellInViewportTests
    {
        private static MainViewModel Opened(out CadDocument document)
        {
            var model = new MainViewModel();
            document = CadDocument.From(CadTemplate.CreateMetric(), "viewport-cells.dxf");
            model.OpenDocument(document);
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
            model.Execute("CTAB");
            model.Execute("Layout1");
            var view = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 150,
                Height = 100,
                ViewCenter = new GeoPoint2(60, -20),
                ViewHeight = 100,
                On = true,
            };
            CadDocument opened = document;
            opened.ApplyEdit("add", null, s => s.Append(opened.CurrentSpace, view));
            opened.WorkThrough(view.Handle, "MSPACE");
            Assert.Same(opened.ModelSpace, opened.WorkingSpace);
            return model;
        }

        [Fact]
        public void AClickInACellSelectsItThroughTheViewport()
        {
            MainViewModel model = Opened(out CadDocument document);

            Assert.True(model.SelectTableCellAt(new GeoPoint2(20, -25), false));

            Assert.Equal(document.ModelSpace.Block.OfType<DxfTable>().Single().Handle, model.TableCell.Handle);
            Assert.Equal("A3", model.TableCell.CellName);
        }

        [Fact]
        public void ZoomToAFindOfModelSpace_ZoomsTheViewport_AndKeepsTheLayout()
        {
            MainViewModel model = Opened(out CadDocument document);
            DxfViewport through = document.ActiveViewport;
            DxfTable table = document.ModelSpace.Block.OfType<DxfTable>().Single();
            double height = through.ViewHeight;

            model.ZoomToObjects(new[] { table.Handle });

            Assert.False(document.CurrentSpace.IsModel);
            Assert.Same(document.ModelSpace, document.WorkingSpace);
            Assert.NotEqual(height, document.ActiveViewport.ViewHeight);
        }

        [Fact]
        public void ADoubleClickInACellEditsItThroughTheViewport()
        {
            MainViewModel model = Opened(out _);

            Assert.True(model.EditTableCellAt(new GeoPoint2(20, -25)));

            Assert.True(model.IsMTextEditorShown);
            Assert.Equal(2, model.TextEditor.Edit.TableRow);
            model.CloseTextEditor(false);
        }
    }
}
