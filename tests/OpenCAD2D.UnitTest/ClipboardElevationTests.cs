using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The height a paste puts objects at: the base point of the copy goes to the point picked, on the plane of the UCS, so
    /// that a paste at the height of the copy moves nothing in Z, through a clipboard in memory.
    /// </summary>
    public class ClipboardElevationTests
    {
        [Theory]
        [InlineData("PASTECLIP", 0.0, 100.0)]
        [InlineData("PASTEBLOCK", 0.0, 100.0)]
        [InlineData("PASTECLIP", 100.0, 100.0)]
        [InlineData("PASTEBLOCK", 100.0, 100.0)]
        [InlineData("PASTECLIP", 100.0, 0.0)]
        [InlineData("PASTEBLOCK", 100.0, 0.0)]
        public void APasteAtA2DPoint_PutsTheObjectsOnThePlaneOfTheUcs(string paste, double copiedAt, double pastedAt)
        {
            CadDocument document = Blank();
            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(document);
            session.Clipboard = clipboard;
            Raise(session, copiedAt);
            Run(session, "LINE", "0,0", "100,0", Enter);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Run(session, "COPYCLIP", new[] { line }, Enter);
            Raise(session, pastedAt - copiedAt);

            Run(session, paste, "1000,500");

            double height =
                paste == "PASTECLIP"
                    ? All<DxfLine>(document.ModelSpace).Last().StartPoint.Z
                    : BlockLineHeight(document);
            Assert.Equal(pastedAt, height, 9);
        }

        [Fact]
        public void ACopyWithABasePoint_IsBasedAtTheHeightOfThePoint()
        {
            CadDocument document = Blank();
            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(document);
            session.Clipboard = clipboard;
            Raise(session, 100.0);
            Run(session, "LINE", "0,0", "100,0", Enter);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Run(session, "COPYBASE", "0,0", new[] { line }, Enter);
            Raise(session, -100.0);

            Run(session, "PASTECLIP", "0,500");

            Assert.Equal(0.0, All<DxfLine>(document.ModelSpace).Last().StartPoint.Z, 9);
        }

        // Moves the origin of the UCS up by a height, or down for a negative one.
        private static void Raise(CadCommandSession session, double by)
        {
            if (by != 0.0)
            {
                Run(session, "UCS", "M", "0,0," + by.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        private static double BlockLineHeight(CadDocument document)
        {
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            DxfLine inside = insert.BlockTableRecord.OfType<DxfLine>().Single();
            return insert.Position.Z + inside.StartPoint.Z - insert.BlockTableRecord.Origin.Z;
        }
    }
}
