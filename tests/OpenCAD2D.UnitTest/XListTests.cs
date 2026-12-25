using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>XLIST, the Express Tools command: an object inside a block listed.</summary>
    public partial class ExpressToolsTests
    {
        [Fact]
        public void XList_ListsTheObjectInsideTheBlock()
        {
            CadDocument document = Blank();
            DxfBlockTableRecord block = Block(document, "INNER", Line(0, 0, 10, 0));
            Add(document, new DxfBlockReference(new GeoPoint3(100, 100, 0), block));
            Add(document, Line(0, 50, 10, 50));
            CadCommandSession session = Session(document);

            Run(session, "XLIST");
            Assert.Equal("Select nested xref or block object to list:", session.PromptText);
            Run(session, P(5, 50));
            Assert.Contains("Object was invalid or was not selected.", session.History);
            Run(session, P(105, 100));

            Assert.False(session.IsRunning);
            Assert.Contains("Object:\tLINE", session.History);
            Assert.Contains("Layer:\t\t0", session.History);
            Assert.Contains("Color:\t\tBylayer", session.History);
            Assert.Contains("Linetype:\tBylayer", session.History);
            Run(session, "-XLIST", Esc);
            Assert.False(session.IsRunning);
        }
    }
}
