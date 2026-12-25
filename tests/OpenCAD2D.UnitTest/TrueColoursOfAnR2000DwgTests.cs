using System;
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

        // AutoCAD keeps the mask in a DXF of R2000 as data of the MTEXT, sets it off there and gives one to a text without.
        [Fact]
        public void TheMaskOfAnMTextInAnR2000Dxf_IsSetOffAndANewOneGivenInProperties()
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

            Assert.True(on.Succeeded, on.Message);
            var read = DxfDatabase.Parse(document.Database.ToText());
            Assert.True(read.ModelSpace.OfType<DxfMText>().Single(t => t.Contents == "Bolt").BackgroundFill);
            Assert.False(read.ModelSpace.OfType<DxfMText>().Single(t => t.Contents == "Plate").BackgroundFill);
        }

        /// <summary>A DXF of R2000 with an MTEXT "Plate" on a mask and an MTEXT "Bolt" without one.</summary>
        private static CadDocument MaskedDxf(out string masked, out string plain)
        {
            var made = new DxfDatabase("AC1027");
            var words = new DxfMText { Contents = "Plate", TextHeight = 5 };
            made.ModelSpace.AppendEntity(words);
            words.BackgroundFill = true;
            var bare = new DxfMText { Contents = "Bolt", TextHeight = 5 };
            made.ModelSpace.AppendEntity(bare);
            masked = words.Handle;
            plain = bare.Handle;

            using (var stream = new MemoryStream())
            {
                DwgWriter.Write(made, stream, "AC1015");
                stream.Position = 0;
                return CadDocument.From(DxfDatabase.Parse(DwgReader.Open(stream).ToText()), "old.dxf");
            }
        }

        private static bool Masked(CadDocument document, string handle) =>
            ((DxfMText)document.FindEntity(handle)).BackgroundFill;

        [Fact]
        public void TheMaskSetOffInAnR2000Dxf_IsGivenBackByUndo_AndSetOffAgainByRedo()
        {
            CadDocument document = MaskedDxf(out string masked, out _);

            Assert.True(CadPropertyEditor.Set(document, new[] { masked }, "Background mask", "No").Succeeded);
            Assert.True(document.Undo());
            Assert.True(Masked(document, masked));
            Assert.True(document.Redo());
            Assert.False(Masked(document, masked));
        }

        [Fact]
        public void ANewMaskOverTwoMTextsOfAnR2000Dxf_IsGiven_AndUndoneInOneStep()
        {
            CadDocument document = MaskedDxf(out string masked, out string plain);
            string before = document.Database.ToText();

            CadEditResult result = CadPropertyEditor.Set(document, new[] { masked, plain }, "Background mask", "Yes");

            Assert.True(result.Succeeded, result.Message);
            Assert.True(Masked(document, plain));
            Assert.True(document.Undo());
            Assert.False(Masked(document, plain));
            Assert.True(Masked(document, masked));
            Assert.Equal(before, document.Database.ToText());
            Assert.True(document.Redo());
            Assert.True(Masked(document, plain));
        }

        // AutoCAD 2021's MATCHPROP takes the mask off a text of such a drawing, as Properties does.
        [Fact]
        public void MatchProp_InAnR2000Dxf_TakesTheMaskOffAsTheSourceHasNone()
        {
            CadDocument document = MaskedDxf(out string masked, out string plain);

            Run(Session(document), "MATCHPROP", new[] { plain }, new[] { masked }, Enter);

            Assert.False(Masked(document, masked));
        }

        [Fact]
        public void MatchProp_InAnR2000Dxf_GivesANewMask()
        {
            CadDocument document = MaskedDxf(out string masked, out string plain);

            Run(Session(document), "MATCHPROP", new[] { masked }, new[] { plain }, Enter);

            Assert.True(Masked(document, plain));
        }

        [Fact]
        public void ANewMaskOfTheMTextEditorInAnR2000Dxf_IsWritten_AsOneUndoStep()
        {
            CadDocument document = MaskedDxf(out _, out string plain);
            CadCommandSession session = Run(Session(document), "TEXTEDIT", new[] { plain });
            CadInPlaceEdit edit = session.Prompt.InPlace;
            edit.NewMask = new CadMTextMask(true, 1.5, true, null);

            session.Feed(edit.Value);
            session.Escape();

            Assert.DoesNotContain(session.History, line => line.Contains("has no background of an MTEXT"));
            Assert.True(Masked(document, plain));
            Assert.True(document.Undo());
            Assert.False(Masked(document, plain));
        }

        [Fact]
        public void ANewMTextWithAMaskInAnR2000Dxf_IsWrittenWithIt()
        {
            CadDocument document = MaskedDxf(out _, out _);
            CadCommandSession session = Run(Session(document), "MTEXT", new GeoPoint2(0, 100), new GeoPoint2(50, 80));
            CadInPlaceEdit edit = session.Prompt.InPlace;
            edit.NewMask = new CadMTextMask(true, 1.5, true, null);

            session.Feed("Washer");

            Assert.DoesNotContain(session.History, line => line.Contains("has no background of an MTEXT"));
            DxfMText made = document.Database.ModelSpace.OfType<DxfMText>().Single(t => t.Contents == "Washer");
            Assert.True(made.BackgroundFill);
        }

        // Before R2000 there is none to give, and the words name the version that has.
        [Theory]
        [InlineData("AC1009")]
        [InlineData("AC1014")]
        public void ANewMaskOfTheMTextEditorInADxfOlderThanR2000_IsRefusedInWords(string version)
        {
            var made = new DxfDatabase("AC1015");
            var words = new DxfMText { Contents = "Plate", TextHeight = 5 };
            made.ModelSpace.AppendEntity(words);
            DxfDatabase older = DxfDatabase.Parse(made.ToText().Replace("AC1015", version));
            CadDocument document = CadDocument.From(older, "old.dxf");
            CadCommandSession session = Run(Session(document), "TEXTEDIT", new[] { words.Handle });
            CadInPlaceEdit edit = session.Prompt.InPlace;
            edit.NewMask = new CadMTextMask(true, 1.5, true, null);

            session.Feed(edit.Value);
            session.Escape();

            Assert.Contains("A DXF older than R2000 (AC1015) has no background of an MTEXT.", session.History);
            Assert.False(Masked(document, words.Handle));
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
