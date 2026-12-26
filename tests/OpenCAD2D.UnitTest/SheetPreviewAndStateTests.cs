using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What a prompt previews on the paper of a layout takes the sheet's own viewport overrides and frozen layers, as the
    /// sheet draws its objects; and a layer state restored as viewport overrides on a sheet with no viewport active goes to
    /// the sheet's own viewport, AutoCAD's current viewport in paper space, whose overrides AutoCAD 2021 takes a state
    /// into (measured in accoreconsole with LayerStateManager.RestoreLayerState).
    /// </summary>
    public class SheetPreviewAndStateTests
    {
        private const int Green = 0x00FF00;
        private const int Red = 0xFF0000;

        /// <summary>Layers L (red) and F (red) and on Layout1 a line on L; VPLAYER in paper space makes L green there and freezes F.</summary>
        private static CadCommandSession Sheet(out CadDocument document, out string line)
        {
            var db = new DxfDatabase("AC1032");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L", ColorIndex = 1 });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "F", ColorIndex = 1 });
            document = CadDocument.From(db, "sheet-preview.dxf");
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "CLAYER", "L", "LINE", P(0, 150), P(100, 150), Enter);
            Run(session, "VPLAYER", "Color", "3", "L", "Current", "Freeze", "F", "Current", Enter);
            line = All<DxfLine>(document.CurrentSpace).Single().Handle;
            return session;
        }

        private static List<int> Colours(IReadOnlyList<DisplayItem2> items) =>
            items.Select(i => i.Style.Rgb).Distinct().ToList();

        [Fact]
        public void TheRectangleDraggedOnTheSheetHasTheColourOfTheSheetsOverride()
        {
            CadCommandSession session = Sheet(out _, out _);
            Run(session, "RECTANG", P(0, 0));

            Assert.Equal(new[] { Green }, Colours(session.Prompt.Preview.Items(P(50, 50))));
        }

        [Fact]
        public void APreviewOnALayerFrozenInTheSheetDrawsNothing()
        {
            CadCommandSession session = Sheet(out _, out _);
            Run(session, "CLAYER", "F", "RECTANG", P(0, 0));

            Assert.Empty(session.Prompt.Preview.Items(P(50, 50)));
        }

        [Fact]
        public void TheStretchOfAGripOnTheSheetHasTheColourOfTheSheetsOverride()
        {
            CadCommandSession session = Sheet(out _, out string line);
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(line, 0) }));

            Assert.Equal(new[] { Green }, Colours(session.Prompt.Preview.Items(P(20, 30))));
        }

        [Fact]
        public void TheBlockInsertDragsOnTheSheetIsDrawnAsTheSheetDrawsIt()
        {
            CadCommandSession session = Sheet(out CadDocument document, out _);
            var block = new DxfBlockTableRecord { Name = "B" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "L" });
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)) { Layer = "F" });
            Run(session, "-INSERT", "B");

            Assert.Equal(new[] { Green }, Colours(session.Prompt.Drag.Items));
        }

        [Fact]
        public void APreviewInModelSpaceKeepsTheColourOfTheLayer()
        {
            CadCommandSession session = Sheet(out CadDocument document, out _);
            document.CurrentSpace = document.Spaces[0];
            Run(session, "RECTANG", P(0, 0));

            Assert.Equal(new[] { Red }, Colours(session.Prompt.Preview.Items(P(50, 50))));
        }

        [Fact]
        public void AStateRestoredAsViewportOverridesOnTheSheetGoesToTheSheetsOwnViewport()
        {
            CadCommandSession session = Sheet(out CadDocument document, out _);
            DxfDatabase db = document.Database;
            Run(session, "-LAYER", "stAte", "Save", "Plan", Enter, Enter, Enter);
            Assert.True(CadLayerEditor.SetColor(document, "L", 5).Succeeded);
            session.UiRequested += (sender, e) =>
            {
                var request = (CadLayerStatesRequest)e.Payload;
                request.Selected = "Plan";
                request.AsViewportOverrides = true;
                request.Action = CadDialogAction.Ok;
                e.Handled = true;
            };

            Run(session, "LAYERSTATE");

            DxfViewport sheet = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number == 1);
            Assert.Equal(5, db.LayerTable["L"].ColorIndex);
            Assert.Equal(1, db.LayerTable["L"].GetViewportOverrides(sheet).Color.ColorIndex);
            Assert.True(document.Undo());
            sheet = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number == 1);
            Assert.Equal(3, document.Database.LayerTable["L"].GetViewportOverrides(sheet).Color.ColorIndex);
            Assert.True(document.Redo());
            sheet = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number == 1);
            Assert.Equal(1, document.Database.LayerTable["L"].GetViewportOverrides(sheet).Color.ColorIndex);
        }
    }
}
