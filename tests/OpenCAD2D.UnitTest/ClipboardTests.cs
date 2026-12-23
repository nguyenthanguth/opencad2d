using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>COPYCLIP, CUTCLIP, COPYBASE, PASTECLIP, PASTEBLOCK and PASTEORIG through a clipboard in memory, as AutoCAD's.</summary>
    public class ClipboardTests
    {
        private static CadCommandSession Session(CadDocument document, ICadClipboard clipboard)
        {
            CadCommandSession session = EditingDrawings.Session(document);
            session.Clipboard = clipboard;
            return session;
        }

        [Fact]
        public void ALineCopiedAndPasted_IsPutByTheLowerLeftCornerOfWhatWasCopied_InOneUndoStep()
        {
            CadDocument document = Plan();
            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(document, clipboard);

            Run(session, "COPYCLIP", new[] { "A1" }, Enter);
            CadClipboardData data = clipboard.GetData();
            Assert.NotNull(data);
            Assert.Equal(1, data.Count);
            int before = All<DxfLine>(document.ModelSpace).Count;

            Run(session, "PASTECLIP", P(1000, 500));

            DxfLine pasted = All<DxfLine>(document.ModelSpace).Last();
            Assert.Equal(before + 1, All<DxfLine>(document.ModelSpace).Count);
            Near(new GeoPoint3(1000, 500, 0), pasted.StartPoint);
            Near(new GeoPoint3(1100, 500, 0), pasted.EndPoint);
            Assert.Equal("Steel", pasted.Layer);
            Assert.Equal("PASTECLIP", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Equal(before, All<DxfLine>(document.ModelSpace).Count);
        }

        [Fact]
        public void ObjectsPastedIntoAnotherDrawing_BringTheirLayer_ButTakeTheTargetsOwnOfTheSameName()
        {
            CadDocument source = Plan();
            var clipboard = new CadMemoryClipboard();
            Run(Session(source, clipboard), "COPYCLIP", new[] { "A1", "A7" }, Enter);

            // A drawing with no layer Steel takes it as the copy had it, red, and the block BOX with it.
            CadDocument blank = Blank();
            Run(Session(blank, clipboard), "PASTECLIP", P(0, 0));
            Assert.Equal(1, blank.Database.LayerTable["Steel"].Color.ColorIndex);
            Assert.True(blank.Database.BlockTable.Has("BOX"));
            Assert.Single(All<DxfBlockReference>(blank.ModelSpace));

            // A drawing whose Steel is blue keeps it blue.
            CadDocument other = Blank();
            Assert.True(CadLayerEditor.Add(other, "Steel").Succeeded);
            Assert.True(CadLayerEditor.SetColor(other, "Steel", 5).Succeeded);
            Run(Session(other, clipboard), "PASTECLIP", P(0, 0));
            Assert.Equal(5, other.Database.LayerTable["Steel"].Color.ColorIndex);
            Assert.Equal("Steel", Assert.Single(All<DxfLine>(other.ModelSpace)).Layer);
            AssertReopens(other);
        }

        /// <summary>
        /// A drawing older than R2018 keeps the frame of an MTEXT as a polyline the text names; one of R2018 has the frame in
        /// the text alone, so the polyline copied with the text is not pasted beside it.
        /// </summary>
        [Fact]
        public void AFramedTextOfAnOlderDrawing_IsPastedIntoR2018_WithoutItsBorderPolyline()
        {
            var db = new DxfDatabase("AC1024");
            var text = new DxfMText { Contents = "AB", TextHeight = 10.0 };
            db.ModelSpace.AppendEntity(text);
            var border = new DxfPolyline { Closed = true };
            border.AddVertexAt(0, new GeoPoint2(-5, -15), 0, 0, 0);
            border.AddVertexAt(1, new GeoPoint2(25, -15), 0, 0, 0);
            border.AddVertexAt(2, new GeoPoint2(25, 5), 0, 0, 0);
            border.AddVertexAt(3, new GeoPoint2(-5, 5), 0, 0, 0);
            db.ModelSpace.AppendEntity(border);
            text.XData = new[]
            {
                new DxfTypedValue(1001, "ACAD"),
                new DxfTypedValue(1000, "ACAD_MTEXT_TEXT_BORDERS_BEGIN"),
                new DxfTypedValue(1070, "80"),
                new DxfTypedValue(1070, "16"),
                new DxfTypedValue(1070, "46"),
                new DxfTypedValue(1040, "1.5"),
                new DxfTypedValue(1070, "81"),
                new DxfTypedValue(1070, "1"),
                new DxfTypedValue(1070, "5"),
                new DxfTypedValue(1005, border.Handle),
                new DxfTypedValue(1000, "ACAD_MTEXT_TEXT_BORDERS_END"),
            };
            var clipboard = new CadMemoryClipboard();
            Run(Session(CadDocument.From(db), clipboard), "COPYCLIP", new[] { text.Handle, border.Handle }, Enter);
            CadDocument target = CadDocument.From(new DxfDatabase("AC1032"));

            Run(Session(target, clipboard), "PASTECLIP", P(100, 100));

            Assert.True(Assert.Single(All<DxfMText>(target.ModelSpace)).ShowBorders);
            Assert.Empty(All<DxfPolyline>(target.ModelSpace));
            Assert.True(target.Undo());
            Assert.Empty(All<DxfMText>(target.ModelSpace));
        }

        [Fact]
        public void CutClip_ErasesWhatItCopies_InOneUndoStep_AndPasteBringsItBack()
        {
            CadDocument document = Plan();
            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(document, clipboard);

            Run(session, "CUTCLIP", new[] { "A3" }, Enter);

            Assert.Null(document.FindEntity("A3"));
            Assert.Equal("CUTCLIP", document.NextUndo.Name);
            Run(session, "PASTECLIP", P(190, -10));
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Near(new GeoPoint3(200, 0, 0), circle.Center);
        }

        [Fact]
        public void CopyBase_AsksTheBasePointFirst_AndPasteClipPutsThatPointAtTheInsertionPoint()
        {
            CadDocument document = Plan();
            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(document, clipboard);

            Run(session, "COPYBASE");
            Assert.Equal("Specify base point:", session.PromptText);
            Run(session, P(200, 0), new[] { "A3" }, Enter, "PASTECLIP", P(0, 1000));

            DxfCircle pasted = All<DxfCircle>(document.ModelSpace).Last();
            Near(new GeoPoint3(0, 1000, 0), pasted.Center);
        }

        [Fact]
        public void PasteBlock_MakesOneBlockNamedAsAutoCADNamesIt_AndAnInsertOfItAtThePoint()
        {
            CadDocument document = Plan();
            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(document, clipboard);

            Run(session, "COPYCLIP", new[] { "A1", "A2" }, Enter, "PASTEBLOCK", P(400, 400));

            DxfBlockReference insert = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Matches("^A\\$C[0-9A-F]{8}$", insert.Name);
            Near(new GeoPoint3(400, 400, 0), insert.Position);
            Assert.Equal(2, insert.BlockTableRecord.Cast<DxfEntity>().Count());
            Assert.Equal("PASTEBLOCK", document.NextUndo.Name);
            AssertReopens(document);
        }

        [Fact]
        public void PasteOrig_PastesWhereTheObjectsWere_InAnotherDrawingOnly()
        {
            CadDocument source = Plan();
            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(source, clipboard);
            Run(session, "COPYCLIP", new[] { "A3" }, Enter, "PASTEORIG");
            Assert.Single(All<DxfCircle>(source.ModelSpace));
            Assert.Contains(session.History, l =>
                l.StartsWith("PASTEORIG pastes objects copied from another drawing", System.StringComparison.Ordinal)
            );

            CadDocument blank = Blank();
            Run(Session(blank, clipboard), "PASTEORIG");
            Near(new GeoPoint3(200, 0, 0), Assert.Single(All<DxfCircle>(blank.ModelSpace)).Center);
        }

        [Fact]
        public void TextOfAnotherApp_IsPastedAsAnMText_ItsLinesItsParagraphs()
        {
            CadDocument document = Blank();
            var clipboard = new CadMemoryClipboard();
            clipboard.SetData(new CadClipboardData(null, "Steel S355\r\nBolts {M20} 8.8\\\r\n"));

            Run(Session(document, clipboard), "PASTECLIP", P(10, 20));

            DxfMText mtext = Assert.Single(All<DxfMText>(document.ModelSpace));
            Assert.Equal("Steel S355\\PBolts \\{M20\\} 8.8\\\\", mtext.Contents);
            Near(new GeoPoint3(10, 20, 0), mtext.Location);
        }

        [Fact]
        public void TextsCopied_GoOnTheClipboardAsPlainTextToo_AndTheObjectsReadBackFromThePrivateFormat()
        {
            CadDocument document = Plan();
            var clipboard = new CadMemoryClipboard();
            Run(Session(document, clipboard), "COPYCLIP", new[] { "A6", "A1" }, Enter);

            CadClipboardData data = clipboard.GetData();
            Assert.Equal("NOTE", data.Text);
            Assert.StartsWith("OpenCAD2D clipboard 1\n", data.ToFormat());
            CadClipboardData again = CadClipboardData.FromFormat(data.ToFormat(), data.Text);
            Assert.Equal(data.Drawing, again.Drawing);
            Assert.Equal(data.Source, again.Source);
            Assert.Equal("plan.dxf", again.SourceName);
            Assert.Equal(2, again.Count);
            Assert.Equal(2, DxfDatabase.Parse(again.Drawing).ModelSpace.Cast<DxfEntity>().Count());
        }

        [Fact]
        public void TheKeysOfTheClipboard_AreAutoCADs()
        {
            Assert.Equal("COPYCLIP", CadShortcuts.Default.Keys["Ctrl+C"]);
            Assert.Equal("CUTCLIP", CadShortcuts.Default.Keys["Ctrl+X"]);
            Assert.Equal("PASTECLIP", CadShortcuts.Default.Keys["Ctrl+V"]);
            Assert.Equal("COPYBASE", CadShortcuts.Default.Keys["Ctrl+Shift+C"]);
            Assert.Equal("PASTEBLOCK", CadShortcuts.Default.Keys["Ctrl+Shift+V"]);
        }

        [Fact]
        public void PasteAskingItsPoint_PreviewsTheObjectsAtTheCursor_BeforeTheDrawingHasTheirBlockOrLayer()
        {
            var clipboard = new CadMemoryClipboard();
            Run(Session(Plan(), clipboard), "COPYCLIP", new[] { "A1", "A7" }, Enter);

            CadDocument blank = Blank();
            CadCommandSession session = Run(Session(blank, clipboard), "PASTECLIP");
            Assert.StartsWith("Specify insertion point", session.PromptText);
            int history = session.History.Count;
            Assert.True(session.Prompt.Preview.Items(P(300, 200)).Count > 1);

            // Nothing came into the drawing or the history for the preview: the block and the layer come with the paste.
            Assert.Equal(history, session.History.Count);
            Assert.False(blank.IsModified);
            Assert.False(blank.Database.BlockTable.Has("BOX"));
            PreviewTests.PreviewMakes(session, P(300, 200));
            Assert.True(blank.Database.BlockTable.Has("BOX"));

            Run(session, "PASTEBLOCK");
            PreviewTests.PreviewMakes(session, P(-40, 70));
        }

        [Fact]
        public void TextOfAnotherAppAskingItsPoint_PreviewsTheMTextAtTheCursor()
        {
            var clipboard = new CadMemoryClipboard();
            clipboard.SetData(new CadClipboardData(null, "Steel S355\r\nBolts"));
            CadCommandSession session = Run(Session(Blank(), clipboard), "PASTECLIP");

            PreviewTests.PreviewMakes(session, P(10, 20));
        }

        [Fact]
        public void PasteWithNothingOnTheClipboard_SaysSo_AndChangesNothing()
        {
            CadDocument document = Plan();
            CadCommandSession session = Run(Session(document, new CadMemoryClipboard()), "PASTECLIP");

            Assert.Contains("The Clipboard holds nothing to paste.", session.History);
            Assert.False(document.IsModified);
        }

        [Fact]
        public void SourceFromFormat_AndMemoryClipboardSourceProbe_ReadOnlyTheDrawingSourceHeader()
        {
            CadDocument docA = Plan();
            CadDocument docB = Blank();
            var clipboard = new CadMemoryClipboard();

            Assert.Null(clipboard.GetObjectsSource());
            Assert.False(CadCommands.CameFrom(clipboard, docA));

            Run(Session(docA, clipboard), "COPYCLIP", new[] { "A1" }, Enter);
            CadClipboardData data = clipboard.GetData();

            Assert.Equal(data.Source, CadClipboardData.SourceFromFormat(data.ToFormat()));
            Assert.Equal(data.Source, clipboard.GetObjectsSource());
            Assert.True(CadCommands.CameFrom(clipboard, docA));
            Assert.False(CadCommands.CameFrom(clipboard, docB));

            // Plain text, picture-only, empty or unrecognized formats carry no drawing-objects source.
            Assert.Null(CadClipboardData.SourceFromFormat(null));
            Assert.Null(CadClipboardData.SourceFromFormat("not a clipboard header\nsource=abc\n\n"));
            Assert.Null(CadClipboardData.SourceFromFormat("OpenCAD2D clipboard 1\nsource=\n\n"));

            clipboard.SetData(new CadClipboardData(null, "plain text", source: data.Source));
            Assert.Null(clipboard.GetObjectsSource());
            Assert.False(CadCommands.CameFrom(clipboard, docA));

            clipboard.SetData(new CadClipboardData(null, null, picture: new byte[] { 1, 2, 3 }));
            Assert.Null(clipboard.GetObjectsSource());
            Assert.False(CadCommands.CameFrom(clipboard, docA));
        }

        [Fact]
        public void PasteBlockFromAnInchesDrawing_PreservesTheDrawingUnitsOnTheBlock()
        {
            CadDocument document = Blank();
            document.Database.Insunits = DxfUnits.Inches;
            document.Database.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0)));
            document.Regen();
            string handle = All<DxfLine>(document.ModelSpace).Single().Handle;
            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(document, clipboard);

            Run(session, "COPYCLIP", new[] { handle }, Enter, "PASTEBLOCK", P(20, 0));

            DxfBlockReference insert = All<DxfBlockReference>(document.ModelSpace).Single();
            Assert.Equal(DxfUnits.Inches, insert.BlockTableRecord.Units);
        }

        private sealed class ThrowingClipboard : ICadClipboard
        {
            public CadClipboardData GetData() => throw new System.InvalidOperationException("Clipboard is locked.");

            public void SetData(CadClipboardData data) { }
        }

        [Theory]
        [InlineData("TEXT", "The Clipboard holds no text.")]
        [InlineData("PICTURE", "The Clipboard holds no picture.")]
        public void PasteSpecialTextAndPicture_HandleLockedClipboardWithoutThrowing(string choice, string expected)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document, new ThrowingClipboard());
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "PASTESPEC")
                {
                    e.Answer = choice;
                    e.Handled = true;
                }
            };

            Run(session, "PASTESPEC");

            Assert.DoesNotContain(session.History, line => line.StartsWith("*Error*", System.StringComparison.Ordinal));
            Assert.Contains(expected, session.History);
            Assert.False(session.IsRunning);
        }
    }
}
