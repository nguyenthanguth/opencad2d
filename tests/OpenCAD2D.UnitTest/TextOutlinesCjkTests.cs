using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The outlines TXTEXP makes of letters Arial lacks, taken from the fonts Windows draws them in, as the canvas draws them.
    /// </summary>
    public sealed class TextOutlinesCjkTests
    {
        [Theory]
        [InlineData("中")]
        [InlineData("한")]
        [InlineData("あ")]
        [InlineData("繁")]
        public void ALetterOfAnotherScriptHasItsOutline(string letter)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "cjk.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            document.Database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    Position = GeoPoint3.Origin,
                    TextString = letter,
                    Height = 10.0,
                }
            );

            DisplayText2 shown = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Single();

            Assert.NotEmpty(CadTextOutlines.Contours(shown));
        }
    }
}
