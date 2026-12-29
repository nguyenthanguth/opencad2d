using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A layer command that changes nothing leaves the drawing unmodified, as AutoCAD 2021's DBMOD stays 0 after it: measured
    /// in accoreconsole, ON of a layer that is on, THAW, Unlock, its own colour, linetype and lineweight, and LOck and Freeze
    /// said twice all read 0; Plot of a plotted layer reads 1.
    /// </summary>
    public sealed class DbmodNoChangeTests
    {
        private static CadCommandSession WithLayer(out CadDocument document)
        {
            document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "a1" });
            return Session(document);
        }

        private static string Read(CadCommandSession session, string command)
        {
            Run(session, command, "(princ (strcat \"#\" (itoa (getvar \"DBMOD\"))))");
            return session.History.Last(line => line.StartsWith("#"));
        }

        [Theory]
        [InlineData("(command \"_.-LAYER\" \"_ON\" \"a1\" \"\")")]
        [InlineData("(command \"_.-LAYER\" \"_T\" \"a1\" \"\")")]
        [InlineData("(command \"_.-LAYER\" \"_U\" \"a1\" \"\")")]
        [InlineData("(command \"_.-LAYER\" \"_C\" \"7\" \"a1\" \"\")")]
        [InlineData("(command \"_.-LAYER\" \"_L\" \"Continuous\" \"a1\" \"\")")]
        [InlineData("(command \"_.-LAYER\" \"_LW\" \"Default\" \"a1\" \"\")")]
        [InlineData("(command \"_.-LAYER\" \"_ON\" \"*\" \"\")")]
        public void ALayerCommandThatChangesNothingLeavesTheDrawingUnmodified_ThroughUndoAndRedoToo(string command)
        {
            CadCommandSession session = WithLayer(out CadDocument document);

            Assert.StartsWith("#0", Read(session, command));
            Assert.False(document.IsModified);

            document.Undo();
            Assert.False(document.IsModified);
            document.Redo();
            Assert.False(document.IsModified);
        }

        [Theory]
        [InlineData("_F")]
        [InlineData("_LO")]
        [InlineData("_OFF")]
        public void SaidASecondTimeItChangesNothing_AndTheFirstTimeItDoes(string option)
        {
            CadCommandSession session = WithLayer(out CadDocument document);
            string command = "(command \"_.-LAYER\" \"" + option + "\" \"a1\" \"\")";

            Assert.DoesNotContain("#0", Read(session, command));
            Assert.True(document.IsModified);

            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".dxf");

            try
            {
                document.SaveAs(path);
                Assert.False(document.IsModified);

                Assert.StartsWith("#0", Read(session, command));
                Assert.False(document.IsModified);
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }

        [Fact]
        public void PlotOfAPlottedLayerModifiesIt_AsAutoCadReadsOne()
        {
            CadCommandSession session = WithLayer(out CadDocument document);

            Assert.StartsWith("#1", Read(session, "(command \"_.-LAYER\" \"_P\" \"_P\" \"a1\" \"\")"));
            Assert.True(document.IsModified);
        }

        [Fact]
        public void AChangeBeforeOrAfterItStillModifies()
        {
            CadCommandSession session = WithLayer(out CadDocument document);
            Read(session, "(command \"_.-LAYER\" \"_ON\" \"a1\" \"\")");

            Assert.StartsWith("#3", Read(session, "(command \"_.-LAYER\" \"_OFF\" \"a1\" \"\")"));
            Assert.True(document.IsModified);

            Read(session, "(command \"_.-LAYER\" \"_OFF\" \"a1\" \"\")");
            Assert.True(document.IsModified);
        }
    }
}
