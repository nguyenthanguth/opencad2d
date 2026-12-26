using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>PASTECLIP at ELEVATION, as PASTEBLOCK and INSERT place a block, through a clipboard in memory.</summary>
    public class PasteElevationTests
    {
        private static CadDocument Pasted(double copiedAt, double pastedAt, string point)
        {
            CadDocument document = Blank();
            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(document);
            session.Clipboard = clipboard;
            document.Database.Elevation = copiedAt;
            Run(session, "LINE", "0,0", "100,0", Enter);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Run(session, "COPYCLIP", new[] { line }, Enter);
            document.Database.Elevation = pastedAt;

            Run(session, "PASTECLIP", point);

            return document;
        }

        [Theory]
        [InlineData(0.0, 10.0, "1000,500", 10.0)]
        [InlineData(10.0, 10.0, "1000,500", 10.0)]
        [InlineData(10.0, 0.0, "1000,500", 0.0)]
        [InlineData(0.0, 10.0, "1000,500,3", 3.0)]
        [InlineData(5.0, 10.0, "1000,500,0", 0.0)]
        public void APasteGoesToTheHeightOfTheInsertionPoint(double copiedAt, double pastedAt, string point, double z)
        {
            CadDocument document = Pasted(copiedAt, pastedAt, point);

            Assert.Equal(z, All<DxfLine>(document.ModelSpace).Last().StartPoint.Z, 9);
        }
    }
}
