using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A colour of a table that is not in the list of a colour box is shown in it as the other colour boxes show it (a true
    /// colour as <c>255,128,0</c>, an index as <c>Color 42</c>), not as ByBlock, Red or a blank box.
    /// </summary>
    public sealed class TableColorChoiceTests
    {
        private static CadDocument Opened()
        {
            var model = new MainViewModel();
            var document = CadDocument.From(CadTemplate.CreateMetric(), "tables.dxf");
            model.OpenDocument(document);
            model.ShowInsertTable = dialog =>
            {
                dialog.Ok();
                return true;
            };
            model.Execute("TABLE");
            model.Execute("0,0");
            model.Escape();
            return document;
        }

        [Fact]
        public void TheModifyDialog_ShowsATrueColourAndAnIndexNotInItsList_AndKeepsThemAtOk()
        {
            CadDocument document = Opened();
            var style = (DxfTableStyle)document.Database.TableStyleDictionary["Standard"];
            style.SetColor(DxfColor.FromRgb(255, 128, 0), DxfRowType.DataRow);
            style.SetColor(DxfColor.FromColorIndex(DxfColorMethod.ByAci, 42), DxfRowType.HeaderRow);
            style.SetBackgroundColorNone(false, DxfRowType.DataRow);
            style.SetBackgroundColor(DxfColor.FromRgb(10, 20, 30), DxfRowType.DataRow);

            var modify = new TableStyleModifyViewModel(document, "Standard", false);
            modify.CellStyle = "Data";

            Assert.Equal("255,128,0", modify.TextColor.Name);
            Assert.Contains(modify.TextColor, modify.ColorChoices);
            Assert.Equal(0xFF8000, modify.TextColor.Rgb);
            Assert.Equal("10,20,30", modify.Fill.Name);
            Assert.Contains(modify.Fill, modify.Fills);

            modify.CellStyle = "Header";
            Assert.Equal("Color 42", modify.TextColor.Name);
            Assert.Contains(modify.TextColor, modify.ColorChoices);

            // A box whose list changes writes back no selection; it must change nothing.
            modify.Fill = null;
            modify.TextColor = null;
            modify.CellStyle = "Data";
            modify.Fill = modify.Fill;
            modify.TextColor = modify.TextColor;
            modify.Ok();

            style = (DxfTableStyle)document.Database.TableStyleDictionary["Standard"];
            Assert.Equal(128, style.Color(DxfRowType.DataRow).Green);
            Assert.Equal(20, style.BackgroundColor(DxfRowType.DataRow).Green);
            Assert.Equal(42, style.Color(DxfRowType.HeaderRow).ColorIndex);
        }
    }
}
