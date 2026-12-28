using System;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Package ss4, the leftovers of selecting as AutoCAD 2021 does them (accoreconsole, <c>.claude/tmp/ss4</c>):
    /// <c>ssnamex</c> of sets picked interactively, the points of <c>command</c> at "Select objects:", a word at FROM's
    /// "Base point:" there, and the first point of a distance kept through a transparent command.
    /// </summary>
    public sealed class LispSs4Tests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        // l1 from (0,0) to (10,0), l2 from (0,5) to (10,5) and a circle of radius 3 at (20,0).
        private static CadCommandSession Drawn()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(setvar \"CMDECHO\" 0)");
            Value(session, "(entmake '((0 . \"LINE\")(10 0.0 0.0 0.0)(11 10.0 0.0 0.0)))");
            Value(session, "(entmake '((0 . \"LINE\")(10 0.0 5.0 0.0)(11 10.0 5.0 0.0)))");
            Value(session, "(entmake '((0 . \"CIRCLE\")(10 20.0 0.0 0.0)(40 . 3.0)))");
            Value(session, "(command \"_.ZOOM\" \"_C\" \"5,2.5\" 534)");
            return session;
        }

        private static string Picked(CadCommandSession session, params object[] inputs)
        {
            Value(session, "(setq s (ssget))");
            Run(session, inputs);
            Assert.False(session.IsRunning);
            return Value(session, "(ssnamex s)");
        }

        private const string Name = "<Entity name: *>";

        // The corners of the window from (-3,-3) to (12,8) under the number given, from the top left round: half a pixel
        // outside, as AutoCAD 2021 lists them (C43), and a pixel is a unit in the view Drawn zooms to.
        private static string Window(int number) =>
            "(" + number + " (0 (-3.5 8.5 0.0)) (0 (12.5 8.5 0.0)) (0 (12.5 -3.5 0.0)) (0 (-3.5 -3.5 0.0)))";

        private static string At(double x, double y) => FormattableString.Invariant($"(0 ({x:0.0###} {y:0.0###} 0.0))");

        [Fact]
        public void APick_GivesTheMethod1AndThePointPicked()
        {
            Assert.Equal(
                "((1 " + Name + " 0 " + At(5, 0) + ") (1 " + Name + " 0 " + At(5, 5) + "))",
                Picked(Drawn(), "5,0", "5,5", Enter)
            );
        }

        [Fact]
        public void Multiple_GivesEachObjectItsPoint()
        {
            Assert.Equal(
                "((1 " + Name + " 0 " + At(5, 0) + ") (1 " + Name + " 0 " + At(5, 5) + "))",
                Picked(Drawn(), "M", "5,0", "5,5", Enter, Enter)
            );
        }

        [Theory]
        [InlineData("W", "-3,-3", "12,8", 2)]
        [InlineData("BOX", "-3,-3", "12,8", 2)]
        [InlineData("C", "12,8", "-3,-3", 3)]
        [InlineData("BOX", "12,8", "-3,-3", 3)]
        public void AWindowOrCrossing_GivesItsMethodAndCorners(string option, string first, string second, int method)
        {
            string entry = "(" + method + " " + Name + " 0 -1) ";

            Assert.Equal("(" + entry + entry + Window(-1) + ")", Picked(Drawn(), option, first, second, Enter));
        }

        [Theory]
        [InlineData("WP", 2)]
        [InlineData("CP", 3)]
        public void APolygon_GivesItsPointsFromTheLastBack(string option, int method)
        {
            string entry = "(" + method + " " + Name + " 0 -1) ";

            Assert.Equal(
                "(" + entry + entry + "(-1 " + At(-3, 7) + " " + At(13, 8) + " " + At(12, -3) + " " + At(-3, -3) + "))",
                Picked(Drawn(), option, "-3,-3", "12,-3", "13,8", "-3,7", Enter, Enter)
            );
        }

        [Fact]
        public void AFence_GivesEachPlaceItCrossesAnObjectAt()
        {
            Assert.Equal(
                "((4 "
                    + Name
                    + " 0 "
                    + At(5, 0)
                    + " "
                    + At(8, 0)
                    + ") (4 "
                    + Name
                    + " 0 "
                    + At(5, 5)
                    + " "
                    + At(8, 5)
                    + "))",
                Picked(Drawn(), "F", "5,-8", "5,8", "8,8", "8,-8", Enter, Enter)
            );
        }

        [Fact]
        public void TwoWindows_AreNumberedInTheOrderOfTheObjects_AndListedTheOtherWayRound()
        {
            Assert.Equal(
                "((2 "
                    + Name
                    + " 0 -1) (2 "
                    + Name
                    + " 0 -2) "
                    + "(-2 (0 (-3.5 8.5 0.0)) (0 (12.5 8.5 0.0)) (0 (12.5 2.5 0.0)) (0 (-3.5 2.5 0.0))) "
                    + "(-1 (0 (-3.5 2.5 0.0)) (0 (12.5 2.5 0.0)) (0 (12.5 -3.5 0.0)) (0 (-3.5 -3.5 0.0))))",
                Picked(Drawn(), "W", "-3,-3", "12,2", "W", "-3,3", "12,8", Enter)
            );
        }

        [Fact]
        public void ASetOfMoreThanOneKind_KeepsTheKindOfEach_AndOneAskedForIsNumberedFirst()
        {
            CadCommandSession session = Drawn();
            string crossing = "(0 (14.5 2.5 0.0)) (0 (25.5 2.5 0.0)) (0 (25.5 -2.5 0.0)) (0 (14.5 -2.5 0.0))";

            string all = Picked(session, "5,5", "C", "25,2", "15,-2", Enter);

            Assert.Equal("((1 " + Name + " 0 " + At(5, 5) + ") (3 " + Name + " 0 -1) (-1 " + crossing + "))", all);
            Assert.Equal("((3 " + Name + " 0 -1) (-1 " + crossing + "))", Value(session, "(ssnamex s 1)"));
        }

        [Theory]
        [InlineData("ALL")]
        [InlineData("L")]
        public void AllAndLast_GiveTheMethod0(string option)
        {
            Assert.StartsWith("((0 " + Name + " 0)", Picked(Drawn(), option, Enter));
        }

        [Fact]
        public void AnObjectRemovedAndPickedAgain_TakesTheNewMethod_AtTheEndOfTheSet()
        {
            Assert.Equal(
                "((2 " + Name + " 0 -1) (1 " + Name + " 0 " + At(5, 0) + ") " + Window(-1) + ")",
                Picked(Drawn(), "W", "-3,-3", "12,8", "R", "5,0", "A", "5,0", Enter)
            );
        }

        [Fact]
        public void Previous_GivesEachObjectTheWayItWasTaken()
        {
            CadCommandSession session = Drawn();
            string before = Picked(session, "5,0", "W", "-3,3", "12,8", Enter);

            Assert.Equal(before, Picked(session, "P", Enter));
            Value(session, "(setq p (ssget \"_P\"))");
            Assert.Equal(before, Value(session, "(ssnamex p)"));
        }

        [Fact]
        public void PreviousOfACommandsSelection_IsNotThatOfAnEarlierSsget()
        {
            CadCommandSession session = Drawn();
            Value(session, "(ssget \"_W\" '(-3 -3) '(12 8))");
            Run(session, "SELECT", "5,0", Enter);
            Value(session, "(setq p (ssget \"_P\"))");

            Assert.Equal("((1 " + Name + " 0 " + At(5, 0) + "))", Value(session, "(ssnamex p)"));
        }

        [Fact]
        public void ASetAddedTo_GivesWhatWasAddedTheMethod0()
        {
            CadCommandSession session = Drawn();
            Picked(session, "5,0", Enter);
            Value(session, "(ssadd (entlast) s)");

            Assert.Equal("((1 " + Name + " 0 " + At(5, 0) + ") (0 " + Name + " 0))", Value(session, "(ssnamex s)"));
        }

        [Fact]
        public void PointsOfACommand_WithMoreToFollow_StartNoWindow()
        {
            CadCommandSession session = Drawn();
            Value(session, "(setvar \"CMDECHO\" 1)");
            int before = session.History.Count;

            Value(session, "(command \"_.ERASE\" \"-3,-3\" \"12,8\" \"\")");

            Assert.False(session.IsRunning);
            Assert.Equal("3", Value(session, "(sslength (ssget \"_X\"))"));
            Assert.Equal(2, CountOf(session, before, "0 found"));
        }

        [Fact]
        public void TheLastPointOfACommand_StillStartsAWindow()
        {
            CadCommandSession session = Drawn();

            Value(session, "(command \"_.SELECT\" \"-3,-3\")");
            Run(session, "12,8", Enter);

            Assert.Equal("2", Value(session, "(sslength (ssget \"_P\"))"));
        }

        // Selects the circle, so that Previous tells whether a selection that follows took anything, and gives the history from there.
        private static int FromTheCircle(CadCommandSession session)
        {
            Value(session, "(setvar \"CMDECHO\" 1)");
            Value(session, "(command \"_.SELECT\" (ssget \"_X\" '((0 . \"CIRCLE\"))) \"\")");
            return session.History.Count;
        }

        [Theory]
        [InlineData("(command \"_.SELECT\" \"-3,-3\") (command \"12,8\") (command \"\")")]
        [InlineData("(command \"_.SELECT\") (command \"-3,-3\" \"12,8\") (command \"\")")]
        [InlineData("(command \"_.SELECT\") (command \"-3,-3\") (command \"12,8\" \"\")")]
        [InlineData("(command \"_.SELECT\" \"-3,-3\") (command \"12,8\" \"\")")]
        [InlineData("(command \"_.SELECT\" '(-3 -3)) (command '(12 8) \"\")")]
        [InlineData("(command \"_.SELECT\") (foreach q '((-3 -3) (12 8)) (command q)) (command \"\")")]
        [InlineData("(command \"_.SELECT\" \"-3,-3\") (vl-cmdf \"12,8\" \"\")")]
        public void PointsOfACommandSplitOverCalls_StartNoWindow(string calls)
        {
            CadCommandSession session = Drawn();
            int before = FromTheCircle(session);

            Value(session, "(progn " + calls + " (princ))");

            Assert.False(session.IsRunning);
            Assert.Equal(2, CountOf(session, before, "0 found"));
            Assert.Equal("1", Value(session, "(sslength (ssget \"_P\"))"));
        }

        [Fact]
        public void APointPendingWhenTheRoutineFails_StartsTheWindow()
        {
            CadCommandSession session = Drawn();

            Value(session, "(progn (command \"_.SELECT\" \"-3,-3\") (car 1))");
            Run(session, "12,8", Enter);

            Assert.False(session.IsRunning);
            Assert.Equal("2", Value(session, "(sslength (ssget \"_P\"))"));
        }

        [Theory]
        [InlineData("(command)")]
        [InlineData("(command nil)")]
        public void APointPendingWhenTheCommandIsCancelled_SaysNothingFoundOnce(string cancel)
        {
            CadCommandSession session = Drawn();
            int before = FromTheCircle(session);

            Value(session, "(progn (command \"_.SELECT\" \"-3,-3\") " + cancel + " (princ))");

            Assert.False(session.IsRunning);
            Assert.Equal(1, CountOf(session, before, "0 found"));
        }

        [Fact]
        public void WhileAPointIsPending_TheCommandIsTheOneRunning()
        {
            CadCommandSession session = Drawn();
            FromTheCircle(session);

            Value(
                session,
                "(progn (command \"_.SELECT\" \"-3,-3\") (setq ca (getvar \"CMDACTIVE\") cn (getvar \"CMDNAMES\"))"
                    + " (command \"12,8\" \"\") (princ))"
            );

            Assert.Equal("(1 \"SELECT\")", Value(session, "(list ca cn)"));
        }

        [Fact]
        public void AGetFunctionWhileAPointIsPending_DoesNotStartTheWindow()
        {
            CadCommandSession session = Drawn();
            int before = FromTheCircle(session);

            Value(session, "(progn (command \"_.SELECT\" \"-3,-3\") (getpoint \"G: \") (command \"\") (princ))");
            Run(session, "12,8");

            // AutoCAD 2021: the point answers getpoint, and "0 found" comes at the next argument of command.
            Assert.False(session.IsRunning);
            Assert.Equal(1, CountOf(session, before, "0 found"));
        }

        [Theory]
        [InlineData("\"-3,-3\" \"12,8\" \"\"", "2")]
        [InlineData("\"-3,-3\" \"12,8\" \"15,-5\" \"16,-4\" \"\"", "2")]
        [InlineData("\"5,0\" \"-3,-3\" \"12,8\" \"\"", "1")]
        [InlineData("\"_L\" \"-3,-3\" \"12,8\" \"\"", "3")]
        [InlineData("\"_W\" \"30,30\" \"31,31\" \"-3,-3\" \"12,8\" \"\"", "2")]
        [InlineData("\"30,30\" \"31,31\" \"-3,-3\" \"12,8\" \"\"", "1")]
        public void AUtoOfACommand_StartsTheWindowForTheOnePointAfterIt(string arguments, string count)
        {
            CadCommandSession session = Drawn();
            FromTheCircle(session);

            Value(session, "(command \"_.SELECT\" \"_AU\" " + arguments + ")");

            Assert.False(session.IsRunning);
            Assert.Equal(count, Value(session, "(sslength (ssget \"_P\"))"));
        }

        [Theory]
        [InlineData("(progn (command \"_.SELECT\" \"-3,-3\") (getpoint \"G: \") (princ))")]
        [InlineData("(progn (defun c:pend () (command \"_.SELECT\" \"-3,-3\") (getpoint \"G: \") (princ)) (c:pend))")]
        public void ARoutineThatEndsAfterAGetFunction_StartsTheWindowOfItsPendingPoint(string routine)
        {
            CadCommandSession session = Drawn();

            Value(session, routine);
            Run(session, "40,30", "12,8", Enter);

            Assert.False(session.IsRunning);
            Assert.Equal("2", Value(session, "(sslength (ssget \"_P\"))"));
        }

        private static int CountOf(CadCommandSession session, int from, string text)
        {
            int count = 0;

            for (int i = from; i < session.History.Count; i++)
            {
                if (session.History[i].TrimEnd().EndsWith(text, StringComparison.Ordinal))
                {
                    count++;
                }
            }

            return count;
        }

        [Theory]
        [InlineData("ALL", "3")]
        [InlineData("AL", "3")]
        public void AWordAtFromsBasePoint_IsTakenAsAnOptionOfTheSelection(string word, string count)
        {
            CadCommandSession session = Drawn();

            Value(session, "(setq s (ssget \":S\"))");
            Run(session, "FROM", word);

            Assert.False(session.IsRunning);
            Assert.Equal(count, Value(session, "(sslength s)"));
        }

        [Fact]
        public void AAtFromsBasePoint_InASingleSelection_AsksAllOrAUto()
        {
            CadCommandSession session = Drawn();

            Value(session, "(setq s (ssget \":S\"))");
            Run(session, "FROM", "A");

            Assert.Equal("ALL or AUto?", session.PromptText.Trim());
        }

        [Fact]
        public void TextThatIsNoOptionAtFromsBasePoint_IsRefused_AndTheBasePointAskedAgain()
        {
            CadCommandSession session = Drawn();

            Run(session, "ERASE", "FROM", "XYZ");

            Assert.StartsWith("Base point", session.PromptText);
        }

        [Fact]
        public void TheFirstPointsZ_IsKeptThroughATransparentCommandThatMeasuresByTwoPoints()
        {
            CadCommandSession session = Drawn();

            Value(session, "(setq d (getdist \"\\nD: \"))");
            Run(session, "0,0,10", "'SETVAR", "TEXTSIZE", "0,0,0", "5,0,0", "0,0,0");

            // AutoCAD 2021: 10, the distance down from the first point; TEXTSIZE takes its own two points.
            Assert.Equal("10.0", Value(session, "!d"));
            Assert.Equal("5.0", Value(session, "(getvar \"TEXTSIZE\")"));
        }
    }
}
