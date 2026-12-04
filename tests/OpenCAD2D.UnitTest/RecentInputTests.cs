using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The Recent Input list of the prompts as AutoCAD 2021 keeps it (measured in its window): 20 entries, the newest first, a
    /// repeat collapsing and moving to the top, a point written as the resolved absolute point in the drawing's units however
    /// it was given (typed, relative, polar or picked), the points shared by every command, a distance or an angle prompt
    /// offering the numbers typed at it and, after them, those derived from the points (the distance of a point from the
    /// origin, its angle), nothing at Select objects, nothing from a script, a routine or a macro, and INPUTHISTORYMODE
    /// choosing what is offered.
    /// </summary>
    public sealed class RecentInputTests
    {
        private static CadCommandSession Started(params object[] inputs)
        {
            CadCommandSession session = Session(Plan());
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        [Fact]
        public void PointsTyped_AreKeptAsTheResolvedAbsolutePoint_NewestFirst()
        {
            // AutoCAD 2021 (window): LINE 1,1 then @10,0 then @5<45 then @5,5 offers the points the answers gave.
            CadCommandSession session = Started("LINE", "1,1", "@10,0", "@5<45", "@5,5");

            Assert.Equal(
                new[] { "19.5355,9.5355", "14.5355,4.5355", "11.0000,1.0000", "1.0000,1.0000" },
                session.RecentInput
            );
        }

        [Fact]
        public void APointPickedOnTheCanvas_IsKept_AsAnAbsolutePoint()
        {
            // AutoCAD 2021 (window): the base point prompt of MOVE offered the points of a window picked with the mouse.
            CadCommandSession session = Started("MOVE", new[] { "A1" }, Enter, P(11.71019, -8.91543));

            Assert.StartsWith("Specify second point", session.PromptText, StringComparison.Ordinal);
            Assert.Equal(new[] { "11.7102,-8.9154" }, session.RecentInput);
        }

        [Fact]
        public void TwentyPoints_AreKept_TheOldestLeaving()
        {
            // AutoCAD 2021 (window): 25 points typed in one LINE list 25.0000,0.0000 down to 6.0000,0.0000, 20 rows.
            var inputs = new object[26];
            inputs[0] = "LINE";

            for (int i = 1; i <= 25; i++)
            {
                inputs[i] = i + ",0";
            }

            CadCommandSession session = Started(inputs);

            Assert.Equal(20, session.RecentInput.Count);
            Assert.Equal("25.0000,0.0000", session.RecentInput[0]);
            Assert.Equal("6.0000,0.0000", session.RecentInput[19]);
        }

        [Fact]
        public void APointTypedAgain_MovesToTheTop_AndIsListedOnce()
        {
            CadCommandSession session = Started("LINE", "0,300", "100,300", "@0,50", "100,350");

            Assert.Equal(new[] { "100.0000,350.0000", "100.0000,300.0000", "0.0000,300.0000" }, session.RecentInput);
        }

        [Fact]
        public void ThePointsOfOneCommand_AreOfferedAtTheNextCommand()
        {
            // AutoCAD 2021 (window): a CIRCLE centre 2,2 was offered at LINE's first point.
            CadCommandSession session = Started("CIRCLE", "2,2", "5", "LINE");

            Assert.Equal(new[] { "2.0000,2.0000" }, session.RecentInput);
        }

        [Fact]
        public void AtSelectObjects_NothingIsOffered_NotEvenTheSetsAnsweredBefore()
        {
            // AutoCAD 2021 (window): after ALL, a window pick or P the menu of MOVE's and COPY's Select objects has no Recent Input.
            CadCommandSession session = Started("MOVE", new[] { "A1", "A2" }, Enter, "0,0", "10,0");
            Run(session, "MOVE");

            Assert.StartsWith("Select objects", session.PromptText, StringComparison.Ordinal);
            Assert.Empty(session.RecentInput);
            Assert.False(session.FeedRecentInput(0));
        }

        [Fact]
        public void ANumberTyped_IsKeptOnce_WhateverWayItIsWritten_ToTheDrawingsPlaces()
        {
            // AutoCAD 2021 (window): radii 10, 25, 10 list 10.0000, 25.0000; 10, 10.0, 7.12345 list 7.1235, 10.0000.
            CadCommandSession session = Started("CIRCLE", "0,0", "10", "CIRCLE", "0,0", "25", "CIRCLE", "0,0", "10.0");
            session.InputHistoryModeSource = () => 2;
            Run(session, "CIRCLE", "0,0");

            Assert.Equal(new[] { "10.0000", "25.0000" }, session.RecentInput);

            Run(session, "7.12345", "CIRCLE", "0,0");

            Assert.Equal(new[] { "7.1235", "10.0000", "25.0000" }, session.RecentInput);
        }

        [Fact]
        public void ADistancePrompt_OffersTheDistancesOfThePointsFromTheOrigin()
        {
            // AutoCAD 2021 (window): CIRCLE 2,2 then the radius prompt offers 2.8284; 20,30 gives 36.0555.
            CadCommandSession session = Started("CIRCLE", "2,2");

            Assert.Equal(new[] { "2.8284" }, session.RecentInput);
            Assert.Equal(0, session.RecentInputOwnCount);

            Run(session, "5", "LINE", "20,30", Enter, "CIRCLE", "3,3");

            // The radius typed first, a line, then the distances newest first.
            Assert.Equal(new[] { "5.0000", "4.2426", "36.0555", "2.8284" }, session.RecentInput);
            Assert.Equal(1, session.RecentInputOwnCount);
        }

        [Fact]
        public void AnAnglePrompt_OffersTheAnglesOfThePointsFromTheOrigin()
        {
            // AutoCAD 2021 (window): ROTATE's angle prompt offered the angle of a point (0,0 gave 0).
            CadCommandSession session = Started("ROTATE", new[] { "A1" }, Enter, "10,10");

            Assert.StartsWith("Specify rotation angle", session.PromptText, StringComparison.Ordinal);
            Assert.Equal(new[] { "45" }, session.RecentInput);
        }

        [Fact]
        public void ANumberOfAnotherCommand_IsOfferedAmongTheOthers_AndACommandWithNoneOfItsOwnSeesOneList()
        {
            // AutoCAD 2021 (window, E1 to E3): CIRCLE 5,0 radius 7 then CIRCLE 5,0 offered 7 then, after a line, the others; OFFSET,
            // with nothing of its own, offered one list, the radius among the others; after 3 typed at OFFSET, CIRCLE
            // offered 7, a line, then 3 and the distance of 5,0.
            CadCommandSession session = Started("CIRCLE", "5,0", "7", "CIRCLE", "5,0");

            Assert.Equal(new[] { "7.0000", "5.0000" }, session.RecentInput);
            Assert.Equal(1, session.RecentInputOwnCount);

            Run(session, Esc, "OFFSET");

            Assert.Equal(new[] { "7.0000", "5.0000" }, session.RecentInput);
            Assert.Equal(0, session.RecentInputOwnCount);

            Run(session, "3", Esc, "CIRCLE", "5,0");

            Assert.Equal(new[] { "7.0000", "3.0000", "5.0000" }, session.RecentInput);
            Assert.Equal(1, session.RecentInputOwnCount);
        }

        [Fact]
        public void OffsetsDistancePrompt_OffersTheDistances_AndChoosingOneFeedsTheNumber()
        {
            // AutoCAD 2021 (window, E2): OFFSET asked for its distance offered the distances, the radius typed at CIRCLE among them.
            CadCommandSession session = Started("CIRCLE", "5,0", "7", Esc, "OFFSET");

            Assert.StartsWith("Specify offset distance", session.PromptText, StringComparison.Ordinal);
            Assert.Equal(new[] { "7.0000", "5.0000" }, session.RecentInput);
            Assert.True(session.FeedRecentInput(0));
            Assert.StartsWith("Select object to offset", session.PromptText, StringComparison.Ordinal);
        }

        [Fact]
        public void ThePointsAPromptThatFollowsTheCursorIsAnsweredWith_AreNotKept()
        {
            // SKETCH's pen moves and REVCLOUD Freehand's cursor are answered with a point at each move of the mouse.
            CadCommandSession session = Started("LINE", "1,1", "@10,0", Esc, "SKETCH", P(100, 100));

            for (int i = 1; i <= 10; i++)
            {
                Run(session, P(100 + i, 100));
            }

            Run(session, Enter, Esc, "LINE");

            Assert.Equal(new[] { "100.0000,100.0000", "11.0000,1.0000", "1.0000,1.0000" }, session.RecentInput);
        }

        [Fact]
        public void TheCornersOfAWindowAtSelectObjects_AreKept_TheSecondNewest()
        {
            // AutoCAD 2021 (window, runSEL): a window picked in MOVE gave 11.7102,-8.9154 (the second corner) then -15.6275,8.5487.
            CadCommandSession session = Started("MOVE");
            var box = new DisplayBox(-15.6275, -8.9154, 11.7102, 8.5487);

            Assert.True(session.StartWindow(P(-15.6275, 8.5487)));
            Assert.True(session.EndWindow());
            Assert.True(session.FeedSelection(new[] { "A1" }, box, true));
            Run(session, Enter);

            Assert.StartsWith("Specify base point", session.PromptText, StringComparison.Ordinal);
            Assert.Equal(new[] { "11.7102,-8.9154", "-15.6275,8.5487" }, session.RecentInput);
        }

        [Fact]
        public void ABoxDraggedAtSelectObjects_KeepsItsLowerLeftAndUpperRightCorners()
        {
            CadCommandSession session = Started("MOVE");

            session.FeedSelection(new[] { "A1" }, new DisplayBox(-15.0, -9.0, 12.0, 8.0), true);
            Run(session, Enter);

            Assert.Equal(new[] { "12.0000,8.0000", "-15.0000,-9.0000" }, session.RecentInput);
        }

        [Fact]
        public void TheOppositeCornerTypedAtSelectObjects_IsKept_AndABoxDraggedAfterKeepsItsPressedAndReleasedCorners()
        {
            // The first corner starts the window, the opposite corner is typed at "Specify opposite corner".
            CadCommandSession session = Started("MOVE");

            Assert.True(session.StartWindow(P(-10, -10)));
            Run(session, "50,60");
            Run(session, Enter);

            Assert.StartsWith("Specify base point", session.PromptText, StringComparison.Ordinal);
            Assert.Equal(new[] { "50.0000,60.0000", "-10.0000,-10.0000" }, session.RecentInput);
            Run(session, Esc, "MOVE");

            // A box dragged from (10,0) to (0,10), pressed and released at those corners, keeps them as they were.
            session.DragCorners(P(10, 0), P(0, 10));
            Assert.True(session.FeedSelection(new[] { "A1" }, new DisplayBox(0, 0, 10, 10), true));
            Run(session, Enter);

            Assert.Equal(
                new[] { "0.0000,10.0000", "10.0000,0.0000", "50.0000,60.0000", "-10.0000,-10.0000" },
                session.RecentInput
            );
        }

        [Fact]
        public void AFenceStartedFromAWindowsFirstCorner_LeavesNoStaleCornerForTheNextBox()
        {
            CadCommandSession session = Started("MOVE");

            Assert.True(session.StartWindow(P(100, 100)));
            Run(session, "F", "0,0", "10,0", Enter);
            Assert.True(session.FeedSelection(new[] { "A1" }, new DisplayBox(0, 0, 10, 10), true));
            Run(session, Enter);

            // Both corners of the box, not the one opposite the corner of the abandoned window.
            Assert.Equal(new[] { "10.0000,10.0000", "0.0000,0.0000", "100.0000,100.0000" }, session.RecentInput);
        }

        [Fact]
        public void WhatAProgramFeeds_IsNotKept_AsWhatAScriptFeeds()
        {
            // A Remote client, a tool of Python and the MCP feed through FeedForProgram.
            CadCommandSession session = Started("LINE");

            Assert.True(session.FeedForProgram(() => session.Feed("1,1")));
            Assert.True(session.FeedForProgram(() => session.Feed(P(2, 2))));
            Assert.Empty(session.RecentInput);

            Run(session, "3,3");
            Assert.Equal(new[] { "3.0000,3.0000" }, session.RecentInput);
        }

        [Theory]
        [InlineData(0, 0, 0)]
        [InlineData(1, 0, 0)]
        [InlineData(8, 0, 0)]
        [InlineData(2, 1, 0)]
        [InlineData(4, 5, 0)]
        [InlineData(15, 5, 1)]
        public void TheRadiusPrompt_FollowsInputHistoryMode(int mode, int count, int own)
        {
            // AutoCAD 2021 (window): CIRCLE 0,0 10, then LINE 1,1 2,2, then CIRCLE 3,3. Mode 0, 1 and 8 show no Recent Input;
            // 2 the radius typed alone; 4 the radius with the distances, newest first, one list; 15 the radius, a line, the distances.
            CadCommandSession session = Started("CIRCLE", "0,0", "10", "LINE", "1,1", "2,2", Enter, "CIRCLE", "3,3");
            session.InputHistoryModeSource = () => mode;

            Assert.Equal(count, session.RecentInput.Count);
            Assert.Equal(own, session.RecentInputOwnCount);

            switch (mode)
            {
                case 2:
                    Assert.Equal(new[] { "10.0000" }, session.RecentInput);
                    break;
                case 4:
                    Assert.Equal(new[] { "4.2426", "2.8284", "1.4142", "10.0000", "0.0000" }, session.RecentInput);
                    break;
                case 15:
                    Assert.Equal(new[] { "10.0000", "4.2426", "2.8284", "1.4142", "0.0000" }, session.RecentInput);
                    break;
            }
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(1, 0)]
        [InlineData(8, 0)]
        [InlineData(2, 3)]
        [InlineData(4, 3)]
        [InlineData(15, 3)]
        public void ThePointPrompt_FollowsInputHistoryMode(int mode, int count)
        {
            // AutoCAD 2021 (window): points typed at LINE show at its next point with 2, 4 and 15, and are hidden with 0, 1 and 8.
            CadCommandSession session = Started("LINE", "0,0", "1,1", "2,2");
            session.InputHistoryModeSource = () => mode;

            Assert.Equal(count, session.RecentInput.Count);
        }

        [Fact]
        public void InputOfARoutineAScriptAndAMacro_IsNotKept_ButWhatIsTypedAfterIs()
        {
            // AutoCAD 2021 (window): only text typed at the command line and points picked are put in the list.
            CadCommandSession session = Started("(command \"_.LINE\" \"1,1\" \"2,2\" \"\")", "LINE");

            Assert.Empty(session.RecentInput);
            Run(session, Esc);

            session.RunMacro("^C^C_LINE;3,3;4,4;;", "Probe", session.Feed);
            Run(session, "LINE");

            Assert.Empty(session.RecentInput);
            Run(session, Esc);

            string file = Path.Combine(Path.GetTempPath(), "gh-recent-" + Guid.NewGuid().ToString("N") + ".scr");
            File.WriteAllText(file, "LINE 5,5 6,6 \n");

            try
            {
                Run(session, "SCRIPT", file, "LINE");
            }
            finally
            {
                File.Delete(file);
            }

            Assert.Empty(session.RecentInput);
            Run(session, "7,7");
            Assert.Equal(new[] { "7.0000,7.0000" }, session.RecentInput);
        }

        [Fact]
        public void AnEntryChosen_AnswersThePromptWithIt_AsTheListShowsIt()
        {
            CadCommandSession session = Started("CIRCLE", "2,2", "5", "CIRCLE", "9,9");

            // 5.0000 is the radius typed at CIRCLE; the others follow the line.
            Assert.True(session.FeedRecentInput(1));
            Assert.False(session.IsRunning);
            Assert.False(session.FeedRecentInput(0));
        }

        [Fact]
        public void APointOutsideLimitsWithLimcheckOn_IsNotKept()
        {
            // AutoCAD 2021 (accoreconsole): LIMCHECK 1 refuses 50,50 with **Outside limits and leaves LASTPOINT at 5,0.
            CadCommandSession session = Started("LIMITS", "0,0", "10,10", "LIMCHECK", "1", "LINE", "1,1", "5,0");

            Assert.False(session.Feed("50,50"));
            Assert.Equal(
                new[] { "5.0000,0.0000", "1.0000,1.0000", "10.0000,10.0000", "0.0000,0.0000" },
                session.RecentInput
            );
            Assert.DoesNotContain("50.0000,50.0000", session.RecentInput);

            Run(session, "2,2");
            Assert.Equal("2.0000,2.0000", session.RecentInput[0]);
        }

        [Fact]
        public void ZeroLengthAndNonPositiveAnswersRefusedByAPrompt_AreNotKept()
        {
            // AutoCAD 2021 (accoreconsole): CIRCLE radius 0 and 2,2 (zero radius) and OFFSET 0 are refused with
            // "Value must be positive and nonzero.".
            CadCommandSession session = Started("CIRCLE", "2,2", "0", "-5");

            Assert.StartsWith("Specify radius of circle", session.PromptText, StringComparison.Ordinal);
            Assert.Equal(new[] { "2.8284" }, session.RecentInput);
            Assert.Equal(0, session.RecentInputOwnCount);

            // Moving another point above 2,2 via transparent ZOOM Window, then answering the radius prompt with the
            // centre 2,2 (zero radius), must neither record it nor promote 2,2 to the top.
            Run(session, "'ZOOM", "W", "3,4", "10,10", "2,2", "5", "LINE");

            Assert.Equal(new[] { "10.0000,10.0000", "3.0000,4.0000", "2.0000,2.0000" }, session.RecentInput);

            Run(session, Esc, "OFFSET", "0");

            Assert.StartsWith("Specify offset distance", session.PromptText, StringComparison.Ordinal);
            Assert.DoesNotContain("0.0000", session.RecentInput);
            Assert.Equal(0, session.RecentInputOwnCount);
        }

        [Fact]
        public void ZeroLengthTwoPointDistanceAndCollinearRectangleCornerRefused_AreNotKept()
        {
            // Two-point zero distance via getdist with initget 6 (no zero, no negative): neither 0 nor the coincident
            // second point is kept.
            CadCommandSession session = Started("(progn (initget 6) (getdist \"D: \"))", "0", "5,5", "5,5");

            Assert.Empty(session.RecentInput);
            Run(session, Esc);

            // RECTANG refuses a second corner collinear with the first ("*Invalid* The corners lie in a line.").
            Run(session, "RECTANG", "1,1", "1,5");

            Assert.StartsWith("Specify other corner point", session.PromptText, StringComparison.Ordinal);
            Assert.Equal(new[] { "1.0000,1.0000" }, session.RecentInput);

            // An out-of-range integer refused by POLYGON is not kept either, even when Quiet hides the history lines.
            Run(session, Esc);
            session.Quiet = true;
            Run(session, "POLYGON", "2");

            Assert.StartsWith("Enter number of sides", session.PromptText, StringComparison.Ordinal);
            Assert.Empty(session.RecentInput);
        }

        [Fact]
        public void APointWhoseOwnStepChangesTheUcs_IsKeptInTheUcsCurrentWhenGiven()
        {
            // Moving the UCS to 10,10 changes the UCS during that step; the point must be kept as 10.0000,10.0000
            // (in the UCS current when given), not 0.0000,0.0000 in the new UCS.
            CadCommandSession session = Started("UCS", "M", "10,10", "LINE");

            Assert.Equal(new[] { "10.0000,10.0000" }, session.RecentInput);

            Run(session, "5,5");
            Assert.Equal(new[] { "5.0000,5.0000", "10.0000,10.0000" }, session.RecentInput);
        }
    }
}
