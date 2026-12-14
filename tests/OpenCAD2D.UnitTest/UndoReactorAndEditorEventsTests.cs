using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The undo reactor of Visual LISP (D6: <c>vlr-undoSubcommand...</c>) as AutoCAD 2021's accoreconsole raised it (probe ev5 of
    /// 2026-12-14: before the steps are taken back, 0 and the number of steps for U, 0 for the options, 4 and the setting for Auto and
    /// Control, none for REDO), and the events of the command line's input (EV-6: <c>PromptingFor...</c>, <c>PromptedFor...</c> and the
    /// quiescent state).
    /// </summary>
    public sealed class UndoReactorAndEditorEventsTests : IDisposable
    {
        // Ends the routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        private const string LogCallback =
            "(defun cb (r a) (setq log (cons (cons (vlr-current-reaction-name) a) log)))";

        private const string LinesCallback =
            "(defun cbl (r a) (setq log (cons (list (vlr-current-reaction-name) (sslength (ssget \"X\" '((0 . \"LINE\"))))) log)))";

        private const string UndoReactor =
            "(vlr-undo-reactor nil '((:vlr-undoSubcommandAuto . cb) (:vlr-undoSubcommandControl . cb) (:vlr-undoSubcommandBegin . cb) (:vlr-undoSubcommandEnd . cb) (:vlr-undoSubcommandMark . cb) (:vlr-undoSubcommandBack . cb) (:vlr-undoSubcommandNumber . cb)))";

        private static CadCommandSession Reacting(params string[] reactors)
        {
            CadCommandSession session = Session(Plan());
            Run(session, "(setq log nil)", LogCallback, LinesCallback);

            foreach (string reactor in reactors)
            {
                Run(session, reactor);
            }

            return session;
        }

        private static string Reactions(CadCommandSession session)
        {
            var items = LispInterpreter.ItemsOf(session.Lisp.GetValue("LOG"));
            items.Reverse();
            return LispInterpreter.Print(LispInterpreter.ListOf(items), true);
        }

        #region The undo reactor

        [Fact]
        public void U_RaisesUndoSubcommandNumber_OnceAndBeforeTheStepIsTakenBack_InsideTheCommand()
        {
            CadCommandSession session = Reacting(
                "(vlr-undo-reactor nil '((:vlr-undoSubcommandNumber . cbl)))",
                "(vlr-editor-reactor nil '((:vlr-commandWillStart . cb) (:vlr-commandEnded . cb)))"
            );
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "(setq log nil)");

            Run(session, "U");

            // The reactor hears it with the three lines of the drawing and the one just drawn still there.
            Assert.Equal(
                "((:VLR-commandWillStart \"U\") (:VLR-undoSubcommandNumber 4) (:VLR-commandEnded \"U\"))",
                Reactions(session)
            );
        }

        [Fact]
        public void UAndUndoWithANumber_RaiseNumberWith0AndTheNumberOfSteps_AndUWhereUndoIsTurnedOffNone()
        {
            CadCommandSession session = Reacting(UndoReactor);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter, "LINE", P(0, 5), P(10, 5), Enter);

            Run(session, "U");
            Run(session, "UNDO", "2");

            Assert.Equal("((:VLR-undoSubcommandNumber 0 1) (:VLR-undoSubcommandNumber 0 2))", Reactions(session));

            Run(session, "UNDO", "C", "N");
            Run(session, "(setq log nil)");
            Run(session, "U");

            Assert.Equal("nil", Reactions(session));
        }

        [Fact]
        public void TheOptionsMarkBackBeginAndEnd_RaiseTheirReactionWithTheOneParameter0()
        {
            CadCommandSession session = Reacting(UndoReactor);

            Run(session, "UNDO", "M");
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "UNDO", "B");
            Run(session, "UNDO", "BE");
            Run(session, "UNDO", "E");

            Assert.Equal(
                "((:VLR-undoSubcommandMark 0) (:VLR-undoSubcommandBack 0) (:VLR-undoSubcommandBegin 0) (:VLR-undoSubcommandEnd 0))",
                Reactions(session)
            );
        }

        [Fact]
        public void AutoAndControl_RaiseTheirReactionWith4AndTheSetting()
        {
            CadCommandSession session = Reacting(UndoReactor);

            Run(session, "UNDO", "A", "OFF");
            Run(session, "UNDO", "A", "ON");
            Run(session, "UNDO", "C", "O");
            Run(session, "UNDO", "C", "A");
            Run(session, "UNDO", "C", "N");

            Assert.Equal(
                "((:VLR-undoSubcommandAuto 4 nil) (:VLR-undoSubcommandAuto 4 T) (:VLR-undoSubcommandControl 4 1) (:VLR-undoSubcommandControl 4 2) (:VLR-undoSubcommandControl 4 0))",
                Reactions(session)
            );
        }

        [Fact]
        public void Redo_RaisesNoUndoReaction()
        {
            CadCommandSession session = Reacting(UndoReactor);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter, "U");
            Run(session, "(setq log nil)");

            Run(session, "REDO");

            Assert.Equal("nil", Reactions(session));
        }

        [Fact]
        public void WithNoUndoReactor_UAndUndoWorkAsBefore()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            int before = All<GeometryHelper.Dxf.DxfLine>(document.ModelSpace).Count;

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "U");

            Assert.Equal(before, All<GeometryHelper.Dxf.DxfLine>(document.ModelSpace).Count);
        }

        #endregion

        #region Prompting and prompted

        // Writes the events of the input to the list, in order, with the prompt's message or the answer's kind.
        private static CadCommandSession Listening(List<string> log)
        {
            CadCommandSession session = Session(Plan());
            session.CommandWillStart += (s, e) => log.Add("CommandWillStart:" + e.GlobalCommandName);
            session.CommandEnded += (s, e) => log.Add("CommandEnded:" + e.GlobalCommandName);
            session.CommandCancelled += (s, e) => log.Add("CommandCancelled:" + e.GlobalCommandName);
            session.PromptingForPoint += (s, e) => log.Add("PromptingForPoint:" + e.Prompt.Message);
            session.PromptedForPoint += (s, e) => log.Add("PromptedForPoint:" + e.Input.Kind);
            session.PromptingForSelection += (s, e) => log.Add("PromptingForSelection:" + e.Prompt.Message);
            session.PromptedForSelection += (s, e) =>
                log.Add("PromptedForSelection:" + string.Join(",", e.Input.Handles));
            session.PromptingForKeyword += (s, e) => log.Add("PromptingForKeyword:" + e.Prompt.Message);
            session.PromptedForKeyword += (s, e) => log.Add("PromptedForKeyword:" + e.Input.Text);
            session.PromptingForInteger += (s, e) => log.Add("PromptingForInteger");
            session.PromptedForInteger += (s, e) => log.Add("PromptedForInteger:" + e.Input.Number);
            session.PromptingForString += (s, e) => log.Add("PromptingForString:" + e.Prompt.Message);
            session.PromptedForString += (s, e) => log.Add("PromptedForString:" + e.Input.Text);
            return session;
        }

        [Fact]
        public void ALine_RaisesPromptingAndPromptedForPoint_ForEachPoint_AfterTheCommandStarted()
        {
            var log = new List<string>();
            CadCommandSession session = Listening(log);

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:LINE",
                    "PromptingForPoint:Specify first point",
                    "PromptedForPoint:Point",
                    "PromptingForPoint:Specify next point",
                    "PromptedForPoint:Point",
                    "PromptingForPoint:Specify next point",
                    "PromptedForPoint:None",
                    "CommandEnded:LINE",
                },
                log
            );
        }

        [Fact]
        public void ASelectionAndAKeywordAndAnInteger_RaiseTheirOwnPairs()
        {
            var log = new List<string>();
            CadCommandSession session = Listening(log);

            Run(session, "COPY", new[] { "A1" }, Enter);

            Assert.Equal("PromptingForSelection:Select objects", log[1]);
            Assert.Equal("PromptedForSelection:A1", log[2]);

            Run(session, Esc);
            log.Clear();

            Run(session, "-XREF");
            Run(session, Esc);

            Assert.Equal("PromptingForKeyword:Enter an option", log[1]);
            Assert.DoesNotContain(log, l => l.StartsWith("PromptedFor", StringComparison.Ordinal));
            log.Clear();

            Run(session, "UNDO");
            Run(session, "1");

            Assert.Equal("PromptingForInteger", log[1]);
            Assert.Equal("PromptedForInteger:1", log[2]);
        }

        [Fact]
        public void GetintAndGetreal_RaiseTheIntegerAndDoublePairs_WithTheNumberAnswered_NotTheKeywordPair_AndGrreadNone()
        {
            var log = new List<string>();
            CadCommandSession session = Session(Plan());
            session.PromptingForInteger += (s, e) => log.Add("PromptingForInteger");
            session.PromptedForInteger += (s, e) =>
                log.Add("PromptedForInteger:" + e.Input.Kind + ":" + e.Input.Number);
            session.PromptingForDouble += (s, e) => log.Add("PromptingForDouble:" + e.Prompt.Message);
            session.PromptedForDouble += (s, e) => log.Add("PromptedForDouble:" + e.Input.Kind + ":" + e.Input.Number);
            session.PromptingForKeyword += (s, e) => log.Add("PromptingForKeyword");
            session.PromptedForKeyword += (s, e) => log.Add("PromptedForKeyword");

            Run(session, "(setq n (getint \"Count: \"))", "7");
            Run(session, "(setq x (getreal \"Width: \"))", "2.5");

            Assert.Equal(
                new[]
                {
                    "PromptingForInteger",
                    "PromptedForInteger:Number:7",
                    "PromptingForDouble:Width: ",
                    "PromptedForDouble:Number:2.5",
                },
                log
            );

            log.Clear();
            Run(session, "(setq g (grread))");
            session.Escape();

            Assert.Empty(log);
        }

        [Fact]
        public void AGetintAnsweredWithNoNumber_IsRefusedAndAskedAgain_AndTheNumberThatFollowsIsTold()
        {
            var log = new List<string>();
            CadCommandSession session = Session(Plan());
            session.PromptingForInteger += (s, e) => log.Add("Prompting");
            session.PromptedForInteger += (s, e) => log.Add("Prompted:" + e.Input.Kind + ":" + e.Input.Number);

            Run(session, "(setq n (getint \"Count: \"))", "x", "4");

            // The refused answer is told with the kind it came as (Text, no number) and asked again; the number that follows comes as Number.
            Assert.Equal(new[] { "Prompting", "Prompted:Text:0", "Prompting", "Prompted:Number:4" }, log);
        }

        [Fact]
        public void EscRaisesNoPrompted_TheCommandIsCancelled()
        {
            var log = new List<string>();
            CadCommandSession session = Listening(log);

            Run(session, "LINE", P(0, 0), Esc);

            Assert.Equal("CommandCancelled:LINE", log[log.Count - 1]);
            Assert.Equal(1, log.Count(l => l.StartsWith("PromptedForPoint", StringComparison.Ordinal)));
        }

        [Fact]
        public void AHandlerOfAPromptEvent_MayNotFeedTheCommandLine()
        {
            CadCommandSession session = Session(Plan());
            var refused = new List<Exception>();
            session.PromptingForPoint += (s, e) =>
            {
                try
                {
                    session.Feed("0,0");
                }
                catch (InvalidOperationException exception)
                {
                    refused.Add(exception);
                }
            };

            Run(session, "LINE");

            Assert.Single(refused);
        }

        #endregion

        #region The quiescent state

        private static CadCommandSession Quiet(List<string> log)
        {
            CadCommandSession session = Session(Plan());
            session.LeavingQuiescentState += (s, e) => log.Add("Leaving");
            session.EnteringQuiescentState += (s, e) => log.Add("Entering");
            session.CommandWillStart += (s, e) => log.Add("CommandWillStart:" + e.GlobalCommandName);
            session.CommandEnded += (s, e) => log.Add("CommandEnded:" + e.GlobalCommandName);
            session.CommandCancelled += (s, e) => log.Add("CommandCancelled:" + e.GlobalCommandName);
            session.LispWillStart += (s, e) => log.Add("LispWillStart");
            session.LispEnded += (s, e) => log.Add("LispEnded");
            return session;
        }

        [Fact]
        public void ACommand_LeavesTheQuiescentStateBeforeItStarts_AndEntersItAfterItEnded()
        {
            var log = new List<string>();
            CadCommandSession session = Quiet(log);

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            Assert.Equal(new[] { "Leaving", "CommandWillStart:LINE", "CommandEnded:LINE", "Entering" }, log);
        }

        [Fact]
        public void ACommandThatEscEnded_EntersTheQuiescentStateAfterCommandCancelled()
        {
            var log = new List<string>();
            CadCommandSession session = Quiet(log);

            Run(session, "CIRCLE", P(0, 0), Esc);

            Assert.Equal(new[] { "Leaving", "CommandWillStart:CIRCLE", "CommandCancelled:CIRCLE", "Entering" }, log);
        }

        [Fact]
        public void ALineOfAutoLisp_LeavesAndEntersOnceAroundTheEvaluation_AndACommandItRunsDoesNotEnterInside()
        {
            var log = new List<string>();
            CadCommandSession session = Quiet(log);

            Run(session, "(command \"_.LINE\" \"0,0\" \"10,0\" \"\")");

            Assert.Equal(
                new[]
                {
                    "Leaving",
                    "LispWillStart",
                    "CommandWillStart:LINE",
                    "CommandEnded:LINE",
                    "LispEnded",
                    "Entering",
                },
                log
            );
        }

        [Fact]
        public void TheCommandLineWaitingAtAPrompt_IsNotQuiescent()
        {
            var log = new List<string>();
            CadCommandSession session = Quiet(log);

            Run(session, "LINE", P(0, 0));

            Assert.DoesNotContain("Entering", log);
        }

        #endregion
    }
}
