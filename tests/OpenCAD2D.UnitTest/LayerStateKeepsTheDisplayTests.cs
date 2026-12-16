using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A layer state saved or deleted changes no layer and so draws nothing again: the next drawing of the space, which took
    /// 2.5 to 2.9 s after -LAYER State Save (3.4 to 3.9 s after Delete) in a drawing of 309,000 objects, draws no object.
    /// </summary>
    public class LayerStateKeepsTheDisplayTests
    {
        private static CadDocument TwoLines(out DisplayItem2 line)
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "A", ColorIndex = 1 });
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Layer = "A" });
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)));
            CadDocument document = CadDocument.From(db, "two.dxf");
            line = document.GetDisplay(document.ModelSpace).Items.First();

            return document;
        }

        [Fact]
        public void ALayerStateSaved_DrawsNoObjectAgain()
        {
            CadDocument document = TwoLines(out DisplayItem2 line);

            Run(Session(document), "-LAYER", "stAte", "Save", "Struct", Enter, Enter, Enter);
            Assert.NotNull(CadLayerStates.NameOf(document.Database, "Struct"));

            Assert.Same(line, document.GetDisplay(document.ModelSpace).Items.First());
        }

        [Fact]
        public void ALayerStateDeleted_DrawsNoObjectAgain_AndOneRestoredDrawsWhatChanged()
        {
            CadDocument document = TwoLines(out DisplayItem2 line);
            Run(Session(document), "-LAYER", "stAte", "Save", "Struct", Enter, Enter, Enter);
            Assert.Same(line, document.GetDisplay(document.ModelSpace).Items.First());

            Run(Session(document), "-LAYER", "stAte", "Delete", "Struct", Enter, Enter);
            Assert.Null(CadLayerStates.NameOf(document.Database, "Struct"));
            Assert.Same(line, document.GetDisplay(document.ModelSpace).Items.First());

            // A state restored draws what its layers changed: the layer A turned off takes its line out of the drawing.
            Run(Session(document), "-LAYER", "stAte", "Save", "Whole", Enter, Enter, Enter);
            CadLayerEditor.SetOn(document, "A", false);
            Run(Session(document), "-LAYER", "stAte", "Restore", "Whole", Enter, Enter);
            Assert.False(document.Database.LayerTable["A"].IsOff);
            Assert.Equal(2, document.GetDisplay(document.ModelSpace).Items.Count);
        }
    }
}
