using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <see cref="CadCommandSession.DragSelection"/>, the drag of the objects selected: MOVE and COPY from the point pressed
    /// to the point let go at, and Paste as Block, with the rules of those commands.
    /// </summary>
    public sealed class DragSelectionTests
    {
        private static CadCommandSession TwoLines(out string a, out string b)
        {
            CadDocument document = Blank();
            var first = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var second = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0));
            document.ApplyEdit("T", null, s =>
            {
                s.Append(document.ModelSpace, first);
                s.Append(document.ModelSpace, second);
            });
            a = first.Handle;
            b = second.Handle;
            return Session(document);
        }

        private static GeoPoint3 StartOf(CadCommandSession session, string handle) =>
            Entity<DxfLine>(session.Document, handle).StartPoint;

        [Fact]
        public void AMoveTakesTheSelectionFromThePointPressedToThePointLetGo_OneUndoStep()
        {
            CadCommandSession session = TwoLines(out string a, out string b);
            session.Document.Selection.Set(new[] { a });

            Assert.True(session.DragSelection(P(1, 1), P(101, 51), CadDragAction.Move));

            Assert.False(session.IsRunning);
            Near(new GeoPoint3(100, 50, 0), StartOf(session, a));
            Near(new GeoPoint3(0, 5, 0), StartOf(session, b));
            Assert.Equal(2, All<DxfLine>(session.Document.ModelSpace).Count);
            Run(session, "U");
            Near(new GeoPoint3(0, 0, 0), StartOf(session, a));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ACopyLeavesTheOriginalAndEnds_WhateverCopyModeSays(bool single)
        {
            CadCommandSession session = TwoLines(out string a, out _);

            if (single)
            {
                Run(session, "COPY", "0,0", Esc);
                session.Document.Selection.Set(new[] { a });
                Run(session, "COPY", "mOde", "Single", Esc);
            }

            session.Document.Selection.Set(new[] { a });

            Assert.True(session.DragSelection(P(0, 0), P(0, 100), CadDragAction.Copy));

            Assert.False(session.IsRunning);
            Assert.Equal(3, All<DxfLine>(session.Document.ModelSpace).Count);
            Near(new GeoPoint3(0, 0, 0), StartOf(session, a));
            Assert.Contains(All<DxfLine>(session.Document.ModelSpace), l => l.StartPoint.Y == 100.0);
            Run(session, "U");
            Assert.Equal(2, All<DxfLine>(session.Document.ModelSpace).Count);
        }

        [Fact]
        public void PasteAsBlockKeepsTheObjects_AndPutsABlockOfThemWhereTheyWereLetGo()
        {
            CadCommandSession session = TwoLines(out string a, out string b);
            session.Document.Selection.Set(new[] { a, b });

            Assert.True(session.DragSelection(P(0, 0), P(200, 0), CadDragAction.PasteAsBlock));

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(session.Document.ModelSpace));
            Assert.StartsWith("A$C", insert.Name);
            Near(new GeoPoint3(200, 0, 0), insert.Position);
            Assert.Equal(2, All<DxfLine>(session.Document.ModelSpace).Count);
            GeoAabb3 box = CadSolids.ExtentsOf(insert);
            Near(new GeoPoint3(200, 0, 0), box.Min, 1E-6);
            Near(new GeoPoint3(210, 5, 0), box.Max, 1E-6);
            Run(session, "U");
            Assert.Empty(All<DxfBlockReference>(session.Document.ModelSpace));
        }

        [Fact]
        public void ObjectsOnLockedLayersStay_AndThoseAloneAreNoDragAtAll()
        {
            CadCommandSession session = TwoLines(out string a, out string b);
            var locked = new DxfLayerTableRecord { Name = "L", ColorIndex = 1 };
            locked.IsLocked = true;
            session.Document.Database.LayerTable.Add(locked);
            Entity<DxfLine>(session.Document, b).Layer = "L";

            session.Document.Selection.Set(new[] { a, b });
            Assert.Equal(new[] { a }, session.DraggedObjects());
            Assert.True(session.DragSelection(P(0, 0), P(100, 0), CadDragAction.Move));
            Near(new GeoPoint3(100, 0, 0), StartOf(session, a));
            Near(new GeoPoint3(0, 5, 0), StartOf(session, b));

            session.Document.Selection.Set(new[] { b });
            Assert.False(session.DragSelection(P(0, 0), P(100, 0), CadDragAction.Move));
            Near(new GeoPoint3(0, 5, 0), StartOf(session, b));
        }

        [Fact]
        public void NothingIsDragged_WithPickFirstOff_WithACommandRunning_OrWithNothingSelected()
        {
            CadCommandSession session = TwoLines(out string a, out _);
            Assert.False(session.DragSelection(P(0, 0), P(100, 0), CadDragAction.Move));

            session.Document.Selection.Set(new[] { a });
            session.Document.PickFirst = 0;
            Assert.False(session.DragSelection(P(0, 0), P(100, 0), CadDragAction.Move));

            session.Document.PickFirst = 1;
            session.Start("LINE");
            Assert.False(session.DragSelection(P(0, 0), P(100, 0), CadDragAction.Move));
            Near(new GeoPoint3(0, 0, 0), StartOf(session, a));
        }

        [Fact]
        public void TheCommandEnterRepeatsStaysWhatItWas_AndNoObjectSnapMovesThePoints()
        {
            CadCommandSession session = TwoLines(out string a, out _);
            Run(session, "REGEN");
            session.Document.Selection.Set(new[] { a });

            session.DragSelection(P(0.001, 0.001), P(10.001, 0.001), CadDragAction.Move);

            Assert.Equal("REGEN", session.LastCommandName);
            Near(new GeoPoint3(10, 0, 0), StartOf(session, a));
        }

        [Fact]
        public void ATiedDimensionFollowsTheDraggedLine_AsItFollowsMove()
        {
            CadDocument document = TiedDimension(out string[] handles);
            CadCommandSession session = Session(document);
            document.Selection.Set(new[] { handles[0] });

            Assert.True(session.DragSelection(P(0, 0), P(0, 200), CadDragAction.Move));

            Near(new GeoPoint3(0, 200, 0), Entity<DxfRotatedDimension>(document, handles[1]).XLine1Point, 1E-6);
        }

        [Fact]
        public void InTheBlockEditorTheObjectsOfTheBlockAreDragged()
        {
            CadCommandSession session = TwoLines(out string a, out _);
            Run(session, "-BLOCK", "NOTE", P(0, 0), new[] { a }, Enter);
            Run(session, "-BEDIT", "NOTE");
            DxfLine inside = All<DxfLine>(session.Document.BlockEditor.Space).Single();
            session.Document.Selection.Set(new[] { inside.Handle });

            Assert.True(session.DragSelection(P(0, 0), P(0, 30), CadDragAction.Move));

            Near(new GeoPoint3(0, 30, 0), inside.StartPoint);
        }

        [Fact]
        public void ARefEditedReferenceDragsItsWorkingSetAlone()
        {
            CadCommandSession session = TwoLines(out string a, out string b);
            Run(session, "-BLOCK", "NOTE", P(0, 0), new[] { a }, Enter);
            Run(session, "-INSERT", "NOTE", P(100, 0), "1", "1", "0");
            Run(session, "-REFEDIT", P(105, 0), "O", "A", "N");
            string working = All<DxfLine>(session.Document.ModelSpace).Single(l => l.Handle != b).Handle;
            session.Document.Selection.Set(new[] { working, b });

            Assert.True(session.DragSelection(P(0, 0), P(0, 30), CadDragAction.Move));

            Near(new GeoPoint3(100, 30, 0), StartOf(session, working));
            Near(new GeoPoint3(0, 5, 0), StartOf(session, b));
        }
    }
}
