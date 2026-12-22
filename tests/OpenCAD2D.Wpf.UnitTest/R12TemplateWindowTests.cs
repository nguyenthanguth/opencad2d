using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A new drawing from a DXF template of R12 is read as an opened one is.</summary>
    public class R12TemplateWindowTests
    {
        [Fact]
        public void ANewDrawingFromADxfOfR12_HasWhatItIsDimensionedBy_AsAnOpenedOne()
        {
            using (var folder = new TestFolder())
            {
                // Entities alone, as other programs write R12.
                string template = folder.WriteText("bare.dxf", "0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n");

                DxfDatabase database = new MainViewModel().NewDrawingFrom(template).Database;

                Assert.Equal("Standard", database.Dimstyle);
                Assert.True(database.DimStyleTable.Has("Standard"));
                Assert.Equal(0.18, database.Dimtxt, 9);
            }
        }

        [Fact]
        public void ANewDrawingFromADxfOfR2000WithoutAHeader_IsMade()
        {
            using (var folder = new TestFolder())
            {
                string template = folder.WriteText(
                    "markers.dxf",
                    "0\nSECTION\n2\nENTITIES\n0\nLINE\n5\nA1\n100\nAcDbEntity\n8\n0\n100\nAcDbLine\n"
                        + "10\n0\n20\n0\n11\n100\n21\n0\n0\nENDSEC\n0\nEOF\n"
                );

                CadDocument document = new MainViewModel().NewDrawingFrom(template);

                Assert.Single(document.Database.ModelSpace.OfType<DxfLine>());
            }
        }
    }
}
