using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The Block Editor and the undo budget (E4-U01), and -BLOCK of the block the editor has open (E4-23): the drawings the
    /// undo list holds are let go of inside BEDIT as outside it, and BCLOSE Discard still reads the drawing back.
    /// </summary>
    public class BlockEditorUndoTrimTests
    {
        /// <summary>A metric drawing with the block DOOR (a sill 900 long) placed once.</summary>
        private static CadDocument Doors()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var door = new DxfBlockTableRecord { Name = "DOOR", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(door);
            door.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(900, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), door));
            return CadDocument.From(database, "doors.dxf");
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static int Lines(CadDocument document, string block) =>
            document.Database.BlockTable[block].Count(e => e is DxfLine && !e.IsErased);

        private static void DrawLines(CadCommandSession session, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Run(session, "LINE", P(0, 10 * (i + 1)), P(100, 10 * (i + 1)), Enter);
            }
        }

        [Fact]
        public void TwelveLinesInTheBlockEditorUnderABudgetOfOne_LeaveFewDrawingsKept()
        {
            CadDocument document = Doors();
            document.UndoBudget = 1;
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");

            DrawLines(session, 12);

            Assert.Equal(13, Lines(document, "DOOR"));
            Assert.True(document.KeptStateCount <= 4, "kept " + document.KeptStateCount);
        }

        [Fact]
        public void BCloseDiscardAfterTheBudgetLetGoOfTheStates_ReadsTheBlockBackAsItWas()
        {
            CadDocument document = Doors();
            document.UndoBudget = 1;
            string start = document.Database.ToText();
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");

            DrawLines(session, 12);
            Run(session, "BCLOSE", "D");

            Assert.Null(document.BlockEditor);
            Assert.Equal(1, Lines(document, "DOOR"));
            Assert.Equal(start, document.Database.ToText());
        }

        [Fact]
        public void BCloseDiscardOfABlockSavedThenEditedMore_ReadsBackTheSavedBlock()
        {
            CadDocument document = Doors();
            document.UndoBudget = 1;
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");

            DrawLines(session, 3);
            Run(session, "BSAVE");
            DrawLines(session, 9);
            Assert.Equal(13, Lines(document, "DOOR"));
            Run(session, "BCLOSE", "D");

            Assert.Null(document.BlockEditor);
            Assert.Equal(4, Lines(document, "DOOR"));
        }

        [Fact]
        public void BCloseDiscardOfANewBlock_AfterTheBudgetLetGoOfTheStates_LeavesNoBlock()
        {
            CadDocument document = Doors();
            document.UndoBudget = 1;
            CadCommandSession session = Start(document, "-BEDIT", "NEWBLK");

            DrawLines(session, 12);
            Run(session, "BCLOSE", "D");

            Assert.Null(document.BlockEditor);
            Assert.False(document.Database.BlockTable.Has("NEWBLK"));
        }

        [Fact]
        public void BCloseSaveAfterTheBudgetLetGoOfTheStates_KeepsEveryLine()
        {
            CadDocument document = Doors();
            document.UndoBudget = 1;
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");

            DrawLines(session, 12);
            Run(session, "BCLOSE", "S");

            Assert.Null(document.BlockEditor);
            Assert.Equal(13, Lines(document, "DOOR"));
        }

        [Fact]
        public void StepsAfterBCloseSave_CanBeUndone_WhereTheBudgetLetGoOfTheEditorsSteps()
        {
            CadDocument document = Doors();
            document.UndoBudget = 1;
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");

            DrawLines(session, 12);
            Run(session, "BCLOSE", "S");
            Run(session, "CIRCLE", P(500, 500), "10");
            Assert.Single(All<DxfCircle>(document.ModelSpace));

            Assert.True(document.CanUndo);
            Run(session, "U");
            Assert.Empty(All<DxfCircle>(document.ModelSpace));
        }

        [Fact]
        public void UndoAfterBCloseSave_BringsBackTheBlockAsItWasBeforeBEdit_WhereTheBudgetTrimmedTheSession()
        {
            CadDocument document = Doors();
            document.UndoBudget = 1;
            string start = document.Database.ToText();
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");

            DrawLines(session, 12);
            Run(session, "BCLOSE", "S");
            Assert.Equal(13, Lines(document, "DOOR"));

            Assert.True(document.CanUndo);
            Run(session, "U");
            Assert.Equal(1, Lines(document, "DOOR"));
            Assert.Equal(start, document.Database.ToText());
        }

        [Fact]
        public void UndoAfterBCloseSave_OfTwoLines_BringsBackTheBlock()
        {
            CadDocument document = Doors();
            document.UndoBudget = 1;
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");

            DrawLines(session, 2);
            Run(session, "BCLOSE", "S");

            Assert.True(document.CanUndo);
            Run(session, "U");
            Assert.Equal(1, Lines(document, "DOOR"));
        }

        [Fact]
        public void UndoAfterBSaveThenBCloseDiscard_BringsBackTheBlockAsItWasBeforeBEdit()
        {
            CadDocument document = Doors();
            document.UndoBudget = 1;
            string start = document.Database.ToText();
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");

            DrawLines(session, 3);
            Run(session, "BSAVE");
            DrawLines(session, 9);
            Run(session, "BCLOSE", "D");
            Assert.Equal(4, Lines(document, "DOOR"));

            Assert.True(document.CanUndo);
            Run(session, "U");
            Assert.Equal(1, Lines(document, "DOOR"));
            Assert.Equal(start, document.Database.ToText());
        }

        [Fact]
        public void UndoAfterBSaveThenBCloseSave_BringsBackTheBlockAsItWasBeforeBEdit()
        {
            CadDocument document = Doors();
            document.UndoBudget = 1;
            string start = document.Database.ToText();
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");

            DrawLines(session, 3);
            Run(session, "BSAVE");
            DrawLines(session, 9);
            Run(session, "BCLOSE", "S");
            Assert.Equal(13, Lines(document, "DOOR"));

            Run(session, "U");
            Assert.Equal(start, document.Database.ToText());
        }

        [Fact]
        public void UndoAfterBSaveAsThenBClose_BringsBackTheDrawingAsItWasBeforeBEdit()
        {
            CadDocument document = Doors();
            document.UndoBudget = 1;
            string start = document.Database.ToText();
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");

            DrawLines(session, 12);
            Run(session, "BSAVEAS", "DOOR_OPEN");
            Run(session, "BCLOSE");
            Assert.Equal(13, Lines(document, "DOOR_OPEN"));

            Assert.True(document.CanUndo);
            Run(session, "U");
            Assert.Equal(start, document.Database.ToText());
        }

        [Fact]
        public void ARefEditUnderABudgetOfOne_IsDiscardedAndUndoneAsBefore()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(5, 0), Enter);
            DxfLine inside = Assert.Single(All<DxfLine>(document.ModelSpace));
            Run(session, "-BLOCK", "BLK", P(0, 0), new[] { inside.Handle }, Enter);
            Run(session, "-INSERT", "BLK", P(0, 50), "1", "1", "0");
            Run(session, "LINE", P(0, 100), P(10, 100), Enter);
            Run(session, "LINE", P(0, 110), P(10, 110), Enter);
            document.UndoBudget = 1;
            string before = document.Database.ToText();

            Run(session, "-REFEDIT", P(2, 50), "O", "A", "N");
            Assert.NotNull(document.RefEdit);

            for (int i = 0; i < 6; i++)
            {
                Run(session, "CIRCLE", P(300 + 30 * i, 0), "5");
            }

            Run(session, "REFCLOSE", "D");

            Assert.Null(document.RefEdit);
            Assert.Equal(1, Lines(document, "BLK"));
            Assert.Empty(All<DxfCircle>(document.ModelSpace));
            Assert.True(document.CanUndo);
            Run(session, "U");
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void BlockOfTheNameOfTheBlockTheEditorHasOpen_IsRefused_AndTheEditorIsLeftAlone()
        {
            CadDocument document = Doors();
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");
            Run(session, "LINE", P(0, 50), P(100, 50), Enter);
            string handle = All<DxfLine>(document.CurrentSpace).Last().Handle;

            Run(session, "-BLOCK", "DOOR");

            Assert.DoesNotContain(session.History, line => line.Contains("hold a null"));
            Assert.Contains(session.History, line => line.Contains("DOOR") && line.Contains("cannot be redefined"));
            Assert.False(session.IsRunning);
            Assert.NotNull(document.BlockEditor);
            Assert.Equal(2, Lines(document, "DOOR"));
            Assert.NotNull(document.FindEntity(handle));
        }

        [Fact]
        public void BlockOfAnotherNameInTheBlockEditor_IsStillMade()
        {
            CadDocument document = Doors();
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");
            Run(session, "LINE", P(0, 50), P(100, 50), Enter);
            string handle = All<DxfLine>(document.CurrentSpace).Last().Handle;

            Run(session, "-BLOCK", "FRAME", P(0, 0), new[] { handle }, Enter);

            Assert.True(document.Database.BlockTable.Has("FRAME"));
        }
    }
}
