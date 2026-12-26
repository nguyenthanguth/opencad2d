using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>SUPERHATCH refused past the limit of MaxArray, and left by Esc with nothing placed.</summary>
    public partial class ExpressToolsTests
    {
        [Fact]
        public void SuperHatch_MoreCopiesThanMaxArrayAreRefused_AndNothingIsLeft()
        {
            CadDocument document = SuperHatchDrawing(Line(0, 0, 10, 10));
            SquareOf(document, 0, 0, 100000);
            CadCommandSession session = Session(document);

            // A tile 10 by 10 on a square 100 000 wide is 100 000 000 copies.
            Run(session, "SUPERHATCH", "Block", "TILE", "0,0", "1", "1", "0", "Yes", Enter, "55,45", Enter);

            Assert.False(session.IsRunning);
            Assert.Contains("Request rejected.", session.History);
            Assert.Contains("This would create approximately 100000000 copies,", session.History);
            Assert.Empty(document.Database.ModelSpace.OfType<DxfBlockReference>());
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void SuperHatch_EscAfterThePlacementLeavesNothing(int prompts)
        {
            CadDocument document = SuperHatchDrawing(Line(0, 0, 10, 10));
            SquareOf(document, 0, 0, 100);
            CadCommandSession session = Session(document);

            // Esc at "acceptable?", at the window's first corner, at its other corner and at the internal point.
            Run(session, "SUPERHATCH", "Block", "TILE", "0,0", "1", "1", "0");

            if (prompts == 1)
            {
                Run(session, "Yes");
            }
            else if (prompts == 2)
            {
                Run(session, "Yes", "0,0");
            }
            else if (prompts == 3)
            {
                Run(session, "Yes", Enter);
            }

            Run(session, Esc);

            Assert.False(session.IsRunning);
            Assert.Empty(document.Database.ModelSpace.OfType<DxfBlockReference>());
        }
    }
}
