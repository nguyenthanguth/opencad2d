using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A command that ends having changed nothing, or that Esc ended, is an undo step as AutoCAD 2021 makes it (fault AC-02 of the
    /// audit): U takes it back and writes its name, the edits of the command before it stay, and it holds no edit, leaves the
    /// drawing as modified as it was and saves nothing. The expected values are those of AutoCAD 2021's accoreconsole read through
    /// stdin (probes e2, e5 of the audit and p1, p2, c1 to c12, l1 to l10, g1 of <c>scratch/ac2</c>), marked <c>AutoCAD 2021</c>.
    /// </summary>
    public sealed class EmptyUndoStepTests : IDisposable
    {
        // Ends a routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Start(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = GeometryHelper.Tolerance.Default;
            return session;
        }

        // The last line the session wrote.
        private static string Said(CadCommandSession session) => session.History[session.History.Count - 1].TrimEnd();

        // The line before the last.
        private static string SaidBefore(CadCommandSession session) =>
            session.History[session.History.Count - 2].TrimEnd();

        private static int Count(CadDocument document) => document.ModelSpace.Block.Count(e => !e.IsErased);

        private static void Dist(CadCommandSession session) => Run(session, "DIST", P(0, 0), P(3, 4));

        [Fact]
        public void UAfterALineACircleADistAndACancelledList_TakesBackTheListThenTheDist_AndKeepsBothObjects()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "CIRCLE", P(50, 50), "5");
            Dist(session);
            Run(session, "LIST", Esc);

            // AutoCAD 2021 (audit e2): LINE, CIRCLE, DIST, LIST, U, U prints "LIST" then "DIST" and keeps both objects. Ours wrote
            // CIRCLE then LINE and emptied the drawing.
            Run(session, "U");
            Assert.Equal("LIST", Said(session));
            Assert.Equal(2, Count(document));
            Run(session, "U");
            Assert.Equal("DIST", Said(session));
            Assert.Equal(2, Count(document));
            Run(session, "U");
            Assert.Equal("CIRCLE", Said(session));
            Assert.Equal(1, Count(document));
        }

        [Fact]
        public void ACancelledPline_IsTheStepU_TakesBack_AndTheLayerMadeBeforeStays()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            Run(session, "-LAYER", "M", "X1", Enter);
            Assert.True(document.Database.LayerTable.Has("X1"));
            Run(session, "PLINE", P(0, 0), Esc);

            // AutoCAD 2021 (audit e5): U after the cancelled PLINE says PLINE and the layer made by -LAYER stays. Ours undid -LAYER.
            Run(session, "U");
            Assert.Equal("PLINE", Said(session));
            Assert.True(document.Database.LayerTable.Has("X1"));
            Run(session, "U");
            Assert.Equal("-LAYER", Said(session));
            Assert.False(document.Database.LayerTable.Has("X1"));
        }

        [Fact]
        public void TheStepOfACommandThatChangedNothing_HoldsNoEdit_AndMarksNothingModified()
        {
            CadDocument document = Plan();
            CadCommandSession session = Start(document);
            Assert.False(document.IsModified);

            Dist(session);
            Run(session, "ID", P(1, 1));
            Run(session, "LIST", Esc);

            // AutoCAD 2021 (p1, d1 to d3): ID, LIST cancelled and the others leave DBMOD at 0, and so does the U that takes them back.
            Assert.True(document.CanUndo);
            Assert.True(document.NextUndo.IsEmpty);
            Assert.Equal("LIST", document.NextUndo.Name);
            Assert.False(document.IsModified);
            Run(session, "U");
            Assert.False(document.IsModified);
            Run(session, "REDO");
            Assert.False(document.IsModified);
            Assert.True(document.NextUndo.IsEmpty);
        }

        [Fact]
        public void TheStepOfACommandThatChangedNothing_SavesNothing_AndReadsNoDrawingToTakeBack()
        {
            CadDocument document = Plan();
            CadCommandSession session = Start(document);
            Run(session, "LINE", P(0, -300), P(10, -300), Enter);
            Run(session, "ID", P(1, 1));
            CadDocument.KeptState kept = document.NewestKept;
            int keptStates = document.KeptStateCount;
            int position = document.UndoPosition;
            DxfDatabase database = document.Database;

            for (int i = 0; i < 20; i++)
            {
                Dist(session);
            }

            // No drawing is saved or packed for the steps, which share the one kept before them.
            Assert.Equal(position + 20, document.UndoPosition);
            Assert.Same(kept, document.NewestKept);
            Assert.Equal(keptStates, document.KeptStateCount);
            Assert.Same(database, document.Database);

            // Taking the steps back reads no drawing either.
            for (int i = 0; i < 20; i++)
            {
                Run(session, "U");
                Assert.Equal("DIST", Said(session));
            }

            Assert.Same(database, document.Database);
            Assert.Equal(position, document.UndoPosition);
        }

        [Fact]
        public void ACommandOfATransparentOneInsideIt_IsOneStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            int position = document.UndoPosition;

            // AutoCAD 2021 (b2 tLINEid, tLINEzoom): a transparent command inside LINE is no step of its own.
            Run(session, "LINE", P(0, 0), "'ID", P(1, 1), P(10, 0), Enter);

            Assert.Equal(position + 1, document.UndoPosition);
            Assert.Equal("LINE", document.NextUndo.Name);
            Assert.False(document.NextUndo.IsEmpty);
        }

        [Fact]
        public void UUndoAndRedo_MakeNoStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            int position = document.UndoPosition;

            // AutoCAD 2021 (b1 REDOn): U, UNDO and REDO are not steps of the list.
            Run(session, "U");
            Run(session, "REDO");
            Run(session, "UNDO", "1");
            Run(session, "REDO");

            Assert.Equal(position, document.UndoPosition);
            Assert.Equal("LINE", document.NextUndo.Name);
        }

        [Fact]
        public void AnUnknownCommand_AndOneRefusedAsItStarts_MakeNoStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            int position = document.UndoPosition;

            // AutoCAD 2021 (p2 FOO, b1 MSPACE and PSPACE on the Model tab): not taken as commands run.
            Run(session, "FOO");
            Run(session, "MSPACE");

            Assert.Equal(position, document.UndoPosition);
            Assert.False(document.CanUndo);
        }

        [Theory]
        [InlineData("MSPACE")]
        [InlineData("CHSPACE")]
        [InlineData("(command \"MVIEW\")")]
        public void ACommandRefusedAsItStarts_LeavesTheStepsUndoneToBeRedone(string typed)
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "U");

            // AutoCAD 2021: after U, "** Command not allowed in Model Tab **" leaves REDO to bring the line back.
            Run(session, typed);
            Run(session, "REDO");

            Assert.Equal("Everything has been redone", Said(session));
            Assert.Equal(1, Count(document));
        }

        [Fact]
        public void AnEmptyStep_IsPutAgainByRedo_WithTheWordsOfAStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Dist(session);

            // AutoCAD 2021 (c5): REDO after the U of DIST writes DIST and "Everything has been redone".
            Run(session, "U");
            Assert.Equal("DIST", Said(session));
            Run(session, "REDO");
            Assert.Equal("Everything has been redone", Said(session));
            Assert.Equal("DIST", SaidBefore(session));
            Run(session, "U");
            Assert.Equal("DIST", Said(session));
            Run(session, "U");
            Assert.Equal("LINE", Said(session));
        }

        [Fact]
        public void ACommandThatChangedNothing_ForgetsTheStepsUndone_AsAnyCommandDoes()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "U");

            // AutoCAD 2021 (c8, c11, c12): a DIST that Esc ended, an -EXPORT, an OFFSET: REDO then says "Nothing to redo".
            Run(session, "DIST", Esc);
            Run(session, "REDO");

            Assert.Equal("Nothing to redo", Said(session));
            Assert.Equal(0, Count(document));
        }

        [Fact]
        public void UndoWithANumber_CountsTheStepsOfNoEdits()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "CIRCLE", P(50, 50), "5");
            Dist(session);
            Run(session, "ID", P(1, 1));

            // AutoCAD 2021 (c7): UNDO 2 writes "ID DIST" and keeps both objects.
            Run(session, "UNDO", "2");

            Assert.Equal("ID DIST", Said(session));
            Assert.Equal(2, Count(document));
        }

        [Fact]
        public void AGroupOfUndoBeginAndEnd_HoldsTheStepsOfNoEdits_AndIsTakenBackWithThem()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "UNDO", "BE");
            Dist(session);
            Run(session, "ID", P(1, 1));
            Run(session, "UNDO", "E");

            // AutoCAD 2021 (c4): U takes the group "GROUP ID DIST", and the line before it stays.
            Run(session, "U");
            Assert.Equal("GROUP ID DIST", Said(session));
            Assert.Equal(1, Count(document));
            Run(session, "U");
            Assert.Equal("LINE", Said(session));
            Assert.Equal(0, Count(document));
        }

        [Fact]
        public void UnderUndoControlOne_ADistIsTheOneStepKept_AndTheLineBeforeItCannotBeTakenBack()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            Run(session, "UNDO", "C", "O");
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Dist(session);

            // AutoCAD 2021 (c1, v2): the DIST is the last step, so U takes it back and the line stays.
            Run(session, "U");

            Assert.Equal("Everything has been undone", Said(session));
            Assert.Equal("DIST", SaidBefore(session));
            Assert.Equal(1, Count(document));
        }

        [Fact]
        public void ARoutineThatRunsACommandThatChangedNothing_LeavesItsGroupOpen()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            session.Feed("(defun c:te () (command \"DIST\" \"0,0\" \"1,1\") (princ))");
            session.Feed("(defun c:tn () (princ))");
            Run(session, "TE");
            Run(session, "TN");

            // AutoCAD 2021's console: U writes "TE" and takes the word alone, so REDO has nothing; the next U writes "GROUP".
            // TN, run after it, is no step.
            Run(session, "U");
            Assert.Equal("TE", Said(session));
            Run(session, "REDO");
            Assert.Equal("Nothing to redo", Said(session));
            Run(session, "U");
            Assert.Equal("GROUP", Said(session));
            Run(session, "U");
            Assert.Equal("Everything has been undone", Said(session));
        }

        [Fact]
        public void ACommandTypedAsAForm_LeavesItsGroupOpen()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            int position = document.UndoPosition;

            // AutoCAD 2021's console: (command "ID" "2,2") typed is one step, U writes "(Lisp Expression)" and the next U
            // "GROUP"; (princ "x") is none.
            session.Feed("(princ \"x\")");
            Assert.Equal(position, document.UndoPosition);
            session.Feed("(command \"ID\" \"2,2\")");
            Assert.Equal(position + 1, document.UndoPosition);
            Run(session, "U");
            Assert.Equal("(Lisp Expression)", Said(session));
            Run(session, "U");
            Assert.Equal("GROUP", Said(session));
            Run(session, "U");

            Assert.Equal("Everything has been undone", Said(session));
        }

        [Fact]
        public void AFormTypedAfterARegen_JoinsItsStepOfNoEdits_AsAutoCadJoinsIt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            session.Feed("(entmake (list '(0 . \"LINE\") (list 10 0.0 0.0 0.0) (list 11 10.0 0.0 0.0)))");
            Run(session, "REGEN");
            session.Feed("(entmake (list '(0 . \"LINE\") (list 10 0.0 600.0 0.0) (list 11 10.0 600.0 0.0)))");
            Run(session, "LINE", P(0, 610), P(10, 610), Enter);
            session.Feed("(entmake (list '(0 . \"LINE\") (list 10 0.0 620.0 0.0) (list 11 10.0 620.0 0.0)))");
            Assert.Equal(4, Count(document));

            // AutoCAD 2021 (g1): U takes the LINE and the entmake after it, the next U the REGEN and the entmake after it, the
            // third what is earlier.
            Run(session, "U");
            Assert.Equal("LINE", Said(session));
            Assert.Equal(2, Count(document));
            Run(session, "U");
            Assert.Equal("REGEN", Said(session));
            Assert.Equal(1, Count(document));
            Run(session, "U");
            Assert.Equal(0, Count(document));
        }

        [Fact]
        public void ACommandATypedLineOfAProgramRan_MakesNoStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // What a Remote client types runs for a program (FeedForProgram): the undo list is as it was.
            session.FeedForProgram(() =>
            {
                session.Feed("DIST");
                session.Feed(P(0, 0));
                session.Feed(P(3, 4));
                return true;
            });

            Assert.False(session.IsRunning);
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void ASessionTheEngineRunsForItsOwnWork_MakesNoStep()
        {
            CadDocument document = Blank();
            var session = new CadCommandSession(document) { StepsEmptyCommands = false };

            Run(session, "DIST", P(0, 0), P(3, 4));
            Run(session, "LIST", Esc);

            Assert.False(document.CanUndo);

            // And the LIST a program asks of an object (CadInquiry), whose session is such a one, leaves the list as it is.
            Run(Start(document), "LINE", P(0, 0), P(10, 0), Enter);
            int position = document.UndoPosition;
            CadInquiry.List(document, new[] { document.ModelSpace.Block.First(e => !e.IsErased).Handle });
            Assert.Equal(position, document.UndoPosition);
        }

        [Fact]
        public void ACommandInsideAnOpenGroupOfTheDocument_MakesNoStepOfItsOwn()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // A group a tool or the MCP server opened is one step or none, as before.
            document.BeginGroup("Tool");
            Dist(session);
            document.EndGroup();

            Assert.False(document.CanUndo);
        }

        [Fact]
        public void ACommandThatChangedNothingInTheBlockEditor_LeavesNothingUnsaved_AndNoStepAfterBclose()
        {
            CadDocument document = Plan();
            CadCommandSession session = Start(document);
            Run(session, "-BEDIT", "BOX");
            Assert.NotNull(document.BlockEditor);
            int position = document.UndoPosition;

            Dist(session);

            // The step of the DIST is no change of the block: the editor closes with no question, and the step goes with it.
            Assert.False(document.BlockEditor.HasUnsavedChanges);
            Run(session, "BCLOSE");
            Assert.Null(document.BlockEditor);
            Assert.False(session.IsRunning);
            Assert.Equal(position, document.UndoPosition);
        }
    }
}
