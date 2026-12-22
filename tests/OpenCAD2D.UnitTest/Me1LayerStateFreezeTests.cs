using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A layer a state holds as frozen in the viewport it was saved from (flag 0x20 of group 90) against the mask of the state,
    /// as AutoCAD 2021's console restored it (2026-12-22): frozen in the drawing with the masks 2047, 2045 (no Frozen), 1535,
    /// 1533, 8, 2, 512 and 1; a layer frozen in the drawing (flag 2) only where the mask has Frozen.
    /// </summary>
    public class Me1LayerStateFreezeTests
    {
        // A layout with a viewport that freezes the layer DIM, and MSPACE in it.
        private static CadDocument Frozen(out CadCommandSession session)
        {
            CadDocument document = Blank();
            session = Session(document);
            Assert.True(CadLayerEditor.Add(document, "DIM").Succeeded);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            DxfViewport viewport = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number != 1);
            Assert.True(
                CadViewportLayerEditor.SetFrozen(document, new[] { viewport.Handle }, new[] { "DIM" }, true).Succeeded
            );
            Assert.True(document.EnterViewport(viewport.Handle));
            return document;
        }

        private static void Mask(CadDocument document, string state, int mask)
        {
            DxfXrecord record = CadLayerStates.Find(document.Database, state);
            record.Data = record
                .Data.Select(g => g.TypeCode == 91 ? new DxfTypedValue(91, mask.ToString()) : g)
                .ToList();
        }

        [Theory]
        [InlineData(2047)]
        [InlineData(2045)]
        [InlineData(1533)]
        [InlineData(8)]
        [InlineData(1)]
        public void ALayerSavedFrozenInTheViewportIsFrozenInTheDrawingWhateverTheMaskHolds(int mask)
        {
            CadDocument document = Frozen(out CadCommandSession session);
            Run(session, "-LAYER", "stAte", "Save", "Vp", Enter, Enter, Enter);
            Mask(document, "Vp", mask);
            document.LeaveViewport();
            DxfLayerTableRecord dim = document.Database.LayerTable["DIM"];
            Assert.False(dim.IsFrozen);

            Run(session, "-LAYER", "stAte", "Restore", "Vp", Enter, Enter);

            Assert.True(dim.IsFrozen);
        }

        [Theory]
        [InlineData(2045)]
        [InlineData(1)]
        public void ALayerSavedFrozenInTheDrawingStaysThawedWhereTheMaskHasNoFrozen(int mask)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Assert.True(CadLayerEditor.Add(document, "DIM").Succeeded);
            DxfLayerTableRecord dim = document.Database.LayerTable["DIM"];
            dim.IsFrozen = true;
            Run(session, "-LAYER", "stAte", "Save", "Plan", Enter, Enter, Enter);
            Mask(document, "Plan", mask);
            dim.IsFrozen = false;

            Run(session, "-LAYER", "stAte", "Restore", "Plan", Enter, Enter);

            Assert.False(document.Database.LayerTable["DIM"].IsFrozen);
        }
    }
}
