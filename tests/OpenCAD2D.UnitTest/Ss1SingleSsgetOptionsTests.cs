using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The options typed at the <c>Select objects:</c> of <c>(ssget ":S")</c>, with what AutoCAD 2021's accoreconsole gave for
    /// the same words (package ss1). The drawing is that of probe q5: a line, a circle, a text, a polyline and a dimension.
    /// </summary>
    public sealed class Ss1SingleSsgetOptionsTests : IDisposable
    {
        // The second line AutoCAD 2021 writes after "*Invalid selection*" under ":S".
        private const string Expects =
            "Expects a point or Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Group/Previous/AUto";

        // Ends the routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Ask(string form)
        {
            CadCommandSession session = Q5();
            Value(session, "(setq s " + form + ")");
            return session;
        }

        // The lines one answer wrote.
        private static List<string> Answered(CadCommandSession session, object answer)
        {
            int before = session.History.Count;
            Run(session, answer);
            return session.History.Skip(before).Select(l => l.Trim()).ToList();
        }

        // The prompt waiting for an answer.
        private static string Asked(CadCommandSession session) => session.Prompt.Text.Trim();

        [Theory]
        [InlineData("SI")]
        [InlineData("si")]
        [InlineData("_SI")]
        [InlineData("SINGLE")]
        [InlineData("M")]
        [InlineData("MULTIPLE")]
        [InlineData("R")]
        [InlineData("RE")]
        [InlineData("REM")]
        [InlineData("REMOVE")]
        [InlineData("AD")]
        [InlineData("ADD")]
        [InlineData("U")]
        [InlineData("UNDO")]
        [InlineData("S")]
        [InlineData("SU")]
        [InlineData("O")]
        [InlineData("OBJECT")]
        [InlineData("XYZ")]
        [InlineData("ALLX")]
        public void SsgetSingle_RefusesAnOptionItDoesNotHave_AndListsThoseItHas(string option)
        {
            CadCommandSession session = Ask("(ssget \":S\")");

            List<string> said = Answered(session, option);

            Assert.Equal(new[] { "Select objects: " + option, "*Invalid selection*", Expects }, said);
            Assert.True(session.IsRunning);

            // the prompt is asked again, and the next answer is taken as ever
            Run(session, "ALL");
            Assert.False(session.IsRunning);
            Assert.Equal("5", Value(session, "(sslength s)"));
        }

        [Theory]
        [InlineData("(ssget \":E:S\")")]
        [InlineData("(ssget \":S:E\")")]
        [InlineData("(ssget \":S:L\")")]
        [InlineData("(ssget \":S\" '((0 . \"LINE\")))")]
        public void EveryColonModeWithS_RefusesTheSameOptions(string form)
        {
            CadCommandSession session = Ask(form);

            foreach (string option in new[] { "SI", "M", "R", "U", "ADD" })
            {
                Assert.Equal(Expects, Answered(session, option).Last());
                Assert.True(session.IsRunning);
            }

            Run(session, "A");
            Assert.Equal("ALL or AUto?", Asked(session));
        }

        [Theory]
        [InlineData("AU")]
        [InlineData("AUT")]
        [InlineData("auto")]
        [InlineData("_AU")]
        public void SsgetSingle_TakesAutoAndAsksAgain(string option)
        {
            CadCommandSession session = Ask("(ssget \":S\")");

            Assert.DoesNotContain("*Invalid selection*", Answered(session, option));
            Assert.True(session.IsRunning);

            Run(session, "5,0");
            Assert.False(session.IsRunning);
            Assert.Equal("1", Value(session, "(sslength s)"));
        }

        [Theory]
        [InlineData("AL", "5")]
        [InlineData("B", null)]
        [InlineData("BO", null)]
        [InlineData("WI", null)]
        [InlineData("CR", null)]
        public void SsgetSingle_TakesAnOptionByTheStartOfItsName(string option, string count)
        {
            CadCommandSession session = Ask("(ssget \":S\")");

            List<string> said = Answered(session, option);

            Assert.DoesNotContain("*Invalid selection*", said);

            if (count != null)
            {
                Assert.Equal(count, Value(session, "(sslength s)"));
            }
            else
            {
                Assert.Equal("Specify first corner:", Asked(session));
            }
        }

        [Theory]
        [InlineData("WPO", "First polygon point or pick/drag cursor:")]
        [InlineData("CPO", "First polygon point or pick/drag cursor:")]
        [InlineData("FE", "Specify first fence point or pick/drag cursor:")]
        [InlineData("GR", "Enter group name:")]
        public void SsgetSingle_TakesAPolygonFenceOrGroupByTheStartOfItsName(string option, string prompt)
        {
            CadCommandSession session = Ask("(ssget \":S\")");

            Run(session, option);

            Assert.Equal(prompt, Asked(session));
        }

        [Theory]
        [InlineData("A")]
        [InlineData("a")]
        [InlineData("_A")]
        public void SsgetSingle_AsksWhichOptionAMeans(string option)
        {
            CadCommandSession session = Ask("(ssget \":S\")");

            Assert.Equal(
                new[] { "Select objects: " + option, "Ambiguous response, please clarify..." },
                Answered(session, option)
            );
            Assert.Equal("ALL or AUto?", Asked(session));
        }

        [Theory]
        [InlineData("ALL", "5")]
        [InlineData("AL", "5")]
        [InlineData("all", "5")]
        [InlineData("_ALL", "5")]
        [InlineData("L", "1")] // an option that is not one of the two is taken too
        public void AtTheQuestion_AnOptionIsTaken(string answer, string count)
        {
            CadCommandSession session = Ask("(ssget \":S\")");

            Run(session, "A", answer);

            Assert.False(session.IsRunning);
            Assert.Equal(count, Value(session, "(sslength s)"));
        }

        [Theory]
        [InlineData("AU")]
        [InlineData("au")]
        public void AtTheQuestion_AutoGoesBackToSelectObjects(string answer)
        {
            CadCommandSession session = Ask("(ssget \":S\")");

            Assert.DoesNotContain("*Invalid selection*", Answered(session, "A").Concat(Answered(session, answer)));
            Run(session, Enter);

            Assert.False(session.IsRunning);
            Assert.Equal("nil", Value(session, "!s"));
        }

        [Fact]
        public void AtTheQuestion_AAsksAgainAndEnterIsNoKeyword()
        {
            CadCommandSession session = Ask("(ssget \":S\")");
            Run(session, "A");

            Assert.Equal(new[] { "ALL or AUto? A", "Ambiguous response, please clarify..." }, Answered(session, "A"));
            Assert.Equal(new[] { "ALL or AUto?", "Invalid option keyword." }, Answered(session, Enter));
            Assert.Equal("ALL or AUto?", Asked(session));

            Run(session, "ALL");
            Assert.Equal("5", Value(session, "(sslength s)"));
        }

        [Theory]
        [InlineData("XYZ")]
        [InlineData("SI")]
        [InlineData("U")]
        [InlineData("0,0")] // a point picks nothing here, though the line lies under it
        public void AtTheQuestion_AnythingElseIsAnInvalidSelection(string answer)
        {
            CadCommandSession session = Ask("(ssget \":S\")");
            Run(session, "A");

            Assert.Equal(new[] { "ALL or AUto? " + answer, "*Invalid selection*", Expects }, Answered(session, answer));
            Assert.True(session.IsRunning);

            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("nil", Value(session, "!s"));
        }

        [Theory]
        [InlineData("'ZOOM", "0,0", "30,15")]
        [InlineData("'ZOOM", "E", null)]
        [InlineData("'ORTHOMODE", "0", null)]
        public void ATransparentCommandAtTheQuestion_HasItsOwnAnswers_AndTheQuestionComesBack(
            string command,
            string first,
            string second
        )
        {
            CadCommandSession session = Ask("(ssget \":S\")");
            Run(session, "A", command, first);

            if (second != null)
            {
                Run(session, second);
            }

            Assert.Equal("ALL or AUto?", Asked(session));

            Run(session, "ALL");
            Assert.False(session.IsRunning);
            Assert.Equal("5", Value(session, "(sslength s)"));
        }

        [Fact]
        public void EscAtTheQuestionInsideACommand_LeavesNoQuestionForItsSelectObjects()
        {
            CadCommandSession session = Q5();
            Run(session, "MOVE", "(setq s (ssget \":S\"))", "A", Esc);
            Assert.Equal("MOVE", session.Current.Name);
            Assert.Equal("Select objects:", Asked(session));

            List<string> said = Answered(session, "A");

            Assert.DoesNotContain("Ambiguous response, please clarify...", said);
            Assert.DoesNotContain("*Invalid selection*", said);
            Assert.Equal("Select objects:", Asked(session));
        }

        [Fact]
        public void EscAtTheQuestionInsideACommand_LeavesItsSelectObjectsTakingAPoint()
        {
            CadCommandSession session = Q5();
            Run(session, "MOVE", "(setq s (ssget \":S\"))", "A", Esc);

            Assert.Contains("1 found", Answered(session, "5,0"));
        }

        [Fact]
        public void ATransparentCommandAtTheQuestionOfInitget_HasItsOwnAnswers()
        {
            CadCommandSession session = Q5();
            Value(session, "(progn (initget \"LIne LAyer\") (setq p (getpoint)))");
            Run(session, "L", "'ZOOM", "E");

            Assert.Equal("LIne or LAyer?", Asked(session));

            Run(session, "LA");
            Assert.False(session.IsRunning);
            Assert.Equal("\"LAyer\"", Value(session, "!p"));
        }

        [Fact]
        public void PlainSsget_KeepsItsOptions()
        {
            CadCommandSession session = Ask("(ssget)");

            // AutoCAD 2021 (ss1 n1, n2, n8): SI, M and A are taken with no question
            Run(session, "M", Enter);
            Value(session, "(setq s (ssget))");

            Assert.DoesNotContain("Ambiguous response, please clarify...", Answered(session, "A"));
            Assert.DoesNotContain("*Invalid selection*", Answered(session, "SI"));
        }
    }
}
