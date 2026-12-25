using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The scale of a viewport changed by <c>edit_viewport</c> or <c>set_viewport_scale</c> takes the annotation scale with it,
    /// as <c>add_viewport</c> sets both, in the one undo step.
    /// </summary>
    public class CadMakeViewportScaleTests
    {
        [Theory]
        [InlineData("edit_viewport")]
        [InlineData("viewport_view")]
        public void TheAnnotationScale_FollowsTheNewScale(string verb)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "v.dxf");
            string handle = CadLayouts.AddViewport(
                document,
                "Layout1",
                new[] { 10.0, 10, 110, 60 },
                "1:50",
                null,
                null
            );
            Assert.Equal("1:50", Scale(document, handle));

            CadMake.Run(document, verb, new CadMakeArgs().Set("handle", handle).Set("scale", 100.0));

            Assert.Equal("1:100", Scale(document, handle));
            Assert.True(document.Undo());
            Assert.Equal("1:50", Scale(document, handle));
        }

        private static string Scale(CadDocument document, string handle) =>
            CadAnnotationScale.ViewportScaleName(document.Database, (DxfViewport)document.FindEntity(handle));
    }
}
