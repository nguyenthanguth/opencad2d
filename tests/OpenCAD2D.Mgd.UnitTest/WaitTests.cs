using System;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>A command of plain code, fed one answer after another with no window.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class WaitTests
    {
        [Fact]
        public void GetPoint_ReturnsWhenThePointIsGiven()
        {
            CadCommandSession session = Tool.Session();

            session.Feed("TT");
            Assert.Equal("First point:", session.Prompt.Text);
            Assert.Equal(1, CadCodeRun.Threads);
            string said = Tool.Type(session, "1,2");

            // AutoCAD 2021 writes the empty line of "\nGot" too.
            Assert.Equal("First point: 1,2\n\nGot (1,2,0)", said);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void Escape_AnswersCancelAndTheCommandGoesOnToItsEnd()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "TT", Tool.Esc);

            Assert.EndsWith("First point: *Cancel*\n\n>>> status=Cancel string=[] value=(0,0,0)", said);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void TwoQuestionsInARow_AreAskedInTurn()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "TWO", "1,1", "2,2");

            Assert.Contains("A: 1,1", said);
            Assert.Contains("B: 2,2", said);
            Assert.Contains("value=(2,2,0)", said);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void AnObjectForEachDrawing_KeepsItsFields()
        {
            CadCommandSession one = Tool.Session();
            CadCommandSession two = Tool.Session();

            Tool.Type(one, "COUNT");
            string second = Tool.Type(one, "COUNT");
            string other = Tool.Type(two, "COUNT");

            Assert.Contains("runs=2", second);
            Assert.Contains("runs=1", other);
        }

        [Fact]
        public void TwoDrawings_EachWaiting_AreAnsweredInEitherOrder()
        {
            CadCommandSession one = Tool.Session();
            CadCommandSession two = Tool.Session();

            one.Feed("TT");
            two.Feed("TT");
            Assert.Equal(2, CadCodeRun.Threads);
            string first = Tool.Type(one, "1,1");
            Assert.True(two.IsRunning);
            string second = Tool.Type(two, "2,2");

            Assert.Contains("Got (1,1,0)", first);
            Assert.Contains("Got (2,2,0)", second);
            Tool.AssertEnded(one);
            Tool.AssertEnded(two);
        }

        [Fact]
        public void ATransparentCommand_RunsInsideAndTheQuestionComesBack()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "TT", "'INNER", "hi", "'ZOOM", "E", "3,3");

            Assert.Contains(">>Inner: hi", said);
            Assert.Contains("Resuming TT command.", said);
            Assert.Contains("Got (3,3,0)", said);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void AnOrdinaryToolCommand_MayNotBeInvokedTransparently()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "TT", "'TWO", "3,3");

            Assert.Contains("may not be invoked transparently", said);
            Assert.Contains("Got (3,3,0)", said);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void ALineOfLisp_AnswersTheQuestions()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "(command \"TWO\" \"1,1\" \"2,2\")");

            Assert.Contains("value=(2,2,0)", said);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void WithCommandEchoOff_TheToolsMessagesStay()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "(setvar \"CMDECHO\" 0)", "(command \"TWO\" \"1,1\" \"2,2\")");

            Assert.Contains("value=(1,1,0)", said);
            Assert.Contains("value=(2,2,0)", said);
            Assert.DoesNotContain("A: 1,1", said);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void LispCancel_GivesTheCodeCancel()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "(command \"TT\")", "(command)");

            Assert.Contains("status=Cancel", said);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void AScript_AnswersTheQuestions()
        {
            CadCommandSession session = Tool.Session();

            session.QueueScript(new System.Collections.Generic.List<string> { "TWO", "1,1 2,2" });
            Tool.Type(session, "REDRAW");

            Assert.Contains(session.History, line => line.Contains("value=(2,2,0)"));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void AnotherCommandStarted_EndsTheWaitingOne()
        {
            CadCommandSession session = Tool.Session();

            session.Feed("TT");
            session.Start("LINE");

            Assert.Equal("LINE", session.Current.Name);
            Assert.Equal(0, CadCodeRun.Threads);
            session.Escape();
        }

        [Fact]
        public void AToolThatAsksAgainAfterEsc_IsEndedByAnotherCommand()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "STUBBORN", Tool.Esc, Tool.Esc);
            Assert.True(session.IsRunning);
            Assert.Contains("Again.", said);
            session.Start("LINE");

            Assert.Equal("LINE", session.Current.Name);
            Assert.Equal(0, CadCodeRun.Threads);
            session.Escape();
        }

        [Fact]
        public void AToolThatSwallowsTheStop_IsLetGo()
        {
            CadCommandSession session = Tool.Session();

            int letGo = CadCodeRun.LetGo;

            session.Feed("DEAF");
            session.Start("LINE");

            Assert.Equal("LINE", session.Current.Name);
            Assert.Equal(letGo + 1, CadCodeRun.LetGo);
            Assert.Equal(0, CadCodeRun.Threads);
            session.Escape();
        }

        [Fact]
        public void ClosingADrawing_EndsTheWaitingCommand()
        {
            CadCommandSession session = Tool.Session();

            session.Feed("STUBBORN");
            session.AbortLisp();
            session.Escape();

            Tool.AssertEnded(session);
        }

        [Fact]
        public void AToolThatThrows_StopsItsCommandOnly()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "BOOM", "x");

            Assert.Contains("*Error* BOOM of the plugin Sample failed: boom", said);
            Tool.AssertEnded(session);
            Assert.Contains("Got", Tool.Type(session, "TT", "1,1"));
        }

        [Fact]
        public void AnAlert_WithNoWindow_IsWrittenAsLines()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "ALERT1");

            Assert.EndsWith("Careful\nTwo lines", said);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void TheLoadedTool_SaysSoInTheDrawing()
        {
            CadCommandSession session = Tool.Session();

            Assert.Equal(0, CadCodeRun.Threads);
            Assert.False(session.IsRunning);
        }
    }
}
