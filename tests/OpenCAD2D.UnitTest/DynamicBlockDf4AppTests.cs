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

        /// <summary>The closed loops of the hatch, those of the door's leaf, span the X given; the jambs are open loops.</summary>
        private static void AssertLeaf(DxfHatch hatch, double from, double to)
        {
            double[] xs = CadHatchBoundaries
                .Shapes(hatch)
                .Where(shape => shape != null && (shape.Type & DxfHatchLoopTypes.NotClosed) == 0)
                .SelectMany(shape => shape.Points.Select(v => v.X))
                .ToArray();
            Assert.Equal(from, xs.Min(), 6);
            Assert.Equal(to, xs.Max(), 6);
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
            AssertSpan(hatch, 0, 750);
            AssertLeaf(hatch, 0, 620);

            Set(document, insert, "Hinge", "1");

            Assert.True(hatch.Associative);
            AssertSpan(hatch, 0, 750);
            AssertLeaf(hatch, 130, 750);
            Assert.True(document.Undo());
            AssertSpan(Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>()), 0, 750);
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

            Set(document, insert, "Hinge", "1");

            Assert.True(CadPropertyEditor.Set(document, new[] { insert }, "Position X", "850").Succeeded);
            AssertSpan(hatch, 100, 850);
            Run(Session(document), "MOVE", new[] { insert }, Enter, P(0, 0), P(100, 0));

            AssertSpan(hatch, 200, 950);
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

        private static DxfPolyline Box(double left, double bottom, double right, double top)
        {
            var box = new DxfPolyline { Closed = true };
            box.AddVertexAt(0, new GeoPoint2(left, bottom), 0, 0, 0);
            box.AddVertexAt(1, new GeoPoint2(right, bottom), 0, 0, 0);
            box.AddVertexAt(2, new GeoPoint2(right, top), 0, 0, 0);
            box.AddVertexAt(3, new GeoPoint2(left, top), 0, 0, 0);
            return box;
        }

        /// <summary>
        /// ROOMS at the origin, a room x 0 to 100 and one x 200 to 250, both 60 high, whose Width stretches the second; and
        /// STATES at (0, 1000), whose Shown is Two (x 0 to 40 and 60 to 100), One (0 to 100) or Open (a line).
        /// </summary>
        private static CadDocument Rooms(out string rooms, out string states)
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "ROOMS", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            DxfPolyline second = Box(200, 0, 250, 60);
            block.AppendEntity(Box(0, 0, 100, 60));
            block.AppendEntity(second);
            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width",
                null,
                new GeoPoint3(200, 0, 0),
                new GeoPoint3(250, 0, 0),
                -10,
                null
            );
            block.AddStretchAction(width, new GeoPoint2(240, -10), new GeoPoint2(260, 70), new DxfEntity[] { second });

            var shown = new DxfBlockTableRecord { Name = "STATES", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(shown);
            DxfEntity[] two = { Box(0, 0, 40, 60), Box(60, 0, 100, 60) };
            DxfEntity[] one = { Box(0, 0, 100, 60) };
            DxfEntity[] open = { new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 60, 0)) };

            foreach (DxfEntity entity in two.Concat(one).Concat(open))
            {
                shown.AppendEntity(entity);
            }

            shown.AddVisibilityParameter(
                "Shown",
                string.Empty,
                new GeoPoint3(0, -20, 0),
                new[]
                {
                    new DxfBlockVisibilityState("Two", two),
                    new DxfBlockVisibilityState("One", one),
                    new DxfBlockVisibilityState("Open", open),
                }
            );
            var first = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            var last = new DxfBlockReference(new GeoPoint3(0, 1000, 0), shown);
            database.ModelSpace.AppendEntity(first);
            database.ModelSpace.AppendEntity(last);
            rooms = first.Handle;
            states = last.Handle;
            return CadDocument.From(database, "rooms.dxf");
        }

        private static DxfHatch Hatch(CadDocument document, params object[] boundary)
        {
            Run(
                Session(document),
                new object[] { "-HATCH", "P", "SOLID" }
                    .Concat(boundary)
                    .ToArray()
            );
            return Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>(), h => !h.IsErased);
        }

        /// <summary>The loops as "flag left to right", in the order of their left sides; one of a line alone as "flag line".</summary>
        private static string Loops(DxfHatch hatch) =>
            string.Join(
                "; ",
                Enumerable
                    .Range(0, hatch.NumberOfLoops)
                    .Select(i => (Flag: (int)hatch.LoopTypeAt(i), Shape: CadGrips.BoundaryOf(hatch.GetLoopAt(i), 0)))
                    .OrderBy(l => l.Shape?.Points.Min(p => p.X) ?? double.MaxValue)
                    .ThenBy(l => l.Shape?.Points.Max(p => p.X) ?? double.MaxValue)
                    .ThenBy(l => l.Flag)
                    .Select(l =>
                        l.Shape == null
                            ? FormattableString.Invariant($"{l.Flag} line")
                            : FormattableString.Invariant(
                                $"{l.Flag} {l.Shape.Points.Min(p => p.X):0.###} to {l.Shape.Points.Max(p => p.X):0.###}"
                            )
                    )
            );

        [Theory]
        [InlineData(50, "7 0 to 100")]
        [InlineData(225, "7 200 to 450")]
        public void AHatchPickedInARoom_StaysInItWhenTheOtherRoomBecomesTheLarger(double x, string loops)
        {
            // AutoCAD 2021 keeps each in its room: x 0 to 100, and 200 to 450.
            CadDocument document = Rooms(out string rooms, out _);
            DxfHatch hatch = Hatch(document, P(x, 30), Enter);

            Set(document, rooms, "Width", "250");

            Assert.True(hatch.Associative);
            Assert.Equal(loops, Loops(hatch));
        }

        [Fact]
        public void AHatchPickedInARoomThatIsGone_TakesTheRoomNearestItsPoint()
        {
            // AutoCAD 2021: the point (55, 25) lies in neither of the two rooms and is nearer the second.
            CadDocument document = Rooms(out _, out string states);
            Set(document, states, "Shown", "One");
            DxfHatch hatch = Hatch(document, P(55, 1025), Enter);

            Set(document, states, "Shown", "Two");

            Assert.True(hatch.Associative);
            Assert.Equal("7 60 to 100", Loops(hatch));
            Set(document, states, "Shown", "One");
            Assert.Equal("7 0 to 100", Loops(hatch));
        }

        [Fact]
        public void TwoRoomsPicked_AreOneLoopWhereTheyBecomeOneRoom()
        {
            // The same loop twice would leave the room bare; AutoCAD 2021 keeps one.
            CadDocument document = Rooms(out _, out string states);
            DxfHatch hatch = Hatch(document, P(20, 1030), P(80, 1030), Enter);
            Assert.Equal("7 0 to 40; 7 60 to 100", Loops(hatch));

            Set(document, states, "Shown", "One");

            Assert.True(hatch.Associative);
            Assert.Equal("7 0 to 100", Loops(hatch));
        }

        [Fact]
        public void AnIslandOfABlock_KeepsItsFlag_AndComesBackAfterAStateThatClosesNothing()
        {
            // AutoCAD 2021: islands 16; the open state leaves its line as a loop 48 and the hatch associative.
            CadDocument document = Rooms(out _, out string states);
            DxfPolyline round = Box(-100, 900, 300, 1200);
            document.ModelSpace.Block.AppendEntity(round);
            DxfHatch hatch = Hatch(document, "S", new[] { round.Handle, states }, Enter, Enter);
            Assert.Equal("1 -100 to 300; 16 0 to 40; 16 60 to 100", Loops(hatch));

            Set(document, states, "Shown", "One");
            Assert.Equal("1 -100 to 300; 16 0 to 100", Loops(hatch));
            Set(document, states, "Shown", "Open");
            Assert.True(hatch.Associative);
            Assert.Equal("1 -100 to 300; 48 line", Loops(hatch));
            Set(document, states, "Shown", "Two");

            Assert.True(hatch.Associative);
            Assert.Equal("1 -100 to 300; 16 0 to 40; 16 60 to 100", Loops(hatch));
        }

        [Fact]
        public void AHatchOfABlockAlone_IsNoMoreAssociativeWhereTheBlockClosesNothing()
        {
            CadDocument document = Rooms(out _, out string states);
            DxfHatch hatch = Hatch(document, "S", new[] { states }, Enter, Enter);

            Set(document, states, "Shown", "Open");

            Assert.False(hatch.Associative);
            Assert.Equal("1 0 to 40; 1 60 to 100", Loops(hatch));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AHatchOfABlockOnAFrozenLayer_StaysAsItIs_Associative(bool picked)
        {
            // AutoCAD 2021 left loop and association alone, of a hatch selected and of one picked.
            CadDocument document = Rooms(out string rooms, out _);
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "ICE" });
            Insert(document, rooms).Layer = "ICE";
            DxfHatch hatch = picked
                ? Hatch(document, P(225, 30), Enter)
                : Hatch(document, "S", new[] { rooms }, Enter, Enter);
            string before = Loops(hatch);
            document.Database.LayerTable["ICE"].IsFrozen = true;

            Set(document, rooms, "Width", "250");

            Assert.True(hatch.Associative);
            Assert.Equal(before, Loops(hatch));
        }

        /// <summary>A hatch of ROOMS as AutoCAD 2021 writes it: the INSERT the source of the first loop alone.</summary>
        private static DxfHatch HatchAsAutoCadWritesIt(CadDocument document, string insert)
        {
            DxfHatch hatch = Hatch(document, "S", new[] { insert }, Enter, Enter);
            hatch.SetAssociatedObjects(
                new[] { new DxfEntity[] { Insert(document, insert) }, Array.Empty<DxfEntity>() }
            );
            Assert.Equal("1 0 to 100; 1 200 to 250", Loops(hatch));
            return hatch;
        }

        [Fact]
        public void AHatchAutoCadMadeOfABlockOfTwoRooms_IsReadAnewWhole()
        {
            CadDocument document = Rooms(out string rooms, out _);
            DxfHatch hatch = HatchAsAutoCadWritesIt(document, rooms);

            Set(document, rooms, "Width", "250");

            Assert.True(hatch.Associative);
            Assert.Equal("1 0 to 100; 1 200 to 450", Loops(hatch));
        }

        [Fact]
        public void AHatchAutoCadMadeOfABlockOfTwoRooms_MovesWhole()
        {
            CadDocument document = Rooms(out string rooms, out _);
            DxfHatch hatch = HatchAsAutoCadWritesIt(document, rooms);

            Run(Session(document), "MOVE", new[] { rooms }, Enter, P(0, 0), P(1000, 0));

            Assert.True(hatch.Associative);
            Assert.Equal("1 1000 to 1100; 1 1200 to 1250", Loops(hatch));
        }
    }
}
