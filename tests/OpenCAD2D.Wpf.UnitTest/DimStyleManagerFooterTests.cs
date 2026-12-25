using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The line at the foot of the Dimension Style Manager counts the styles, not those kept for one kind of dimension.</summary>
    public class DimStyleManagerFooterTests
    {
        [Fact]
        public void AChildStyle_IsNotCounted()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "styles.dxf");
            var plain = new DimStyleManagerViewModel(document).Footer;
            document.Database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "Standard$0" });

            var manager = new DimStyleManagerViewModel(document);

            Assert.Contains(manager.Styles, s => s.IsChild);
            Assert.Equal(plain, manager.Footer);
        }
    }
}
