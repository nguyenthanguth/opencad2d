using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Selection as AutoCAD 2021's accoreconsole answered it (package c52): Undo at "Remove objects:", a duplicate pick as a
    /// step, PICKADD 0, the objects SCALETEXT, JUSTIFYTEXT and DIMDISASSOCIATE take, _M then _AU, LASTPOINT and the methods
    /// and segment numbers of <c>ssnamex</c>. The drawing: lines from 0,0 to 10,0 and from 0,5 to 10,5.
    /// </summary>
    public sealed class C52SelectionTests : IDisposable
    {
        // Ends a routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Drawn()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(command \"_.LINE\" \"0,0\" \"10,0\" \"\")");
            Value(session, "(command \"_.LINE\" \"0,5\" \"10,5\" \"\")");
            Value(session, "(command \"_.ZOOM\" \"_W\" \"-15,-15\" \"40,30\")");
            return session;
        }

        private static string[] Written(CadCommandSession session, string inputs)
        {
            int before = session.History.Count;

            foreach (string input in inputs.Split('|'))
            {
                Run(session, input.Length == 0 ? Enter : (object)input);
            }

            return session.History.Skip(before).Select(l => l.Trim()).ToArray();
        }

        private static string Said(CadCommandSession session, string inputs) =>
            string.Join(
                "|",
                Written(session, inputs)
                    .Where(l => l.Contains(" found") || l.StartsWith("All sel", StringComparison.Ordinal))
            );

        [Fact]
        public void UndoAtRemoveObjects_TakesBackTheLastStep_AndGoesBackToSelectObjects()
        {
            CadCommandSession session = Drawn();
            Run(session, "ERASE");

            Written(session, "5,0|5,5|R|5,0|U");

            Assert.Equal("Select objects:", session.PromptText.Trim());
            // The removal is taken back first, then the two picks; R itself is no step.
            Assert.Equal("All selections have been undone.", Said(session, "U|U|U"));
        }

        [Fact]
        public void ADuplicatePick_IsAStepOfUndo()
        {
            CadCommandSession session = Drawn();
            Run(session, "ERASE");

            Assert.Equal("1 found|1 found (1 duplicate), 1 total", Said(session, "5,0|5,0"));
            Assert.Equal(string.Empty, Said(session, "U|U"));
            Assert.Equal("All selections have been undone.", Said(session, "U"));
        }

        [Fact]
        public void UnderPickadd0_SsgetEGathersThePicks_AndItsMissKeepsThem()
        {
            CadCommandSession session = Drawn();
            Value(session, "(setvar \"PICKADD\" 0)");
            Run(session, "(setq s (ssget \":E\"))");

            Assert.Equal("1 found|0 found, 1 total|1 found, 2 total", Said(session, "5,0|15,25|5,5"));
        }

        [Fact]
        public void UnderPickadd0_AMultipleThatTakesNothingSaysHowManyPointsItHad()
        {
            CadCommandSession session = Drawn();
            Value(session, "(setvar \"PICKADD\" 0)");
            Run(session, "SELECT");

            Assert.Equal("1 found|1 selected, 0 found, 0 total", Said(session, "5,0|M|15,25|"));
        }

        [Theory]
        [InlineData("SCALETEXT", "0 found|1 found, 1 total")]
        [InlineData("JUSTIFYTEXT", "0 found|1 found, 1 total")]
        public void TextCommandsTakeNoLine(string command, string said)
        {
            CadCommandSession session = Drawn();
            Value(session, "(command \"_.TEXT\" \"0,10\" \"2\" \"0\" \"HHH\")");
            Run(session, command);

            Assert.Equal(said, Said(session, "5,0|1,11"));
        }

        [Fact]
        public void DimdisassociateTakesNoLine()
        {
            CadCommandSession session = Drawn();
            Run(session, "DIMDISASSOCIATE");

            Assert.Equal("0 found", Said(session, "5,0"));
        }

        [Fact]
        public void AutoAfterMultiple_EndsMultiple_AndThePointsMakeAWindow()
        {
            CadCommandSession session = Drawn();
            Run(session, "SELECT");

            Assert.Equal("2 found", Said(session, "M|AU|-3,-3|12,8"));
        }

        [Theory]
        // A miss and a hit typed at Select objects set LASTPOINT; a window its first corner.
        [InlineData("SELECT|30,30", "(30.0 30.0 0.0)")]
        [InlineData("SELECT|5,0|", "(5.0 0.0 0.0)")]
        [InlineData("SELECT|30,30|40,31|", "(30.0 30.0 0.0)")]
        // A routine's ssget leaves it.
        [InlineData("(setq s (ssget))|30,32|40,33|", "(2.0 2.0 0.0)")]
        [InlineData("(setq s (ssget))|5,0|", "(2.0 2.0 0.0)")]
        public void LastpointOfAPickAtSelectObjects(string inputs, string at)
        {
            CadCommandSession session = Drawn();
            Value(session, "(command \"_.LINE\" \"1,1\" \"2,2\" \"\")");

            Written(session, inputs);
            session.Escape();
            session.Escape();

            Assert.Equal(at, Value(session, "(getvar \"LASTPOINT\")"));
        }

        [Theory]
        // The corners and points of an option typed set nothing.
        [InlineData("SELECT|W|-1,-1|11,6|", "(99.0 99.0 0.0)")]
        [InlineData("SELECT|C|11,6|-1,-1|", "(99.0 99.0 0.0)")]
        [InlineData("SELECT|BOX|11,6|-1,-1|", "(99.0 99.0 0.0)")]
        [InlineData("SELECT|F|5,-1|5,6||", "(99.0 99.0 0.0)")]
        [InlineData("SELECT|WP|-1,-1|11,-1|11,6||", "(99.0 99.0 0.0)")]
        [InlineData("SELECT|CP|-1,-1|11,-1|11,6||", "(99.0 99.0 0.0)")]
        [InlineData("(command \"_.SELECT\" \"_W\" \"-1,-1\" \"11,6\" \"\")", "(99.0 99.0 0.0)")]
        // Multiple's points do, the last of them.
        [InlineData("SELECT|M|5,0|5,5||", "(5.0 5.0 0.0)")]
        // A pick a command asks for one object at, not a routine's entsel.
        [InlineData("LENGTHEN|5,5", "(5.0 5.0 0.0)")]
        [InlineData("BREAK|5,0", "(5.0 0.0 0.0)")]
        [InlineData("(entsel)|5,5", "(99.0 99.0 0.0)")]
        [InlineData("(nentsel)|5,5", "(99.0 99.0 0.0)")]
        public void LastpointOfTheOtherPicks(string inputs, string at)
        {
            CadCommandSession session = Drawn();
            Value(session, "(setvar \"LASTPOINT\" '(99.0 99.0 0.0))");

            Written(session, inputs);
            session.Escape();
            session.Escape();

            Assert.Equal(at, Value(session, "(getvar \"LASTPOINT\")"));
        }

        [Fact]
        public void TakingOutWhatIsNotInTheSet_IsAStepOfUndo()
        {
            CadCommandSession session = Drawn();
            Run(session, "ERASE");

            Written(session, "5,0|R|5,5");

            Assert.Equal(string.Empty, Said(session, "U|U"));
            Assert.Equal("All selections have been undone.", Said(session, "U"));
        }

        [Theory]
        [InlineData("(command \"_.SELECT\" (ssget \"_X\") \"\")", "6 6")]
        [InlineData("(command \"_.SELECT\" (entlast) \"\")", "6")]
        [InlineData("(command \"_.SELECT\" \"_ALL\" \"\")", "0 0")]
        public void SsnamexOfObjectsGivenAsAValue_IsMethod6(string command, string methods)
        {
            CadCommandSession session = Drawn();
            Value(session, command);

            Assert.Equal(methods, Methods(session, "(ssget \"_P\")"));
        }

        [Fact]
        public void SsnamexOfTheSelectionMadeBeforeSsget_IsMethod6()
        {
            CadCommandSession session = Drawn();
            Value(session, "(setvar \"PICKFIRST\" 1)");
            Value(session, "(sssetfirst nil (ssget \"_X\"))");

            Assert.Equal("6 6", Methods(session, "(ssget \"_I\")"));
            Assert.Equal("6 6", Methods(session, "(ssget)"));
        }

        [Fact]
        public void SsnamexOfAGroupNamed_IsMethod9()
        {
            CadCommandSession session = Drawn();
            Value(session, "(command \"_.-GROUP\" \"_C\" \"GA\" \"\" \"5,0\" \"5,5\" \"\")");
            Run(session, "(setq s (ssget))");
            Written(session, "G|GA|");

            Assert.Equal("9 9", Methods(session, "s"));
        }

        private static string Methods(CadCommandSession session, string set)
        {
            Value(session, "(setq z " + set + ")");
            return Value(session, "(mapcar 'car (ssnamex z))").Trim('(', ')');
        }

        // An open polyline 0,0 - 10,0 - (a half circle) - 10,10 - 0,10.
        private const string Polyline =
            "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 4) (70 . 0) "
            + "(10 0.0 0.0) (10 10.0 0.0) (42 . 1.0) (10 10.0 10.0) (10 0.0 10.0)))";

        [Theory]
        [InlineData("(ssget '(5.0 0.0))", "1")]
        [InlineData("(ssget '(15.0 5.0))", "2")]
        [InlineData("(ssget '(10.0 10.0))", "2")]
        [InlineData("(ssget '(5.0 10.0))", "3")]
        [InlineData("(ssget \"_C\" '(16 4) '(4 12))", "2")]
        [InlineData("(ssget \"_C\" '(6 -1) '(16 12))", "1")]
        [InlineData("(ssget \"_C\" '(-2 -2) '(18 12))", "1")]
        [InlineData("(ssget \"_W\" '(-2 -2) '(18 12))", "0")]
        [InlineData("(ssget \"_CP\" '((6 -1) (16 -1) (16 4) (6 4)))", "1")]
        [InlineData("(ssget \"_F\" '((5 -2) (5 12)))", "3")]
        [InlineData("(ssget \"_F\" '((4 12) (4 -2)))", "3")]
        [InlineData("(ssget \"_X\")", "0")]
        public void SsnamexGivesTheSegmentOfAPolyline(string set, string segment)
        {
            CadCommandSession session = Session(Blank());
            Value(session, Polyline);
            Value(session, "(command \"_.ZOOM\" \"_W\" \"-15,-10\" \"35,25\")");

            Assert.Equal(segment, Value(session, "(caddr (car (ssnamex " + set + ")))"));
        }
    }
}
