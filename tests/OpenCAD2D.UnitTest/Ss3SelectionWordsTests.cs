using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words typed at "Select objects:" as AutoCAD 2021's accoreconsole takes them (package ss3). The drawing: lines from
    /// 0,0 to 10,0 and from 0,5 to 10,5, a circle of radius 3 at 20,0, and a line from 0,9 to 10,9 on a locked layer. An input
    /// of "15,10|16,11" is a window round nothing; an empty one is Enter.
    /// </summary>
    public sealed class Ss3SelectionWordsTests : IDisposable
    {
        private const string Long =
            "Expects a point or Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Group/Add/Remove/Multiple/Previous/Undo/AUto/SIngle/SUbobject/Object";

        private const string Short =
            "Expects a point or Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Group/Add/Remove/Multiple/Previous/Undo/AUto/SIngle";

        private const string Ssget = "(setq s (ssget))";

        // Ends the routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Drawn()
        {
            CadCommandSession session = Session(Blank());

            foreach (
                string form in new[]
                {
                    "(command \"_.LINE\" \"0,0\" \"10,0\" \"\")",
                    "(command \"_.LINE\" \"0,5\" \"10,5\" \"\")",
                    "(command \"_.CIRCLE\" \"20,0\" \"3\")",
                    "(command \"_.-LAYER\" \"_M\" \"LK\" \"\")",
                    "(command \"_.LINE\" \"0,9\" \"10,9\" \"\")",
                    "(command \"_.-LAYER\" \"_S\" \"0\" \"_LO\" \"LK\" \"\")",
                }
            )
            {
                Value(session, form);
            }

            return session;
        }

        // The lines written for the inputs, separated by "|", trimmed and joined the same way.
        private static string[] Written(CadCommandSession session, string inputs)
        {
            int before = session.History.Count;

            foreach (string input in inputs.Split('|'))
            {
                Run(session, input.Length == 0 ? Enter : (object)input);
            }

            return session.History.Skip(before).Select(l => l.Trim()).ToArray();
        }

        private static string Found(CadCommandSession session, string inputs) =>
            string.Join("|", Written(session, inputs).Where(l => l.Contains(" found")));

        [Theory]
        [InlineData("ERASE", "AL", "4 found")]
        [InlineData("ERASE", "al", "4 found")]
        [InlineData(Ssget, "AL", "4 found")]
        [InlineData("ERASE", "B|-1,-1|11,6", "2 found")]
        [InlineData("ERASE", "BO|-1,-1|11,6", "2 found")]
        [InlineData(Ssget, "B|-1,-1|11,6", "2 found")]
        [InlineData(Ssget, "BO|-1,-1|11,6", "2 found")]
        public void AStartOfOneOptionOnly_IsThatOption(string command, string inputs, string said)
        {
            CadCommandSession session = Drawn();
            Run(session, command);

            Assert.Equal(said, Found(session, inputs));
        }

        [Theory]
        [InlineData("SU")]
        [InlineData("SUB")]
        [InlineData("SUBO")]
        [InlineData("O")]
        [InlineData("OB")]
        [InlineData("OBJECT")]
        public void PlainSsget_RefusesSubobjectAndObject_AndListsNeither(string word)
        {
            CadCommandSession session = Drawn();
            Run(session, Ssget);

            Assert.Equal(new[] { "Select objects: " + word, "*Invalid selection*", Short }, Written(session, word));

            // "Remove objects:" of the same ssget too.
            Run(session, "R");
            Assert.Equal(new[] { "Remove objects: " + word, "*Invalid selection*", Short }, Written(session, word));

            session.Escape();
            Run(session, "ERASE");
            Assert.Equal(new[] { "Select objects: " + word }, Written(session, word));
            Assert.Equal(new[] { "Select objects: XYZ", "*Invalid selection*", Long }, Written(session, "XYZ"));
        }

        [Fact]
        public void PlainSsget_ListsNeither_AtAPointModifiersPromptToo()
        {
            CadCommandSession session = Drawn();
            Run(session, Ssget, "FROM");

            Assert.Equal(Short, Written(session, "XYZ").Last(l => l.StartsWith("Expects", StringComparison.Ordinal)));
        }

        [Theory]
        [InlineData(Ssget, "Select objects")]
        [InlineData("(setq s (ssget \":E\"))", "Select objects")]
        [InlineData("STRETCH", "Select objects")]
        [InlineData("MIRROR", "Select objects")]
        [InlineData("GROUP", "Select objects or [Name/Description]")]
        [InlineData("CHPROP", "Select objects")]
        [InlineData("ARRAY", "Select objects")]
        [InlineData("LIST", "Select objects")]
        public void S_IsTakenWithNoWord_WhereTheListHasNoSubobject(string command, string prompt)
        {
            CadCommandSession session = Drawn();
            Run(session, command);

            Assert.Equal(new[] { prompt + ": S" }, Written(session, "S"));

            // It is not SIngle: the pick after it does not end the selection.
            Assert.Equal("1 found|1 found, 2 total", Found(session, "5,0|5,5"));
            Assert.Equal(CadPromptKind.Selection, session.Prompt.Kind);
        }

        [Fact]
        public void SThenNAtGroup_AsksTheName()
        {
            CadCommandSession session = Drawn();
            Run(session, "GROUP", "S", "N", "G1", "5,0");

            Assert.DoesNotContain("*Invalid selection*", session.History);
            Assert.Contains("1 found", session.History.Select(l => l.Trim()));
        }

        [Theory]
        [InlineData("MIRROR")]
        [InlineData("GROUP")]
        [InlineData("STRETCH")]
        [InlineData("CHANGE")]
        public void SubobjectAndObject_AreRefusedByTheOtherCommands_WithTheShortList(string command)
        {
            CadCommandSession session = Drawn();
            Run(session, command);
            string list = command == "STRETCH" ? Short.Replace("Group/", string.Empty) : Short;

            foreach (string word in new[] { "SU", "O" })
            {
                string[] written = Written(session, word);

                Assert.Equal(new[] { "*Invalid selection*", list }, written.Skip(1));
            }
        }

        [Theory]
        [InlineData("ERASE")]
        [InlineData("MOVE")]
        [InlineData("COPY")]
        [InlineData("ROTATE")]
        [InlineData("SCALE")]
        [InlineData("SELECT")]
        [InlineData("_.erase")]
        [InlineData("M")]
        public void TheSixCommandsThatOfferSubobject_AskAtS_AndListIt(string command)
        {
            CadCommandSession session = Drawn();
            Run(session, command);

            Assert.Equal("Ambiguous response, please clarify...", Written(session, "S").Last());
            Assert.Equal(Long, Written(session, "XYZ").Last());
            Assert.Single(Written(session, "SU"));
        }

        [Theory]
        [InlineData("MIRROR", "'ZOOM|E|S")]
        [InlineData("ERASE", "'ZOOM|E|S")]
        public void TheCommandIsTheSameAfterATransparentOne(string command, string inputs)
        {
            CadCommandSession session = Drawn();
            Run(session, command);
            string[] written = Written(session, inputs);

            Assert.Equal(command == "ERASE", written.Contains("Ambiguous response, please clarify..."));
        }

        [Theory]
        [InlineData("MIRROR")]
        [InlineData("CHPROP")]
        public void ARoutinesCommandFedS_GoesOnWhereSubobjectIsNotOffered(string command)
        {
            CadCommandSession session = Drawn();
            string[] written = Written(
                session,
                "(command \"_." + command + "\" \"_S\" (ssname (ssget \"X\" '((0 . \"CIRCLE\"))) 0) \"\")"
            );

            Assert.DoesNotContain("*Invalid selection*", written);
            Assert.DoesNotContain("Ambiguous response, please clarify...", written);
            Assert.True(session.IsRunning);
        }

        [Fact]
        public void ARoutinesGroupFedS_IsMade()
        {
            CadCommandSession session = Drawn();
            string[] written = Written(
                session,
                "(command \"_.-GROUP\" \"_C\" \"GG\" \"\" \"_S\" (ssname (ssget \"X\" '((0 . \"CIRCLE\"))) 0) \"\")"
            );

            Assert.DoesNotContain("*Invalid selection*", written);
            Assert.False(session.IsRunning);
        }

        [Theory]
        [InlineData("S")]
        [InlineData("s")]
        [InlineData("_S")]
        public void SAtACommand_AsksWhichOfSingleAndSubobject(string word)
        {
            CadCommandSession session = Drawn();
            Run(session, "ERASE");

            Assert.Equal(
                new[] { "Select objects: " + word, "Ambiguous response, please clarify..." },
                Written(session, word)
            );
            Assert.Equal("SIngle or SUbobject?", session.Prompt.Text.Trim());
        }

        [Theory]
        [InlineData("SI")]
        [InlineData("SIN")]
        [InlineData("si")]
        [InlineData("_SI")]
        public void SingleAnsweredToTheQuestion_EndsAtTheNextPick(string answer)
        {
            CadCommandSession session = Drawn();
            Run(session, "SELECT", "S", answer);
            Assert.Equal("1 found", Found(session, "5,0"));

            Assert.Null(session.Prompt);
        }

        [Fact]
        public void TheQuestionOfS_TakesAnyOption_AndRefusesTheRest()
        {
            CadCommandSession session = Drawn();
            Run(session, "SELECT", "S");
            Assert.Equal("4 found", Found(session, "ALL"));
            Assert.Equal("Select objects", session.Prompt.Text.Trim().TrimEnd(':'));

            session.Escape();
            Run(session, "SELECT", "S");
            Written(session, "S");
            Assert.Equal("SIngle or SUbobject?", session.Prompt.Text.Trim());
            Assert.Equal(new[] { "SIngle or SUbobject?", "Invalid option keyword." }, Written(session, ""));
            Assert.Equal(new[] { "SIngle or SUbobject? XYZ", "*Invalid selection*", Long }, Written(session, "XYZ"));
            Run(session, "S");
            Assert.Equal(new[] { "SIngle or SUbobject? 5,0", "*Invalid selection*", Long }, Written(session, "5,0"));
            Run(session, "S", "SUB");
            Assert.Equal("Select objects", session.Prompt.Text.Trim().TrimEnd(':'));
        }

        [Fact]
        public void ARoutinesCommandFedS_IsRefusedAndAsksNothing()
        {
            // AutoCAD 2021 cancels the routine's command there (cf_S), as a word it cannot take.
            CadCommandSession session = Drawn();
            string[] written = Written(session, "(command \"_.SELECT\" \"S\" \"SI\" \"5,0\")");

            Assert.DoesNotContain("Ambiguous response, please clarify...", written);
            Assert.Contains("*Invalid selection*", written);
        }

        [Theory]
        [InlineData("ERASE", "U")]
        [InlineData("ERASE", "UNDO")]
        [InlineData("MOVE", "U")]
        [InlineData("SELECT", "U")]
        [InlineData("GROUP", "U")]
        [InlineData(Ssget, "U")]
        [InlineData("(setq s (ssget \":E\"))", "U")]
        public void UndoWithNothingSelected_SaysSo(string command, string word)
        {
            CadCommandSession session = Drawn();
            Run(session, command);
            const string said = "All selections have been undone.";

            Assert.Equal(said, Written(session, word).Last());

            // The undo of the only pick says nothing, the one after it does.
            Run(session, "5,0");
            Assert.DoesNotContain(said, Written(session, word));
            Assert.Equal(said, Written(session, word).Last());
        }

        [Theory]
        [InlineData("ERASE")]
        [InlineData("MOVE")]
        [InlineData("COPY")]
        [InlineData("ROTATE")]
        [InlineData("SCALE")]
        [InlineData("MIRROR")]
        [InlineData("STRETCH")]
        [InlineData("CHANGE")]
        [InlineData("CHPROP")]
        [InlineData("SCALETEXT")]
        [InlineData("JUSTIFYTEXT")]
        [InlineData("DIMDISASSOCIATE")]
        [InlineData("-BLOCK|BB1|0,0")]
        [InlineData("ALIGN")]
        [InlineData("ARRAY")]
        [InlineData("GROUP")]
        [InlineData("JOIN")]
        [InlineData("REGION")]
        [InlineData("-OVERKILL")]
        [InlineData("REVERSE")]
        public void ALockedObject_IsLeftOutAsItIsPicked(string command)
        {
            CadCommandSession session = Drawn();
            Run(session, command.Split('|'));

            string[] first = Written(session, "5,9");
            Assert.Equal(new[] { "1 found", "1 was on a locked layer." }, first.Skip(first.Length - 2));
            // SCALETEXT, JUSTIFYTEXT and DIMDISASSOCIATE take no line: AutoCAD 2021 (ss3 lk2) "0 found, 0 total".
            bool noLine = command is "SCALETEXT" or "JUSTIFYTEXT" or "DIMDISASSOCIATE";
            Assert.Equal(noLine ? "0 found, 0 total" : "1 found, 1 total", Found(session, "5,0"));
        }

        [Theory]
        [InlineData("SELECT")]
        [InlineData("DRAWORDER")]
        [InlineData("LIST")]
        [InlineData("HIDEOBJECTS")]
        [InlineData("ISOLATEOBJECTS")]
        public void ALockedObject_IsKeptByTheCommandsThatSayNothingOfIt(string command)
        {
            CadCommandSession session = Drawn();
            Run(session, command);

            Assert.Equal("1 found|1 found, 2 total", Found(session, "5,9|5,0"));
        }

        [Theory]
        [InlineData("5,9|5,9|5,0", "1 found|1 found, 0 total|1 found, 1 total")] // erase_lk_lk
        [InlineData("-1,-1|11,11|5,0", "3 found|1 found (1 duplicate), 2 total")] // win_erase
        [InlineData("ALL|5,0", "4 found|1 found (1 duplicate), 3 total")] // all_move
        [InlineData("5,0|5,9|R|5,9|5,0", "1 found|1 found, 1 total|1 found, 1 total|1 found, 1 removed, 0 total")]
        public void TheTotalsAfterALockedObject_CountWhatStayed(string inputs, string said)
        {
            CadCommandSession session = Drawn();
            Run(session, "ERASE");

            Assert.Equal(said, Found(session, inputs));
        }

        [Fact]
        public void ALockedPick_IsAStepThatUndoTakesBack()
        {
            // erase_lk_U: two picks, two steps, and the third U has nothing left.
            CadCommandSession session = Drawn();
            Run(session, "ERASE", "5,0", "5,9");
            const string said = "All selections have been undone.";

            Assert.DoesNotContain(said, Written(session, "U"));
            Assert.Equal(said, Written(session, "U|U").Last());
        }

        private static CadCommandSession DrawnPickAdd0()
        {
            CadCommandSession session = Drawn();
            Value(session, "(setvar \"PICKADD\" 0)");
            return session;
        }

        [Theory]
        [InlineData("5,0|15,10|16,11", "1 found|0 found, 0 total", 0)] // implied_miss
        [InlineData("5,0|W|15,10|16,11", "1 found|0 found, 0 total", 0)] // pick_Wmiss
        [InlineData("5,0|F|15,10|16,11|", "1 found|0 found, 0 total", 0)] // F_miss
        [InlineData("5,0|G|NOPE|", "1 found|0 found, 0 total", 0)] // G_bad
        [InlineData("5,0|ALL", "1 found|4 found (1 duplicate), 4 total", 4)] // all_dup
        [InlineData("ALL|5,0", "4 found|1 found, 1 total", 1)] // ALL_pick
        [InlineData("5,0|L", "1 found|1 found, 2 total", 2)] // L_
        [InlineData("5,0|W|-1,4|11,6", "1 found|1 found, 2 total", 2)] // W_hit
        [InlineData("5,0|F|3,4|3,6|", "1 found|1 found, 2 total", 2)] // F_hit
        [InlineData("W|-1,4|11,6|5,0", "1 found|1 found, 1 total", 1)] // hit_pickadds
        [InlineData("15,10|16,11|5,5", "0 found|1 found, 1 total", 1)] // miss1_hit
        [InlineData("W|15,10|16,11|ALL", "0 found|4 found, 4 total", 4)] // Wmiss1_ALL
        [InlineData("ALL|W|15,10|16,11", "4 found|0 found, 4 total", 4)] // ALL_Fmiss: no point yet, nothing is emptied
        [InlineData("L|W|15,10|16,11", "1 found|0 found, 1 total", 1)] // L_Wmiss
        [InlineData("5,0|R|W|15,10|16,11", "1 found|0 found, 1 total", 1)] // R_W_miss
        [InlineData("5,0|W|15,10|16,11|U", "1 found|0 found, 0 total", 1)] // Wmiss_U
        public void WithPickAdd0_OptionsAdd_AndAMissAfterAPointEmptiesTheSet(string inputs, string said, int left)
        {
            CadCommandSession session = DrawnPickAdd0();
            Run(session, Ssget);

            Assert.Equal(said, Found(session, inputs));
            Written(session, "");
            Assert.Equal(left.ToString(), Value(session, "(if s (sslength s) 0)").ToString());
        }

        [Theory]
        [InlineData("N|G1")]
        [InlineData("Name|G1")]
        [InlineData("D|words")]
        public void GroupWithObjectsPicked_IsMadeAsSoonAsItIsNamed(string inputs)
        {
            CadCommandSession session = Drawn();
            Run(session, "GROUP", "5,0");

            string[] written = Written(session, inputs);

            Assert.Null(session.Prompt);
            Assert.EndsWith("group has been created.", written.Last().Replace("\"G1\" ", "group "));
        }

        [Fact]
        public void GroupWithNothingPicked_AsksTheObjectsAfterTheName()
        {
            CadCommandSession session = Drawn();
            Run(session, "GROUP", "5,0", "R", "5,0", "N", "G1");

            Assert.Equal(CadPromptKind.Selection, session.Prompt.Kind);
        }

        [Fact]
        public void GroupLeavesALockedObjectOut()
        {
            CadCommandSession session = Drawn();
            Run(session, "GROUP", "5,9", "N", "G1");

            // Nothing is left after the locked line, so the objects are asked.
            Assert.Equal(CadPromptKind.Selection, session.Prompt.Kind);
        }

        [Theory]
        [InlineData("ERASE")]
        [InlineData("SELECT")]
        [InlineData(Ssget)]
        public void SIngle_WritesNoPromptAfterTheFoundLine(string command)
        {
            CadCommandSession session = Drawn();
            Run(session, command, "SI");

            string[] written = Written(session, "5,0");

            Assert.Equal(
                "1 found",
                written.Last(l =>
                    !l.StartsWith("Command", StringComparison.Ordinal) && !l.StartsWith("<", StringComparison.Ordinal)
                )
            );
        }
    }
}
