using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>RESETBLOCK puts back an INSERT scaled unlike along its axes too, as AutoCAD 2021 does.</summary>
    public sealed class ResetBlockScaledUnevenlyTests
    {
        [Fact]
        public void ADoorScaledTwoByThree_IsPutBackByResetBlock_AndUBringsItsWidthBack()
        {
            CadDocument document = CadDocument.From(DynamicBlockDrawings.Door(out string handle), "door.dxf");
            CadMake.Run(
                document,
                "set_dynamic_property",
                new CadMakeArgs().Set("handles", new[] { handle }).Set("name", "Width").Set("value", "1200")
            );
            var insert = (DxfBlockReference)document.FindEntity(handle);
            string placed = insert.Name;
            insert.ScaleFactors = new GeoVector3(2.0, 3.0, 2.0);

            CadEditResult result = CadDynamicBlocks.ResetBlock(document, new[] { handle });

            Assert.True(result.Succeeded, result.Message);
            Assert.Single(result.Records);
            Assert.NotEqual(placed, ((DxfBlockReference)document.FindEntity(handle)).Name);
            Assert.True(document.Undo());
            Assert.Equal(placed, ((DxfBlockReference)document.FindEntity(handle)).Name);
        }
    }
}
