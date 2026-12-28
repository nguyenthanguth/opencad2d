using System.Linq;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>Load or Reload Linetypes knows AutoCAD's acadiso.lin, which does not ship here, as LINETYPE Load does (package c52).</summary>
    public class C52LinetypeLoadTests
    {
        [Theory]
        [InlineData("acadiso.lin")]
        [InlineData("acad")]
        public void AFileOfAutoCadsOwn_IsTheBuiltInSet(string file)
        {
            var document = CadDocument.From(CadTemplate.CreateMetric(), "new.dxf");

            var load = new LoadLinetypesViewModel(document) { File = file };

            Assert.Equal(string.Empty, load.Message);
            Assert.EndsWith(".lin", load.FilePath);
            load.Rows.First(r => r.Name == "DASHED").IsChosen = true;
            Assert.Equal("DASHED", Assert.Single(load.Chosen).Name);
        }
    }
}
