using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The mask behind a dimension's words under DIMTFILL 2: ByLayer and ByBlock
    /// take the colour of the dimension's layer, green on a layer of colour 3, as AutoCAD 2021 plots them.
    /// </summary>
    public class DimensionFillColourTests
    {
        [Theory]
        [InlineData("layer", 0x00FF00)]
        [InlineData("block", 0x00FF00)]
        [InlineData("index", 0xFF0000)]
        public void TheMaskTakesTheColourOfDimtfillclr(string colour, int rgb)
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "G", ColorIndex = 3 });
            document.Database.Clayer = "G";
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimtfill = 2;
            style.Dimtfillclr =
                colour == "layer" ? DxfColor.ByLayer
                : colour == "block" ? DxfColor.ByBlock
                : DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            StandardCurrent(document.Database);
            Run(Session(document), "DIMLINEAR", "0,0", "40,0", "20,8");

            DisplayFill2 mask = Assert.Single(
                new DisplayBuilder(document.Database, document)
                    .Build(document.Database.ModelSpace, true)
                    .Items.OfType<DisplayText2>()
                    .SelectMany(t => t.Parts)
                    .OfType<DisplayFill2>()
            );

            Assert.Equal(rgb, mask.Style.Rgb);
        }
    }
}
