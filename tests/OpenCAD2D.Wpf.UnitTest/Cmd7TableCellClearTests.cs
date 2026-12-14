using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A table cell whose words are taken out in the editor and committed is written empty; Esc leaves it as it was.</summary>
    public sealed class Cmd7TableCellClearTests
    {
        private static MainViewModel Opened(out CadDocument document, out string handle)
        {
            var model = new MainViewModel();
            document = CadDocument.From(CadTemplate.CreateMetric(), "cells.dxf");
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
            handle = document.ModelSpace.Block.OfType<DxfTable>().Single().Handle;
            Assert.True(CadTableEditor.SetText(document, handle, 2, 0, "OLD").Succeeded);
            return model;
        }

        [Fact]
        public void ACellEmptiedInTheEditorAndClosed_IsWrittenEmpty()
        {
            MainViewModel model = Opened(out CadDocument document, out _);
            model.Execute("TABLEDIT");
            model.Execute("20,-25");
            Assert.True(model.IsMTextEditorShown);
            Assert.Equal(2, model.TextEditor.Edit.TableRow);

            model.TextEditor.Editor.SelectAll();
            model.TextEditor.Editor.Delete();
            model.CloseTextEditor(true);

            Assert.False(model.IsCommandRunning);
            Assert.Equal(string.Empty, document.ModelSpace.Block.OfType<DxfTable>().Single().TextString(2, 0));
        }

        [Fact]
        public void ACellEmptiedInTheEditorAndClosedWithEsc_KeepsItsWords()
        {
            MainViewModel model = Opened(out CadDocument document, out _);
            model.Execute("TABLEDIT");
            model.Execute("20,-25");
            Assert.True(model.IsMTextEditorShown);

            model.TextEditor.Editor.SelectAll();
            model.TextEditor.Editor.Delete();
            model.CloseTextEditor(false);

            Assert.False(model.IsCommandRunning);
            Assert.Equal("OLD", document.ModelSpace.Block.OfType<DxfTable>().Single().TextString(2, 0));
        }
    }
}
