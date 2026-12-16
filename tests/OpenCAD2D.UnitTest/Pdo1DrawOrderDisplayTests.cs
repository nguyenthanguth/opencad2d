using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.TestDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// DRAWORDER, TEXTTOFRONT and -BLOCK change the order the display list is in, or add a block nothing draws yet, but not
    /// what is drawn: the list of the space is put in its new order by one walk of its runs, no list of another space is
    /// dropped, and in a drawing with a draw order table an edit is patched in place, the order kept. On a plan of 309 134
    /// objects (990 091 display items) DRAWORDER of one object took 3.4 s of drawing and now 0.36 s, and MOVE of one line
    /// 0.17 s and now 0.02 s. Each test checks the list, item by item, and the pick order against a drawing that gets the same
    /// edits and is regenerated after each of them.
    /// </summary>
    public sealed class Pdo1DrawOrderDisplayTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static readonly GeoVector3 Up = new GeoVector3(0, 0, 1);

        /// <summary>The handles of the plan's entities, in the order model space holds them, as the first plan made gave them.</summary>
        private static string[] _handles;

        private static string Ln(int i) => _handles[i];

        private static string Ci(int i) => _handles[40 + i];

        private static string Tx(int i) => _handles[46 + i];

        private static string Bx(int i) => _handles[51 + i];

        private static string CrossA => _handles[54];

        private static string CrossB => _handles[55];

        /// <summary>
        /// A drawing of R2013: 40 lines in a row, 6 circles, 5 texts, 3 inserts of a box and two lines that cross at (500, 500), in
        /// that order, on layers Steel and 0.
        /// </summary>
        private static string PlanText()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel" });
            var box = new DxfBlockTableRecord { Name = "BOX" };
            db.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            box.AppendEntity(new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(10, 10, 0)));
            box.AppendEntity(new DxfLine(new GeoPoint3(10, 10, 0), new GeoPoint3(0, 10, 0)));
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(0, 0, 0)));

            for (int i = 0; i < 40; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(i * 20, 0, 0), new GeoPoint3(i * 20 + 15, 10 + i % 5, 0))
                    {
                        Layer = i % 3 == 0 ? "Steel" : "0",
                    }
                );
            }

            for (int i = 0; i < 6; i++)
            {
                db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(i * 40, 100, 0), Up, 8) { Layer = "Steel" });
            }

            for (int i = 0; i < 5; i++)
            {
                var text = new DxfDBText();
                text.SetDatabaseDefaults(db);
                text.Position = new GeoPoint3(i * 60, 200, 0);
                text.Height = 5;
                text.TextString = "T" + i;
                db.ModelSpace.AppendEntity(text);
            }

            for (int i = 0; i < 3; i++)
            {
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(i * 100, 300, 0), box));
            }

            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(450, 500, 0), new GeoPoint3(550, 500, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(500, 450, 0), new GeoPoint3(500, 550, 0)));
            _handles = db.ModelSpace.Select(e => e.Handle).ToArray();
            return db.ToText();
        }

        /// <summary>The drawing with its draw order table, model space drawn and a line added to the first layout, whose list is drawn too.</summary>
        private static CadDocument Open()
        {
            CadDocument document = CadDocument.From(DxfDatabase.Parse(PlanText()), "pdo1.dxf");
            document
                .Database.ModelSpace.CreateDrawOrderTable()
                .MoveToBottom(
                    new[] { document.FindEntity(Ln(3)), document.FindEntity(Ln(32)), document.FindEntity(Tx(2)) }
                );
            Layout(document).Block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 50, 0)));
            Layout(document).Block.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(50, 0, 0)));
            document.Regen();
            document.GetDisplay(document.ModelSpace);
            document.GetDisplay(Layout(document));
            return document;
        }

        private static CadSpace Layout(CadDocument document) => document.Spaces.First(s => !s.IsModel);

        private static string[] Handles(DisplayList2 list)
        {
            var handles = new string[list.RunCount];

            for (int i = 0; i < handles.Length; i++)
            {
                handles[i] = list.RunHandle(i);
            }

            return handles;
        }

        /// <summary>Every item of the list of a space, its box, and the order its entities stand in, as a regeneration of a drawing that got the same edits gives them.</summary>
        private static void AssertAsRegen(CadDocument patched, CadDocument whole, CadSpace patchedSpace, string step)
        {
            whole.Regen();
            CadSpace wholeSpace = whole.Spaces.First(s => s.Name == patchedSpace.Name);
            DisplayList2 expected = whole.GetDisplay(wholeSpace);
            DisplayList2 got = patched.GetDisplay(patchedSpace);
            Assert.Equal(Handles(expected), Handles(got));
            List<string> want = DisplayPatchTests.Describe(expected);
            List<string> have = DisplayPatchTests.Describe(got);
            Assert.Equal(want.Count, have.Count);

            for (int i = 0; i < want.Count; i++)
            {
                if (!string.Equals(want[i], have[i], StringComparison.Ordinal))
                {
                    Assert.Fail(step + ": line " + i + "\n  patched " + have[i] + "\n  regen   " + want[i]);
                }
            }

            // The pick order: the lines that cross at (500, 500) and the objects near the row of circles.
            foreach (double[] point in new[] { new[] { 500.0, 500.0 }, new[] { 40.0, 100.0 }, new[] { 12.0, 5.0 } })
            {
                Assert.Equal(
                    whole.GetPickIndex(wholeSpace).Pick(point[0], point[1], 6.0),
                    patched.GetPickIndex(patchedSpace).Pick(point[0], point[1], 6.0)
                );
            }
        }

        /// <summary>How many items the list holds that the other list holds the very same object of: the entities drawn again make new ones.</summary>
        private static int Shared(DisplayList2 before, DisplayList2 after)
        {
            var kept = new HashSet<DisplayItem2>(before.Items);
            return after.Items.Count(kept.Contains);
        }

        private static void Both(CadDocument a, CadDocument b, Action<CadCommandSession> command)
        {
            command(Session(a));
            command(Session(b));
        }

        [Theory]
        [InlineData("F")]
        [InlineData("B")]
        public void DrawOrderFrontAndBack_OfSomeObjects_PutTheListInTheNewOrder_WithoutDrawingTheOthersAgain(
            string option
        )
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            DisplayList2 before = patched.GetDisplay(patched.ModelSpace);

            Both(patched, whole, s => Run(s, "DRAWORDER", new[] { Ln(5), Ci(0), Bx(0) }, Enter, option));

            DisplayList2 after = patched.GetDisplay(patched.ModelSpace);
            AssertAsRegen(patched, whole, patched.ModelSpace, "DRAWORDER " + option);
            Assert.False(ReferenceEquals(before, after));
            Assert.True(Shared(before, after) >= before.Count - 12, "the entities left alone are not drawn again");
        }

        [Theory]
        [InlineData("A", 18)]
        [InlineData("U", 18)]
        [InlineData("A", 3)]
        [InlineData("U", 48)]
        public void DrawOrderAboveAndUnder_OfSomeObjects_PutTheListInTheNewOrder_WithoutDrawingTheOthersAgain(
            string option,
            int referenceAt
        )
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            DisplayList2 before = patched.GetDisplay(patched.ModelSpace);

            Both(patched, whole, s =>
                Run(
                    s,
                    "DRAWORDER",
                    new[] { Ln(5), Ci(1), Bx(1) },
                    Enter,
                    option,
                    new[] { _handles[referenceAt] },
                    Enter
                )
            );

            AssertAsRegen(patched, whole, patched.ModelSpace, "DRAWORDER " + option + " " + referenceAt);
            Assert.True(Shared(before, patched.GetDisplay(patched.ModelSpace)) >= before.Count - 12);
        }

        [Theory]
        [InlineData("T")]
        [InlineData("A")]
        public void TextToFront_PutsTheListInTheNewOrder_WithoutDrawingTheOthersAgain(string option)
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            DisplayList2 before = patched.GetDisplay(patched.ModelSpace);

            Both(patched, whole, s => Run(s, "TEXTTOFRONT", option));

            AssertAsRegen(patched, whole, patched.ModelSpace, "TEXTTOFRONT " + option);
            Assert.True(Shared(before, patched.GetDisplay(patched.ModelSpace)) >= before.Count - 12);
        }

        [Fact]
        public void DrawOrder_InTheFirstLayout_KeepsTheListOfModelSpace_AndOrdersTheLayoutLikeARegen()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            patched.CurrentSpace = Layout(patched);
            whole.CurrentSpace = Layout(whole);
            DisplayList2 model = patched.GetDisplay(patched.ModelSpace);
            DisplayList2 sheet = patched.GetDisplay(Layout(patched));
            string[] drawn = Layout(patched).Block.Select(e => e.Handle).ToArray();

            Both(patched, whole, s => Run(s, "DRAWORDER", new[] { drawn[0] }, Enter, "F"));

            Assert.Same(model, patched.GetDisplay(patched.ModelSpace));
            Assert.NotSame(sheet, patched.GetDisplay(Layout(patched)));
            AssertAsRegen(patched, whole, Layout(patched), "DRAWORDER in the layout");
            AssertAsRegen(patched, whole, patched.ModelSpace, "model space after it");
        }

        [Fact]
        public void DrawOrderInModelSpace_KeepsTheListOfTheLayoutToBePatchedForItsViewports()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();

            Both(patched, whole, s => Run(s, "DRAWORDER", new[] { Ln(5) }, Enter, "F"));

            AssertAsRegen(patched, whole, Layout(patched), "the layout");
            AssertAsRegen(patched, whole, patched.ModelSpace, "model space");
        }

        [Fact]
        public void UndoAndRedoOfDrawOrder_PutTheListBackInTheOrderTheDrawingHas()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();

            Both(patched, whole, s => Run(s, "DRAWORDER", new[] { Ln(5), Ci(0) }, Enter, "F"));
            AssertAsRegen(patched, whole, patched.ModelSpace, "front");

            Both(patched, whole, s => Run(s, "TEXTTOFRONT", "A"));
            AssertAsRegen(patched, whole, patched.ModelSpace, "texts to front");

            Both(patched, whole, s => Assert.True(s.Document.Undo()));
            AssertAsRegen(patched, whole, patched.ModelSpace, "undo texts");

            Both(patched, whole, s => Assert.True(s.Document.Undo()));
            AssertAsRegen(patched, whole, patched.ModelSpace, "undo front");

            Both(patched, whole, s => Assert.True(s.Document.Redo()));
            AssertAsRegen(patched, whole, patched.ModelSpace, "redo front");

            Both(patched, whole, s => Assert.True(s.Document.Redo()));
            AssertAsRegen(patched, whole, patched.ModelSpace, "redo texts");
        }

        [Fact]
        public void DrawOrder_OnADrawingWithNoTableYet_MakesTheTableAndOrdersTheListLikeARegen()
        {
            CadDocument patched = CadDocument.From(DxfDatabase.Parse(PlanText()), "pdo1.dxf");
            CadDocument whole = CadDocument.From(DxfDatabase.Parse(PlanText()), "pdo1.dxf");
            patched.GetDisplay(patched.ModelSpace);

            Both(patched, whole, s => Run(s, "DRAWORDER", new[] { Ln(1), Ln(20) }, Enter, "B"));

            Assert.NotNull(patched.Database.ModelSpace.DrawOrderTable);
            AssertAsRegen(patched, whole, patched.ModelSpace, "first table");
        }

        [Fact]
        public void DrawOrder_AfterSortentsHasLostItsBit_LeavesTheListInTheOrderOfTheRecords()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            patched.Database.SortEnts = 127 & ~16;
            whole.Database.SortEnts = 127 & ~16;
            patched.Regen();
            whole.Regen();

            Both(patched, whole, s => Run(s, "DRAWORDER", new[] { Ln(5) }, Enter, "F"));

            AssertAsRegen(patched, whole, patched.ModelSpace, "no order drawn");
        }

        [Fact]
        public void AMoveInADrawingWithADrawOrderTable_IsPatchedInPlace_AndKeepsTheOrder()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            DisplayList2 before = patched.GetDisplay(patched.ModelSpace);

            Both(patched, whole, s => Run(s, "MOVE", new[] { Ln(16) }, Enter, P(0, 0), P(3, 4)));

            DisplayList2 after = patched.GetDisplay(patched.ModelSpace);
            Assert.True(after.PatchedInPlace);
            Assert.False(ReferenceEquals(before, after));
            AssertAsRegen(patched, whole, patched.ModelSpace, "move");

            Both(patched, whole, s => Run(s, "MOVE", new[] { Ln(3), Tx(2) }, Enter, P(0, 0), P(-2, 1)));
            Assert.True(patched.GetDisplay(patched.ModelSpace).PatchedInPlace, "two of those the table orders");
            AssertAsRegen(patched, whole, patched.ModelSpace, "move of two at the back");
        }

        [Fact]
        public void AMoveAfterADrawOrder_IsPatchedInPlace_AndKeepsTheNewOrder()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();

            Both(patched, whole, s => Run(s, "DRAWORDER", new[] { Ln(5), Ci(0) }, Enter, "F"));
            patched.GetDisplay(patched.ModelSpace);

            Both(patched, whole, s => Run(s, "MOVE", new[] { Ln(5) }, Enter, P(0, 0), P(3, 4)));

            Assert.True(patched.GetDisplay(patched.ModelSpace).PatchedInPlace);
            AssertAsRegen(patched, whole, patched.ModelSpace, "move after draw order");
        }

        [Fact]
        public void ACopyAndAnErase_InADrawingWithADrawOrderTable_DrawAsARebuildDoes_TheCopyPatchedInPlace()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();

            Both(patched, whole, s => Run(s, "COPY", new[] { Ln(3) }, Enter, P(0, 0), P(5, 5), Enter));
            Assert.True(patched.GetDisplay(patched.ModelSpace).PatchedInPlace, "copy");
            AssertAsRegen(patched, whole, patched.ModelSpace, "copy");

            Both(patched, whole, s => Run(s, "ERASE", new[] { Ln(16), Ci(2) }, Enter));
            // An erase rewrites the draw order table record, so this one is rebuilt by the walk (still as a full rebuild would draw it).
            AssertAsRegen(patched, whole, patched.ModelSpace, "erase");

            Both(patched, whole, s => Run(s, "COPY", new[] { Ln(5), Ci(1) }, Enter, P(0, 0), P(5, 5), P(9, 9), Enter));
            Assert.True(patched.GetDisplay(patched.ModelSpace).PatchedInPlace, "copies");
            AssertAsRegen(patched, whole, patched.ModelSpace, "copies");
        }

        [Fact]
        public void AnEntityAddedBelowTheTopOfTheTable_IsNotPatchedInPlace_ButIsDrawnWhereTheTableSaysLikeARegen()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();

            // A line the table does not list, erased and brought back by OOPS to its place among the others, with a sort handle that is
            // not the top one.
            Both(patched, whole, s => Run(s, "ERASE", new[] { Ln(5) }, Enter));
            patched.GetDisplay(patched.ModelSpace);
            Both(patched, whole, s => Run(s, "OOPS"));

            Assert.False(patched.GetDisplay(patched.ModelSpace).PatchedInPlace);
            AssertAsRegen(patched, whole, patched.ModelSpace, "oops of an object below the top");
        }

        [Fact]
        public void AMoveAfterAnUndoOfADrawOrder_IsPatchedInPlaceAgain_AndKeepsTheOrderOfThatTable()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();

            Both(patched, whole, s => Run(s, "DRAWORDER", new[] { Ln(5) }, Enter, "B"));
            Both(patched, whole, s => Assert.True(s.Document.Undo()));
            AssertAsRegen(patched, whole, patched.ModelSpace, "undo");

            Both(patched, whole, s => Run(s, "MOVE", new[] { Ln(16) }, Enter, P(0, 0), P(3, 4)));

            Assert.True(patched.GetDisplay(patched.ModelSpace).PatchedInPlace);
            AssertAsRegen(patched, whole, patched.ModelSpace, "move after undo");
        }

        /// <summary>Makes the block of the objects as the Block Definition dialog would, with what is done to the objects.</summary>
        internal static void MakeBlock(
            CadCommandSession session,
            string name,
            CadBlockObjectAction action,
            bool redefine,
            params string[] handles
        )
        {
            void Answer(object sender, CadUiRequestEventArgs e)
            {
                if (e.Payload is CadBlockDefinitionRequest request)
                {
                    request.Name = name;
                    request.Objects = handles;
                    request.ObjectAction = action;
                    request.Redefine = redefine;
                    request.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            }

            session.UiRequested += Answer;
            Run(session, "BLOCK");
            session.UiRequested -= Answer;
        }

        [Fact]
        public void BlockRetain_OfANewName_KeepsEveryListOfTheDrawing()
        {
            CadDocument document = Open();
            DisplayList2 model = document.GetDisplay(document.ModelSpace);
            DisplayList2 sheet = document.GetDisplay(Layout(document));
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            MakeBlock(Session(document), "MADE", CadBlockObjectAction.Retain, false, Ln(5), Ln(6), Ci(1));

            Assert.True(document.Database.BlockTable.Has("MADE"));
            Assert.Same(model, document.GetDisplay(document.ModelSpace));
            Assert.Same(sheet, document.GetDisplay(Layout(document)));
            Assert.Same(index, document.GetPickIndex(document.ModelSpace));
        }

        [Fact]
        public void BlockConvertToBlockAndDelete_DrawOnlyWhatTheyChange_LikeARegen()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            DisplayList2 before = patched.GetDisplay(patched.ModelSpace);

            MakeBlock(Session(patched), "MADE", CadBlockObjectAction.ConvertToBlock, false, Ln(5), Ln(6), Ci(1));
            MakeBlock(Session(whole), "MADE", CadBlockObjectAction.ConvertToBlock, false, Ln(5), Ln(6), Ci(1));

            AssertAsRegen(patched, whole, patched.ModelSpace, "convert to block");
            Assert.True(Shared(before, patched.GetDisplay(patched.ModelSpace)) >= before.Count - 12);

            MakeBlock(Session(patched), "GONE", CadBlockObjectAction.Delete, false, Ln(7), Ci(2));
            MakeBlock(Session(whole), "GONE", CadBlockObjectAction.Delete, false, Ln(7), Ci(2));

            AssertAsRegen(patched, whole, patched.ModelSpace, "delete");

            Both(patched, whole, s => Assert.True(s.Document.Undo()));
            AssertAsRegen(patched, whole, patched.ModelSpace, "undo delete");

            Both(patched, whole, s => Assert.True(s.Document.Undo()));
            AssertAsRegen(patched, whole, patched.ModelSpace, "undo convert");

            Both(patched, whole, s => Assert.True(s.Document.Redo()));
            AssertAsRegen(patched, whole, patched.ModelSpace, "redo convert");
        }

        [Fact]
        public void BlockRetain_OfANameAnInsertAlreadyNames_DrawsTheInsertLikeARegen()
        {
            // An INSERT of a block the drawing has none of draws nothing; the block made under its name is what it draws.
            string text = Drawing(
                    Layer("Steel", 1),
                    string.Empty,
                    Line(0, 0, 10, 0, handle: "A1"),
                    Line(0, 5, 10, 5, handle: "A2"),
                    Insert("LATER", 100, 100, handle: "A3")
                )
                .ToText();
            CadDocument patched = CadDocument.From(DxfDatabase.Parse(text), "later.dxf");
            CadDocument whole = CadDocument.From(DxfDatabase.Parse(text), "later.dxf");
            int empty = patched.GetDisplay(patched.ModelSpace).Count;

            MakeBlock(Session(patched), "LATER", CadBlockObjectAction.Retain, false, "A1", "A2");
            MakeBlock(Session(whole), "LATER", CadBlockObjectAction.Retain, false, "A1", "A2");

            Assert.True(patched.GetDisplay(patched.ModelSpace).Count > empty, "the insert draws the block now");
            AssertAsRegen(patched, whole, patched.ModelSpace, "a block under the name of an insert");
        }

        [Fact]
        public void BlockRedefine_OfABlockInserted_DrawsItsInsertsAgain_LikeARegen()
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            DisplayList2 before = patched.GetDisplay(patched.ModelSpace);

            MakeBlock(Session(patched), "BOX", CadBlockObjectAction.Retain, true, Ln(5), Ln(6));
            MakeBlock(Session(whole), "BOX", CadBlockObjectAction.Retain, true, Ln(5), Ln(6));

            AssertAsRegen(patched, whole, patched.ModelSpace, "a block defined again");
            Assert.NotEqual(before.Count, patched.GetDisplay(patched.ModelSpace).Count);
        }

        /// <summary>
        /// A drawing of R2013: 12 lines in a row, the 4th and 8th on layer Steel, the 6th sent to the back by a draw order table.
        /// </summary>
        private static string TwelveLines(out string[] handles)
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel" });

            for (int i = 0; i < 12; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(i * 20, 0, 0), new GeoPoint3(i * 20 + 15, 10 + i, 0))
                    {
                        Layer = i == 3 || i == 7 ? "Steel" : "0",
                    }
                );
            }

            handles = db.ModelSpace.Select(e => e.Handle).ToArray();
            db.ModelSpace.CreateDrawOrderTable().MoveToBottom(new DxfEntity[] { db.ModelSpace.ElementAt(5) });
            return db.ToText();
        }

        /// <summary>The two drawings of a text, the first with its model space drawn and the handles of its entities looked for.</summary>
        private static (CadDocument Patched, CadDocument Whole) Twins(string text, string[] handles)
        {
            CadDocument patched = CadDocument.From(DxfDatabase.Parse(text), "twin.dxf");
            CadDocument whole = CadDocument.From(DxfDatabase.Parse(text), "twin.dxf");
            patched.GetDisplay(patched.ModelSpace);
            patched.FindEntity(handles[0]);
            return (patched, whole);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(5)]
        [InlineData(8)]
        [InlineData(10)]
        public void AnEntityBroughtBackByOops_ToItsPlaceInTheBlock_IsNotTakenForOneAddedAtTheEnd(int which)
        {
            // Entity 5 is listed in the table, the others are not; 11 is the last of the block.
            string text = TwelveLines(out string[] h);
            (CadDocument patched, CadDocument whole) = Twins(text, h);

            Both(patched, whole, s => Run(s, "ERASE", new[] { h[which] }, Enter));
            patched.GetDisplay(patched.ModelSpace);
            Both(patched, whole, s => Run(s, "OOPS"));

            Assert.False(
                patched.GetDisplay(patched.ModelSpace).PatchedInPlace,
                "an entity put back is drawn by the walk"
            );
            AssertAsRegen(patched, whole, patched.ModelSpace, "oops");
        }

        [Fact]
        public void AnEntityBroughtBackAtTheEndOfTheBlock_IsDrawnLikeARegen()
        {
            string text = TwelveLines(out string[] h);
            (CadDocument patched, CadDocument whole) = Twins(text, h);

            Both(patched, whole, s => Run(s, "ERASE", new[] { h[11] }, Enter));
            patched.GetDisplay(patched.ModelSpace);
            Both(patched, whole, s => Run(s, "OOPS"));

            AssertAsRegen(patched, whole, patched.ModelSpace, "oops of the last entity");
        }

        [Fact]
        public void AnEntityErasedAndBroughtBackByEntdel_IsDrawnWhereItStoodLikeARegen()
        {
            LispApplication.Reset();

            try
            {
                string text = TwelveLines(out string[] h);
                (CadDocument patched, CadDocument whole) = Twins(text, h);
                string form = "!(setq e (handent \"" + h[8] + "\"))";

                Both(patched, whole, s => s.Feed(form));
                Both(patched, whole, s => s.Feed("!(entdel e)"));
                AssertAsRegen(patched, whole, patched.ModelSpace, "entdel");
                Both(patched, whole, s => s.Feed("!(entdel e)"));

                AssertAsRegen(patched, whole, patched.ModelSpace, "entdel again");
            }
            finally
            {
                LispApplication.Reset();
            }
        }

        [Fact]
        public void TwoEntitiesOfOneHandle_ByALayerChange_DrawEachItsOwnGeometry()
        {
            string text = TwelveLines(out string[] h);

            // The 8th line takes the handle of the 4th: both are on layer Steel.
            string twice = text.Replace("\n  5\n" + h[7] + "\n", "\n  5\n" + h[3] + "\n");
            Assert.NotEqual(text, twice);
            (CadDocument patched, CadDocument whole) = Twins(twice, h);

            Both(patched, whole, s => Run(s, "-LAYER", "C", "1", "Steel", Enter));

            Assert.False(
                patched.GetDisplay(patched.ModelSpace).PatchedInPlace,
                "two runs of a handle are not told apart"
            );
            AssertAsRegen(patched, whole, patched.ModelSpace, "layer colour");
        }

        [Fact]
        public void ALayerChange_InADrawingWithADrawOrderTable_IsPatchedInPlace_AndEqualsARegen()
        {
            string text = TwelveLines(out string[] h);
            (CadDocument patched, CadDocument whole) = Twins(text, h);

            Both(patched, whole, s => Run(s, "-LAYER", "C", "1", "Steel", Enter));

            Assert.True(patched.GetDisplay(patched.ModelSpace).PatchedInPlace);
            AssertAsRegen(patched, whole, patched.ModelSpace, "layer colour");
        }

        [Fact]
        public void BlockRetain_OfANameADimensionNames_DrawsTheDimensionAgain_LikeARegen()
        {
            const string dimension =
                "0\nDIMENSION\n5\nD1\n8\n0\n2\nLATERD\n10\n0.0\n20\n0.0\n30\n0.0\n11\n50.0\n21\n10.0\n31\n0.0\n70\n0\n"
                + "13\n0.0\n23\n0.0\n33\n0.0\n14\n100.0\n24\n0.0\n34\n0.0\n";
            string text = Drawing(
                    string.Empty,
                    string.Empty,
                    Line(0, 0, 10, 0, handle: "A1"),
                    Line(0, 5, 10, 5, handle: "A2"),
                    dimension
                )
                .ToText();
            CadDocument patched = CadDocument.From(DxfDatabase.Parse(text), "dim.dxf");
            CadDocument whole = CadDocument.From(DxfDatabase.Parse(text), "dim.dxf");
            int empty = patched.GetDisplay(patched.ModelSpace).Count;

            MakeBlock(Session(patched), "LATERD", CadBlockObjectAction.Retain, false, "A1", "A2");
            MakeBlock(Session(whole), "LATERD", CadBlockObjectAction.Retain, false, "A1", "A2");

            Assert.True(patched.GetDisplay(patched.ModelSpace).Count > empty, "the dimension draws the block now");
            AssertAsRegen(patched, whole, patched.ModelSpace, "a block under the name of a dimension's picture");
        }

        /// <summary>Sequences of edits, undos and draw order changes on a drawing with a table, each compared with a regeneration after every step.</summary>
        [Fact]
        public void EveryStepOfTwoHundredSequences_OfEditsUndosAndDrawOrders_DrawsLikeARegen()
        {
            string text = TwelveLines(out string[] first);
            var summary = new List<string>();

            for (int seed = 1; seed <= 200; seed++)
            {
                (CadDocument patched, CadDocument whole) = Twins(text, first);
                var random = new Random(seed);
                var log = new List<string>();

                for (int step = 0; step < 20; step++)
                {
                    string[] alive = patched.ModelSpace.Block.Select(e => e.Handle).ToArray();
                    string pick = alive[random.Next(alive.Length)];
                    string other = alive[random.Next(alive.Length)];
                    int operation = random.Next(11);
                    Action<CadCommandSession> command;
                    string name;

                    switch (operation)
                    {
                        case 0:
                            name = "MOVE " + pick;
                            command = s => Run(s, "MOVE", new[] { pick }, Enter, P(0, 0), P(1, 2));
                            break;
                        case 1:
                            name = "COPY " + pick;
                            command = s => Run(s, "COPY", new[] { pick }, Enter, P(0, 0), P(3, 1), Enter);
                            break;
                        case 2:
                            name = "ERASE " + pick;
                            command = s => Run(s, "ERASE", new[] { pick }, Enter);
                            break;
                        case 3:
                        case 4:
                            name = "OOPS";
                            command = s => Run(s, "OOPS");
                            break;
                        case 5:
                            name = "DRAWORDER F " + pick;
                            command = s => Run(s, "DRAWORDER", new[] { pick }, Enter, "F");
                            break;
                        case 6:
                            name = "DRAWORDER B " + pick;
                            command = s => Run(s, "DRAWORDER", new[] { pick }, Enter, "B");
                            break;
                        case 7:
                            name = "DRAWORDER A " + pick + " over " + other;
                            command = s => Run(s, "DRAWORDER", new[] { pick }, Enter, "A", new[] { other }, Enter);
                            break;
                        case 8:
                            name = "U";
                            command = s => s.Document.Undo();
                            break;
                        case 9:
                            name = "REDO";
                            command = s => s.Document.Redo();
                            break;
                        default:
                            string colour = (1 + random.Next(7)).ToString(CultureInfo.InvariantCulture);
                            name = "-LAYER C " + colour;
                            command = s => Run(s, "-LAYER", "C", colour, "Steel", Enter);
                            break;
                    }

                    Both(patched, whole, command);
                    log.Add(name);

                    try
                    {
                        AssertAsRegen(patched, whole, patched.ModelSpace, "step " + step);
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException(
                            "seed " + seed + ": " + string.Join(" | ", log) + "\n" + ex.Message,
                            ex
                        );
                    }
                }
            }
        }
    }
}
