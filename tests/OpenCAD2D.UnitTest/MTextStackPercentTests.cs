using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The %%d, %%p and %%c of stacked words are the signs, as AutoCAD 2021 draws them.</summary>
    public sealed class MTextStackPercentTests
    {
        private static double Width(string contents)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "stack.dxf");
            var mtext = new DxfMText
            {
                Location = GeoPoint3.Origin,
                TextHeight = 2.5,
                Contents = contents,
            };
            document.Database.ModelSpace.AppendEntity(mtext);
            return document.LayoutOf(mtext).ActualWidth;
        }

        [Theory]
        [InlineData("\\S+0.5%%d^-0.5%%d;", "\\S+0.5°^-0.5°;")]
        [InlineData("\\S%%c10^%%P1;", "\\S\u220510^±1;")]
        public void AStackShowsTheSigns(string written, string shown) => Assert.Equal(Width(shown), Width(written), 6);
    }
}
