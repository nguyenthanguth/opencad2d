using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// When "N found" says ", N total", as AutoCAD 2021's accoreconsole writes it (package ss2): the pick or option found
    /// something, filtered or locked or not, and an earlier one of the same selection did too. The drawing: lines from 0,0 to
    /// 10,0 and from 0,5 to 10,5, a circle of radius 3 at 20,0, and a line from 0,9 to 10,9 on a locked layer. An input of
    /// "15,10|16,11" is a window round nothing.
    /// </summary>
    public sealed class Ss2SelectionTotalTests : IDisposable
    {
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

        // The "found" lines written for the inputs, separated by "|" (an empty one is Enter), joined the same way.
        private static string Found(CadCommandSession session, string inputs)
        {
            int before = session.History.Count;

            foreach (string input in inputs.Split('|'))
            {
                Run(session, input.Length == 0 ? Enter : (object)input);
            }

            return string.Join(
                "|",
                session.History.Skip(before).Select(l => l.Trim()).Where(l => l.Contains(" found"))
            );
        }

        [Theory]
        [InlineData("5,0|U|5,5", "1 found|1 found, 1 total")] // g6, hit_u_hit
        [InlineData("5,0|R|5,0|A|5,5", "1 found|1 found, 1 removed, 0 total|1 found, 1 total")] // g4
        [InlineData("R|5,0|A|5,5", "1 found|1 found, 1 total")] // r_miss: nothing was there to remove
        [InlineData("R|5,0|5,0", "1 found|1 found, 0 total")] // r_miss_r
        [InlineData("5,0|U|R|5,5", "1 found|1 found, 0 total")] // hit_u_r
        [InlineData("5,0|U|W|-3,-3|12,6", "1 found|2 found, 2 total")] // hit_u_w
        [InlineData("5,0|U|15,10|16,11|5,5", "1 found|0 found|1 found, 1 total")] // hit_u_miss_hit
        [InlineData("5,0|15,10|16,11", "1 found|0 found")] // hit_miss: nothing found takes no total
        [InlineData("5,0|R|15,10|16,11", "1 found|0 found")] // hit_r_miss
        [InlineData("15,10|16,11|5,0", "0 found|1 found")] // miss_hit: a miss before the first object is not counted
        [InlineData("XYZ|5,0", "1 found")] // junk_hit
        public void EveryPrompt_SaysTheTotalOnceSomethingWasFound(string inputs, string said)
        {
            foreach (string command in new[] { "(setq s (ssget))", "ERASE", "MOVE", "SELECT" })
            {
                CadCommandSession session = Drawn();
                Run(session, command);

                Assert.Equal(command + ": " + said, command + ": " + Found(session, inputs));
            }
        }

        [Theory]
        [InlineData("(setq s (ssget '((0 . \"LINE\"))))", "23,0|5,0", "0 found|1 found, 1 total")] // g11
        [InlineData("(setq s (ssget '((0 . \"LINE\"))))", "23,0|23,0|5,0", "0 found|0 found, 0 total|1 found, 1 total")]
        [InlineData("(setq s (ssget '((0 . \"TEXT\"))))", "ALL|5,0", "0 found|0 found, 0 total")] // ALL_nomatch_hit
        [InlineData("(setq s (ssget \":L\"))", "5,9|5,0", "1 found|1 found, 1 total")] // g9
        [InlineData("SELECT", "M|5,0|5,0||5,5", "2 selected, 2 found (1 duplicate)|1 found, 2 total")] // M_twice_first
        public void AFilteredOrLockedPick_CountsForTheTotalOfTheNext(string command, string inputs, string said)
        {
            CadCommandSession session = Drawn();
            Run(session, command);

            Assert.Equal(said, Found(session, inputs));
        }

        [Fact]
        public void WithPickAdd0_APickThatReplacesTheSetSaysTheTotal()
        {
            CadCommandSession session = Drawn();
            Value(session, "(setvar \"PICKADD\" 0)");
            Run(session, "(setq s (ssget))");

            // AutoCAD 2021 (pa0_hit_hit)
            Assert.Equal("1 found|1 found, 1 total", Found(session, "5,0|5,5"));
        }

        [Theory]
        [InlineData("(setq s (ssget))", "5,0", "'ZOOM|E|5,5", "1 found, 2 total")] // g2
        [InlineData("(setq s (ssget))", "5,0|U", "'ZOOM|E|5,5", "1 found, 1 total")] // g7
        [InlineData("ERASE", "5,0", "'ORTHOMODE|0|5,5", "1 found, 2 total")] // g8
        [InlineData("(setq s (ssget '((0 . \"LINE\"))))", "23,0", "'ZOOM|E|5,0", "1 found, 1 total")] // g12
        public void ATransparentCommand_KeepsTheCount(string command, string first, string inputs, string said)
        {
            CadCommandSession session = Drawn();
            Run(session, command);
            Found(session, first);

            Assert.Equal(said, Found(session, inputs));
        }

        [Theory]
        [InlineData("A", "5,11", "'ZOOM|E|5,13", "1 found, 5 total")] // h2: three members and two picked
        [InlineData("R", "5,0", "'ZOOM|E|5,5", "1 found, 1 removed, 1 total")] // h5
        [InlineData("A", "5,11", "15,10|16,11", "0 found")] // A_hit_miss_hit: nothing found takes no total
        public void GroupsAddAndRemove_KeepTheCount(string option, string first, string inputs, string said)
        {
            CadCommandSession session = Drawn();
            Value(session, "(setvar \"PICKSTYLE\" 0)");
            Value(session, "(command \"_.LINE\" \"0,11\" \"10,11\" \"\")");
            Value(session, "(command \"_.LINE\" \"0,13\" \"10,13\" \"\")");
            Value(session, "(command \"_.-GROUP\" \"_C\" \"G1\" \"\" \"5,0\" \"5,5\" \"23,0\" \"\")");
            Run(session, "-GROUP", option, "G1");
            Found(session, first);

            Assert.Equal(said, Found(session, inputs));
        }

        // Drawn() with two dimensions; l1 and l2 are the lines of layer 0, d1 and d2 the dimensions.
        private static CadCommandSession Dimensioned()
        {
            CadCommandSession session = Drawn();

            foreach (
                string form in new[]
                {
                    "(setq lines (ssget \"X\" '((0 . \"LINE\") (8 . \"0\"))))",
                    "(setq l1 (ssname lines 0) l2 (ssname lines 1))",
                    "(command \"_.DIMLINEAR\" \"0,0\" \"10,0\" \"5,-3\")",
                    "(setq d1 (entlast))",
                    "(command \"_.DIMLINEAR\" \"0,5\" \"10,5\" \"5,13\")",
                    "(setq d2 (entlast))",
                }
            )
            {
                Value(session, form);
            }

            return session;
        }

        [Theory]
        [InlineData("l1 l2 d1")] // z db_l_l_d
        [InlineData("d1 l2 d2")] // z db_d_l_d
        [InlineData("(ssadd l1) (ssadd l2) (ssadd d1)")]
        [InlineData("(ssadd d1) (ssadd l2) (ssadd d2)")]
        public void ACommandFedObjectsItDrops_GoesOnToItsNextArgument(string fed)
        {
            CadCommandSession session = Dimensioned();

            Value(session, "(command \"_.DIMBREAK\" \"_M\" " + fed + " \"\")");

            // AutoCAD 2021: the command is at "Select object to break dimensions or [Auto/Remove] <Auto>:"
            Assert.True(session.IsRunning);
            Assert.StartsWith("Select object to break dimensions", session.Prompt.Text);
        }

        [Fact]
        public void EraseFedAnEmptySet_GoesOnAndErasesTheOthers()
        {
            CadCommandSession session = Dimensioned();

            Value(session, "(command \"_.ERASE\" l1 (ssadd) l2 \"\")");

            // AutoCAD 2021 (z er_empty): CMDACTIVE 0 after it, both lines gone
            Assert.False(session.IsRunning);
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((0 . \"LINE\") (8 . \"0\")))"));
        }

        [Fact]
        public void GroupAskingItsObjectsAgain_WithNoneGathered_CountsAfresh()
        {
            CadCommandSession session = Drawn();
            Run(session, "GROUP");

            // AutoCAD 2021 (z grp): "1 found" both times
            Assert.Equal("1 found|1 found", Found(session, "5,0|U|N|G9|5,5"));
        }
    }
}
