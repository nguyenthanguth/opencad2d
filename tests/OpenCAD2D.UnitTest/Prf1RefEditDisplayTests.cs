using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The display lists after REFEDIT and REFCLOSE: only the references that draw the block being edited (the INSERTs of it, and
    /// of the blocks that place it, in every space), the copies of the working set and the objects the close erases are drawn
    /// again, where the lists were drawn whole, as a REGEN is (on a plan of 309 134 objects, 2.8 to 3.2 s for REFEDIT and 2.5 to 2.8 s for REFCLOSE
    /// of a block placed three times). Each drawing is edited twice, the same way, and the one that was patched is compared with
    /// the other one regenerated: every item, the order of the runs, and what a pick finds.
    /// </summary>
    public sealed class Prf1RefEditDisplayTests : IDisposable
    {
        private static readonly GeoVector3 Up = new GeoVector3(0, 0, 1);

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "gh-prf1-" + Guid.NewGuid().ToString("N"));

        public Prf1RefEditDisplayTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            WaitingRoutines.EndAll();

            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file still held is left for the system to clear.
            }
        }

        /// <summary>
        /// A metric drawing with the block BOX (a line from (0, 0) to (100, 0) and a circle of 10 about (50, 30)) placed at (1 000, 0),
        /// at (2 000, 0) twice as large and turned a quarter, and by the block ROOM (a line and BOX at (150, 0)) at (3 000, 0); a line
        /// of the drawing's own, 40 lines that no block draws, a draw order table, and in the first layout a line and BOX at (10, 10).
        /// Every list is drawn, and every index of picks made.
        /// </summary>
        private static CadDocument Drawing()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var box = new DxfBlockTableRecord { Name = "BOX", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            box.AppendEntity(new DxfCircle(new GeoPoint3(50, 30, 0), Up, 10.0));
            var room = new DxfBlockTableRecord { Name = "ROOM", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(room);
            room.AppendEntity(new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(300, 100, 0)));
            room.AppendEntity(new DxfBlockReference(new GeoPoint3(150, 0, 0), box));

            for (int i = 0; i < 40; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(i * 30, 500, 0), new GeoPoint3(i * 30 + 20, 520 + i % 7, 0))
                    {
                        Layer = i % 3 == 0 ? "0" : "Defpoints",
                    }
                );
            }

            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(1000, 0, 0), box));
            var turned = new DxfBlockReference(new GeoPoint3(2000, 0, 0), box);
            database.ModelSpace.AppendEntity(turned);
            turned.ScaleFactors = new GeoVector3(2, 2, 2);
            turned.Rotation = Math.PI / 2.0;
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(3000, 0, 0), room));
            CadDocument document = CadDocument.From(database, "prf1.dxf");
            document
                .Database.ModelSpace.CreateDrawOrderTable()
                .MoveToBottom(new[] { document.ModelSpace.Block.First(e => e is DxfLine) });
            Layout(document).Block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 50, 0)));
            Layout(document).Block.AppendEntity(new DxfBlockReference(new GeoPoint3(10, 10, 0), box));
            document.Regen();
            Frame(document);
            return document;
        }

        private static CadSpace Layout(CadDocument document) => document.Spaces.First(s => !s.IsModel);

        private static void Frame(CadDocument document)
        {
            foreach (CadSpace space in document.Spaces)
            {
                document.GetDisplay(space);
                document.GetPickIndex(space);
            }
        }

        private static string[] Inserts(CadDocument document) =>
            All<DxfBlockReference>(document.ModelSpace).Select(r => r.Handle).ToArray();

        private static string[] Handles(DisplayList2 list)
        {
            var handles = new string[list.RunCount];

            for (int i = 0; i < handles.Length; i++)
            {
                handles[i] = list.RunHandle(i);
            }

            return handles;
        }

        /// <summary>
        /// Every item of every space's list, the order of its runs, and the pick order of a few points, as a regeneration of a drawing
        /// that got the same edits gives them.
        /// </summary>
        private static void AssertAsRegen(CadDocument patched, CadDocument whole, string step)
        {
            whole.Regen();

            foreach (CadSpace space in patched.Spaces)
            {
                CadSpace other = whole.Spaces.First(s => s.Name == space.Name);
                DisplayList2 expected = whole.GetDisplay(other);
                DisplayList2 got = patched.GetDisplay(space);
                Assert.Equal(Handles(expected), Handles(got));
                List<string> want = DisplayPatchTests.Describe(expected);
                List<string> have = DisplayPatchTests.Describe(got);
                Assert.Equal(want.Count, have.Count);

                for (int i = 0; i < want.Count; i++)
                {
                    if (!string.Equals(want[i], have[i], StringComparison.Ordinal))
                    {
                        Assert.Fail(
                            step
                                + ", "
                                + space.Name
                                + ": line "
                                + i
                                + "\n  patched "
                                + have[i]
                                + "\n  regen   "
                                + want[i]
                        );
                    }
                }

                foreach (
                    double[] point in new[] { new[] { 1050.0, 30.0 }, new[] { 1000.0, 0.0 }, new[] { 12.0, 20.0 } }
                )
                {
                    Assert.Equal(
                        whole.GetPickIndex(other).Pick(point[0], point[1], 6.0),
                        patched.GetPickIndex(space).Pick(point[0], point[1], 6.0)
                    );
                }
            }
        }

        /// <summary>Whether every item the list held of the entities of the handles is held by the list after it, the very same object.</summary>
        private static void AssertKept(DisplayList2 before, DisplayList2 after, IEnumerable<string> handles)
        {
            var named = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);
            var held = new HashSet<DisplayItem2>(after.Items);
            int kept = 0;

            foreach (DisplayItem2 item in before.Items)
            {
                if (item.Handle != null && named.Contains(item.Handle))
                {
                    Assert.Contains(item, held);
                    kept++;
                }
            }

            Assert.True(kept >= named.Count, "items kept: " + kept);
        }

        private static IEnumerable<string> Own(CadDocument document) =>
            All<DxfLine>(document.ModelSpace).Select(l => l.Handle);

        [Fact]
        public void Refedit_OfABlockPlacedTwiceAndByAnother_DrawsOnlyTheReferencesAndTheCopies_AsARegenDoes()
        {
            CadDocument patched = Drawing();
            CadDocument whole = Drawing();
            DisplayList2 before = patched.GetDisplay(patched.ModelSpace);
            DisplayList2 layout = patched.GetDisplay(Layout(patched));
            string[] own = Own(patched).ToArray();
            CadCommandSession a = Session(patched);
            CadCommandSession b = Session(whole);

            Run(a, "REFEDIT", P(1050, 0), Enter);
            Run(b, "REFEDIT", P(1050, 0), Enter);

            Assert.NotNull(patched.RefEdit);
            AssertAsRegen(patched, whole, "REFEDIT");
            AssertKept(before, patched.GetDisplay(patched.ModelSpace), own);
            Assert.NotSame(layout, patched.GetDisplay(Layout(patched)));
        }

        [Fact]
        public void Refedit_InTheWorkingSet_AMoveOfACopy_DrawsAsARegen_AndAnObjectOutsideItIsRefusedWithTheListsKept()
        {
            CadDocument patched = Drawing();
            CadDocument whole = Drawing();
            CadCommandSession a = Session(patched);
            CadCommandSession b = Session(whole);
            Run(a, "REFEDIT", P(1050, 0), Enter);
            Run(b, "REFEDIT", P(1050, 0), Enter);
            string circleA = All<DxfCircle>(patched.ModelSpace)[0].Handle;
            string circleB = All<DxfCircle>(whole.ModelSpace)[0].Handle;
            Frame(patched);

            Run(a, "MOVE", new[] { circleA }, Enter, P(0, 0), P(0, 50));
            Run(b, "MOVE", new[] { circleB }, Enter, P(0, 0), P(0, 50));
            AssertAsRegen(patched, whole, "MOVE of the copy");

            DisplayList2 kept = patched.GetDisplay(patched.ModelSpace);
            string outside = Own(patched).First();
            CadEditResult refused = patched.ApplyEdit(
                "MOVE",
                new[] { new CadEditRecord(CadEditRecordKind.Transformed, outside, "Position", null, "10,0") },
                s => { }
            );

            Assert.False(refused.Succeeded);
            Assert.Same(kept, patched.GetDisplay(patched.ModelSpace));
            AssertAsRegen(patched, whole, "after the refusal");
        }

        [Fact]
        public void Refclose_Save_OfAMovedCircle_DrawsEveryReferenceAnew_AsARegenDoes()
        {
            CadDocument patched = Drawing();
            CadDocument whole = Drawing();
            string[] own = Own(patched).ToArray();
            string[] sheetLine = All<DxfLine>(Layout(patched)).Select(l => l.Handle).ToArray();
            CadCommandSession a = Session(patched);
            CadCommandSession b = Session(whole);
            Run(a, "REFEDIT", P(1050, 0), Enter);
            Run(b, "REFEDIT", P(1050, 0), Enter);
            Run(a, "MOVE", new[] { All<DxfCircle>(patched.ModelSpace)[0].Handle }, Enter, P(0, 0), P(0, 50));
            Run(b, "MOVE", new[] { All<DxfCircle>(whole.ModelSpace)[0].Handle }, Enter, P(0, 0), P(0, 50));
            Frame(patched);
            DisplayList2 before = patched.GetDisplay(patched.ModelSpace);
            DisplayList2 sheet = patched.GetDisplay(Layout(patched));

            Run(a, "REFCLOSE", Enter);
            Run(b, "REFCLOSE", Enter);

            Assert.Null(patched.RefEdit);
            AssertAsRegen(patched, whole, "REFCLOSE Save");
            AssertKept(before, patched.GetDisplay(patched.ModelSpace), own);
            AssertKept(sheet, patched.GetDisplay(Layout(patched)), sheetLine);
        }

        [Fact]
        public void Refclose_Discard_GivesBackTheListsBeforeTheEdit_ItemForItem()
        {
            CadDocument patched = Drawing();
            CadDocument whole = Drawing();
            List<string> model = DisplayPatchTests.Describe(patched.GetDisplay(patched.ModelSpace));
            List<string> sheet = DisplayPatchTests.Describe(patched.GetDisplay(Layout(patched)));
            CadCommandSession a = Session(patched);
            CadCommandSession b = Session(whole);
            Run(a, "REFEDIT", P(1050, 0), Enter);
            Run(b, "REFEDIT", P(1050, 0), Enter);
            Frame(patched);

            Run(a, "REFCLOSE", "D");
            Run(b, "REFCLOSE", "D");

            AssertAsRegen(patched, whole, "REFCLOSE Discard");
            Assert.Equal(model, DisplayPatchTests.Describe(patched.GetDisplay(patched.ModelSpace)));
            Assert.Equal(sheet, DisplayPatchTests.Describe(patched.GetDisplay(Layout(patched))));
        }

        [Fact]
        public void UndoAndRedo_OfASavedSession_DrawAsARegenDoes()
        {
            CadDocument patched = Drawing();
            CadDocument whole = Drawing();
            List<string> model = DisplayPatchTests.Describe(patched.GetDisplay(patched.ModelSpace));
            CadCommandSession a = Session(patched);
            CadCommandSession b = Session(whole);
            Run(a, "REFEDIT", P(1050, 0), Enter);
            Run(b, "REFEDIT", P(1050, 0), Enter);
            Run(a, "MOVE", new[] { All<DxfCircle>(patched.ModelSpace)[0].Handle }, Enter, P(0, 0), P(0, 50));
            Run(b, "MOVE", new[] { All<DxfCircle>(whole.ModelSpace)[0].Handle }, Enter, P(0, 0), P(0, 50));
            Run(a, "REFCLOSE", Enter);
            Run(b, "REFCLOSE", Enter);
            Frame(patched);

            Assert.True(patched.Undo());
            Assert.True(whole.Undo());
            AssertAsRegen(patched, whole, "undo");
            Assert.Equal(model, DisplayPatchTests.Describe(patched.GetDisplay(patched.ModelSpace)));

            Assert.True(patched.Redo());
            Assert.True(whole.Redo());
            AssertAsRegen(patched, whole, "redo");
        }

        [Fact]
        public void UndoOfADiscardedSession_AndRedoOfIt_DrawAsARegenDoes()
        {
            CadDocument patched = Drawing();
            CadDocument whole = Drawing();
            CadCommandSession a = Session(patched);
            CadCommandSession b = Session(whole);
            Run(a, "REFEDIT", P(1050, 0), Enter, "REFCLOSE", "D");
            Run(b, "REFEDIT", P(1050, 0), Enter, "REFCLOSE", "D");
            Frame(patched);

            Assert.True(patched.Undo());
            Assert.True(whole.Undo());
            AssertAsRegen(patched, whole, "undo");
            Assert.True(patched.Redo());
            Assert.True(whole.Redo());
            AssertAsRegen(patched, whole, "redo");
        }

        [Fact]
        public void UndoInsideTheSession_TakesTheMoveBack_AndDrawsAsARegenDoes()
        {
            CadDocument patched = Drawing();
            CadDocument whole = Drawing();
            CadCommandSession a = Session(patched);
            CadCommandSession b = Session(whole);
            Run(a, "REFEDIT", P(1050, 0), Enter);
            Run(b, "REFEDIT", P(1050, 0), Enter);
            Run(a, "MOVE", new[] { All<DxfCircle>(patched.ModelSpace)[0].Handle }, Enter, P(0, 0), P(0, 50));
            Run(b, "MOVE", new[] { All<DxfCircle>(whole.ModelSpace)[0].Handle }, Enter, P(0, 0), P(0, 50));
            Frame(patched);

            Assert.True(patched.Undo());
            Assert.True(whole.Undo());

            Assert.NotNull(patched.RefEdit);
            AssertAsRegen(patched, whole, "undo of the move");
        }

        [Fact]
        public void ANestedBlock_EditedThroughTheBlockThatPlacesIt_DrawsAsARegenDoes_SavedAndDiscarded()
        {
            CadDocument patched = Drawing();
            CadDocument whole = Drawing();

            foreach (bool save in new[] { true, false })
            {
                foreach (CadDocument document in new[] { patched, whole })
                {
                    string roomInsert = Inserts(document)[2];
                    string boxInside = document.Database.BlockTable["ROOM"].OfType<DxfBlockReference>().First().Handle;
                    Assert.True(document.OpenRefEdit(new[] { roomInsert, boxInside }, null).Succeeded);
                }

                Frame(patched);
                AssertAsRegen(patched, whole, "nested REFEDIT");

                foreach (CadDocument document in new[] { patched, whole })
                {
                    string circle = All<DxfCircle>(document.ModelSpace)[0].Handle;
                    Run(Session(document), "MOVE", new[] { circle }, Enter, P(0, 0), P(0, 50));
                }

                Frame(patched);
                AssertAsRegen(patched, whole, "nested, moved");

                foreach (CadDocument document in new[] { patched, whole })
                {
                    Assert.True(document.CloseRefEdit(save).Succeeded);
                }

                AssertAsRegen(patched, whole, save ? "nested, saved" : "nested, discarded");
                Assert.True(patched.Undo());
                Assert.True(whole.Undo());
                AssertAsRegen(patched, whole, "nested, undone");
            }
        }

        [Fact]
        public void Refedit_OfAReferenceInALayout_DrawsAsARegenDoes_SavedAndDiscarded()
        {
            CadDocument patched = Drawing();
            CadDocument whole = Drawing();

            foreach (bool save in new[] { true, false })
            {
                foreach (CadDocument document in new[] { patched, whole })
                {
                    string insert = Layout(document).Block.OfType<DxfBlockReference>().First().Handle;
                    Assert.True(document.OpenRefEdit(new[] { insert }, null).Succeeded);
                }

                Frame(patched);
                AssertAsRegen(patched, whole, "REFEDIT in the layout");

                foreach (CadDocument document in new[] { patched, whole })
                {
                    Assert.True(document.CloseRefEdit(save).Succeeded);
                }

                AssertAsRegen(patched, whole, save ? "layout, saved" : "layout, discarded");
            }
        }

        [Fact]
        public void RefsetAdd_OfALineOfTheDrawing_DrawsNothingAgain()
        {
            CadDocument document = Drawing();
            CadCommandSession session = Session(document);
            Run(session, "REFEDIT", P(1050, 0), Enter);
            Frame(document);
            DisplayList2 model = document.GetDisplay(document.ModelSpace);
            DisplayList2 sheet = document.GetDisplay(Layout(document));
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            string line = Own(document).First();

            Run(session, "REFSET", Enter, new[] { line }, Enter);

            Assert.Contains(line, document.RefEdit.WorkingSet);
            Assert.Same(model, document.GetDisplay(document.ModelSpace));
            Assert.Same(sheet, document.GetDisplay(Layout(document)));
            Assert.Same(index, document.GetPickIndex(document.ModelSpace));
        }

        [Fact]
        public void RefsetRemove_OfACopy_DrawsAsARegen_AndTheCloseSavesWhatIsLeft()
        {
            CadDocument patched = Drawing();
            CadDocument whole = Drawing();
            CadCommandSession a = Session(patched);
            CadCommandSession b = Session(whole);
            Run(a, "REFEDIT", P(1050, 0), Enter);
            Run(b, "REFEDIT", P(1050, 0), Enter);
            Frame(patched);
            DisplayList2 model = patched.GetDisplay(patched.ModelSpace);

            Run(a, "REFSET", "R", new[] { All<DxfCircle>(patched.ModelSpace)[0].Handle }, Enter);
            Run(b, "REFSET", "R", new[] { All<DxfCircle>(whole.ModelSpace)[0].Handle }, Enter);

            Assert.Same(model, patched.GetDisplay(patched.ModelSpace));
            AssertAsRegen(patched, whole, "REFSET Remove");
            Run(a, "REFCLOSE", Enter);
            Run(b, "REFCLOSE", Enter);
            AssertAsRegen(patched, whole, "REFCLOSE Save");
        }

        /// <summary>The block ARR placed at (5 000, 0), and a linear dimension drawn with it as its arrowheads (its picture holds an INSERT of ARR).</summary>
        private static CadDocument Arrows()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var arrow = new DxfBlockTableRecord { Name = "ARR", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(arrow);
            arrow.AppendEntity(new DxfLine(new GeoPoint3(-3, 1, 0), new GeoPoint3(0, 0, 0)));
            arrow.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(-3, -1, 0)));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(5000, 0, 0), arrow));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            CadDocument document = CadDocument.From(database, "prf1-arrows.dxf");
            CadCommandSession session = Session(document);
            Run(session, "DIMBLK", "ARR");
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            document.Regen();
            Frame(document);
            return document;
        }

        [Fact]
        public void ABlockUsedAsAnArrowhead_EditedInPlace_RedrawsTheDimensionsThatUseIt_AsARegenDoes()
        {
            CadDocument patched = Arrows();
            CadDocument whole = Arrows();
            Assert.True(
                patched.Database.BlockTable.Any(b =>
                    b.IsAnonymous && b.OfType<DxfBlockReference>().Any(r => r.Name == "ARR")
                ),
                "the picture of the dimension holds an INSERT of ARR"
            );
            CadCommandSession a = Session(patched);
            CadCommandSession b = Session(whole);

            Run(a, "REFEDIT", P(5000, 0), Enter);
            Run(b, "REFEDIT", P(5000, 0), Enter);
            AssertAsRegen(patched, whole, "REFEDIT");

            Run(a, "REFCLOSE", "D");
            Run(b, "REFCLOSE", "D");
            AssertAsRegen(patched, whole, "REFCLOSE Discard");
        }

        /// <summary>The block V placed at (5 000, 0), and a multileader at (0, 0) whose arrowhead is V (its picture is drawn from the entity, not stored).</summary>
        private static CadDocument Leaders() => Leaders(true);

        /// <summary>The drawing of <see cref="Leaders()"/>, the arrow of the multileader V where it is given, else none.</summary>
        private static CadDocument Leaders(bool arrowOfItsOwn)
        {
            CadDocument document = BlankWithMLeaderStyle();
            DxfDatabase database = document.Database;
            var arrow = new DxfBlockTableRecord { Name = "V", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(arrow);
            arrow.AppendEntity(new DxfLine(new GeoPoint3(-1, 0.2, 0), new GeoPoint3(0, 0, 0)));
            arrow.AppendEntity(new DxfLine(new GeoPoint3(-1, -0.2, 0), new GeoPoint3(0, 0, 0)));
            document.ModelSpace.Block.AppendEntity(new DxfBlockReference(new GeoPoint3(5000, 0, 0), arrow));
            document.ModelSpace.Block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            Run(Session(document), "MLEADER", P(0, 0), P(30, 20), "B-12");
            DxfMLeader mleader = All<DxfMLeader>(document.ModelSpace).Single();
            mleader.ArrowSize = 4;

            if (arrowOfItsOwn)
            {
                mleader.ArrowSymbol = arrow;
            }

            document.Regen();
            Frame(document);
            return document;
        }

        [Fact]
        public void ABlockUsedAsTheArrowOfAMultileader_EditedInPlace_RedrawsTheMultileader_AsARegenDoes()
        {
            CadDocument patched = Leaders();
            CadDocument whole = Leaders();
            CadCommandSession a = Session(patched);
            CadCommandSession b = Session(whole);

            Run(a, "REFEDIT", P(5000, 0), Enter);
            Run(b, "REFEDIT", P(5000, 0), Enter);
            AssertAsRegen(patched, whole, "REFEDIT");

            Run(a, "REFCLOSE", "D");
            Run(b, "REFCLOSE", "D");
            AssertAsRegen(patched, whole, "REFCLOSE Discard");
        }

        /// <summary>
        /// The drawing of <see cref="Leaders()"/> read again from its text with the arrow V given to the leader line as AutoCAD
        /// writes one of its own (group 94, the line, and 345, the block, at the end of the record), not to the multileader.
        /// </summary>
        private static CadDocument LineArrows()
        {
            CadDocument made = Leaders(false);
            string handle = made.Database.BlockTable["V"].Handle;
            string text = made.Database.ToText();
            int start = text.IndexOf("  0\nMULTILEADER\n", StringComparison.Ordinal);
            Assert.True(start >= 0, "the text holds the multileader");
            int end = text.IndexOf("  0\n", start + 5, StringComparison.Ordinal);
            text = text.Insert(end, " 94\n0\n345\n" + handle + "\n");
            CadDocument document = CadDocument.From(DxfDatabase.Parse(text), "prf1-lines.dxf");
            document.Regen();
            Frame(document);
            return document;
        }

        [Fact]
        public void ABlockUsedAsTheArrowOfALeaderLine_EditedInPlace_RedrawsTheMultileader_AsARegenDoes()
        {
            CadDocument patched = LineArrows();
            CadDocument whole = LineArrows();
            Assert.Contains("345", patched.Database.ToText());
            CadCommandSession a = Session(patched);
            CadCommandSession b = Session(whole);

            Run(a, "REFEDIT", P(5000, 0), Enter);
            Run(b, "REFEDIT", P(5000, 0), Enter);
            AssertAsRegen(patched, whole, "REFEDIT");

            Run(a, "REFCLOSE", "D");
            Run(b, "REFCLOSE", "D");
            AssertAsRegen(patched, whole, "REFCLOSE Discard");
        }

        private string PathOf(string name) => Path.Combine(_folder, name);

        /// <summary>host.dxf with site.dxf (a line and a circle) attached as SITE at (1 000, 0), and a line of its own, opened from its file.</summary>
        private CadDocument Hosted(string tag)
        {
            DxfDatabase site = CadTemplate.CreateMetric();
            site.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            site.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(50, 30, 0), Up, 10.0));
            Assert.Equal(string.Empty, CadDrawingFile.Save(site, PathOf("site-" + tag + ".dxf"), null, null, null));
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 500, 0), new GeoPoint3(300, 500, 0)));
            database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(1000, 0, 0), database.AttachXref(".\\site-" + tag + ".dxf", "SITE"))
            );
            database.Save(PathOf("host-" + tag + ".dxf"));
            CadDocument document = CadDocument.Open(PathOf("host-" + tag + ".dxf"));
            Frame(document);
            return document;
        }

        [Fact]
        public void AnExternalReference_EditedInPlace_DrawsAsARegenDoes_DuringTheEditAndAfterTheDiscard()
        {
            CadDocument patched = Hosted("a");
            CadDocument whole = Hosted("b");
            CadCommandSession a = Session(patched);
            CadCommandSession b = Session(whole);

            Run(a, "REFEDIT", P(1050, 0), Enter);
            Run(b, "REFEDIT", P(1050, 0), Enter);
            Assert.True(patched.RefEdit != null, string.Join(" | ", a.History) + " / " + a.PromptText);
            AssertAsRegen(patched, whole, "REFEDIT of an xref");

            Run(a, "REFCLOSE", "D");
            Run(b, "REFCLOSE", "D");
            AssertAsRegen(patched, whole, "REFCLOSE Discard of an xref");
        }
    }
}
