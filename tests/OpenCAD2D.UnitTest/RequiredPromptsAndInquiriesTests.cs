using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Prompt behaviour measured in AutoCAD 2021 (accoreconsole, 2026-12-15): Enter at the required point or name of ROTATE,
    /// SCALE, MIRROR, ALIGN, TEXT, MTEXT, POLYGON, -BLOCK, -ATTDEF and -TABLE is refused with the words a text the prompt cannot
    /// take gets and the prompt is asked again; Enter at OFFSET's second point takes the distance offered; an implied window
    /// leaves REDO alone; DIST measures in space; TEXTEVAL evaluates only the text typed on the command line; -OSNAP runs inside
    /// another command and a session with no window has an OSMODE.
    /// </summary>
    public class RequiredPromptsAndInquiriesTests : IDisposable
    {
        /// <summary>The marker standing for the selection of the line the drawing holds, made with Enter.</summary>
        private const string Selected = "<line selected>";

        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Start(out DxfLine line, params object[] inputs)
        {
            CadDocument document = Blank();
            line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            document.Database.ModelSpace.AppendEntity(line);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            foreach (object input in inputs)
            {
                if (ReferenceEquals(input, Selected))
                {
                    Run(session, new[] { line.Handle }, Enter);
                }
                else
                {
                    Run(session, input);
                }
            }

            return session;
        }

        public static IEnumerable<object[]> RequiredPrompts()
        {
            const string invalidPoint = "Invalid point.";
            const string invalid2D = "Invalid 2D point.";
            const string pointOrKeyword = "Point or option keyword required.";
            const string distance = "Requires numeric distance or second point.";
            const string input = "Invalid input.";

            yield return Case("ROTATE", invalidPoint, "Specify base point:", "ROTATE", Selected);
            yield return Case("SCALE", invalidPoint, "Specify base point:", "SCALE", Selected);
            yield return Case("MIRROR first", invalid2D, "Specify first point of mirror line:", "MIRROR", Selected);
            yield return Case(
                "MIRROR second",
                invalid2D,
                "Specify second point of mirror line:",
                "MIRROR",
                Selected,
                P(0, 0)
            );
            yield return Case("ALIGN first source", input, "Specify first source point:", "ALIGN", Selected);
            yield return Case(
                "ALIGN first destination",
                input,
                "Specify first destination point:",
                "ALIGN",
                Selected,
                P(0, 0)
            );
            yield return Case(
                "ALIGN second destination",
                input,
                "Specify second destination point:",
                "ALIGN",
                Selected,
                P(0, 0),
                P(10, 10),
                P(50, 0)
            );
            yield return Case(
                "ALIGN third destination",
                input,
                "Specify third destination point:",
                "ALIGN",
                Selected,
                P(0, 0),
                P(10, 10),
                P(50, 0),
                P(50, 30),
                P(0, 50)
            );
            yield return Case("TEXT justified point", invalidPoint, "Specify middle point of text:", "TEXT", "J", "MC");
            yield return Case(
                "TEXT justification",
                "Invalid option keyword.",
                "Enter an option [Left/Center/Right/Align/Middle/Fit/TL/TC/TR/ML/MC/MR/BL/BC/BR]:",
                "TEXT",
                "J"
            );
            yield return Case(
                "TEXT second endpoint",
                invalid2D,
                "Specify second endpoint of text baseline:",
                "TEXT",
                "J",
                "A",
                P(0, 0)
            );
            yield return Case("MTEXT first corner", invalidPoint, "Specify first corner:", "MTEXT");
            yield return Case("POLYGON centre", pointOrKeyword, "Specify center of polygon or [Edge]:", "POLYGON", "5");
            yield return Case("POLYGON radius", distance, "Specify radius of circle:", "POLYGON", "5", P(0, 0), "I");
            yield return Case(
                "POLYGON edge first",
                invalidPoint,
                "Specify first endpoint of edge:",
                "POLYGON",
                "5",
                "E"
            );
            yield return Case(
                "POLYGON edge second",
                invalid2D,
                "Specify second endpoint of edge:",
                "POLYGON",
                "5",
                "E",
                P(0, 0)
            );
            yield return Case(
                "-BLOCK base point",
                pointOrKeyword,
                "Specify insertion base point or [Annotative/mOde]:",
                "-BLOCK",
                "BLK1"
            );
            yield return Case("-ATTDEF tag", "Tag cannot be null", "Enter attribute tag name:", "-ATTDEF", Enter);
            yield return Case(
                "-TABLE insertion point",
                pointOrKeyword,
                "Specify insertion point or [Style/Width/Height]:",
                "-TABLE",
                Enter,
                Enter
            );
        }

        private static object[] Case(string label, string refusal, string prompt, params object[] inputs) =>
            new object[] { label, refusal, prompt, inputs };

        [Theory]
        [MemberData(nameof(RequiredPrompts))]
        public void EnterAtARequiredPromptIsRefusedWithTheWordsOfAnAnswerItCannotTake_AndThePromptIsAskedAgain(
            string label,
            string refusal,
            string prompt,
            object[] inputs
        )
        {
            CadCommandSession session = Start(out _, inputs);
            Assert.True(session.IsRunning, label + ": the command is not at the prompt before Enter");
            Assert.Equal(prompt, session.Prompt.Text);

            for (int times = 0; times < 2; times++)
            {
                session.Enter();

                Assert.True(session.IsRunning, label + ": Enter ended the command");
                Assert.Equal(prompt, session.Prompt.Text);
                Assert.Equal(refusal, session.History.Last());
            }

            // Esc alone ends the command there.
            session.Escape();
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void EnterAtARequiredPromptWritesTheWordsOfTheTextItCannotTake_ForTextTypedToo()
        {
            // The words an Enter gets are those a typed word gets: MIRROR and ALIGN say what AutoCAD 2021 says.
            CadCommandSession mirror = Start(out _, "MIRROR", Selected);
            mirror.Feed("abc");
            Assert.Equal("Invalid 2D point.", mirror.History.Last());

            CadCommandSession align = Start(out _, "ALIGN", Selected);
            align.Feed("abc");
            Assert.Equal("Invalid input.", align.History.Last());
        }

        [Fact]
        public void EnterAtTheSecondSourcePointOfAlignMovesTheObjectsByThePairAsBefore()
        {
            CadCommandSession session = Start(out DxfLine line, "ALIGN", Selected, P(0, 0), P(10, 10), Enter);

            Assert.False(session.IsRunning);
            Near(new GeoPoint3(10, 10, 0), line.StartPoint);
        }

        [Fact]
        public void EnterAtScaleFactorEndsTheCommandAsBefore()
        {
            CadCommandSession session = Start(out DxfLine line, "SCALE", Selected, P(0, 0), Enter);

            Assert.False(session.IsRunning);
            Near(new GeoPoint3(100, 0, 0), line.EndPoint);
        }

        [Fact]
        public void EnterAtTheSecondPointOfOffsetsDistanceTakesTheDistanceTheFirstPromptOffered()
        {
            // AutoCAD 2021: with OFFSETDIST 7, "5,5" then Enter at "Specify second point:" goes on to "Select object to offset" with the
            // distance 7 (OFFSETDIST stays 7); with Through offered it goes on with Through.
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            document.Database.ModelSpace.AppendEntity(line);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "OFFSET", "7", new[] { line.Handle }, P(50, 20), Enter);
            Assert.False(session.IsRunning);

            Run(session, "OFFSET", P(5, 5), Enter);

            Assert.True(session.IsRunning);
            Assert.StartsWith("Select object to offset", session.Prompt.Text);
            Run(session, new[] { line.Handle }, P(50, -20), Enter);
            Assert.False(session.IsRunning);

            List<DxfLine> lines = All<DxfLine>(document.ModelSpace);
            Assert.Equal(3, lines.Count);
            Assert.Contains(lines, l => Math.Abs(l.StartPoint.Y - 7.0) < 1E-9);
            Assert.Contains(lines, l => Math.Abs(l.StartPoint.Y + 7.0) < 1E-9);

            // With Through offered (the first run), Enter goes on to the through-point question.
            CadCommandSession through = Start(out _, "OFFSET", P(5, 5), Enter);
            Assert.True(through.IsRunning);
            Assert.StartsWith("Select object to offset", through.Prompt.Text);
        }

        [Fact]
        public void AnImpliedWindowOnNothingLeavesRedoAlone()
        {
            // A selection at the Command prompt is no command: after U, a window on nothing and REDO the line is back (AutoCAD 2021's
            // console takes no window at Command:, so this follows its documentation: REDO reverses the last U or UNDO).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            Run(session, "U");
            Assert.Empty(All<DxfLine>(document.ModelSpace));

            Assert.True(session.StartWindow(P(500, 500)));
            Run(session, P(600, 600));
            Assert.False(session.IsRunning);
            Run(session, "REDO");

            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.DoesNotContain("Nothing to redo", session.History.Last());
        }

        [Fact]
        public void ACommandAfterUStillClearsRedo()
        {
            // The rule the implied window is excepted from: a command that completes (ID here) clears what REDO would bring back.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            Run(session, "U");
            Run(session, "ID", P(1, 1));
            Run(session, "REDO");

            Assert.Empty(All<DxfLine>(document.ModelSpace));
        }

        [Fact]
        public void DistMeasuresInSpace_ThreeDimensionalDistanceAnglesAndDeltaZ()
        {
            // AutoCAD 2021: DIST 0,0,0 to 300,400,1200 says "Distance = 1300.0000,  Angle in XY Plane = 53,  Angle from XY Plane = 67"
            // and "Delta X = 300.0000,  Delta Y = 400.0000,   Delta Z = 1200.0000".
            CadDocument document = Blank();
            document.Database.Auprec = 0;
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "DIST", "0,0,0", "300,400,1200");

            Assert.Contains(
                "Distance = 1300.0000,  Angle in XY Plane = 53,  Angle from XY Plane = 67",
                session.History
            );
            Assert.Equal("Delta X = 300.0000,  Delta Y = 400.0000,   Delta Z = 1200.0000", session.History.Last());
            Assert.Equal(1300.0, session.Registry.FindVariable("DISTANCE").GetNumbers(session)[0], 9);
        }

        [Fact]
        public void DistDownwardsInSpaceReportsTheNegativeDeltaZ()
        {
            CadDocument document = Blank();
            document.Database.Auprec = 0;
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "DIST", "0,0,100", "0,0,50");

            Assert.Equal("Delta X = 0.0000,  Delta Y = 0.0000,   Delta Z = -50.0000", session.History.Last());
            Assert.Contains("Distance = 50.0000,  Angle in XY Plane = 0,  Angle from XY Plane = 270", session.History);
        }

        [Fact]
        public void TextEvalOneTakesTheLinesOfTextDrawnOnTheScreenAsTyped()
        {
            // AutoCAD 2021: TEXTEVAL 1 evaluates the text typed at -TEXT and -MTEXT (probed: "(strcat \"a\" \"b\")" is "ab", "(TYP.)" an
            // AutoLISP error); TEXT and the in-place MTEXT editor take "(TYP.)" as typed.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "TEXTEVAL", "1");

            Run(session, "TEXT", "0,0", "2.5", "0", "(TYP.)", Enter);
            Assert.Equal("(TYP.)", Assert.Single(All<DxfDBText>(document.ModelSpace)).TextString);

            Run(session, "MTEXT", P(0, 100), P(100, 0), "(ALL DIMS IN MM)");
            Assert.Equal("(ALL DIMS IN MM)", Assert.Single(All<DxfMText>(document.ModelSpace)).Contents);

            // On the command line it is still evaluated.
            Run(session, "-TEXT", "0,50", "2.5", "0", "(strcat \"a\" \"b\")");
            Assert.Equal("ab", All<DxfDBText>(document.ModelSpace).Last().TextString);
        }

        [Fact]
        public void TextEvalOneEvaluatesTheTextOfTextInAScriptAndFedByAProgram_AsOnTheCommandLine()
        {
            // AutoCAD 2021's help: TEXT takes its input literally "unless it is executed completely from a script or AutoLISP
            // expression", where TEXTEVAL 1 evaluates it; a program (Remote, MCP) feeds the session as a script does.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "TEXTEVAL", "1");

            string file = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "gh-texteval-" + Guid.NewGuid().ToString("N") + ".scr"
            );
            System.IO.File.WriteAllText(file, "TEXT 0,50 2.5 0 (strcat \"s\" \"c\")\n\n");

            try
            {
                Run(session, "SCRIPT", file);
            }
            finally
            {
                System.IO.File.Delete(file);
            }

            Assert.Equal("sc", Assert.Single(All<DxfDBText>(document.ModelSpace)).TextString);

            session.FeedForProgram(() => session.Feed("TEXT"));
            session.FeedForProgram(() => session.Feed("0,80"));
            session.FeedForProgram(() => session.Feed("2.5"));
            session.FeedForProgram(() => session.Feed("0"));
            session.FeedForProgram(() => session.Feed("(strcat \"p\" \"r\")"));
            session.Enter();
            Assert.Equal("pr", All<DxfDBText>(document.ModelSpace).Last().TextString);
        }

        [Fact]
        public void ASessionWithNoWindowSnapsNoTypedPointInAScript()
        {
            // OSMODE 0 there: a script's LINE 100.01,0.01 starts where it says, not at the end of the line drawn before.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", "100,0", "200,50", Enter);

            string file = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "gh-osmode-" + Guid.NewGuid().ToString("N") + ".scr"
            );
            System.IO.File.WriteAllText(file, "LINE 100.01,0.01 200,50\n\n");

            try
            {
                Run(session, "SCRIPT", file);
            }
            finally
            {
                System.IO.File.Delete(file);
            }

            Near(new GeoPoint3(100.01, 0.01, 0), All<DxfLine>(document.ModelSpace).Last().StartPoint);
        }

        [Fact]
        public void EnterAtAPromptThatRefusesItIsTakenAsTheDefaultWhereThePromptHasOne()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            bool answered = false;
            session.Registry.Add(new CadCommand("PICKX", c => AskedWithDefault(c, () => answered = true)));

            Run(session, "PICKX");
            session.Enter();

            Assert.True(answered);
            Assert.False(session.IsRunning);
        }

        private static IEnumerable<CadPrompt> AskedWithDefault(CadCommandContext c, Action answered)
        {
            yield return CadPrompt.ForPoint("Specify point", null, null, "0,0").RefusingEmpty();
            answered();
        }

        [Fact]
        public void DashOsnapRunsInsideAnotherCommand_AsAutoCadsDoes()
        {
            // AutoCAD 2021: at LINE's next point, '-OSNAP writes "Current osnap modes" when any is on, asks ">>Enter list of object snap
            // modes:", sets OSMODE and resumes LINE.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0));

            Run(session, "'-OSNAP");

            Assert.True(session.IsTransparent);
            Assert.Equal(">>Enter list of object snap modes:", session.Prompt.Text);

            Run(session, "END,MID");

            Assert.False(session.IsTransparent);
            Assert.Contains("Resuming LINE command.", session.History);
            Assert.Equal(3.0, session.Registry.FindVariable("OSMODE").GetNumbers(session)[0], 9);
        }

        [Fact]
        public void ASessionWithNoWindowHasAnOsmodeOfNone_SoTypedPointsStayExact()
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;

            CadSystemVariable osmode = session.Registry.FindVariable("OSMODE");
            Assert.NotNull(osmode);
            Assert.Equal(0.0, osmode.GetNumbers(session)[0], 9);

            Run(session, "-OSNAP", "END");
            Assert.Equal(1.0, osmode.GetNumbers(session)[0], 9);
        }
    }
}
