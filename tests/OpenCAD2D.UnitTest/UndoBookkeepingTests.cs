using System;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The undo bookkeeping faults of the verify of 2026-12-14 (E4-17, E4-19, E4-03, E4-16, E4-20, E4-35, E4-34, E4-32, E4-33):
    /// what a command changes beside the drawing, and what U brings back after a command that ended by Esc.
    /// </summary>
    public class UndoBookkeepingTests
    {
        /// <summary>A blank drawing with layer WALL, and a red line on it.</summary>
        private static CadDocument RedWall(out DxfLine wall)
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
            wall = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "WALL", ColorIndex = 1 };
            document.Database.ModelSpace.AppendEntity(wall);
            return document;
        }

        [Fact]
        public void AddSelectedEndedByEsc_GivesTheLayerAndColourBack_SoUndoOfTheNextCommandDoesNotBringThemIn()
        {
            CadDocument document = RedWall(out DxfLine wall);
            CadCommandSession session = Session(document);

            Run(session, "ADDSELECTED", new[] { wall.Handle }, P(0, 20), P(10, 20), Esc);
            Assert.False(session.IsRunning);
            Assert.Equal("0", document.Database.Clayer);

            Run(session, "LINE", P(0, 5), P(10, 5), Enter);
            Assert.Equal(3, document.ModelSpace.Block.OfType<DxfLine>().Count());
            Run(session, "U");

            Assert.Equal(2, document.ModelSpace.Block.OfType<DxfLine>().Count());
            Assert.Equal("0", document.Database.Clayer);
            Assert.Equal(DxfColorMethod.ByLayer, document.Database.Cecolor.ColorMethod);
        }

        /// <summary>A blank drawing with a named view V1, and a session with a View Manager that does what <paramref name="dialog"/> says.</summary>
        private static CadCommandSession ViewSession(out CadDocument document, Action<CadViewManagerRequest> dialog)
        {
            document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-VIEW", "S", "V1");
            Assert.True(document.Database.ViewTable.Has("V1"));
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "VIEW")
                {
                    dialog((CadViewManagerRequest)e.Payload);
                    e.Handled = true;
                }
            };
            return session;
        }

        [Fact]
        public void ViewEndedByEscAtDefineWindow_TakesTheDialogsDeletionBack()
        {
            CadDocument document;
            CadCommandSession session = ViewSession(out document, request =>
            {
                request.Selected = "V1";
                Assert.True(request.Delete());
                request.Pick = "NewWindow";
                request.Action = CadDialogAction.SelectObjects;
            });
            string before = document.Database.ToText();

            Run(session, "VIEW");
            Assert.Equal("Specify first corner:", session.PromptText);
            Assert.False(document.Database.ViewTable.Has("V1"));
            Run(session, Esc);

            Assert.False(session.IsRunning);
            Assert.True(document.Database.ViewTable.Has("V1"));
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void ViewClosedByOk_KeepsTheDialogsDeletion_AsOneStepOfUndo()
        {
            CadDocument document;
            CadCommandSession session = ViewSession(out document, request =>
            {
                request.Selected = "V1";
                Assert.True(request.Delete());
                request.Action = CadDialogAction.Ok;
            });

            Run(session, "VIEW");

            Assert.False(session.IsRunning);
            Assert.False(document.Database.ViewTable.Has("V1"));
            Assert.True(document.Undo());
            Assert.True(document.Database.ViewTable.Has("V1"));
        }

        [Fact]
        public void BlockEditorOfANewBlockDiscarded_UnderUndoControlNone_LeavesTheEditorAndNoBlock()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "UNDO", "C", "N", "-BEDIT", "NEWBLK");
            Assert.NotNull(document.BlockEditor);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter, "BCLOSE", "D");

            Assert.Null(document.BlockEditor);
            Assert.False(document.Database.BlockTable.Has("NEWBLK"));
            Assert.DoesNotContain(session.History, line => line.Contains("Object reference"));
        }

        [Fact]
        public void BlockEditorSaved_UnderUndoControlOne_LeavesTheNextCommandToUndo()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "UNDO", "C", "O", "-BEDIT", "NB");
            Run(
                session,
                "LINE",
                P(0, 0),
                P(10, 0),
                Enter,
                "LINE",
                P(10, 0),
                P(10, 10),
                Enter,
                "LINE",
                P(10, 10),
                P(0, 10),
                Enter
            );
            Run(session, "BCLOSE", "S");
            Assert.Null(document.BlockEditor);

            // Under One the last command is the one U takes back, as AutoCAD 2021 does for a CIRCLE (measured): here the session.
            Assert.True(document.CanUndo);
            Assert.Equal("BEDIT", document.NextUndo.Name);

            Run(session, "CIRCLE", P(50, 50), "5");

            Assert.True(document.CanUndo);
            Assert.True(document.Undo());
            Assert.Empty(document.ModelSpace.Block.OfType<DxfCircle>());
        }

        [Fact]
        public void BlockEditorDiscarded_UnderUndoControlOne_LeavesNothingToUndoBeforeTheEditor()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "UNDO", "C", "O");
            Assert.False(document.CanUndo);

            Run(session, "-BEDIT", "NB", "LINE", P(0, 0), P(5, 5), Enter);
            Run(session, "BCLOSE", "D");
            Assert.Null(document.BlockEditor);

            // The drawing before UNDO Control One was let go of: U must not reach for it.
            Assert.False(document.CanUndo);
            Assert.False(document.Undo());
            Assert.Single(document.ModelSpace.Block.OfType<DxfLine>());
        }

        /// <summary>A blank drawing with one line, shown, and its handle.</summary>
        private static CadDocument OneLine(out DxfLine line)
        {
            CadDocument document = Blank();
            line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            document.Database.ModelSpace.AppendEntity(line);
            return document;
        }

        private static bool SavedVisible(CadDocument document, string name)
        {
            string path = Path.Combine(TestRun.Folder("crs6-" + Guid.NewGuid().ToString("N")), name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            document.SaveAs(path);
            return CadDocument.Open(path).ModelSpace.Block.OfType<DxfLine>().Single().Visible;
        }

        [Fact]
        public void UnisolateTakenBackByU_HidesTheLineAgain_AndASaveStillWritesItShown()
        {
            CadDocument document = OneLine(out DxfLine line);
            CadCommandSession session = Session(document);

            Run(session, "HIDEOBJECTS", new[] { line.Handle }, Enter, "UNISOLATEOBJECTS");
            Assert.True(document.FindEntity(line.Handle).Visible);
            Run(session, "U");

            Assert.False(document.FindEntity(line.Handle).Visible);
            Assert.Contains(line.Handle, document.IsolationHidden);
            Assert.True(SavedVisible(document, "undone.dxf"));
            Assert.False(document.FindEntity(line.Handle).Visible);
        }

        [Fact]
        public void HideTakenBackByU_LeavesNothingListedAsHidden_AndRedoListsItAgain()
        {
            CadDocument document = OneLine(out DxfLine line);
            CadCommandSession session = Session(document);

            Run(session, "HIDEOBJECTS", new[] { line.Handle }, Enter);
            Assert.Contains(line.Handle, document.IsolationHidden);
            Run(session, "U");

            Assert.True(document.FindEntity(line.Handle).Visible);
            Assert.Empty(document.IsolationHidden);
            Run(session, "REDO");

            Assert.False(document.FindEntity(line.Handle).Visible);
            Assert.Contains(line.Handle, document.IsolationHidden);
        }

        /// <summary>A blank drawing with lines on layers A, B and C, and the line on C.</summary>
        private static CadDocument ThreeLayers(out DxfLine onC)
        {
            CadDocument document = Blank();

            foreach (string name in new[] { "A", "B", "C" })
            {
                document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = name });
                document.Database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = name }
                );
            }

            onC = document.ModelSpace.Block.OfType<DxfLine>().Single(l => l.Layer == "C");
            return document;
        }

        [Fact]
        public void LayUnisoTakenBackByU_KeepsWhatLayIsoSaved_SoLayUnisoWorksAgain()
        {
            CadDocument document = ThreeLayers(out DxfLine onC);
            CadCommandSession session = Session(document);

            Run(session, "LAYISO", new[] { onC.Handle }, Enter, "LAYUNISO");
            Assert.False(document.Database.LayerTable["B"].IsOff);
            Run(session, "U");
            Assert.True(document.Database.LayerTable["B"].IsOff);
            int before = session.History.Count;
            Run(session, "LAYUNISO");

            Assert.DoesNotContain("No layers to restore from LAYISO command.", session.History.Skip(before));
            Assert.Contains("Layers isolated by LAYISO command have been restored.", session.History.Skip(before));
            Assert.False(document.Database.LayerTable["A"].IsOff);
            Assert.False(document.Database.LayerTable["B"].IsOff);
        }

        [Fact]
        public void RevcloudArcLengthKeptThenEsc_IsOneStepOfUndo_AndMarksTheDrawingModified()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            double before = CadCommands.ReadDrawingRealVariable(document.Database, "REVCLOUDAPPROXARCLEN", 0.0, 0.0);
            Assert.False(document.IsModified);
            Run(session, "REVCLOUDMINARCLENGTH");
            string offered = session.PromptText;
            Run(session, Esc);

            Run(session, "REVCLOUD", "A", "25", Esc);

            Assert.False(session.IsRunning);
            Assert.Equal(
                25.0,
                CadCommands.ReadDrawingRealVariable(document.Database, "REVCLOUDAPPROXARCLEN", 0.0, 0.0),
                9
            );
            Assert.True(document.IsModified);
            Assert.True(document.CanUndo);
            Assert.True(document.Undo());
            Assert.Equal(
                before,
                CadCommands.ReadDrawingRealVariable(document.Database, "REVCLOUDAPPROXARCLEN", 0.0, 0.0),
                9
            );
            Run(session, "REVCLOUDMINARCLENGTH");
            Assert.Equal(offered, session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void SketchToleranceKeptThenEsc_IsOneStepOfUndo_AndMarksTheDrawingModified()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Assert.False(document.IsModified);

            Run(session, "SKETCH", "L", "0.3", Esc);

            Assert.False(session.IsRunning);
            Assert.Equal(0.3, CadCommands.ReadDrawingRealVariable(document.Database, "SKTOLERANCE", 0.5, 0.5), 9);
            Assert.True(document.IsModified);
            Assert.True(document.Undo());
            Assert.Equal(0.5, CadCommands.ReadDrawingRealVariable(document.Database, "SKTOLERANCE", 0.5, 0.5), 9);
        }

        [Fact]
        public void BcloseAnsweredSaveAfterATransparentZoom_ClosesTheEditorAndKeepsTheBlock()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "-BEDIT", "NB", "LINE", P(0, 0), P(10, 0), Enter, "BCLOSE", "'ZOOM", "E");
            Assert.Equal("Save changes to NB? [Save/Discard/Cancel] <Save>:", session.PromptText);
            Run(session, "S");

            Assert.False(session.IsRunning);
            Assert.Null(document.BlockEditor);
            Assert.DoesNotContain("A command is running: end it first.", session.History);
            Assert.Single(document.Database.BlockTable["NB"].OfType<DxfLine>());
        }

        [Fact]
        public void OopsAfterABlockEditorDiscarded_DoesNotBringTheBlocksErasedLineIntoModelSpace()
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "A" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0)));
            CadCommandSession session = Session(document);

            Run(session, "-BEDIT", "A", "ERASE", "All", Enter);
            Assert.DoesNotContain(document.BlockEditor.Space.Block, e => !e.IsErased);
            Run(session, "BCLOSE", "D");
            Assert.Null(document.BlockEditor);
            Run(session, "OOPS");

            Assert.Empty(document.ModelSpace.Block.OfType<DxfLine>());
            Assert.Single(document.Database.BlockTable["A"].OfType<DxfLine>());
        }

        [Fact]
        public void RedoOfUnisolate_LeavesNothingListedAsHidden_AndASaveWritesTheLineShown()
        {
            CadDocument document = OneLine(out DxfLine line);
            CadCommandSession session = Session(document);

            Run(session, "HIDEOBJECTS", new[] { line.Handle }, Enter, "UNISOLATEOBJECTS", "U");
            Assert.Contains(line.Handle, document.IsolationHidden);
            Run(session, "REDO");

            Assert.True(document.FindEntity(line.Handle).Visible);
            Assert.Empty(document.IsolationHidden);
            Assert.True(SavedVisible(document, "redone.dxf"));
        }

        [Fact]
        public void RevcloudArcLengthAndTheCloudInADrawingWithNoVariableDictionary_AreOneStepOfUndo()
        {
            const string minimalR14 =
                "  0\nSECTION\n  2\nHEADER\n  9\n$ACADVER\n  1\nAC1014\n  0\nENDSEC\n"
                + "  0\nSECTION\n  2\nENTITIES\n  0\nENDSEC\n  0\nEOF\n";
            DxfDatabase database;

            using (var stream = new MemoryStream(Encoding.ASCII.GetBytes(minimalR14)))
            {
                database = DxfDatabase.Open(stream);
            }

            CadDocument document = CadDocument.From(database, "r14.dxf");
            CadCommandSession session = Session(document);
            Run(session, "REVCLOUDMINARCLENGTH");
            string offered = session.PromptText;
            Run(session, Esc);

            Run(session, "REVCLOUD", "A", "25", "R", P(0, 0), P(100, 100));

            Assert.False(session.IsRunning);
            Assert.NotEmpty(document.ModelSpace.Block);
            Assert.True(document.CanUndo);
            Assert.True(document.Undo());
            Assert.Empty(document.ModelSpace.Block);
            UndoSteps.AssertNoEdit(document);
            Run(session, "REVCLOUDMINARCLENGTH");
            Assert.Equal(offered, session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void LayIsoTakenBackByU_LeavesNothingForLayUnisoToRestore()
        {
            CadDocument document = ThreeLayers(out DxfLine onC);
            CadCommandSession session = Session(document);

            Run(session, "LAYISO", new[] { onC.Handle }, Enter, "U");
            Assert.False(document.Database.LayerTable["B"].IsOff);
            Run(session, "LAYUNISO");
            Assert.Equal("No layers to restore from LAYISO command.", session.History.Last());
        }

        [Fact]
        public void RedoOfLayIso_GivesLayUnisoWhatItSavedAgain()
        {
            CadDocument document = ThreeLayers(out DxfLine onC);
            CadCommandSession session = Session(document);

            Run(session, "LAYISO", new[] { onC.Handle }, Enter, "U", "REDO");
            Assert.True(document.Database.LayerTable["B"].IsOff);
            Run(session, "LAYUNISO");

            Assert.Equal("Layers isolated by LAYISO command have been restored.", session.History.Last());
            Assert.False(document.Database.LayerTable["B"].IsOff);
        }

        [Fact]
        public void RefcloseAnsweredSaveAfterATransparentZoom_ClosesTheReferenceEdit()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(5, 0), Enter);
            DxfLine inside = document.ModelSpace.Block.OfType<DxfLine>().Single();
            Run(session, "-BLOCK", "BLK", P(0, 0), new[] { inside.Handle }, Enter);
            Run(session, "-INSERT", "BLK", P(0, 50), "1", "1", "0");
            Run(session, "-REFEDIT", P(2, 50), "O", "A", "N");
            Assert.NotNull(document.RefEdit);

            Run(session, "REFCLOSE", "'ZOOM", "E");
            Assert.Contains("Enter option", session.PromptText);
            Run(session, "S");

            Assert.False(session.IsRunning);
            Assert.Null(document.RefEdit);
            Assert.DoesNotContain("A command is running: end it first.", session.History);
        }

        [Fact]
        public void ArrayCloseAnsweredYesAfterATransparentZoom_ClosesTheSourceEdit()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            string line = document.ModelSpace.Block.OfType<DxfLine>().Single().Handle;
            Run(session, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "COU", "2", "2", "S", "20", "15", "X");
            string array = document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            Run(session, "ARRAYEDIT", new[] { array }, "S", P(5, 0));
            Assert.NotNull(document.RefEdit);

            Run(session, "-ARRAYCLOSE", "'ZOOM", "E");
            Assert.Equal("Save changes to array [Yes/No] <Yes>:", session.PromptText);
            Run(session, "Y");

            Assert.False(session.IsRunning);
            Assert.Null(document.RefEdit);
            Assert.DoesNotContain("A command is running: end it first.", session.History);
        }
    }
}
