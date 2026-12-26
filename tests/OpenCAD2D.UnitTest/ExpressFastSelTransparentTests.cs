using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>'FASTSEL at "Select objects:", as AutoCAD 2021's passes the set to the command waiting.</summary>
    public partial class ExpressToolsTests
    {
        [Fact]
        public void FastSel_Transparent_GivesTheSetToSelectObjects()
        {
            CadDocument document = Blank();
            DxfLine[] lines = Chain(document);
            CadCommandSession session = Session(document);

            Run(session, "ERASE", "'FS");
            Assert.Equal(">>Select touching object:", session.PromptText);
            Run(session, P(10, 0));

            Assert.Contains("Resuming ERASE command.", session.History);
            Assert.Equal("Select objects:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
            Assert.True(document.Undo());
            Assert.Equal(4, All<DxfLine>(document.ModelSpace).Count);

            Run(session, "ERASE", "'FSMODE", "ON", "'FASTSEL", P(10, 0), Enter);
            Assert.Equal(lines[3].Handle, All<DxfLine>(document.ModelSpace).Single().Handle);
        }
    }
}
