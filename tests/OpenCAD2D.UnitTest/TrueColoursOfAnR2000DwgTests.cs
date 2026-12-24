using System.IO;
using System.Linq;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A DWG of AutoCAD 2000 has no group for a true colour, and AutoCAD 2021 keeps one in it as data: such a drawing takes true
    /// colours here as it does there, and a copy the program makes of it does too. A DXF of AutoCAD 2000 still takes none.
    /// </summary>
    public class TrueColoursOfAnR2000DwgTests
    {
        private static readonly DxfColor Orange = DxfColor.FromRgb(200, 100, 30);

        /// <summary>An R2000 DWG opened, with the layer WALL and the block DOOR, a line of a true colour in it.</summary>
        private static CadDocument Opened()
        {
            var made = new DxfDatabase("AC1027");
            made.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL", ColorIndex = 3 });
            var door = new DxfBlockTableRecord { Name = "DOOR", Origin = new GeoPoint3(0, 0, 0) };
            made.BlockTable.Add(door);
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            door.AppendEntity(line);
            line.Color = Orange;
            return Reopened(made);
        }

        private static CadDocument Reopened(DxfDatabase database)
        {
            using (var stream = new MemoryStream())
            {
                DwgWriter.Write(database, stream, "AC1015");
                stream.Position = 0;
                return CadDocument.From(DwgReader.Open(stream), "old.dwg");
            }
        }

        [Fact]
        public void ALayerTakesATrueColour_AndASavedDwgOfR2000GivesItBack()
        {
            CadDocument document = Opened();

            CadEditResult result = CadLayerEditor.SetColor(document, "WALL", Orange);

            Assert.True(result.Succeeded, result.Message);
            Assert.Equal(Orange, document.Database.LayerTable["WALL"].Color);
            Assert.Equal(Orange, Reopened(document.Database).Database.LayerTable["WALL"].Color);
        }

        [Fact]
        public void ALayerOfAnR2000DxfTakesNoTrueColour()
        {
            var database = new DxfDatabase("AC1015");
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL", ColorIndex = 3 });
            CadDocument document = CadDocument.From(database, "old.dxf");

            CadEditResult result = CadLayerEditor.SetColor(document, "WALL", Orange);

            Assert.True(result.Refused);
            Assert.Equal(
                "A drawing older than AutoCAD 2004 has no true colours: pick a colour of the index.",
                result.Message
            );
        }

        [Fact]
        public void ALayerStateBringsBackTheTrueColourItWasSavedWith()
        {
            CadDocument document = Opened();
            CadLayerEditor.SetColor(document, "WALL", Orange);
            Run(Session(document), "-LAYER", "stAte", "Save", "Plan", Enter, Enter, Enter, Enter);
            CadLayerEditor.SetColor(document, "WALL", 5);

            Run(Session(document), "-LAYER", "stAte", "Restore", "Plan", Enter, Enter);

            Assert.Equal(Orange, document.Database.LayerTable["WALL"].Color);
        }

        [Fact]
        public void ALayerBroughtFromANewerDrawingKeepsItsTrueColour()
        {
            var newer = new DxfDatabase("AC1032");
            newer.LayerTable.Add(new DxfLayerTableRecord { Name = "PIPE", ColorIndex = 7 });
            newer.LayerTable["PIPE"].Color = Orange;
            CadDocument document = Opened();

            CadDesignCenter.Add(
                document,
                CadDesignCenterDrawing.Of(CadDocument.From(newer, "newer.dxf"), "newer.dxf"),
                CadDesignCenterKind.Layers,
                new[] { "PIPE" }
            );

            Assert.Equal(Orange, document.Database.LayerTable["PIPE"].Color);
        }

        // AutoCAD 2021 gives a layer a true colour in one viewport of an R2000 DWG too; GeometryHelper does not write one there
        // yet, so the program says no as it did, and does not fail with the library's words.
        [Fact]
        public void AViewportOfAnR2000DwgTakesNoTrueColourForALayerYet()
        {
            CadDocument document = WithAViewport(out DxfViewport viewport);

            CadEditResult result = CadViewportLayerEditor.SetColor(document, viewport.Handle, "WALL", Orange);

            Assert.True(result.Refused, result.Message);
            Assert.Equal(
                "A drawing older than AutoCAD 2004 has no true colours: pick a colour of the index.",
                result.Message
            );
        }

        [Fact]
        public void ALayerStateRestoredIntoAViewportOfAnR2000Dwg_GivesTheRestAndLeavesTheTrueColour()
        {
            CadDocument document = WithAViewport(out DxfViewport viewport);
            DxfLayerTableRecord wall = document.Database.LayerTable["WALL"];
            CadLayerEditor.SetColor(document, "WALL", Orange);
            wall.LineWeight = DxfLineWeight.LineWeight050;
            Run(Session(document), "-LAYER", "stAte", "Save", "Plan", Enter, Enter, Enter, Enter);
            CadLayerEditor.SetColor(document, "WALL", 5);
            wall.LineWeight = DxfLineWeight.LineWeight025;

            CadLayerStates.RestoreAsOverrides(document.Database, "Plan", viewport, false);

            DxfLayerViewportProperties there = wall.GetViewportOverrides(viewport);
            Assert.False(there.IsColorOverridden);
            Assert.Equal(DxfLineWeight.LineWeight050, there.LineWeight);
        }

        /// <summary>The drawing of <see cref="Opened"/> with a viewport on its first layout.</summary>
        private static CadDocument WithAViewport(out DxfViewport viewport)
        {
            CadDocument document = Opened();
            DxfLayout sheet = document.Database.Layouts.Single(l => l.LayoutName == "Layout1");
            sheet.Initialize();
            viewport = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 100,
                Height = 100,
            };
            sheet.BlockTableRecord.AppendEntity(viewport);
            return document;
        }

        [Fact]
        public void TheCopyDesignCenterReadsFrom_AndTheOneOfTheTestBlockWindow_TakeTrueColoursToo()
        {
            CadDocument document = Opened();
            DxfDatabase copy = CadDesignCenterDrawing.Of(document, "old.dwg").WorkingCopy();
            copy.LayerTable["WALL"].Color = Orange;
            Assert.Equal(Orange, copy.LayerTable["WALL"].Color);

            CadCommandSession session = Session(document);
            CadTestBlockRequest asked = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "BTESTBLOCK")
                {
                    asked = (CadTestBlockRequest)e.Payload;
                    e.Handled = true;
                }
            };
            Run(session, "-BEDIT", "DOOR");
            Run(session, "BTESTBLOCK");

            DxfLine line = asked.Database.BlockTable["DOOR"].OfType<DxfLine>().Single();
            Assert.Equal(Orange, line.Color);
            line.Color = DxfColor.FromRgb(1, 2, 3);
            Assert.Equal(DxfColor.FromRgb(1, 2, 3), line.Color);
        }
    }
}
