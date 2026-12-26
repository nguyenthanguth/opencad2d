using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>ORTHO, SNAP and ELEV with no window, and HPNAME's underscore, as AutoCAD 2021 (accoreconsole).</summary>
    public class ToggleCommandsTests
    {
        private static DxfViewportTableRecord Tile(CadDocument document) =>
            document.Database.ViewportTable.First(r => r.Name == "*Active");

        [Fact]
        public void Ortho_AsksTheMode_AndSetsOrthomode_UndoneByU()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "ORTHO");
            Assert.Equal("Enter mode [ON/OFF] <OFF>:", session.PromptText);
            Run(session, "ON");
            Assert.True(document.Database.Orthomode);
            Run(session, "ORTHO", Enter);
            Assert.True(document.Database.Orthomode);
            Run(session, "U", "U");
            Assert.False(document.Database.Orthomode);
        }

        [Fact]
        public void Snap_TakesASpacing_TurnsItOn_AndOffAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "SNAP");
            Assert.Equal("Specify snap spacing or [ON/OFF/Aspect/Legacy/Style/Type] <10.0000>:", session.PromptText);
            Run(session, "5");
            Assert.True(Tile(document).SnapEnabled);
            Assert.Equal(5.0, Tile(document).SnapIncrements.X);
            Assert.Equal(5.0, Tile(document).SnapIncrements.Y);
            Run(session, "SNAP", "OFF");
            Assert.False(Tile(document).SnapEnabled);
            Assert.Equal(5.0, Tile(document).SnapIncrements.X);
        }

        [Fact]
        public void Snap_Aspect_TakesTwo_AndIsOfferedAsA()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "SNAP", "Aspect", "2", "3");
            Assert.Equal(2.0, Tile(document).SnapIncrements.X);
            Assert.Equal(3.0, Tile(document).SnapIncrements.Y);
            Run(session, "SNAP");
            Assert.Equal("Specify snap spacing or [ON/OFF/Aspect/Legacy/Style/Type] <A>:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void Snap_RefusesNought_AndSaysWhatIsTheWindows()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "SNAP", "0");
            Assert.Contains("Value must be positive and nonzero.", session.History);
            Assert.True(session.IsRunning);
            Run(session, "Style");
            Assert.False(session.IsRunning);
            Assert.Contains("That is a setting of the drawing window; this session has none.", session.History);
        }

        [Fact]
        public void Elev_SetsElevationAndThickness_InOneUndoStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "ELEV", "5", "2");
            Assert.Equal(5.0, document.Database.Elevation);
            Assert.Equal(2.0, document.Database.Thickness);
            Run(session, "U");
            Assert.Equal(0.0, document.Database.Elevation);
            Assert.Equal(0.0, document.Database.Thickness);
        }

        [Theory]
        [InlineData("_SOLID", "_SOLID")]
        [InlineData("solid", "SOLID")]
        [InlineData("_U", "_U")]
        [InlineData("_USER", "_USER")]
        [InlineData("_ANSI31", "_ANSI31")]
        [InlineData("ANSI31", "ANSI31")]
        public void Hpname_KeepsTheUnderscoreTyped(string typed, string read)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "(progn (setvar \"HPNAME\" \"" + typed + "\") (princ (getvar \"HPNAME\")) (princ))");

            Assert.Equal(read, session.History.Last());
        }
    }
}
