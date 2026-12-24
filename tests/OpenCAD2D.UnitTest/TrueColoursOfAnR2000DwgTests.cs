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

        // AutoCAD 2021's VPLAYER Color True does so in an R2000 DWG.
        [Fact]
        public void ALayerTakesATrueColourInAViewport_AndASavedDwgOfR2000GivesItBack()
        {
            CadDocument document = WithAViewport(out DxfViewport viewport);

            CadEditResult result = CadViewportLayerEditor.SetColor(document, viewport.Handle, "WALL", Orange);

            Assert.True(result.Succeeded, result.Message);
            CadDocument again = Reopened(document.Database);
            var there = (DxfViewport)again.FindEntity(viewport.Handle);
            Assert.Equal(Orange, again.Database.LayerTable["WALL"].GetViewportOverrides(there).Color);
        }

        [Fact]
        public void ALayerStateRestoredIntoAViewportOfAnR2000Dwg_GivesItsTrueColourToo()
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
            Assert.Equal(Orange, there.Color);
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

        // AutoCAD keeps the mask in a DXF of R2000 as data of the MTEXT and sets it off there; GeometryHelper gives no new mask to
        // a text of such a drawing, and the program says so.
        [Fact]
        public void TheMaskOfAnMTextInAnR2000Dxf_IsSetOffInProperties_AndANewOneIsRefusedInWords()
        {
            var made = new DxfDatabase("AC1027");
            var words = new DxfMText { Contents = "Plate", TextHeight = 5 };
            made.ModelSpace.AppendEntity(words);
            words.BackgroundFill = true;
            var plain = new DxfMText { Contents = "Bolt", TextHeight = 5 };
            made.ModelSpace.AppendEntity(plain);
            string old;

            using (var stream = new MemoryStream())
            {
                DwgWriter.Write(made, stream, "AC1015");
                stream.Position = 0;
                old = DwgReader.Open(stream).ToText();
            }

            CadDocument document = CadDocument.From(DxfDatabase.Parse(old), "old.dxf");
            Assert.True(((DxfMText)document.FindEntity(words.Handle)).BackgroundFill);

            CadEditResult off = CadPropertyEditor.Set(document, new[] { words.Handle }, "Background mask", "No");

            Assert.True(off.Succeeded, off.Message);
            Assert.False(((DxfMText)document.FindEntity(words.Handle)).BackgroundFill);

            CadEditResult on = CadPropertyEditor.Set(document, new[] { plain.Handle }, "Background mask", "Yes");

            Assert.False(on.Succeeded);
            Assert.Equal("A DXF older than R2004 (AC1018) has no background of an MTEXT.", on.Message);
            Assert.False(((DxfMText)document.FindEntity(plain.Handle)).BackgroundFill);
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
