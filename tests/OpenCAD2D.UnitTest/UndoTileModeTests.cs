using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// $TILEMODE follows the space shown through U and REDO. AutoCAD 2021's console (probed with TILEMODE 0, a LINE, TILEMODE 1,
    /// a LINE, then U four times and REDO, and again with CTAB): U of the last LINE leaves TILEMODE 1 and CTAB Model, the next U
    /// goes back to the layout with TILEMODE 0, and the two never disagree. The drawing read back for an undo carries the
    /// $TILEMODE of the state kept, so a switch that made no step (a space shown by the program, as a sheet opened) must not
    /// leave the header saying the other space.
    /// </summary>
    public class UndoTileModeTests
    {
        private static void AssertShown(CadDocument document, bool model, string where)
        {
            Assert.True(document.CurrentSpace.IsModel == model, where + ": the space shown");
            Assert.True(document.Database.TileMode == model, where + ": $TILEMODE of the drawing");
        }

        /// <summary>Saves and reopens the drawing: the file must open on the space the app shows.</summary>
        private static void AssertSavedAsShown(CadDocument document, string where)
        {
            string folder = Path.Combine(Path.GetTempPath(), "oc2d-tmu1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "tilemode.dxf");
                document.SaveAs(path);
                CadDocument reopened = CadDocument.Open(path);
                Assert.True(
                    reopened.CurrentSpace.IsModel == document.CurrentSpace.IsModel,
                    where + ": the file reopens on the space shown"
                );
                Assert.Equal(document.CurrentSpace.Name, reopened.CurrentSpace.Name);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void UndoAfterReturningToModelWithoutAStep_KeepsTileModeOfTheSpaceShown_AndSaveWritesIt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.ShowSpace(document.Spaces[1]);
            Run(session, "LINE", P(0, 0), P(10, 10), Enter);
            document.CurrentSpace = document.ModelSpace;
            Run(session, "LINE", P(20, 20), P(30, 30), Enter);
            AssertShown(document, true, "before U");

            Run(session, "U");
            AssertShown(document, true, "after U");
            AssertSavedAsShown(document, "after U");

            Run(session, "REDO");
            AssertShown(document, true, "after REDO");
            AssertSavedAsShown(document, "after REDO");
        }

        [Fact]
        public void UndoAfterLeavingModelWithoutAStep_KeepsTileModeOfTheSpaceShown_AndSaveWritesIt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(20, 20), P(30, 30), Enter);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "LINE", P(0, 0), P(10, 10), Enter);
            AssertShown(document, false, "before U");

            Run(session, "U");
            AssertShown(document, false, "after U");
            AssertSavedAsShown(document, "after U");

            Run(session, "REDO");
            AssertShown(document, false, "after REDO");
            AssertSavedAsShown(document, "after REDO");
        }

        [Fact]
        public void UndoAndRedoAcrossATabSwitchMadeAsAStep_FollowTheSwitch_TheHeaderAlwaysAgreeing()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(20, 20), P(30, 30), Enter);
            document.ShowSpace(document.Spaces[1]);
            Run(session, "LINE", P(0, 0), P(10, 10), Enter);
            AssertShown(document, false, "in the layout");

            // As AutoCAD: U of the LINE stays in the layout, the next U goes back to Model.
            Run(session, "U");
            AssertShown(document, false, "U 1");
            Run(session, "U");
            AssertShown(document, true, "U 2");
            AssertSavedAsShown(document, "U 2");
            Run(session, "REDO");
            AssertShown(document, false, "REDO 1");
            Run(session, "REDO");
            AssertShown(document, false, "REDO 2");
            AssertSavedAsShown(document, "REDO 2");
        }

        [Fact]
        public void UndoAfterReturningToModelWithoutAStep_KeepsPsltscaleOfTheSpaceShown_AndSaveWritesIt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.ShowSpace(document.Spaces[1]);
            Run(session, "PSLTSCALE", "0");
            Run(session, "LINE", P(0, 0), P(10, 10), Enter);
            document.CurrentSpace = document.ModelSpace;
            Run(session, "LINE", P(20, 20), P(30, 30), Enter);
            Assert.True(document.Database.Psltscale);

            Run(session, "U");

            Assert.True(document.CurrentSpace.IsModel);
            Assert.True(document.Database.Psltscale);
            string folder = Path.Combine(Path.GetTempPath(), "oc2d-tmu1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "psltscale.dxf");
                document.SaveAs(path);
                Assert.True(CadDocument.Open(path).Database.Psltscale);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public async Task UndoRedoUndoWithTheHeaderFollowingTheSpaceShown_ReusesTheDrawingReadAheadAndGivesTheSameBytes()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.ShowSpace(document.Spaces[1]);
            Run(session, "LINE", P(0, 0), P(10, 10), Enter);
            document.CurrentSpace = document.ModelSpace;
            Run(session, "LINE", P(20, 20), P(30, 30), Enter);

            // The state this U reads was kept with $TILEMODE 0, and Model is shown: the header follows Model.
            Run(session, "U");
            await document.ReadingAhead;
            DxfDatabase first = document.Database;
            AssertShown(document, true, "U");
            byte[] saved = Saved(document);

            Run(session, "REDO");
            await document.ReadingAhead;
            Run(session, "U");

            // The drawing left by the REDO was read ahead for this U from the one shown before it, not read again.
            Assert.Same(first, document.Database);
            AssertShown(document, true, "U again");
            Assert.True(saved.SequenceEqual(Saved(document)), "the drawing of the step, byte for byte");
        }

        private static byte[] Saved(CadDocument document)
        {
            var stream = new MemoryStream();
            document.Database.Save(stream);
            return stream.ToArray();
        }
    }
}
