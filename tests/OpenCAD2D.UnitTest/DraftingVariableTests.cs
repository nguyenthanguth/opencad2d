using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The snap and grid variables of a session with no window (MCP, the Remote server, tests): read and set where the
    /// drawing keeps them, as AutoCAD 2021 answers them in accoreconsole.
    /// </summary>
    public class DraftingVariableTests
    {
        private static DxfViewportTableRecord Tile(CadDocument document) =>
            document.Database.ViewportTable.First(r => r.Name == "*Active");

        private static string Value(CadCommandSession session, string form) => LispEntityTests.Value(session, form);

        [Theory]
        [InlineData("SNAPMODE", "0")]
        [InlineData("GRIDMODE", "0")]
        [InlineData("SNAPSTYL", "0")]
        [InlineData("SNAPISOPAIR", "0")]
        [InlineData("GRIDMAJOR", "5")]
        [InlineData("GRIDDISPLAY", "3")]
        public void AVariableOfTheSnapOrTheGrid_Answers_WithNoWindow(string name, string expected)
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal(expected, Value(session, "(getvar \"" + name + "\")"));
        }

        [Theory]
        [InlineData("SNAPMODE")]
        [InlineData("GRIDMODE")]
        [InlineData("SNAPSTYL")]
        [InlineData("SNAPISOPAIR")]
        [InlineData("GRIDMAJOR")]
        [InlineData("GRIDDISPLAY")]
        [InlineData("SNAPUNIT")]
        [InlineData("GRIDUNIT")]
        [InlineData("SNAPBASE")]
        public void AVariableOfTheSnapOrTheGrid_IsNotNil_WithNoWindow(string name)
        {
            CadCommandSession session = Session(Blank());

            Assert.NotEqual("nil", Value(session, "(getvar \"" + name + "\")"));
        }

        [Fact]
        public void SetVar_WritesIntoTheDrawing_AndUTakesItBack()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var unit = Tile(document).SnapIncrements;

            Value(session, "(setvar \"SNAPMODE\" 1)");
            Value(session, "(setvar \"SNAPUNIT\" '(4.0 6.0))");
            Value(session, "(setvar \"GRIDMODE\" 1)");
            Value(session, "(setvar \"GRIDUNIT\" '(-2.0 3.0))");
            Value(session, "(setvar \"SNAPBASE\" '(1.0 2.0))");
            Value(session, "(setvar \"SNAPISOPAIR\" 2)");
            Value(session, "(setvar \"GRIDMAJOR\" 10)");
            Value(session, "(setvar \"GRIDDISPLAY\" 7)");

            DxfViewportTableRecord tile = Tile(document);
            Assert.True(tile.SnapEnabled);
            Assert.Equal(4.0, tile.SnapIncrements.X);
            Assert.Equal(6.0, tile.SnapIncrements.Y);
            Assert.True(tile.GridEnabled);
            Assert.Equal(2.0, tile.GridIncrements.X);
            Assert.Equal(3.0, tile.GridIncrements.Y);
            Assert.Equal(1.0, tile.SnapBase.X);
            Assert.Equal(2.0, tile.SnapBase.Y);
            Assert.Equal(2, tile.SnapPair);
            Assert.Equal(10, tile.GridMajor);
            Assert.Equal(7, tile.GridDisplay);
            Assert.Equal("1", Value(session, "(getvar \"SNAPMODE\")"));
            Assert.Equal("1", Value(session, "(getvar \"GRIDMODE\")"));
            Assert.Equal("(4.0 6.0)", Value(session, "(getvar \"SNAPUNIT\")"));

            Run(session, "U", "U", "U", "U", "U", "U", "U", "U");

            tile = Tile(document);
            Assert.False(tile.SnapEnabled);
            Assert.False(tile.GridEnabled);
            Assert.Equal(unit.X, tile.SnapIncrements.X);
            Assert.Equal(0, tile.SnapPair);
            Assert.Equal(5, tile.GridMajor);
        }

        // AutoCAD 2021: with SNAPSTYL 1 the SNAPUNIT 4,6 reads 4,12, and SNAPSTYL 2 is 1.
        [Fact]
        public void AnIsometricSnap_ReadsTwiceItsSpacingUp()
        {
            CadCommandSession session = Session(Blank());

            Value(session, "(setvar \"SNAPUNIT\" '(4.0 6.0))");
            Value(session, "(setvar \"SNAPSTYL\" 1)");

            Assert.Equal("1", Value(session, "(getvar \"SNAPSTYL\")"));
            Assert.Equal("(4.0 12.0)", Value(session, "(getvar \"SNAPUNIT\")"));
        }

        // AutoCAD 2021 refuses these: the value stays.
        [Theory]
        [InlineData("SNAPUNIT", "'(0.0 5.0)")]
        [InlineData("SNAPUNIT", "'(-1.0 1.0)")]
        [InlineData("SNAPMODE", "\"1\"")]
        [InlineData("SNAPISOPAIR", "3")]
        [InlineData("GRIDDISPLAY", "16")]
        [InlineData("GRIDMAJOR", "0")]
        [InlineData("GRIDMAJOR", "101")]
        public void ARefusedValue_LeavesTheVariable(string name, string value)
        {
            CadCommandSession session = Session(Blank());
            string before = Value(session, "(getvar \"" + name + "\")");

            Value(session, "(setvar \"" + name + "\" " + value + ")");

            Assert.Equal(before, Value(session, "(getvar \"" + name + "\")"));
        }

        [Fact]
        public void TheValues_AreSavedInTheDrawing()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Value(session, "(setvar \"SNAPMODE\" 1)");
            Value(session, "(setvar \"SNAPUNIT\" '(4.0 6.0))");
            Value(session, "(setvar \"GRIDMAJOR\" 8)");

            using (var folder = new FontFolder())
            {
                string path = folder.FullPath + "/drafting.dxf";
                document.Database.Save(path);
                CadCommandSession again = Session(CadDocument.Open(path));

                Assert.Equal("1", Value(again, "(getvar \"SNAPMODE\")"));
                Assert.Equal("(4.0 6.0)", Value(again, "(getvar \"SNAPUNIT\")"));
                Assert.Equal("8", Value(again, "(getvar \"GRIDMAJOR\")"));
            }
        }
    }
}
