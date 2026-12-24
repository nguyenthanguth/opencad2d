using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A dynamic property named "Width " in the drawing, set by a user or a program that does not see the space.</summary>
    public class DynamicPropertyNameSpacesTests
    {
        private static double Value(CadDocument document, string handle, string name) =>
            (double)
                ((DxfBlockReference)document.FindEntity(handle))
                    .DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == name)
                    .Value;

        private static CadDocument Slat(bool both, out string handle) =>
            CadDocument.From(SpacedPropertyDrawing.Slat(both, out handle), "slat.dxf");

        [Theory]
        [InlineData("Width")]
        [InlineData("Width ")]
        public void APropertyNamedWithASpaceAtItsEnd_IsSetByItsNameWithAndWithoutTheSpace(string typed)
        {
            CadDocument document = Slat(false, out string handle);

            CadEditResult result = CadDynamicBlocks.SetProperty(document, new[] { handle }, typed, "150");

            Assert.True(result.Succeeded, result.Message);
            Assert.Equal(150.0, Value(document, handle, "Width "), 9);
            Assert.Equal(50.0, Value(document, handle, "Height"), 9);
        }

        [Theory]
        [InlineData("Width", 100.0, 150.0)]
        [InlineData("Width ", 150.0, 50.0)]
        public void TwoPropertiesThatDifferInTheSpaceOnly_AreEachSetByTheExactName(
            string name,
            double across,
            double up
        )
        {
            CadDocument document = Slat(true, out string handle);

            CadMake.Run(
                document,
                "set_dynamic_property",
                new CadMakeArgs().Set("handles", new[] { handle }).Set("name", name).Set("value", "150")
            );

            Assert.Equal(across, Value(document, handle, "Width "), 9);
            Assert.Equal(up, Value(document, handle, "Width"), 9);
        }
    }
}
