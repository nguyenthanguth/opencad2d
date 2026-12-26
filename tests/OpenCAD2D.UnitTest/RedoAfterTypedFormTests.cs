using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// REDO after a form typed once something was undone, as AutoCAD 2021's accoreconsole answered it (probes t10, t11): a form
    /// that changes nothing keeps what was undone, one that changes the drawing or runs a command drops it.
    /// </summary>
    [Collection("LispSerial")]
    public sealed class RedoAfterTypedFormTests
    {
        private static CadCommandSession Undone(params object[] then)
        {
            CadCommandSession session = Run(Session(Blank()), "LINE", "0,0", "10,0", Enter, "U");
            return Run(session, then);
        }

        private static int Lines(CadCommandSession session) => All<DxfLine>(session.Document.ModelSpace).Count();

        [Fact]
        public void RedoBringsTheLineBack_AfterAFormThatChangesNothing()
        {
            CadCommandSession session = Undone("(setq a 5)", "(+ 1 1)", "REDO");

            Assert.Equal(1, Lines(session));
        }

        [Theory]
        [InlineData("(entmake (list (cons 0 \"POINT\") (list 10 1.0 1.0 0.0)))")]
        [InlineData("(command \"_.CIRCLE\" \"0,0\" \"3\")")]
        [InlineData("(command \"_.REGEN\")")]
        public void RedoHasNothing_AfterAFormThatChangesTheDrawingOrRunsACommand(string form)
        {
            CadCommandSession session = Undone(form, "REDO");

            Assert.Equal(0, Lines(session));
        }
    }
}
