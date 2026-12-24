using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What GeometryHelper's df4 dynamic blocks ask of the app, measured against AutoCAD 2021 on its Door - Metric sample: a
    /// flip that moves the INSERT, and an associative hatch made of an INSERT, which AutoCAD works out again from what the
    /// block reference holds after a property is set.
    /// </summary>
    public sealed class DynamicBlockDf4AppTests
    {
        private static DxfHatch HatchOf(CadDocument document, string handle)
        {
            Run(Session(document), "-HATCH", "P", "U", "0", "1", "N", "S", new[] { handle }, Enter, Enter);
            return Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>(), h => !h.IsErased);
        }

        private static DxfBlockReference Insert(CadDocument document, string handle) =>
            (DxfBlockReference)document.FindEntity(handle);

        private static void Set(CadDocument document, string handle, string name, string value)
        {
            CadEditResult result = CadDynamicBlocks.SetProperty(document, new[] { handle }, name, value);
            Assert.True(result.Succeeded, result.Message);
        }

        private static void AssertSpan(DxfHatch hatch, double left, double right)
        {
            GeoAabb3 box = hatch.GeometricExtents;
            Assert.Equal(left, box.Min.X, 3);
            Assert.Equal(right, box.Max.X, 3);
        }

        [Fact]
        public void TheFlipDoorOfTheTests_MovesItsInsertAndLeavesItsAttribute()
        {
            CadDocument document = CadDocument.From(FlipDoorDrawing.Door(out string insert), "f.dxf");

            Set(document, insert, "Hinge", "1");

            Assert.Equal(750.0, Insert(document, insert).Position.X, 6);
            GeoPoint3 tag = Insert(document, insert)
                .AttributeCollection.Cast<DxfAttributeReference>()
                .Single()
                .Position;
            Assert.Equal(30.0, tag.X, 6);
        }

        [Fact]
        public void AHatchOfAnInsert_FollowsAFlipThatMovesTheInsertInPlace()
        {
            CadDocument document = CadDocument.From(FlipDoorDrawing.Door(out string insert), "f.dxf");
            DxfHatch hatch = HatchOf(document, insert);
            AssertSpan(hatch, 0, 620);

            Set(document, insert, "Hinge", "1");

            Assert.True(hatch.Associative);
            AssertSpan(hatch, 130, 750);
            Assert.True(document.Undo());
            AssertSpan(Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>()), 0, 620);
            Assert.Equal(0.0, Insert(document, insert).Position.X, 6);
        }

        [Fact]
        public void AHatchOfAnInsert_FollowsAStretchOfItsDynamicBlock()
        {
            CadDocument document = CadDocument.From(DynamicBlockDrawings.Door(out string insert), "d.dxf");
            DxfHatch hatch = HatchOf(document, insert);
            AssertSpan(hatch, 0, 900);

            Set(document, insert, "Width", "1200");

            Assert.True(hatch.Associative);
            AssertSpan(hatch, 0, 1200);
        }

        [Fact]
        public void AHatchOfAFlippedInsert_StillMovesWithTheInsertMovedInProperties()
        {
            CadDocument document = CadDocument.From(FlipDoorDrawing.Door(out string insert), "f.dxf");
            DxfHatch hatch = HatchOf(document, insert);

            Run(Session(document), "MOVE", new[] { insert }, Enter, P(0, 0), P(100, 0));

            AssertSpan(hatch, 100, 720);
        }

        [Fact]
        public void AHatchPickedInsideTheLeafOfAFlippedDoor_GoesWithTheLeafAsAutoCadsDid()
        {
            // AutoCAD 2021: the loop picked at (310, 155) went to the mirrored leaf, x 130 to 750, the seed left outside it.
            CadDocument document = CadDocument.From(FlipDoorDrawing.Door(out string insert), "f.dxf");
            Run(Session(document), "-HATCH", "P", "U", "0", "1", "N", P(310, 155), Enter);
            DxfHatch hatch = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>(), h => !h.IsErased);
            AssertSpan(hatch, 0, 620);
            Set(document, insert, "Hinge", "1");

            Assert.True(hatch.Associative);
            AssertSpan(hatch, 130, 750);
        }

        [Fact]
        public void ADimensionOnTheInsertionPoint_GoesWithTheInsertAFlipMoves_AndUndoPutsInsertAndAttributeBack()
        {
            // AutoCAD 2021: the first point of a linear dimension snapped to the INSertion of the Door went from 5 000 to 5 750.
            CadDocument document = CadDocument.From(FlipDoorDrawing.Door(out string insert), "f.dxf");
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR");
            var snaps = new ObjectSnap(GeometryHelper.Tolerance.Default) { Modes = CadSnapModes.Insertion };
            CadSnapResult snapped = snaps.Snap(document.GetPickIndex(document.ModelSpace), P(300, 175), 3.0);
            Assert.Equal(CadSnapKind.Insertion, snapped.Kind);
            Assert.True(session.Feed(snapped, false));
            Run(session, P(2000, 0), P(1000, 800));
            DxfRotatedDimension dimension = Assert.Single(document.ModelSpace.Block.OfType<DxfRotatedDimension>());
            Assert.Equal(0.0, dimension.XLine1Point.X, 6);

            Set(document, insert, "Hinge", "1");

            Assert.Equal(750.0, dimension.XLine1Point.X, 6);
            Assert.True(document.Undo());
            DxfBlockReference back = Insert(document, insert);
            Assert.Equal(0.0, back.Position.X, 6);
            Assert.Equal(30.0, back.AttributeCollection.Cast<DxfAttributeReference>().Single().Position.X, 6);
            Assert.True(document.Redo());
            Assert.Equal(750.0, Insert(document, insert).Position.X, 6);
            Assert.Equal(
                30.0,
                Insert(document, insert).AttributeCollection.Cast<DxfAttributeReference>().Single().Position.X,
                6
            );
        }
    }
}
