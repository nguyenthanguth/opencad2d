using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A zoom or a pan through a layout's viewport is an undo step that keeps no copy of the drawing: the view is put back by
    /// the step's own record, alone or with the edits before and after it.
    /// </summary>
    public sealed class ViewportViewUndoTests
    {
        private static CadDocument Drawing(out DxfViewport viewport, out string line)
        {
            var database = new DxfDatabase("AC1027");
            var drawn = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 50, 0));
            database.ModelSpace.AppendEntity(drawn);
            CadDocument document = CadDocument.From(database, "v.dxf");
            viewport = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 150,
                Height = 100,
                ViewCenter = new GeoPoint2(50, 25),
                ViewHeight = 200,
                ViewDirection = new GeoVector3(0, 0, 1),
                On = true,
            };
            document.Spaces.First(s => !s.IsModel).Block.AppendEntity(viewport);
            line = drawn.Handle;
            return document;
        }

        private static DxfViewport Shown(CadDocument document, string handle) =>
            (DxfViewport)document.FindEntity(handle);

        private static void Move(CadDocument document, string line)
        {
            CadCommandSession session = Session(document);
            Run(session, "MOVE", new[] { line }, Enter, P(0, 0), P(0, 10));
        }

        private static double LineY(CadDocument document, string line) =>
            ((DxfLine)document.FindEntity(line)).StartPoint.Y;

        [Fact]
        public void APanThroughAViewport_KeepsNoCopyOfTheDrawing()
        {
            CadDocument document = Drawing(out DxfViewport viewport, out string line);
            string handle = viewport.Handle;
            Move(document, line);
            int kept = document.KeptStateCount;

            for (int i = 1; i <= 5; i++)
            {
                Assert.True(document.SetViewportView(handle, new GeoPoint2(50 + i, 25), 200, "PAN").Succeeded);
            }

            Assert.Equal(kept, document.KeptStateCount);
        }

        [Fact]
        public void UndoAndRedoOfAViewAmongEdits_PutBackEachInItsTurn()
        {
            CadDocument document = Drawing(out DxfViewport viewport, out string line);
            string handle = viewport.Handle;
            Move(document, line);
            Assert.True(document.SetViewportView(handle, new GeoPoint2(60, 25), 100, "ZOOM").Succeeded);
            Move(document, line);
            Assert.True(document.SetViewportView(handle, new GeoPoint2(70, 25), 50, "ZOOM").Succeeded);

            // The last view, then the edit before it: the drawing read back for the edit still has the view of the step before.
            Assert.True(document.Undo());
            Assert.Equal(60.0, Shown(document, handle).ViewCenter.X, 9);
            Assert.True(document.Undo());
            Assert.Equal(10.0, LineY(document, line), 9);
            Assert.Equal(60.0, Shown(document, handle).ViewCenter.X, 9);
            Assert.Equal(100.0, Shown(document, handle).ViewHeight, 9);
            Assert.True(document.Undo());
            Assert.Equal(50.0, Shown(document, handle).ViewCenter.X, 9);
            Assert.Equal(200.0, Shown(document, handle).ViewHeight, 9);
            Assert.True(document.Undo());
            Assert.Equal(0.0, LineY(document, line), 9);

            Assert.True(document.Redo());
            Assert.True(document.Redo());
            Assert.Equal(60.0, Shown(document, handle).ViewCenter.X, 9);
            Assert.True(document.Redo());
            Assert.Equal(20.0, LineY(document, line), 9);
            Assert.Equal(60.0, Shown(document, handle).ViewCenter.X, 9);
            Assert.True(document.Redo());
            Assert.Equal(70.0, Shown(document, handle).ViewCenter.X, 9);
            Assert.Equal(50.0, Shown(document, handle).ViewHeight, 9);
        }

        [Fact]
        public void RealTimePansInARow_AreOneStep_UndoneToTheViewBeforeThem()
        {
            CadDocument document = Drawing(out DxfViewport viewport, out string line);
            string handle = viewport.Handle;
            document.UndoCombine = true;
            Move(document, line);

            for (int i = 1; i <= 3; i++)
            {
                Assert.True(document.SetViewportView(handle, new GeoPoint2(50 + i, 25), 200, "PAN", true).Succeeded);
            }

            Assert.True(document.Undo());
            Assert.Equal(50.0, Shown(document, handle).ViewCenter.X, 9);
            Assert.Equal(10.0, LineY(document, line), 9);
            Assert.True(document.Redo());
            Assert.Equal(53.0, Shown(document, handle).ViewCenter.X, 9);
        }
    }
}
