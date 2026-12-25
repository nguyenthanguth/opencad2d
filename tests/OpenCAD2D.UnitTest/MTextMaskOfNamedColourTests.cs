using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A background mask of the colour ByLayer or ByBlock, which AutoCAD writes as 63 of 256 and 0, is given to an MTEXT.</summary>
    public class MTextMaskOfNamedColourTests
    {
        [Theory]
        [InlineData(false, (short)256)]
        [InlineData(true, (short)0)]
        public void AMaskByLayerOrByBlock_IsWritten_AndReadBack(bool byBlock, short index)
        {
            var database = new DxfDatabase("AC1032");
            var text = new DxfMText
            {
                Contents = "Note",
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 5.0,
            };
            database.ModelSpace.AppendEntity(text);
            var mask = new CadMTextMask(true, 2.0, false, byBlock ? DxfColor.ByBlock : DxfColor.ByLayer);

            mask.ApplyTo(text);

            var read = (DxfMText)DxfDatabase.Parse(database.ToText()).GetObject(text.Handle);
            Assert.Equal(index, read.BackgroundFillColor.ColorIndex);
            Assert.Equal(mask, CadMTextMask.Of(read));
        }
    }
}
