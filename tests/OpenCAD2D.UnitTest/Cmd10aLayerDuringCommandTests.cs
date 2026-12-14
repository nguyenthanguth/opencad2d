using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// USE-01 in the core: a layer changed from outside the command line while a command waits (the Layer Properties Manager
    /// does it) joins the command's undo step once the window opens it with <see cref="CadCommandSession.OpenUndoStep"/>, as a
    /// transparent <c>'-LAYER</c> does in AutoCAD 2021 (probe: LINE, a segment, <c>'-LAYER OFF A</c>, Enter, then one U takes the
    /// line and the layer back, also where the layer was turned off before the first point).
    /// </summary>
    public sealed class Cmd10aLayerDuringCommandTests
    {
        private static CadCommandSession LineWaiting(out CadDocument document)
        {
            document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "A", ColorIndex = 7 });
            return Session(document);
        }

        [Fact]
        public void ALayerTurnedOffAfterOpenUndoStep_DuringLine_IsOneUndoWithTheLine()
        {
            CadCommandSession session = LineWaiting(out CadDocument document);
            Run(session, "LINE", P(0, 0), P(10, 0));

            session.OpenUndoStep();
            Assert.True(CadLayerEditor.SetOn(document, "A", false).Succeeded);
            Run(session, P(10, 10), Enter);

            Assert.True(document.Database.LayerTable["A"].IsOff);
            Assert.True(document.Undo());
            Assert.False(document.Database.LayerTable["A"].IsOff);
            Assert.Empty(All<DxfLine>(document.ModelSpace));
        }

        [Fact]
        public void ALayerTurnedOffAfterOpenUndoStep_BeforeTheFirstPointOfLine_IsOneUndoWithTheLine()
        {
            CadCommandSession session = LineWaiting(out CadDocument document);
            Run(session, "LINE");

            session.OpenUndoStep();
            Assert.True(CadLayerEditor.SetOn(document, "A", false).Succeeded);
            Run(session, P(0, 0), P(10, 0), Enter);

            Assert.True(document.Undo());
            Assert.False(document.Database.LayerTable["A"].IsOff);
            Assert.Empty(All<DxfLine>(document.ModelSpace));
        }

        [Fact]
        public void ALayerTurnedOffWithoutOpenUndoStep_BeforeTheFirstPointOfLine_IsAStepOfItsOwn()
        {
            CadCommandSession session = LineWaiting(out CadDocument document);
            Run(session, "LINE");

            Assert.True(CadLayerEditor.SetOn(document, "A", false).Succeeded);
            Run(session, P(0, 0), P(10, 0), Enter);

            Assert.True(document.Undo());
            Assert.True(document.Database.LayerTable["A"].IsOff);
            Assert.Empty(All<DxfLine>(document.ModelSpace));
        }
    }
}
