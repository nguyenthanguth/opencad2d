using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The heights of objects pasted, through a clipboard in memory: PASTECLIP puts the base point at the insertion point in
    /// all three coordinates, as PASTEBLOCK does, so that a base point typed or snapped above the plane carries over.
    /// </summary>
    public class ClipboardHeightTests
    {
        private static CadCommandSession Session(CadDocument document, ICadClipboard clipboard)
        {
            CadCommandSession session = EditingDrawings.Session(document);
            session.Clipboard = clipboard;
            return session;
        }

        private static (CadDocument document, string handle) RaisedLine()
        {
            var database = new DxfDatabase("AC1032");
            var line = new DxfLine(new GeoPoint3(0, 0, 50), new GeoPoint3(100, 0, 50));
            database.ModelSpace.AppendEntity(line);
            return (CadDocument.From(database), line.Handle);
        }

        private static DxfLine Last(CadDocument document) => All<DxfLine>(document.ModelSpace).Last();

        [Theory]
        [InlineData("1000,500", 50.0)]
        [InlineData("1000,500,30", 80.0)]
        public void PasteClip_KeepsTheHeights_AboveTheInsertionPoint(string at, double z)
        {
            (CadDocument document, string handle) = RaisedLine();
            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(document, clipboard);
            Run(session, "COPYCLIP", new[] { handle }, Enter);

            Run(session, "PASTECLIP", at);

            Near(new GeoPoint3(1000, 500, z), Last(document).StartPoint);
            Near(new GeoPoint3(1100, 500, z), Last(document).EndPoint);
            Assert.True(document.Undo());
            Assert.True(document.Redo());
            Near(new GeoPoint3(1000, 500, z), Last(document).StartPoint);
        }

        [Fact]
        public void PasteClip_AndPasteBlock_PutTheBasePointsHeight_AtTheInsertionPoints()
        {
            (CadDocument document, string handle) = RaisedLine();
            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(document, clipboard);
            Run(session, "COPYBASE", "0,0,50", new[] { handle }, Enter);

            Run(session, "PASTECLIP", "1000,500,80");

            Near(new GeoPoint3(1000, 500, 80), Last(document).StartPoint);

            Run(session, "PASTEBLOCK", "2000,500,80");

            DxfBlockReference insert = All<DxfBlockReference>(document.ModelSpace).Last();
            Near(new GeoPoint3(2000, 500, 80), insert.Position);
            DxfBlockTableRecord block = document.Database.BlockTable[insert.Name];
            // The block's origin is the base point, so that the line it holds is where it was to the insertion point.
            Near(new GeoPoint3(0, 0, 50), block.Origin);
            Near(new GeoPoint3(0, 0, 50), block.OfType<DxfLine>().Single().StartPoint);
        }
    }
}
