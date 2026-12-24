using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// U, UNDO n and UNDO Back at a group UNDO BEgin has left open, and the empty group, as AutoCAD 2021's console has them (fed
    /// through its standard input, UNDOCTL and UNDOMARKS read between): nothing from before the group is taken back and two lines
    /// say why, a REDO after a U that took nothing is refused, and a BEgin and End with nothing between them is a step of U.
    /// </summary>
    public class UndoOpenGroupTests
    {
        private const string Start = "Start of Group encountered.";
        private const string Must = "Must enter UNDO END to go back further.";
        private const string Late = "REDO must immediately follow the U or UNDO command.";

        /// <summary>A plan with A1 erased before UNDO BEgin and A2 erased in the open group.</summary>
        private static CadCommandSession InAGroup(CadDocument document)
        {
            CadCommandSession session = Session(document);
            Run(session, "E", new[] { "A1" }, Enter);
            Run(session, "UNDO", "BE");
            Run(session, "E", new[] { "A2" }, Enter);
            return session;
        }

        private static string Var(CadCommandSession session, string name) =>
            LispEntityTests.Value(session, "(getvar \"" + name + "\")");

        private static string[] Tail(CadCommandSession session, int count) =>
            session.History.Skip(session.History.Count - count).ToArray();

        [Fact]
        public void UAtTheStartOfAnOpenGroup_TakesNothing_AndSaysTheGroupMustBeEnded()
        {
            CadDocument document = Plan();
            CadCommandSession session = InAGroup(document);
            Run(session, "U");

            Run(session, "U");
            Run(session, "U");

            Assert.Equal(new[] { Start, Must }, Tail(session, 2));
            Assert.Null(document.FindEntity("A1"));
            Assert.NotNull(document.FindEntity("A2"));
            Assert.True(document.HasStepsToUndo);

            // AutoCAD 2021: the line undone before is not put again past a U that took nothing.
            Run(session, "REDO");

            Assert.Equal(Late, session.History.Last());

            Run(session, "UNDO", "E", "U");
            Assert.Equal("GROUP", session.History.Last());
            Run(session, "U");
            Assert.NotNull(document.FindEntity("A1"));
        }

        [Fact]
        public void AGroupBegunBeforeAnyStep_StillAnswersCtrlZ()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            Run(session, "UNDO", "BE");

            Assert.True(document.HasStepsToUndo);
            Run(session, "U");

            Assert.Equal(new[] { Start, Must }, Tail(session, 2));
        }

        [Fact]
        public void UndoANumberPastTheStartOfAnOpenGroup_TakesTheGroupsSteps_AndRedoPutsThemAgain()
        {
            CadDocument document = Plan();
            CadCommandSession session = InAGroup(document);
            Run(session, "E", new[] { "A3" }, Enter);

            Run(session, "UNDO", "5");

            Assert.Equal(new[] { "ERASE ERASE", Start, Must }, Tail(session, 3));
            Assert.Null(document.FindEntity("A1"));
            Assert.NotNull(document.FindEntity("A2"));
            Assert.NotNull(document.FindEntity("A3"));

            Run(session, "REDO");

            Assert.Equal(new[] { "ERASE ERASE", "Everything has been redone" }, Tail(session, 2));
            Assert.Null(document.FindEntity("A3"));
        }

        [Fact]
        public void UndoBackInAnOpenGroup_StopsAtItsStart_AndTheMarkBeforeItStays()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            Run(session, "UNDO", "M");
            Run(session, "UNDO", "BE");
            Run(session, "E", new[] { "A2" }, Enter);

            Run(session, "UNDO", "B");

            Assert.Equal(new[] { "ERASE", Start, Must }, Tail(session, 3));
            Assert.NotNull(document.FindEntity("A2"));
            Assert.Equal("1", Var(session, "UNDOMARKS"));

            // No "This will undo everything" is asked inside a group, mark or none.
            Run(session, "UNDO", "B");

            Assert.Equal(new[] { Start, Must }, Tail(session, 2));

            Run(session, "UNDO", "E");
            Run(session, "UNDO", "B");

            Assert.Equal(new[] { "GROUP", "Mark encountered" }, Tail(session, 2));
            Assert.Equal("0", Var(session, "UNDOMARKS"));
        }

        [Fact]
        public void AMarkSetInAnOpenGroup_IsNotCountedByUndoMarks_AndUndoBackStopsAtIt()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            Run(session, "UNDO", "BE");
            Run(session, "UNDO", "M");

            Assert.Equal("0", Var(session, "UNDOMARKS"));

            Run(session, "E", new[] { "A2" }, Enter);
            Run(session, "UNDO", "B");

            Assert.Equal(new[] { "ERASE", "Mark encountered" }, Tail(session, 2));
            Assert.NotNull(document.FindEntity("A2"));
        }

        [Fact]
        public void ABeginAndEndWithNothingBetween_AreAStepOfU_AndRedo()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            Run(session, "E", new[] { "A1" }, Enter);
            Run(session, "UNDO", "BE");
            Run(session, "UNDO", "E");

            Run(session, "U");

            Assert.Equal("GROUP", session.History.Last());
            Assert.Null(document.FindEntity("A1"));

            Run(session, "REDO");

            Assert.Equal(new[] { "GROUP", "Everything has been redone" }, Tail(session, 2));
            Run(session, "U", "U");
            Assert.NotNull(document.FindEntity("A1"));
        }

        [Fact]
        public void RedoAfterUOfAGroupWithAStepUndoneInIt_BringsTheGroupAlone()
        {
            CadDocument document = Plan();
            CadCommandSession session = InAGroup(document);
            Run(session, "E", new[] { "A3" }, Enter);
            Run(session, "U");
            Run(session, "UNDO", "E", "U");

            Assert.Equal("GROUP ERASE", session.History.Last());
            Run(session, "REDO");

            Assert.Equal(new[] { "GROUP ERASE", "Everything has been redone" }, Tail(session, 2));
            Assert.Null(document.FindEntity("A2"));
            Assert.NotNull(document.FindEntity("A3"));
        }

        [Fact]
        public void AGroupAllOfWhoseStepsWereUndone_IsStillAStepOfU()
        {
            CadDocument document = Plan();
            CadCommandSession session = InAGroup(document);
            Run(session, "U");
            Run(session, "UNDO", "E", "U");

            Assert.Equal("GROUP", session.History.Last());
            Assert.Null(document.FindEntity("A1"));
        }

        [Fact]
        public void ARoutineThatFailsInItsGroup_LeavesItOpen_AndUStopsAtItsStart()
        {
            CadDocument document = Plan();
            CadCommandSession session = InAGroup(document);
            Run(session, "(progn (command \"_.ERASE\" (handent \"A3\") \"\") (/ 1 0))");

            Run(session, "U", "U");
            Run(session, "(command \"_.U\")");

            Assert.Contains(Start, session.History);
            Assert.Null(document.FindEntity("A1"));
            Assert.NotNull(document.FindEntity("A2"));
            Assert.NotNull(document.FindEntity("A3"));
        }
    }
}
