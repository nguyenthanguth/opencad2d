using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A block with a constraint parameter whose value leaves an arc free to change its radius: AutoCAD 2021 draws another arc
    /// there than GeometryHelper would, so the library refuses the value. The program says so and leaves the drawing as it is.
    /// </summary>
    public class FreeArcOfAConstrainedBlockTests
    {
        /// <summary>An INSERT of A, a slot 100 x 50 with a half circle on its right and W from its corner to the centre, which touches no side.</summary>
        private static CadDocument Slot(out string insert)
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "A" };
            db.BlockTable.Add(block);
            var outline = new DxfPolyline { Closed = true };
            outline.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            outline.AddVertexAt(1, new GeoPoint2(100, 0), 1, 0, 0);
            outline.AddVertexAt(2, new GeoPoint2(100, 50), 0, 0, 0);
            outline.AddVertexAt(3, new GeoPoint2(0, 50), 0, 0, 0);
            block.AppendEntity(outline);

            foreach (int side in new[] { 0, 2, 3 })
            {
                block.AddGeometricConstraint(
                    side == 3 ? DxfGeometricConstraintType.Vertical : DxfGeometricConstraintType.Horizontal,
                    DxfConstraintReference.Segment(outline, side)
                );
            }

            block.AddHorizontalConstraintParameter(
                "W",
                string.Empty,
                DxfConstraintReference.Vertex(outline, 0),
                DxfConstraintReference.CentreOf(outline, 1),
                -20
            );
            db = DxfDatabase.Parse(db.ToText());
            var placed = new DxfBlockReference(new GeoPoint3(0, 0, 0), db.BlockTable["A"]);
            db.ModelSpace.AppendEntity(placed);
            insert = placed.Handle;
            return CadDocument.From(db, "slot.dxf");
        }

        private const string Told = "the arc from (100, 0) to (100, 50)";

        [Fact]
        public void AValueSetInProperties_IsRefusedInWords_AndChangesNothing()
        {
            CadDocument document = Slot(out string insert);
            string before = document.Database.ToText();

            CadEditResult result = CadDynamicBlocks.SetProperty(document, new[] { insert }, "W", "150");

            Assert.False(result.Succeeded);
            Assert.Contains(Told, result.Message);
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void AGripDragged_SaysSoOnTheCommandLine_AndChangesNothing()
        {
            CadDocument document = Slot(out string insert);
            CadGrip grip = CadGrips.Of(document.FindEntity(insert)).Last(g => g.Kind == CadGripKind.CustomLinear);
            string before = document.Database.ToText();
            CadCommandSession session = Session(document);
            document.Selection.Set(new[] { insert });

            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(insert, grip.Index) }));
            session.Feed(new GeoPoint2(grip.Point.X + 50, grip.Point.Y));

            Assert.Contains(session.History, line => line.Contains(Told));
            Assert.Equal(before, document.Database.ToText());
            Assert.Null(document.NextUndo);
        }

        /// <summary>Adds an INSERT of B, a rectangle 100 x 50 with W along its bottom, whose handle sorts before the slot's.</summary>
        private static CadDocument SlotAndRectangle(out string rectangle, out string slot)
        {
            CadDocument made = Slot(out slot);
            DxfDatabase db = made.Database;
            var block = new DxfBlockTableRecord { Name = "B" };
            db.BlockTable.Add(block);
            var outline = new DxfPolyline { Closed = true };
            outline.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            outline.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            outline.AddVertexAt(2, new GeoPoint2(100, 50), 0, 0, 0);
            outline.AddVertexAt(3, new GeoPoint2(0, 50), 0, 0, 0);
            block.AppendEntity(outline);

            foreach (int side in new[] { 0, 1, 2, 3 })
            {
                block.AddGeometricConstraint(
                    side % 2 == 1 ? DxfGeometricConstraintType.Vertical : DxfGeometricConstraintType.Horizontal,
                    DxfConstraintReference.Segment(outline, side)
                );
            }

            block.AddHorizontalConstraintParameter(
                "W",
                string.Empty,
                DxfConstraintReference.Vertex(outline, 0),
                DxfConstraintReference.Vertex(outline, 1),
                -20
            );
            db = DxfDatabase.Parse(db.ToText());
            var placed = new DxfBlockReference(new GeoPoint3(0, 200, 0), db.BlockTable["B"]);
            db.ModelSpace.AppendEntity(placed);
            rectangle = placed.Handle;
            return CadDocument.From(db, "slot.dxf");
        }

        [Fact]
        public void OfTwoInsertsInProperties_OneRefused_NeitherIsChanged()
        {
            CadDocument document = SlotAndRectangle(out string rectangle, out string slot);
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { rectangle }, "W", "150").Succeeded);
            Assert.True(document.Undo());
            string before = document.Database.ToText();

            foreach (string[] handles in new[] { new[] { rectangle, slot }, new[] { slot, rectangle } })
            {
                CadEditResult result = CadDynamicBlocks.SetProperty(document, handles, "W", "150");

                Assert.False(result.Succeeded);
                Assert.Contains(Told, result.Message);
                Assert.Equal(before, document.Database.ToText());
                Assert.False(document.Undo());
            }
        }

        [Fact]
        public void AValueSetByAnEditOfTheMcpServer_IsRefusedInWords_AndChangesNothing()
        {
            CadDocument document = Slot(out string insert);
            string before = document.Database.ToText();

            Exception refused = Assert.ThrowsAny<Exception>(() =>
                CadMake.Run(
                    document,
                    "set_dynamic_property",
                    new CadMakeArgs().Set("handles", new[] { insert }).Set("name", "W").Set("value", "150")
                )
            );

            Assert.Contains(Told, refused.Message);
            Assert.Equal(before, document.Database.ToText());
            Assert.False(document.Undo());
        }

        [Fact]
        public void AValuePutByLisp_IsAnErrorOfTheRoutine_AndChangesNothing()
        {
            CadDocument document = Slot(out string insert);
            string before = document.Database.ToText();
            CadCommandSession session = Session(document);
            Run(session, "(vl-load-com)");

            Run(
                session,
                "(vla-put-value (car (vlax-safearray->list (vlax-variant-value (vla-getdynamicblockproperties "
                    + "(vlax-ename->vla-object (handent \""
                    + insert
                    + "\")))))) 150.0)"
            );

            Assert.Contains(session.History, line => line.Contains("error"));
            Assert.Equal(before, document.Database.ToText());
            WaitingRoutines.EndAll();
        }
    }
}
