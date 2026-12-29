using System.Linq;
using GeometryHelper.Dxf;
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
        [InlineData("(command \"_.-LAYER\" \"_F\" \"a1\" \"\")", "1")]
        [InlineData("(command \"_.-LAYER\" \"_LW\" \"0.5\" \"0\" \"\")", "1")]
        [InlineData("(command \"_.-LAYER\" \"_OFF\" \"a1\" \"\")", "3")]
        public void DbmodTellsWhatMinusLayerChanged(string command, string expected)
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "a1" });
            CadCommandSession session = Session(document);

            Run(session, command, "(princ (strcat \"#\" (itoa (getvar \"DBMOD\"))))");

            Assert.Contains(session.History, line => line.StartsWith("#" + expected));
        }

        // A named view or a layer state is no layer's own change: 5, as before the layers were told apart.
        [Theory]
        [InlineData("(command \"_.-VIEW\" \"_S\" \"v1\")")]
        [InlineData("(command \"_.-LAYER\" \"_A\" \"_S\" \"s1\" \"\" \"\" \"\")")]
        public void DbmodReadsFiveAfterAViewOrALayerStateIsSaved(string command)
        {
            CadCommandSession session = Session(Blank());

            Run(session, command, "(princ (strcat \"#\" (itoa (getvar \"DBMOD\"))))");

            Assert.Contains(session.History, line => line.StartsWith("#5"));
        }
    }
}
