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

        [Fact]
        public void APasteInATurnedAndRaisedUcsPutsTheBasePointAtTheElevationAboveIt()
        {
            CadDocument document = Blank();
            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(document);
            session.Clipboard = clipboard;
            Run(session, "UCS", "0,0,100", Enter, "UCS", "Z", "30", "ELEVATION", "7");
            Run(session, "LINE", "0,0", "100,0", Enter);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Run(session, "COPYCLIP", new[] { line }, Enter);
            Run(session, "ELEVATION", "2", "PASTECLIP", "1000,500");

            DxfLine pasted = All<DxfLine>(document.ModelSpace).Last();
            Assert.Equal(102.0, pasted.StartPoint.Z, 9);
            Assert.Equal(100.0, pasted.StartPoint.DistanceTo(pasted.EndPoint), 9);
            Assert.Equal(
                System.Math.PI / 6,
                System.Math.Atan2(pasted.EndPoint.Y - pasted.StartPoint.Y, pasted.EndPoint.X - pasted.StartPoint.X),
                9
            );
        }
    }
}
