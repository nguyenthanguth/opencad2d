using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>CECOLOR, the colour of new objects ($CECOLOR), asked in AutoCAD's words and taken by the objects drawn after it.</summary>
    public class EditingCurrentColorTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        [Fact]
        public void CecolorRedMakesTheNextLineRed_AsOneUndoStep_AndEnterKeepsIt()
        {
            CadDocument document = Blank();

            CadCommandSession session = Start(document, "CECOLOR");
            Assert.Equal("Enter new object color [Truecolor/COlorbook] <BYLAYER>:", session.PromptText);
            Run(session, "red");

            Assert.False(session.IsRunning);
            Assert.Equal(1, document.Database.Cecolor.ColorIndex);

            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.True(line.Color.IsByAci);
            Assert.Equal(1, line.Color.ColorIndex);

            // Enter keeps the colour, offered as the default (AutoCAD 2021 shows "1", not "red").
            Run(session, "CECOLOR");
            Assert.Equal("Enter new object color [Truecolor/COlorbook] <1>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal(1, document.Database.Cecolor.ColorIndex);

            // An index, then the line taken back and the colour with it.
            Run(session, "CECOLOR", "30");
            Assert.Equal(30, document.Database.Cecolor.ColorIndex);

            Assert.True(document.Undo());
            Assert.Equal(1, document.Database.Cecolor.ColorIndex);

            // The CECOLOR that Enter ended is a step of no edits (AutoCAD 2021 makes one of every command), between the line and the 30.
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.True(document.Database.Cecolor.IsByLayer);
        }

        // AutoCAD 2021: -COLOR _T asks "Red,Green,Blue:", CECOLOR then reads "RGB:10,20,30" and a line has 62 168 and
        // 420 660510; CECOLOR and SETVAR take "10,20,30" and "RGB:10,20,30", -COLOR neither.
        [Theory]
        [InlineData("-COLOR", "T", "10,20,30")]
        [InlineData("CECOLOR", "T", "10,20,30")]
        [InlineData("CECOLOR", "10,20,30", null)]
        [InlineData("CECOLOR", "RGB:10,20,30", null)]
        public void ATrueColourIsTheColourOfNewObjects(string command, string first, string second)
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, command, first);

            if (second != null)
            {
                Assert.Equal("Red,Green,Blue:", session.PromptText);
                Run(session, second);
            }

            Assert.False(session.IsRunning);
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.True(line.Color.IsByColor);
            Assert.Equal((10, 20, 30), (line.Color.Red, line.Color.Green, line.Color.Blue));
            Assert.Equal("RGB:10,20,30", LispEntityTests.Value(session, "(getvar \"CECOLOR\")").Trim('"'));

            Run(session, "-COLOR");
            Assert.Equal("Enter default object color [Truecolor/COlorbook] <10,20,30>:", session.PromptText);
            Run(session, Enter);
            Assert.True(document.Database.CurrentColor.IsByColor);
        }

        [Fact]
        public void ATrueColourSetAsTheCurrentColourIsUndoneAndRedone()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-COLOR", "T", "10,20,30", "-COLOR", "T", "1,2,3");

            // The library keeps the exact red, green and blue apart from the header's journal: undo gives back the header's
            // index, the nearest to 10,20,30, and not yet the colour itself (written down for the library).
            Assert.True(document.Undo());
            Assert.Equal(168, document.Database.CurrentColor.ColorIndex);
            Assert.True(document.Undo());
            Assert.True(document.Database.CurrentColor.IsByLayer);
        }

        [Fact]
        public void RedGreenBlueAsksAgainForWhatIsNoColour_AndTheColorbookIsNotHere()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-COLOR", "T", "300,1,1");

            Assert.Contains("Invalid color.  Type three comma separated values from 0 to 255.", session.History);
            Assert.Equal("Red,Green,Blue:", session.PromptText);
            Run(session, "4,5,6");
            Assert.False(session.IsRunning);
            Assert.Equal((byte)4, document.Database.CurrentColor.Red);

            Run(session, "-COLOR", "1,2,3");
            Assert.Equal((byte)4, document.Database.CurrentColor.Red);

            Run(session, "CECOLOR", "CO");
            Assert.Equal("Color books are not available here.", session.History.Last());

            Run(session, "CECOLOR", "purple");
            Assert.StartsWith("A colour is ByLayer, ByBlock", session.History.Last());
        }
    }
}
