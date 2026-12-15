using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A layer state renamed, given a new mask or edited, and a view's layer snapshot saved, renamed or deleted, change
    /// no layer either, so the next drawing of the space draws no object again (as for a layer state saved or deleted).
    /// </summary>
    public class LayerStateSiblingsKeepTheDisplayTests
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
        public void ALayerStateRenamedByTheCommand_DrawsNoObjectAgain()
        {
            CadDocument document = TwoLines(out DisplayItem2 line);
            Run(Session(document), "-LAYER", "stAte", "Save", "Struct", Enter, Enter, Enter);
            Assert.Same(line, document.GetDisplay(document.ModelSpace).Items.First());

            Run(Session(document), "-LAYER", "stAte", "Name", "Struct", "Plan", Enter, Enter);
            Assert.Equal(new[] { "Plan" }, document.Database.LayerStateManager.GetLayerStateNames());
            Assert.Same(line, document.GetDisplay(document.ModelSpace).Items.First());
        }

        [Fact]
        public void ALayerStateEditedByTheCommand_DrawsNoObjectAgain()
        {
            CadDocument document = TwoLines(out DisplayItem2 line);
            Run(Session(document), "-LAYER", "stAte", "Save", "Struct", Enter, Enter, Enter);
            string saved = document.Database.ToText();

            CadCommandSession session = Run(Session(document), "-LAYER", "stAte", "Edit", "Struct");
            Run(session, "Lock", Enter, Enter, Enter);

            Assert.NotEqual(saved, document.Database.ToText());
            Assert.Same(line, document.GetDisplay(document.ModelSpace).Items.First());
        }

        [Fact]
        public void ALayerStateRenamedAndGivenAMaskInTheManager_DrawsNoObjectAgain()
        {
            CadDocument document = TwoLines(out DisplayItem2 line);
            Run(Session(document), "-LAYER", "stAte", "Save", "Struct", Enter, Enter, Enter);
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name != "LAYERSTATE")
                {
                    return;
                }

                var request = (CadLayerStatesRequest)e.Payload;
                request.Selected = "Struct";
                Assert.True(request.SetMask(2015));
                Assert.True(request.Rename("Plan"));
                e.Handled = true;
            };

            Run(session, "LAS");

            Assert.Equal(new[] { "Plan" }, document.Database.LayerStateManager.GetLayerStateNames());
            Assert.Same(line, document.GetDisplay(document.ModelSpace).Items.First());
        }

        [Fact]
        public void AViewSaved_DrawsNoObjectAgain()
        {
            CadDocument document = TwoLines(out DisplayItem2 line);

            Run(Session(document), "-VIEW", "S", "V1");

            Assert.True(document.Database.ViewTable.Has("V1"));
            Assert.Same(line, document.GetDisplay(document.ModelSpace).Items.First());
        }

        [Fact]
        public void AViewLayerSnapshotSavedAndDeleted_DrawsNoObjectAgain()
        {
            CadDocument document = TwoLines(out DisplayItem2 line);
            Run(Session(document), "-VIEW", "S", "V1");
            line = document.GetDisplay(document.ModelSpace).Items.First();

            Run(Session(document), "-VIEW", "E", "L", "V1", "Save", Enter, Enter);
            Assert.NotEqual(string.Empty, document.Database.ViewTable["V1"].LayerState);
            Assert.Same(line, document.GetDisplay(document.ModelSpace).Items.First());

            Run(Session(document), "-VIEW", "E", "L", "V1", "Delete", Enter, Enter);
            Assert.Equal(string.Empty, document.Database.ViewTable["V1"].LayerState);
            Assert.Same(line, document.GetDisplay(document.ModelSpace).Items.First());
        }

        [Fact]
        public void AViewRenamedAndDeleted_DrawsNoObjectAgain()
        {
            CadDocument document = TwoLines(out DisplayItem2 line);
            Run(Session(document), "-VIEW", "S", "V1");
            line = document.GetDisplay(document.ModelSpace).Items.First();

            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "RENAME")
                {
                    var request = (CadRenameRequest)e.Payload;
                    request.Renames.Add(new CadRename("Views", "V1", "V2"));
                    request.IsAccepted = true;
                    e.Handled = true;
                }
            };
            Run(session, "RENAME");
            Assert.True(document.Database.ViewTable.Has("V2"));
            Assert.Same(line, document.GetDisplay(document.ModelSpace).Items.First());

            Run(Session(document), "-VIEW", "D", "V2");
            Assert.False(document.Database.ViewTable.Has("V2"));
            Assert.Same(line, document.GetDisplay(document.ModelSpace).Items.First());
        }
    }
}
