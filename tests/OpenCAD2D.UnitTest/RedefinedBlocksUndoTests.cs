using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The blocks the drawing remembers as redefined, whose hatches read their loops anew, after UNDO and REDO.</summary>
    public class RedefinedBlocksUndoTests
    {
        [Fact]
        public void UndoOfARedefinition_ForgetsIt_AndRedoNotesItAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(50, 0), Enter);
            Run(session, "-BLOCK", "B", P(0, 0), new[] { All<DxfLine>(document.ModelSpace).Single().Handle }, Enter);
            Run(session, "LINE", P(0, 0), P(0, 50), Enter);
            string second = All<DxfLine>(document.ModelSpace).Single().Handle;

            Run(session, "-BLOCK", "B", "Yes", P(0, 0), new[] { second }, Enter);
            Assert.True(document.RedefinedBlocks.ContainsKey("B"));

            Run(session, "U");
            Assert.False(document.RedefinedBlocks.ContainsKey("B"));

            Run(session, "REDO");
            Assert.True(document.RedefinedBlocks.ContainsKey("B"));
        }
    }
}
