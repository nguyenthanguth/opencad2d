using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The <c>make_dynamic</c> edit of <see cref="CadMake"/>: a plain block made dynamic from a spec of parameters and actions (DOOR,
    /// SIGN, NEEDLE and PANEL of <see cref="PlainBlockDrawings"/>), the INSERTs of it set afterwards as the Properties palette sets
    /// them, one undo step, a refusal that changes nothing and leaves no Block Editor open, and a block that keeps its parameters
    /// through a DXF and a DWG saved and opened again.
    /// </summary>
    public sealed class MakeDynamicTests : IDisposable
    {
        private static readonly Tolerance Tol = new Tolerance(1E-6, 1E-6);
        private readonly ScratchFolders _folders = new ScratchFolders();

        public void Dispose() => _folders.Dispose();

        private static IReadOnlyList<string> Make(
            CadDocument document,
            string block,
            string spec,
            bool replace = false
        ) =>
            CadMake.Run(
                document,
                "make_dynamic",
                new CadMakeArgs().Set("block", block).Set("spec", PlainBlockDrawings.Json(spec)).Set("replace", replace)
            );

        private static void Set(CadDocument document, string handle, string name, string value) =>
            CadMake.Run(
                document,
                "set_dynamic_property",
                new CadMakeArgs().Set("handles", new[] { handle }).Set("name", name).Set("value", value)
            );

        private static DxfBlockReference Insert(CadDocument document, string handle) =>
            (DxfBlockReference)document.FindEntity(handle);

        private static object ValueOf(CadDocument document, string handle, string name) =>
            Insert(document, handle).DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == name).Value;

        private static bool HasLine(DxfBlockReference insert, double x1, double y1, double x2, double y2) =>
            insert
                .BlockTableRecord.OfType<DxfLine>()
                .Any(l =>
                    !l.IsErased
                    && l.Visible
                    && l.StartPoint.IsEqualTo(new GeoPoint3(x1, y1, 0), Tol)
                    && l.EndPoint.IsEqualTo(new GeoPoint3(x2, y2, 0), Tol)
                );

        /// <summary>The parameters and actions of a block in one text, so that two readings are compared in a line.</summary>
        private static string Summary(CadDocument document, string block)
        {
            CadDynamicBlockInfo info = CadDynamicBlocks.Describe(document, block);

            if (info == null)
            {
                return "none";
            }

            return string.Join(
                    "; ",
                    info.Parameters.Select(p =>
                        p.Kind
                        + " "
                        + string.Join(",", p.Labels)
                        + " ["
                        + string.Join(
                            ",",
                            p.ValueSets.Select(v =>
                                v == null ? "-" : v.Values.Count + "/" + v.Minimum + "/" + v.Maximum + "/" + v.Increment
                            )
                        )
                        + "] "
                        + string.Join(",", p.VisibilityStates.Select(s => s.Name + s.Entities.Count))
                        + " "
                        + string.Join(",", p.LookupRows.Select(r => r.Label + "=" + string.Join(" ", r.Cells)))
                    )
                )
                + " | "
                + string.Join("; ", info.Actions.Select(a => a.Kind + " " + a.Parameter + " " + a.Entities));
        }

        private static void AssertNothingChanged(CadDocument document, string block)
        {
            Assert.Null(document.BlockEditor);
            Assert.False(document.CanUndo);
            Assert.False(document.Database.BlockTable[block].IsDynamicBlock);
            Assert.Null(CadDynamicBlocks.Describe(document, block));
        }

        [Fact]
        public void ADoorMadeFromAPlainBlock_StretchesAndTakesItsValueSet_AsOneUndoStep()
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Door(out string handle), "door.dxf");
            Assert.False(CadDynamicBlocks.IsDynamic(Insert(document, handle)));

            IReadOnlyList<string> labels = Make(document, "DOOR", PlainBlockDrawings.DoorSpec);

            Assert.Equal(new[] { "Width" }, labels);
            Assert.Null(document.BlockEditor);
            Assert.True(CadDynamicBlocks.IsDynamic(Insert(document, handle)));
            Assert.Equal(900.0, (double)ValueOf(document, handle, "Width"), 9);
            CadDynamicBlockInfo info = CadDynamicBlocks.Describe(document, "DOOR");
            CadDynamicParameterInfo width = Assert.Single(info.Parameters);
            Assert.Equal("Linear parameter", width.Kind);
            Assert.True(width.BasePoint.Value.IsEqualTo(new GeoPoint3(0, 0, 0), Tol));
            Assert.True(width.EndPoint.Value.IsEqualTo(new GeoPoint3(900, 0, 0), Tol));
            DxfBlockParameterValueSet set = Assert.Single(width.ValueSets);
            Assert.Equal(600.0, set.Minimum, 9);
            Assert.Equal(1200.0, set.Maximum, 9);
            Assert.Equal(100.0, set.Increment, 9);
            CadDynamicActionInfo stretch = Assert.Single(info.Actions);
            Assert.Equal("Stretch action", stretch.Kind);
            Assert.Equal(3, stretch.Entities);

            Set(document, handle, "Width", "1130");

            Assert.Equal(1100.0, (double)ValueOf(document, handle, "Width"), 9);
            DxfBlockReference insert = Insert(document, handle);
            Assert.Equal("DOOR", insert.DynamicBlockTableRecord.Name);
            Assert.True(HasLine(insert, 1100, 0, 1100, 50));
            Assert.True(HasLine(insert, 0, 0, 1100, 0));
            Assert.True(HasLine(insert, 0, 50, 1100, 50));
            Assert.True(HasLine(insert, 0, 50, 0, 0));

            Assert.True(document.Undo());
            Assert.True(document.Undo());
            AssertNothingChanged(document, "DOOR");
            Assert.False(CadDynamicBlocks.IsDynamic(Insert(document, handle)));
        }

        [Fact]
        public void TheInsertsOfTheBlockPlacedBeforeAndAfter_AreAllDynamic()
        {
            DxfDatabase database = PlainBlockDrawings.Door(out string first);
            DxfBlockReference second = new DxfBlockReference(new GeoPoint3(2000, 0, 0), database.BlockTable["DOOR"])
            {
                ScaleFactors = new GeoVector3(2, 2, 2),
            };
            database.ModelSpace.AppendEntity(second);
            CadDocument document = CadDocument.From(database, "door.dxf");

            Make(document, "DOOR", PlainBlockDrawings.DoorSpec);
            DxfBlockReference after = new DxfBlockReference(
                new GeoPoint3(4000, 0, 0),
                document.Database.BlockTable["DOOR"]
            );
            document.Database.ModelSpace.AppendEntity(after);

            Assert.True(CadDynamicBlocks.IsDynamic(Insert(document, first)));
            Assert.True(CadDynamicBlocks.IsDynamic(Insert(document, second.Handle)));
            Assert.True(CadDynamicBlocks.IsDynamic(after));
            Set(document, second.Handle, "Width", "1600");
            Assert.Equal(1600.0, (double)ValueOf(document, second.Handle, "Width"), 9);
            Assert.Equal(900.0, (double)ValueOf(document, first, "Width"), 9);
        }

        [Fact]
        public void ASignMadeFromAPlainBlock_ShowsTheStateSetAndHidesTheOther()
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Sign(out string handle), "sign.dxf");

            IReadOnlyList<string> labels = Make(document, "SIGN", PlainBlockDrawings.SignSpec);

            Assert.Equal(new[] { "Visibility1" }, labels);
            Assert.Equal("Cross", ValueOf(document, handle, "Visibility1"));
            CadDynamicParameterInfo visibility = Assert.Single(CadDynamicBlocks.Describe(document, "SIGN").Parameters);
            Assert.Equal(new[] { "Cross", "Tick" }, visibility.VisibilityStates.Select(s => s.Name));
            Assert.Equal(new[] { 1, 1 }, visibility.VisibilityStates.Select(s => s.Entities.Count));

            Set(document, handle, "Visibility1", "Tick");

            Assert.Equal("Tick", ValueOf(document, handle, "Visibility1"));
            DxfBlockReference insert = Insert(document, handle);
            Assert.True(HasLine(insert, 0, 0, 40, 0));
            Assert.True(HasLine(insert, 10, 20, 20, 10));
            Assert.False(HasLine(insert, 0, 0, 40, 40));
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            AssertNothingChanged(document, "SIGN");
        }

        [Fact]
        public void ANeedleMadeFromAPlainBlock_TurnsItsLineAboutTheBasePoint()
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Needle(out string handle), "needle.dxf");

            Assert.Equal(new[] { "Angle1" }, Make(document, "NEEDLE", PlainBlockDrawings.NeedleSpec));

            Set(document, handle, "Angle1", "90");

            Assert.Equal(Math.PI / 2, (double)ValueOf(document, handle, "Angle1"), 9);
            Assert.True(HasLine(Insert(document, handle), 50, 25, 50, 55));
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            AssertNothingChanged(document, "NEEDLE");
        }

        [Fact]
        public void APanelMadeFromAPlainBlock_ASizeOfALookupSetsItsWidthAndHeight()
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Panel(out string handle), "panel.dxf");

            IReadOnlyList<string> labels = Make(document, "PANEL", PlainBlockDrawings.PanelSpec);

            Assert.Equal(new[] { "Width", "Height", "Size" }, labels);
            Assert.Equal("Small", ValueOf(document, handle, "Size"));
            CadDynamicParameterInfo size = CadDynamicBlocks
                .Describe(document, "PANEL")
                .Parameters.Single(p => p.Kind == "Lookup parameter");
            Assert.Equal(new[] { "Width", "Height" }, size.LookupColumns);
            Assert.Equal(new[] { "Small", "Large" }, size.LookupRows.Select(r => r.Label));

            Set(document, handle, "Size", "Large");

            Assert.Equal(200.0, (double)ValueOf(document, handle, "Width"), 9);
            Assert.Equal(80.0, (double)ValueOf(document, handle, "Height"), 9);
            DxfBlockReference insert = Insert(document, handle);
            Assert.True(HasLine(insert, 200, 0, 200, 80));
            Assert.True(HasLine(insert, 0, 80, 200, 80));
            Assert.True(HasLine(insert, 0, 80, 0, 0));
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            AssertNothingChanged(document, "PANEL");
        }

        [Fact]
        public void MakingABlockDynamic_IsOneUndoStepInsideAnOpenGroupToo()
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Door(out string handle), "door.dxf");

            document.BeginGroup("plan");
            Make(document, "DOOR", PlainBlockDrawings.DoorSpec);
            Set(document, handle, "Width", "700");
            document.EndGroup();

            Assert.Equal(700.0, (double)ValueOf(document, handle, "Width"), 9);
            Assert.True(document.Undo());
            Assert.False(document.CanUndo);
            AssertNothingChanged(document, "DOOR");
        }

        [Fact]
        public void ARefusalOfTheLibraryInsideAnOpenGroup_DoesNotTakeTheGroupBack()
        {
            DxfDatabase database = PlainBlockDrawings.Door(out string door);
            DxfBlockTableRecord sign = new DxfBlockTableRecord { Name = "SIGN", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(sign);
            sign.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(40, 0, 0)));
            CadDocument document = CadDocument.From(database, "door.dxf");

            document.BeginGroup("plan");
            Make(document, "DOOR", PlainBlockDrawings.DoorSpec);
            InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() =>
                Make(
                    document,
                    "SIGN",
                    "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [40, 0]}],"
                        + " 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [0], 'frame': [100, 100, 200, 200]}]}"
                )
            );

            Assert.Contains("Action 1 (stretch of W) is refused", refused.Message);
            Assert.False(document.IsGroupTakenBack);
            Assert.True(document.IsInGroup);
            Assert.False(document.Database.BlockTable["SIGN"].IsDynamicBlock);
            Assert.True(CadDynamicBlocks.IsDynamic(Insert(document, door)));
            document.EndGroup();
            Assert.True(document.Undo());
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void ASpecWithAnArrayAFlipAPointAndAnXyParameter_IsWrittenAsTheLibraryWritesIt()
        {
            DxfDatabase database = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "BOLTS", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5));
            block.AppendEntity(new DxfLine(new GeoPoint3(-10, -10, 0), new GeoPoint3(40, -10, 0)));
            var plate = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(plate);
            var leaf = new DxfBlockTableRecord { Name = "LEAF", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(leaf);
            leaf.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(90, 0, 0)));
            var hung = new DxfBlockReference(new GeoPoint3(0, 0, 0), leaf);
            database.ModelSpace.AppendEntity(hung);
            CadDocument document = CadDocument.From(database, "bolts.dxf");

            IReadOnlyList<string> labels = Make(
                document,
                "BOLTS",
                "{'parameters': [{'kind': 'xy', 'label': 'Width', 'yLabel': 'Depth', 'from': [0, 0], 'to': [40, 30]},"
                    + " {'kind': 'point', 'label': 'Tag', 'at': [10, 10]}],"
                    + " 'actions': [{'kind': 'array', 'parameter': 'Depth', 'entities': [0], 'spacing': 25, 'rowSpacing': 20},"
                    + " {'kind': 'move', 'parameter': 'Tag', 'entities': [1]}]}"
            );
            IReadOnlyList<string> flipped = Make(
                document,
                "LEAF",
                "{'parameters': [{'kind': 'flip', 'label': 'Hand', 'from': [0, 0], 'to': [0, 50]}],"
                    + " 'actions': [{'kind': 'flip', 'parameter': 'Hand', 'entities': 'all'}]}"
            );

            Assert.Equal(new[] { "Width", "Depth", "Tag X", "Tag Y" }, labels);
            Assert.Equal(
                new[] { "Width", "Depth", "Tag X", "Tag Y" },
                Insert(document, plate.Handle)
                    .DynamicBlockReferencePropertyCollection.Select(p => p.PropertyName)
                    .Where(n => n != "Origin")
            );
            Assert.Equal(new[] { "Hand" }, flipped);
            Set(document, hung.Handle, "Hand", "1");
            Assert.True(HasLine(Insert(document, hung.Handle), 0, 0, -90, 0));
            Assert.True(CadDynamicBlocks.IsDynamic(Insert(document, plate.Handle)));
        }

        [Fact]
        public void ABlockDynamicAlready_IsRefusedUnlessReplaceTakesItsParametersAndActionsOut()
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Door(out string handle), "door.dxf");
            Make(document, "DOOR", PlainBlockDrawings.DoorSpec);
            Set(document, handle, "Width", "1000");
            string before = Summary(document, "DOOR");

            InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() =>
                Make(document, "DOOR", PlainBlockDrawings.DoorSpec)
            );

            Assert.Contains("DOOR is dynamic already", refused.Message);
            Assert.Contains("replace", refused.Message);
            Assert.Equal(before, Summary(document, "DOOR"));

            IReadOnlyList<string> labels = Make(
                document,
                "DOOR",
                "{'parameters': [{'kind': 'linear', 'label': 'Height', 'from': [0, 0], 'to': [0, 50]}],"
                    + " 'actions': [{'kind': 'stretch', 'parameter': 'Height', 'entities': [2], 'frame': [-10, 40, 910, 60]}]}",
                replace: true
            );

            Assert.Equal(new[] { "Height" }, labels);
            Assert.Equal(
                new[] { "Height" },
                CadDynamicBlocks.Describe(document, "DOOR").Parameters.SelectMany(p => p.Labels)
            );
            Set(document, handle, "Height", "80");
            Assert.True(HasLine(Insert(document, handle), 0, 80, 900, 80));
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.Equal(before, Summary(document, "DOOR"));
        }

        [Fact]
        public void ReplacingTheVisibilityOfASign_ShowsItsEntitiesAgain()
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Sign(out string handle), "sign.dxf");
            Make(document, "SIGN", PlainBlockDrawings.SignSpec);
            Assert.Contains(document.Database.BlockTable["SIGN"].OfType<DxfLine>(), l => !l.Visible);

            Make(
                document,
                "SIGN",
                "{'parameters': [{'kind': 'linear', 'label': 'Width', 'from': [0, 0], 'to': [40, 0]}]}",
                replace: true
            );

            Assert.All(document.Database.BlockTable["SIGN"].OfType<DxfLine>(), l => Assert.True(l.Visible));
            Assert.Equal(40.0, (double)ValueOf(document, handle, "Width"), 9);
        }

        [Theory]
        [InlineData(
            "NOBLOCK",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0]}]}",
            "has no block NOBLOCK"
        )]
        [InlineData("DOOR", "{'parameters': []}", "needs at least one parameter")]
        [InlineData("DOOR", "{'parameters': [{'kind': 'sprocket', 'label': 'W'}]}", "has the kind sprocket")]
        [InlineData("DOOR", "{'parameters': [{'kind': 'linear', 'from': [0, 0], 'to': [9, 0]}]}", "needs label")]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0]}], 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [9], 'frame': [0, 0, 1, 1]}]}",
            "names the entity 9, but the block has 4 entities"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0]}], 'actions': [{'kind': 'stretch', 'parameter': 'Nope', 'entities': [0], 'frame': [0, 0, 1, 1]}]}",
            "follows a parameter the spec has not"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0]}], 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [0], 'frame': [0, 0, 1, 1, 2, 2]}]}",
            "needs frame, the stretch frame as a rectangle"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0]}], 'actions': [{'kind': 'rotate', 'parameter': 'W', 'entities': [0]}]}",
            "a rotate follows a rotation parameter"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [900, 0]}, {'kind': 'flip', 'label': 'Hand', 'from': [450, 0], 'to': [450, 50]}], 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [0, 1, 2], 'frame': [850, -10, 950, 60]}, {'kind': 'flip', 'parameter': 'Hand', 'entities': [1]}]}",
            "mirrors a part of what another action"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [900, 0]}], 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [0], 'frame': [[850, -10], [950, -10], [950, 60], [700, 60], [800, 80], [800, 50]]}]}",
            "does not cross or touch itself"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0]}, {'kind': 'linear', 'label': 'w', 'from': [0, 0], 'to': [0, 9]}]}",
            "every label is used once"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'lookup', 'label': 'Size', 'at': [0, 0], 'inputs': ['Width'], 'rows': [{'label': 'A', 'values': [1]}]}]}",
            "reads the property Width, which no parameter of the spec gives"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0]}], 'actions': [{'kind': 'lookup', 'parameter': 'W', 'entities': [0]}]}",
            "lookup parameter brings with it"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0], 'valueSet': {'minimum': 5, 'maximum': 2, 'increment': 1}}]}",
            "a maximum above it"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [900, 0], 'valueSet': {'minimum': 1000, 'maximum': 2000, 'increment': 100}}]}",
            "Parameter 1 (W) is refused"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [900, 0]}], 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [3], 'frame': [850, -10, 950, 60]}]}",
            "is refused"
        )]
        [InlineData("DOOR", "not json", "The spec is not JSON")]
        public void ARefusedSpec_ChangesNothingAndLeavesNoBlockEditorOpen(string block, string spec, string words)
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Door(out _), "door.dxf");

            Exception refused = Assert.ThrowsAny<Exception>(() => Make(document, block, spec));

            Assert.True(refused is ArgumentException || refused is InvalidOperationException, refused.GetType().Name);
            Assert.Contains(words, refused.Message);
            AssertNothingChanged(document, "DOOR");
        }

        [Fact]
        public void ReplacingEveryParameter_GivesTheInsertTheNewParametersOwnValueNotTheOldOnes()
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Door(out string handle), "door.dxf");
            Make(document, "DOOR", PlainBlockDrawings.DoorSpec);
            Set(document, handle, "Width", "1000");

            Make(
                document,
                "DOOR",
                "{'parameters': [{'kind': 'linear', 'label': 'Height', 'from': [0, 0], 'to': [0, 50]}],"
                    + " 'actions': [{'kind': 'stretch', 'parameter': 'Height', 'entities': [2], 'frame': [-10, 40, 910, 60]}]}",
                replace: true
            );

            Assert.Equal(50.0, (double)ValueOf(document, handle, "Height"), 9);
            Assert.True(HasLine(Insert(document, handle), 0, 50, 900, 50));
            Assert.False(HasLine(Insert(document, handle), 0, 1000, 900, 1000));
        }

        private const string HeightSpec =
            "{'parameters': [{'kind': 'linear', 'label': 'Height', 'from': [0, 0], 'to': [0, 50]}],"
            + " 'actions': [{'kind': 'stretch', 'parameter': 'Height', 'entities': [2], 'frame': [-10, 40, 910, 60]}]}";

        /// <summary>DOOR made dynamic, its INSERT set to a Width of 1 000, then every parameter and action erased in the Block Editor and saved.</summary>
        private static CadDocument DoorErasedInTheBlockEditor(out string handle)
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Door(out handle), "door.dxf");
            Make(document, "DOOR", PlainBlockDrawings.DoorSpec);
            Set(document, handle, "Width", "1000");
            Assert.True(document.OpenBlockEditor("DOOR").Succeeded);
            string[] elements = document.BlockEditor.Elements.Select(e => e.Handle).ToArray();
            Assert.True(document.EraseBlockElements(elements).Succeeded);
            Assert.True(document.CloseBlockEditor(true).Succeeded);
            Assert.False(document.Database.BlockTable["DOOR"].IsDynamicBlock);
            return document;
        }

        [Fact]
        public void AfterTheBlockEditorErasedEveryParameterAndTheDrawingWasSavedAndOpened_ANewHeightHasItsOwnValue()
        {
            CadDocument document = DoorErasedInTheBlockEditor(out string handle);
            string path = Path.Combine(_folders.Make("makedyn"), "door.dxf");
            document.SaveAs(path);
            CadDocument again = CadDocument.Open(path);

            Make(again, "DOOR", HeightSpec);

            Assert.Equal(50.0, (double)ValueOf(again, handle, "Height"), 9);
            Assert.True(HasLine(Insert(again, handle), 0, 50, 900, 50));
            Assert.False(HasLine(Insert(again, handle), 0, 1000, 900, 1000));
        }

        [Fact]
        public void AfterTheBlockEditorErasedEveryParameterAndAnUndoAndARedo_ANewHeightHasItsOwnValue()
        {
            CadDocument document = DoorErasedInTheBlockEditor(out string handle);
            Assert.True(
                document
                    .ApplyEdit("LINE", null, s =>
                        s.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, 500, 0), new GeoPoint3(10, 500, 0)))
                    )
                    .Succeeded
            );
            Assert.True(document.Undo());
            Assert.True(document.Redo());

            Make(document, "DOOR", HeightSpec);

            Assert.Equal(50.0, (double)ValueOf(document, handle, "Height"), 9);
            Assert.True(HasLine(Insert(document, handle), 0, 50, 900, 50));
            Assert.False(HasLine(Insert(document, handle), 0, 1000, 900, 1000));
        }

        [Fact]
        public void ARefusedEntityOfABlockOfMoreThan300Entities_IsNamedByItsIndexWhateverItsHandleIs()
        {
            DxfDatabase database = new DxfDatabase("AC1032");
            DxfBlockTableRecord block = PlainBlockDrawings.AddBlock(database, "LONG");

            for (int i = 0; i < 400; i++)
            {
                block.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 5, 0)));
            }

            CadDocument document = CadDocument.From(database, "long.dxf");

            InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() =>
                Make(
                    document,
                    "LONG",
                    "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [100, 0]}],"
                        + " 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [200], 'frame': [-10, -10, 50, 50]}]}"
                )
            );

            Assert.Contains("The entity 200 has no point in the stretch frame", refused.Message);
        }

        [Fact]
        public void ALookupThatReadsALookup_IsRefusedInWords()
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Door(out _), "door.dxf");

            ArgumentException refused = Assert.Throws<ArgumentException>(() =>
                Make(
                    document,
                    "DOOR",
                    "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [900, 0]},"
                        + " {'kind': 'lookup', 'label': 'One', 'at': [0, 0], 'inputs': ['W'], 'rows': [{'label': 'A', 'values': [900]}]},"
                        + " {'kind': 'lookup', 'label': 'Two', 'at': [0, 0], 'inputs': ['One'], 'rows': [{'label': 'B', 'values': [1]}]}]}"
                )
            );

            Assert.Equal(
                "Parameter 3 (Two) reads One, a lookup parameter: a table of two lookup properties is made in the Block Editor.",
                refused.Message
            );
            AssertNothingChanged(document, "DOOR");
        }

        [Fact]
        public void ARefusalOfTheLibrary_NamesTheEntityByItsIndexAndLeavesTheNetSuffixesOut()
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Door(out _), "door.dxf");

            InvalidOperationException frame = Assert.Throws<InvalidOperationException>(() =>
                Make(
                    document,
                    "DOOR",
                    "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [900, 0]}],"
                        + " 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [3], 'frame': [850, -10, 950, 60]}]}"
                )
            );
            InvalidOperationException radius = Assert.Throws<InvalidOperationException>(() =>
                Make(
                    document,
                    "DOOR",
                    "{'parameters': [{'kind': 'rotation', 'label': 'A', 'at': [0, 0], 'radius': 0}]}"
                )
            );

            Assert.Equal(
                "Action 1 (stretch of W) is refused: The entity 3 has no point in the stretch frame, so nothing of it would move.",
                frame.Message
            );
            Assert.Equal(
                "Parameter 1 (A) is refused: The radius of a rotation parameter is a finite number above the point tolerance.",
                radius.Message
            );
            AssertNothingChanged(document, "DOOR");
        }

        [Fact]
        public void AnOpenRefEdit_RefusesWithTheWordsOfBedit()
        {
            DxfDatabase database = PlainBlockDrawings.Door(out string handle);
            CadDocument document = CadDocument.From(database, "door.dxf");
            Assert.True(document.OpenRefEdit(new[] { handle }, null).Succeeded);

            InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() =>
                Make(document, "DOOR", PlainBlockDrawings.DoorSpec)
            );

            Assert.Equal(document.RefEdit.NotAllowedFor("BEDIT"), refused.Message);
            Assert.False(document.Database.BlockTable["DOOR"].IsDynamicBlock);
        }

        [Fact]
        public void ABlockOfAnExternalReference_IsRefusedInWords()
        {
            string text = PlainBlockDrawings
                .Door(out _)
                .ToText()
                .Replace("\n  2\nDOOR\n", "\n  2\nxref|DOOR\n")
                .Replace("\n  3\nDOOR\n", "\n  3\nxref|DOOR\n");
            CadDocument document = CadDocument.From(DxfDatabase.Parse(text), "xref.dxf");
            Assert.True(document.Database.BlockTable["xref|DOOR"].IsDependent);

            InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() =>
                Make(document, "xref|DOOR", PlainBlockDrawings.DoorSpec)
            );

            Assert.Contains("xref|DOOR cannot be made dynamic", refused.Message);
            Assert.Contains("external reference", refused.Message);
            Assert.False(document.Database.BlockTable["xref|DOOR"].IsDynamicBlock);
        }

        [Fact]
        public void TheXAndYOfAPointParameter_CountInTheLabelsUsedOnce()
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Door(out _), "door.dxf");

            ArgumentException refused = Assert.Throws<ArgumentException>(() =>
                Make(
                    document,
                    "DOOR",
                    "{'parameters': [{'kind': 'point', 'label': 'Tag', 'at': [0, 0]},"
                        + " {'kind': 'linear', 'label': 'tag x', 'from': [0, 0], 'to': [9, 0]}]}"
                )
            );

            Assert.Contains("every label is used once", refused.Message);
            Assert.Contains("Tag X", refused.Message);
            AssertNothingChanged(document, "DOOR");
        }

        [Theory]
        [InlineData(
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0]}], 'actions': 5}",
            "actions is a list of objects"
        )]
        [InlineData(
            "{'parameters': {'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0]}}",
            "parameters is a list of objects"
        )]
        [InlineData(
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0], 'valueset': {'values': [9]}}]}",
            "Parameter 1 (W) has the unknown key valueset"
        )]
        [InlineData(
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0]}], 'actions': [{'kind': 'move', 'parameter': 'W', 'entities': [0], 'frame': [0, 0, 1, 1]}]}",
            "has the unknown key frame"
        )]
        [InlineData(
            "{'paramters': [], 'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0]}]}",
            "The spec has the unknown key paramters"
        )]
        [InlineData(
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0]}], 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [0], 'frame': 'big'}]}",
            "frame"
        )]
        public void AMemberOfTheWrongTypeOrAnUnknownKey_IsRefusedInWordsAndNothingIsDropped(string spec, string words)
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Door(out _), "door.dxf");

            ArgumentException refused = Assert.Throws<ArgumentException>(() => Make(document, "DOOR", spec));

            Assert.Contains(words, refused.Message);
            AssertNothingChanged(document, "DOOR");
        }

        [Fact]
        public void ADrawingOlderThanR2010_RefusesInWordsAndChangesNothing()
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Door(out _, "AC1015"), "old.dxf");

            InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() =>
                Make(document, "DOOR", PlainBlockDrawings.DoorSpec)
            );

            Assert.Contains("older than AutoCAD 2010", refused.Message);
            Assert.Contains("AC1024", refused.Message);
            AssertNothingChanged(document, "DOOR");
        }

        [Fact]
        public void AnOpenBlockEditor_RefusesInWordsAndStaysAsItWas()
        {
            CadDocument document = CadDocument.From(PlainBlockDrawings.Door(out _), "door.dxf");
            Assert.True(document.OpenBlockEditor("DOOR").Succeeded);

            InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() =>
                Make(document, "DOOR", PlainBlockDrawings.DoorSpec)
            );

            Assert.Contains("Block Editor is open on DOOR", refused.Message);
            Assert.NotNull(document.BlockEditor);
            Assert.False(document.Database.BlockTable["DOOR"].IsDynamicBlock);
        }

        [Fact]
        public void TheFourBlocks_KeepTheirParametersThroughADxfAndADwgSavedAndOpenedAgain()
        {
            string folder = _folders.Make("makedyn");
            var cases = new (string Name, DxfDatabase Database, string Spec)[]
            {
                ("DOOR", PlainBlockDrawings.Door(out _), PlainBlockDrawings.DoorSpec),
                ("SIGN", PlainBlockDrawings.Sign(out _), PlainBlockDrawings.SignSpec),
                ("NEEDLE", PlainBlockDrawings.Needle(out _), PlainBlockDrawings.NeedleSpec),
                ("PANEL", PlainBlockDrawings.Panel(out _), PlainBlockDrawings.PanelSpec),
            };

            foreach ((string name, DxfDatabase database, string spec) in cases)
            {
                CadDocument document = CadDocument.From(database, name + ".dxf");
                Make(document, name, spec);
                string expected = Summary(document, name);
                Assert.NotEqual("none", expected);

                foreach (string extension in new[] { ".dxf", ".dwg" })
                {
                    string path = Path.Combine(folder, name + extension);
                    document.SaveAs(path);
                    CadDocument again = CadDocument.Open(path);

                    Assert.Equal(expected, Summary(again, name));
                    Assert.True(
                        CadDynamicBlocks.IsDynamic(again.Database.ModelSpace.OfType<DxfBlockReference>().First())
                    );
                }
            }
        }
    }
}
