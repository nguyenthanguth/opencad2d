using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// SETVAR run inside another command as AutoCAD 2021 runs 'SETVAR, and the Recent Input the prompts keep: points and
    /// numbers typed written in the drawing's units, and none at Select objects.
    /// </summary>
    public class TransparentSetvarTests
    {
        [Fact]
        public void SetvarTypedAtLinesNextPoint_SetsTheVariable_AndTheLineGoesOn()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            int lines = All<DxfLine>(document.ModelSpace).Count();

            Run(session, "LINE", "0,300", "'SETVAR");

            Assert.True(session.IsTransparent);
            Assert.Equal("SETVAR", session.Current.Name);
            Assert.StartsWith(">>Enter variable name or [?]", session.PromptText);

            Run(session, "LTSCALE", "2");

            Assert.Equal(2.0, document.Database.Ltscale, 9);
            Assert.False(session.IsTransparent);
            Assert.Equal("LINE", session.Current.Name);
            Assert.Equal("Resuming LINE command.", session.History.Last());
            Assert.Equal("Specify next point or [Undo]:", session.PromptText);

            Run(session, "100,300", Enter);

            Assert.Equal(lines + 1, All<DxfLine>(document.ModelSpace).Count());
        }

        [Fact]
        public void PointsTypedInDecimalUnits_AreKeptToTheDrawingsPlaces_AsTheDrawingWritesThem()
        {
            CadDocument document = Plan();
            document.Database.Luprec = 2;
            CadCommandSession session = Session(document);

            Run(session, "LINE", "0,300", "100.456,300", "@0,50");

            Assert.Equal(new[] { "100.46,350.00", "100.46,300.00", "0.00,300.00" }, session.RecentInput);
        }

        [Fact]
        public void SelectionSetsAnswered_AreNotOfferedAgainAtSelectObjects_AsAutoCad2021DoesNot()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            string[] handles = All<DxfLine>(document.ModelSpace).Select(l => l.Handle).ToArray();

            Run(session, "MOVE");
            Assert.Empty(session.RecentInput);
            Run(session, (object)new[] { handles[0] }, Enter, Esc);
            Run(session, "MOVE", (object)new[] { handles[0], handles[1] }, Esc);
            Run(session, "COPY");

            Assert.StartsWith("Select objects", session.PromptText);
            Assert.Empty(session.RecentInput);
            Assert.False(session.FeedRecentInput(0));
        }

        [Fact]
        public void TransparentPickaddBeforeLinesFirstSegment_UndoesLineAndPickaddInOneU()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Assert.Equal(2, document.PickAdd);

            // AutoCAD 2021: LINE, 'PICKADD 0, 0,0, 10,0, Enter, then one U undoes both LINE and PICKADD.
            Run(session, "LINE", "'PICKADD", "0", "0,0", "10,0", Enter);

            Assert.Equal(0, document.PickAdd);
            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Equal("LINE", document.NextUndo.Name);

            Run(session, "U");

            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Equal(2, document.PickAdd);
            Assert.False(document.CanUndo);
            Assert.Contains("LINE", session.History);
        }

        [Fact]
        public void TransparentSetvarAndLtscaleBeforeLinesFirstSegment_UndoInOneU()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", "'SETVAR", "PICKADD", "0", "'LTSCALE", "3", "0,0", "10,0", Enter);

            Assert.Equal(0, document.PickAdd);
            Assert.Equal(3.0, document.Database.Ltscale, 9);
            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Equal("LINE", document.NextUndo.Name);

            Run(session, "U");

            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Equal(2, document.PickAdd);
            Assert.Equal(1.0, document.Database.Ltscale, 9);
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void TransparentPickaddBeforeCancelledLine_UndoesInOneStepNamedLine()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", "'PICKADD", "0", Esc);

            Assert.Equal(0, document.PickAdd);
            Assert.Equal("LINE", document.NextUndo.Name);

            Run(session, "U");

            Assert.Equal(2, document.PickAdd);
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void UndoWithTransparentPickadd_UndoesLastLine_AndRedoRestoresIt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Assert.Equal(2, document.PickAdd);

            Run(session, "LINE", "0,0", "10,0", Enter);
            Run(session, "LINE", "0,10", "10,10", Enter);
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count());

            // AutoCAD 2021 (r3_undo_redo Case 1 & r3b_undo_redo_detail D2): two LINEs, UNDO, 'PICKADD, 0, 1 undoes the
            // last LINE and rolls PICKADD back. Immediate REDO (with no intervening ssget) puts the LINE back and writes
            // "LINE" / "Everything has been redone"; OpenCAD2D keeps PICKADD at 2 because UNDO cancelled the transparent
            // change rather than joining it to the undone LINE (in AutoCAD D2, REDO also restores PICKADD to 0).
            Run(session, "UNDO", "'PICKADD", "0", "1");

            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Equal(2, document.PickAdd);
            Assert.DoesNotContain("Everything has been undone", session.History);
            Assert.True(document.CanRedo);

            Run(session, "REDO");
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count());
            Assert.Equal(2, document.PickAdd);
            Assert.Contains("Everything has been redone", session.History);

            // UNDO with count 2 after transparent 'PICKADD undoes both LINEs.
            Run(session, "UNDO", "'PICKADD", "0", "2");
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Equal(2, document.PickAdd);
        }

        [Fact]
        public void SaveAsWithTransparentPickadd_SavesFileAndKeepsPickadd()
        {
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "transparent-saveas-" + Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                string file = Path.Combine(folder, "saved.dxf");
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "FILEDIA", "0");
                Run(session, "LINE", "0,0", "10,0", Enter);
                Assert.Equal(2, document.PickAdd);

                Run(session, "SAVEAS", "Dxf", "'PICKADD", "0", Enter, file);

                Assert.True(File.Exists(file));
                Assert.Equal(0, document.PickAdd);
                Assert.False(document.IsModified);
                Assert.DoesNotContain(session.History, l => l.StartsWith("*Error*", StringComparison.Ordinal));
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (IOException)
                {
                    // Left for the OS if held briefly.
                }
            }
        }

        [Fact]
        public void ReadOnlyTransparentCommand_DoesNotOpenOuterUndoGroup()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", "'DIST", "0,0", "10,0");

            Assert.True(session.IsRunning);
            Assert.Equal("LINE", session.Current.Name);
            Assert.False(document.IsInGroup);

            Run(session, Esc);
            UndoSteps.AssertNoEdit(document);
        }

        [Fact]
        public void TransparentZoomAndPanBeforeLinesFirstSegment_UndoWithLineInOneU()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var view = new CadView(800, 600);
            session.View = view;

            Run(session, "CIRCLE", "0,0", "100");
            Run(session, "ZOOM", "W", "-200,-200", "200,200");
            DisplayBox before = view.VisibleBox;

            // AutoCAD 2021: LINE, 'ZOOM W 0,0 10,10, 0,0, 10,0, Enter, U undoes both LINE and ZOOM in one step.
            Run(session, "LINE", "'ZOOM", "W", "0,0", "10,10", "0,0", "10,0", Enter);
            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.NotEqual(before.Width, view.VisibleBox.Width);
            Assert.Equal("LINE", document.NextUndo.Name);

            Run(session, "U");
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Equal(before.MinX, view.VisibleBox.MinX, 4);
            Assert.Equal(before.MaxX, view.VisibleBox.MaxX, 4);
            Assert.Equal(before.MinY, view.VisibleBox.MinY, 4);
            Assert.Equal(before.MaxY, view.VisibleBox.MaxY, 4);
            Assert.Equal("ZOOM", document.NextUndo.Name);

            // AutoCAD 2021: LINE, 'PAN 0,0 50,50, 0,0, 10,0, Enter, U undoes both LINE and PAN in one step.
            Run(session, "LINE", "'-PAN", "0,0", "50,50", "0,0", "10,0", Enter);
            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.NotEqual(before.MinX, view.VisibleBox.MinX);
            Assert.Equal("LINE", document.NextUndo.Name);

            Run(session, "U");
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Equal(before.MinX, view.VisibleBox.MinX, 4);
            Assert.Equal(before.MaxX, view.VisibleBox.MaxX, 4);
            Assert.Equal(before.MinY, view.VisibleBox.MinY, 4);
            Assert.Equal(before.MaxY, view.VisibleBox.MaxY, 4);
            Assert.Equal("ZOOM", document.NextUndo.Name);

            // Transparent 'ZOOM P (CadZoom.PreviousOfSpace -> session.RecordSpaceView) inside LINE joins LINE's single U.
            Run(session, "ZOOM", "W", "0,0", "20,20");
            DisplayBox zoomed = view.VisibleBox;
            Assert.NotEqual(before.Width, zoomed.Width);

            Run(session, "LINE", "'ZOOM", "P", "0,0", "10,0", Enter);
            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Equal(before.MinX, view.VisibleBox.MinX, 4);
            Assert.Equal(before.MaxX, view.VisibleBox.MaxX, 4);
            Assert.Equal(before.MinY, view.VisibleBox.MinY, 4);
            Assert.Equal(before.MaxY, view.VisibleBox.MaxY, 4);
            Assert.Equal("LINE", document.NextUndo.Name);

            Run(session, "U");
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Equal(zoomed.MinX, view.VisibleBox.MinX, 4);
            Assert.Equal(zoomed.MaxX, view.VisibleBox.MaxX, 4);
            Assert.Equal(zoomed.MinY, view.VisibleBox.MinY, 4);
            Assert.Equal(zoomed.MaxY, view.VisibleBox.MaxY, 4);
            Assert.Equal("ZOOM", document.NextUndo.Name);
        }
    }
}
