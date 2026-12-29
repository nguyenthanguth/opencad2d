using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>DBMOD after -LAYER alone, as AutoCAD 2021's accoreconsole read it (C64).</summary>
    public sealed class DbmodLayerC64Tests
    {
        [Theory]
        [InlineData("(command \"_.-LAYER\" \"_N\" \"abc\" \"\")", "1")]
        [InlineData("(command \"_.-LAYER\" \"_C\" \"1\" \"0\" \"\")", "3")]
        [InlineData("(command \"_.-LAYER\" \"_ON\" \"0\" \"\")", "0")]
        [InlineData("(command \"_.-LAYER\" \"_N\" \"abc\" \"_S\" \"abc\" \"\")", "5")]
        [InlineData("(command \"_.-LAYER\" \"_?\" \"*\" \"\")", "0")]
        public void DbmodTellsWhatMinusLayerChanged(string command, string expected)
        {
            CadCommandSession session = Session(Blank());

            Run(session, command, "(princ (strcat \"#\" (itoa (getvar \"DBMOD\"))))");

            Assert.Contains(session.History, line => line.StartsWith("#" + expected));
        }
    }
}
