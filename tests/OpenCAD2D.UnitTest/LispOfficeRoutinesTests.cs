using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The AutoLISP an office routine calls every day, with what AutoCAD 2021's accoreconsole gave for the same calls (probes a1
    /// to a7 of the fp3 package): <c>ssget</c> with the point mode <c>+.</c>, <c>entmake</c> with groups 67 and 410, <c>layoutlist</c>,
    /// <c>initdia</c>, <c>acad_colordlg</c> and <c>startapp</c>. The console has none of the last four, so what they give is the
    /// documented behaviour and is marked so.
    /// </summary>
    public sealed class LispOfficeRoutinesTests : IDisposable
    {
        // Ends the routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Eval(CadCommandSession session, string code)
        {
            LispResult result = session.Lisp.Run(code);
            return result.Failed ? "error: " + result.Error : LispInterpreter.Print(result.Value, true);
        }

        #region ssget with +.

        [Fact]
        public void SsgetPlusDotSingle_TakesTheObjectAtTheTypedPoint_AndEndsAtOnce()
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (fp3 a1, R1): "Select objects:" then 5,0 on the line gives a set of that one line, no second prompt.
            Value(session, "(setq s (ssget \"_+.:E:S\" '((0 . \"LINE\"))))");
            Assert.True(session.IsLispWaiting);
            Run(session, "5,0");

            Assert.False(session.IsRunning);
            Assert.Equal("1", Value(session, "(sslength s)"));
            Assert.Equal("\"LINE\"", Value(session, "(cdr (assoc 0 (entget (ssname s 0))))"));
        }

        [Fact]
        public void SsgetPlusDotSingle_OfAnObjectTheFilterRefuses_GivesNilAtOnce()
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (fp3 a2, C5): the pick on the line with a CIRCLE filter gives nil and the call ends; it asks no more.
            Value(session, "(setq s (ssget \"_+.:E:S\" '((0 . \"CIRCLE\"))))");
            Run(session, "5,0");

            Assert.False(session.IsRunning);
            Assert.Equal("nil", Value(session, "!s"));
        }

        [Fact]
        public void SsgetPlusDotSingle_OfNothing_GivesNil()
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (fp3 a1, R3): a point on no object gives nil, the call ends.
            Value(session, "(setq s (ssget \"_+.:E:S\"))");
            Run(session, "5,5");

            Assert.False(session.IsRunning);
            Assert.Equal("nil", Value(session, "!s"));
        }

        [Fact]
        public void SsgetPlusDotWithoutSingle_AsksUntilEnter_LikeTheColonMode()
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (fp3 a2, C3/C4): "+.:E" says "1 found" and asks again; Enter ends it.
            Value(session, "(setq s (ssget \"_+.:E\"))");
            Run(session, "5,0");

            Assert.True(session.IsRunning);
            Assert.Contains("1 found", session.History.Select(l => l.Trim()));

            Run(session, Enter);

            Assert.Equal("1", Value(session, "(sslength s)"));
        }

        [Fact]
        public void SsgetPlusDotSingleLocked_LeavesOutAnObjectOnALockedLayer()
        {
            CadCommandSession session = Q5();
            Run(session, "-LAYER", "Lock", "GHA", Enter);

            // AutoCAD 2021 (fp3 a2, C7): "+.:E:S:L" on a locked layer says "1 was on a locked layer." and gives nil.
            Value(session, "(setq s (ssget \"_+.:E:S:L\"))");
            Run(session, "5,0");

            Assert.False(session.IsRunning);
            Assert.Contains("1 was on a locked layer.", session.History.Select(l => l.Trim()));
            Assert.Equal("nil", Value(session, "!s"));

            // without :L the same pick gives the line (C6 is the same call on an unlocked layer)
            Value(session, "(setq s (ssget \"_+.:E:S\"))");
            Run(session, "5,0");

            Assert.Equal("1", Value(session, "(sslength s)"));
        }

        [Theory]
        [InlineData("(ssget \":$\" '(\"Pick lines:\" \"Remove lines:\") '((0 . \"LINE\")))", "bad point argument")]
        [InlineData("(ssget \":$\" '(\"Pick lines:\" \"Remove lines:\"))", "bad point argument")]
        [InlineData("(ssget \":$\" '(\"Pick lines:\"))", "bad point argument")]
        [InlineData("(ssget \":$\" \"Pick lines:\")", "bad point argument")]
        [InlineData("(ssget \":$\" '(nil nil))", "bad SSGET list")]
        [InlineData("(ssget \"_+.:$\" '(\"Pick lines:\" \"Remove lines:\") '((0 . \"LINE\")))", "bad point argument")]
        public void SsgetWithThePromptMode_IsRefusedAsAutoCads2021ConsoleRefusesIt(string form, string error)
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (fp3 a7): the prompt pair of ":$" is not taken in the console: it is read as the filter and refused
            Assert.Equal("error: " + error, Eval(session, form));
        }

        [Fact]
        public void SsgetPlusDot_PickedOnNothing_StartsNoWindow()
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (fp3 a10, F1): where ":S" would ask "Specify opposite corner:", "+.:S" gives nil at once
            Value(session, "(setq s (ssget \"+.:S\"))");
            Run(session, "-3,-3");

            Assert.False(session.IsRunning);
            Assert.DoesNotContain("Specify opposite corner:", session.History.Select(l => l.Trim()));
            Assert.Equal("nil", Value(session, "!s"));
            Assert.Single(session.History, l => l.Trim() == "Select objects: -3,-3");

            // without :S the miss says "0 found" and asks again (F3), the point written once
            int before = session.History.Count;
            Value(session, "(setq s (ssget \"+.:E\"))");
            Run(session, "-3,-3");

            Assert.True(session.IsRunning);
            Assert.Equal("0 found", session.History.Last().Trim());
            Assert.Single(session.History.Skip(before), l => l.Trim() == "Select objects: -3,-3");
        }

        [Fact]
        public void SsgetPlusDot_RefusesTheOptionsOfAWindow()
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (fp3 a10, F4, F11): W, ALL and L are invalid, and the words say what is expected
            Value(session, "(setq s (ssget \"+.:S\"))");
            Run(session, "W");

            Assert.True(session.IsRunning);
            Assert.Contains("*Invalid selection*", session.History.Select(l => l.Trim()));
            Assert.Contains("Expects a single object.", session.History.Select(l => l.Trim()));

            Run(session, "ALL");
            Assert.True(session.IsRunning);

            // AutoCAD 2021 (fp3 a11): with :S no option is kept, A, R, U and SI are as invalid as W
            foreach (string option in new[] { "A", "R", "U", "SI" })
            {
                int before = session.History.Count;
                Run(session, option);
                Assert.True(session.IsRunning);
                Assert.Equal("Expects a single object.", session.History.Last().Trim());
                Assert.Contains("*Invalid selection*", session.History.Skip(before).Select(l => l.Trim()));
            }

            Run(session, "5,0");
            Assert.False(session.IsRunning);

            Value(session, "(setq s (ssget \"+.:E\"))");
            Run(session, "W");

            Assert.True(session.IsRunning);
            Assert.Equal("Expects a point or Add/Remove/Undo/SIngle", session.History.Last().Trim());

            // the options it keeps work: Remove, then a pick takes the object out again
            Run(session, "5,0", "R", "5,0", Enter);
            Assert.Equal("nil", Value(session, "!s"));
        }

        [Theory]
        [InlineData(":E:S")]
        [InlineData("_:S:E")]
        public void SsgetEdgeSingle_PickedOnNothing_EndsWithNilAtOnce(string mode)
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (fp3 a11, G6): where ":S" asks "Specify opposite corner:" (G5), ":E:S" gives nil at a pick on nothing,
            // the prompt is not asked again and the next line is a command
            Value(session, "(setq s (ssget \"" + mode + "\"))");
            Run(session, "-3,-3");

            Assert.False(session.IsRunning);
            Assert.DoesNotContain("Specify opposite corner:", session.History.Select(l => l.Trim()));
            Assert.Equal("nil", Value(session, "!s"));

            // the point typed is written once, as AutoCAD 2021 writes it (a11 G6)
            Assert.Single(session.History, l => l.Trim() == "Select objects: -3,-3");

            // a pick on an object still takes it (fp3 a9, E4)
            Value(session, "(setq s (ssget \"" + mode + "\"))");
            Run(session, "5,0");

            Assert.False(session.IsRunning);
            Assert.Equal("1", Value(session, "(sslength s)"));

            // ":S" alone keeps asking for the opposite corner (fp3 a11, G5)
            Value(session, "(setq s (ssget \":S\"))");
            Run(session, "-3,-3");

            Assert.True(session.IsRunning);
        }

        [Theory]
        [InlineData(":E")]
        [InlineData(":E:L")]
        [InlineData("_:L:E")]
        public void SsgetEdge_PickedOnNothing_SaysZeroFoundAndAsksAgain_AndStartsNoWindow(string mode)
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (ms1 m2, m2d): ":E" at a point on no object says "0 found" and asks again, the next point on nothing
            // too, with no "Specify opposite corner:"; Enter ends with nil. ":S" and ":L" alone start a window (G5, K4).
            Value(session, "(setq s (ssget \"" + mode + "\"))");
            Run(session, "-3,-3");

            Assert.True(session.IsRunning);
            Assert.Equal("0 found", session.History.Last().Trim());
            Assert.DoesNotContain("Specify opposite corner:", session.History.Select(l => l.Trim()));
            Assert.Single(session.History, l => l.Trim() == "Select objects: -3,-3");

            Run(session, "12,8");
            Assert.True(session.IsRunning);
            Assert.Equal("0 found", session.History.Last().Trim());
            Assert.DoesNotContain("Specify opposite corner:", session.History.Select(l => l.Trim()));

            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("nil", Value(session, "!s"));
        }

        [Fact]
        public void SsgetEdge_KeepsItsOptions_AWindowTypedStillWorksAfterAMiss()
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (ms1 m2c K1, K7): unlike "+.:E", ":E" takes W, C, ALL, L, A and SI typed.
            Value(session, "(setq s (ssget \":E\"))");
            Run(session, "-3,-3", "W", "-3,-3", "12,3");

            Assert.Equal("1 found", session.History.Last().Trim());
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("1", Value(session, "(sslength s)"));

            // the edge mode with a pick on an object takes it, and ":L" alone still starts a window
            Value(session, "(setq s (ssget \":E\"))");
            Run(session, "5,0", Enter);
            Assert.Equal("1", Value(session, "(sslength s)"));

            Value(session, "(setq s (ssget \":L\"))");
            Run(session, "-3,-3");
            Assert.True(session.IsRunning);
            Assert.True(session.IsWindowing);
            Run(session, Esc);
        }

        [Fact]
        public void SsgetSingle_WithAWindowThatFindsNothing_EndsWithNil()
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (fp3 a9 E6, a11 G5): ":S", a point on nothing, then an opposite corner round nothing: nil, the call ends
            Value(session, "(setq s (ssget \":S\"))");
            Run(session, "-3,-3");
            Assert.True(session.IsRunning);
            Run(session, "-1,-1");

            Assert.False(session.IsRunning);
            Assert.Equal("nil", Value(session, "!s"));
            Assert.DoesNotContain("0 found", session.History.Select(l => l.Trim()));

            // a window that finds something still ends it with the set (E7)
            Value(session, "(setq s (ssget \":S\"))");
            Run(session, "-3,-3", "11,1");
            Assert.False(session.IsRunning);
            Assert.Equal("1", Value(session, "(sslength s)"));
        }

        [Fact]
        public void SsgetSingle_OfAnObjectTheFilterRefuses_EndsWithNilAndWritesNothing()
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (fp3 a9, E2): ":S" with a CIRCLE filter, a pick on the line gives nil and the call ends
            Value(session, "(setq s (ssget \":S\" '((0 . \"CIRCLE\"))))");
            Run(session, "5,0");

            Assert.False(session.IsRunning);
            Assert.Equal("nil", Value(session, "!s"));
            Assert.DoesNotContain("0 found", session.History.Select(l => l.Trim()));
        }

        [Theory]
        [InlineData("(ssget \"_+.\")", "too few arguments")] // AutoCAD 2021 (fp3 a1, R5): not nil
        [InlineData("(ssget \"_+.\" '(5 0))", "too few arguments")] // R6
        [InlineData("(ssget \"_+.:E:S\" '(5 0))", "bad point argument")] // R7
        [InlineData("(ssget \"_+.:E:S\" '(5 0) '((0 . \"LINE\")))", "too many arguments")] // R8
        [InlineData("(ssget \":E:S\" '((0 . \"LINE\")) 7)", "too many arguments")] // fp3 a8
        [InlineData("(ssget \":S\" '(5 0))", "bad point argument")] // fp3 a8
        [InlineData("(ssget \":$\" nil '((0 . \"LINE\")))", "too many arguments")] // fp3 a7
        public void SsgetPlusDot_WithArgumentsItDoesNotTake_RaisesAutoCadsErrors(string form, string error)
        {
            CadCommandSession session = Q5();

            Assert.Equal("error: " + error, Eval(session, form));
        }

        #endregion

        #region entmake with 67 and 410

        // A drawing with the layouts Layout1, Second and Alpha, on the Model tab.
        private static CadCommandSession Layouts()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(command \"_.-LAYOUT\" \"_N\" \"Second\")");
            Value(session, "(command \"_.-LAYOUT\" \"_N\" \"Alpha\")");
            return session;
        }

        // The space groups of an entity just made: (67 410).
        private const string Spaces = "(list (cdr (assoc 67 (entget e))) (cdr (assoc 410 (entget e))))";

        private static string Made(CadCommandSession session, string groups)
        {
            Value(session, "(setq e (entmakex '((0 . \"LINE\") " + groups + " (10 0.0 0.0 0.0) (11 100.0 0.0 0.0))))");
            return Value(session, Spaces);
        }

        [Theory]
        [InlineData("(67 . 1) (410 . \"Layout1\")", "(1 \"Layout1\")")] // AutoCAD 2021 (fp3 a3, m1): from the Model tab, on Layout1
        [InlineData("(67 . 1)", "(1 \"Layout1\")")] // m2: 67 alone is the layout last shown, here the first
        [InlineData("(410 . \"Second\")", "(1 \"Second\")")] // m3: 410 alone names the layout
        [InlineData("(410 . \"Model\")", "(0 \"Model\")")] // m4
        [InlineData("(67 . 0)", "(0 \"Model\")")] // m5
        [InlineData("(67 . 0) (410 . \"Layout1\")", "(1 \"Layout1\")")] // m6: 410 wins over 67
        [InlineData("(67 . 1) (410 . \"Model\")", "(0 \"Model\")")] // m7
        [InlineData("(410 . \"Nope\")", "(0 \"Model\")")] // m8: no such layout, the current space
        [InlineData("(410 . \"layout1\")", "(1 \"Layout1\")")] // m9: the case of the name does not matter
        [InlineData("(410 . \"SECOND\")", "(1 \"Second\")")] // m10
        [InlineData("(67 . 5)", "(1 \"Layout1\")")] // m11: any 67 but 0 is paper space
        public void EntmakexFromTheModelTab_PutsTheEntityWhereGroups67And410SayAsAutoCad(string groups, string expected)
        {
            CadCommandSession session = Layouts();

            Assert.Equal(expected, Made(session, groups));
            Assert.Equal("\"Model\"", Value(session, "(getvar \"CTAB\")"));
        }

        [Theory]
        [InlineData("", "(1 \"Second\")")] // AutoCAD 2021 (fp3 a3, p1): the layout shown
        [InlineData("(67 . 0)", "(0 \"Model\")")] // p2
        [InlineData("(410 . \"Model\")", "(0 \"Model\")")] // p3
        [InlineData("(67 . 1)", "(1 \"Second\")")] // p4
        [InlineData("(410 . \"Layout1\")", "(1 \"Layout1\")")] // p5
        [InlineData("(67 . 1) (410 . \"Model\")", "(0 \"Model\")")] // p6
        public void EntmakexFromALayoutTab_PutsTheEntityWhereGroups67And410SayAsAutoCad(string groups, string expected)
        {
            CadCommandSession session = Layouts();
            Value(session, "(command \"_.LAYOUT\" \"_S\" \"Second\")");

            Assert.Equal(expected, Made(session, groups));
            Assert.Equal("\"Second\"", Value(session, "(getvar \"CTAB\")"));
        }

        [Fact]
        public void EntmakexWith67Alone_FromTheModelTab_GoesToTheLayoutLastShown()
        {
            CadCommandSession session = Layouts();
            Value(session, "(command \"_.LAYOUT\" \"_S\" \"Alpha\")");
            Value(session, "(command \"_.LAYOUT\" \"_S\" \"Model\")");

            // AutoCAD 2021 (fp3 a4, m16): Alpha was shown last, so a plain paper space entity goes there
            Assert.Equal("(1 \"Alpha\")", Made(session, "(67 . 1)"));
        }

        [Fact]
        public void Entmake_WithAListGroup410ThatIsNotAString_IsRefused()
        {
            CadCommandSession session = Layouts();

            // AutoCAD 2021 (fp3 a3, m12)
            Assert.Equal(
                "error: bad DXF group: (410 . 5)",
                Eval(session, "(entmakex '((0 . \"LINE\") (410 . 5) (10 0.0 0.0 0.0) (11 100.0 0.0 0.0)))")
            );
        }

        [Fact]
        public void Entmake_OfAnEntityWhileABlockIsPending_KeepsItForTheBlockWhateverGroup410Says()
        {
            CadCommandSession session = Layouts();

            // AutoCAD 2021 (fp3 a4): the line made between BLOCK and ENDBLK is in the definition, not on Layout1
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"BB\") (70 . 0) (10 0.0 0.0 0.0)))");
            Value(
                session,
                "(entmake '((0 . \"LINE\") (67 . 1) (410 . \"Layout1\") (10 0.0 0.0 0.0) (11 100.0 0.0 0.0)))"
            );
            Value(session, "(entmake '((0 . \"ENDBLK\")))");

            Assert.Equal("nil", Value(session, "(ssget \"_X\" '((410 . \"Layout1\")))"));
            Assert.Equal(
                "\"LINE\"",
                Value(session, "(cdr (assoc 0 (entget (cdr (assoc -2 (tblsearch \"BLOCK\" \"BB\"))))))")
            );
        }

        #endregion

        #region initdia, acad_colordlg and startapp

        // A session whose window shows the dialog of SAVEAS and records the dialogs asked for.
        private static CadCommandSession Watched(List<string> asked)
        {
            CadCommandSession session = Session(Blank());
            session.UiRequested += (sender, e) =>
            {
                if (e.Payload == null)
                {
                    asked.Add(e.Name);
                    e.Handled = true;
                }
            };
            return session;
        }

        [Fact]
        public void Initdia_MakesTheNextCommandShowItsDialog_AndOnlyThatOne()
        {
            var asked = new List<string>();
            CadCommandSession session = Watched(asked);

            // FILEDIA 1: a command a routine runs asks on the command line (hi2), no dialog
            Run(session, "(command \"_.SAVEAS\")");
            Assert.Empty(asked);
            Run(session, Esc);

            // after (initdia) the next one shows its dialog, as a typed command does
            Run(session, "(progn (initdia) (command \"_.SAVEAS\"))");
            Assert.Equal(new[] { "SAVEAS" }, asked);

            // and the one after asks on the command line again
            asked.Clear();
            Run(session, "(command \"_.SAVEAS\")");
            Assert.Empty(asked);
        }

        [Fact]
        public void Initdia_OfARoutineThatRunsNoCommand_DoesNotReachALaterRoutine()
        {
            var asked = new List<string>();
            CadCommandSession session = Watched(asked);

            Run(session, "(initdia)");
            Run(session, "(command \"_.SAVEAS\")");

            Assert.Empty(asked);
        }

        [Fact]
        public void Initdia_WithFiledia0_StillAsksOnTheCommandLine()
        {
            var asked = new List<string>();
            CadCommandSession session = Watched(asked);
            Run(session, "(setvar \"FILEDIA\" 0)");

            Run(session, "(progn (initdia) (command \"_.SAVEAS\"))");

            Assert.Empty(asked);
        }

        [Fact]
        public void Initdia0_TakesTheRequestBack()
        {
            var asked = new List<string>();
            CadCommandSession session = Watched(asked);

            Run(session, "(progn (initdia) (initdia 0) (command \"_.SAVEAS\"))");

            Assert.Empty(asked);
        }

        [Fact]
        public void Initdia_GivesNil()
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal("nil", Eval(session, "(initdia)"));
            Assert.Equal("nil", Eval(session, "(initdia 1)"));
        }

        [Fact]
        public void AcadColordlg_GivesTheIndexTheWindowChose_AndAsksItWithTheColourAndFlag()
        {
            CadCommandSession session = Session(Blank());
            var seen = new List<CadColorDialogRequest>();
            session.UiRequested += (sender, e) =>
            {
                if (e.ColorDialog != null)
                {
                    seen.Add(e.ColorDialog);
                    e.Answer = "30";
                    e.Handled = true;
                }
            };

            Assert.Equal("30", Eval(session, "(acad_colordlg 1)"));
            Assert.Equal("30", Eval(session, "(acad_colordlg 256 nil)"));

            Assert.Equal(1, seen[0].ColorNumber);
            Assert.True(seen[0].OffersByLayerAndByBlock);
            Assert.Equal(256, seen[1].ColorNumber);
            Assert.False(seen[1].OffersByLayerAndByBlock);
        }

        [Fact]
        public void AcadColordlg_IsNilWhereTheUserGivesUpOrNoWindowShowsIt()
        {
            CadCommandSession session = Session(Blank());

            // no window: nil, as a dialog in the console
            Assert.Equal("nil", Eval(session, "(acad_colordlg 1)"));

            // a window that is closed with Cancel handles the request and answers nothing
            session.UiRequested += (sender, e) => e.Handled = e.ColorDialog != null;
            Assert.Equal("nil", Eval(session, "(acad_colordlg 1)"));
        }

        [Fact]
        public void AcadColordlg_OfAColourOutsideZeroTo256_IsNilWithoutAskingTheWindow()
        {
            CadCommandSession session = Session(Blank());
            int asked = 0;
            session.UiRequested += (sender, e) => asked += e.ColorDialog != null ? 1 : 0;

            Assert.Equal("nil", Eval(session, "(acad_colordlg 257)"));
            Assert.Equal("nil", Eval(session, "(acad_colordlg -1)"));
            Assert.Equal(0, asked);
            Assert.Equal("error: bad argument type: fixnump: \"red\"", Eval(session, "(acad_colordlg \"red\")"));
        }

        [Fact]
        public void Startapp_HandsTheProgramAndFileToTheWindow_AndGives33WhereItStartedElseNil()
        {
            CadCommandSession session = Session(Blank());
            var started = new List<string>();
            session.Lisp.AppStarter = (program, file) =>
            {
                started.Add(program + "|" + file);
                return program != "missing.exe";
            };

            Assert.Equal("33", Eval(session, "(startapp \"notepad.exe\" \"D:/out.txt\")"));
            Assert.Equal("33", Eval(session, "(startapp \"calc.exe\")"));
            Assert.Equal("nil", Eval(session, "(startapp \"missing.exe\")"));
            Assert.Equal(new[] { "notepad.exe|D:/out.txt", "calc.exe|", "missing.exe|" }, started);
        }

        [Fact]
        public void Startapp_WithNoWindowToStartIt_GivesNil()
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal("nil", Eval(session, "(startapp \"notepad.exe\")"));
            Assert.Equal("error: bad argument type: stringp 5", Eval(session, "(startapp 5)"));
            Assert.Equal("error: too few arguments", Eval(session, "(startapp)"));
        }

        #endregion

        #region ACADLSPASDOC and TRUSTEDPATHS

        [Fact]
        public void Acadlspasdoc_IsZeroAtTheStart_AndTakesZeroAndOneOnly()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021 (fp3 a5): the value is 0 at the start, setvar takes 0 and 1, and 2 is rejected
            Assert.Equal("0", Value(session, "(getvar \"ACADLSPASDOC\")"));
            Value(session, "(setvar \"ACADLSPASDOC\" 1)");
            Assert.Equal("1", Value(session, "(getvar \"ACADLSPASDOC\")"));
            Value(session, "(setvar \"ACADLSPASDOC\" 0)");
            Assert.Equal("0", Value(session, "(getvar \"ACADLSPASDOC\")"));
            Assert.Equal(
                "error: AutoCAD variable setting rejected: \"ACADLSPASDOC\" 2",
                Eval(session, "(setvar \"ACADLSPASDOC\" 2)")
            );
        }

        [Fact]
        public void TrustedPathsEntryEndingInSlashDots_IsTheFolderAloneAsAutoCad()
        {
            // The files need not exist: the trust of a folder is read from the path.
            string root = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "gk",
                "fp3-" + Guid.NewGuid().ToString("N")
            );
            string top = System.IO.Path.Combine(root, "a.lsp");
            string under = System.IO.Path.Combine(root, "sub", "deeper", "c.lsp");

            // AutoCAD 2021 (fp3 a6): "D:/tools/..." trusts the folder and not the folders under it; only "\..." does that
            var security = new CadLoadSecurity { TrustedPaths = root.Replace('\\', '/') + "/..." };
            Assert.True(security.IsTrusted(top));
            Assert.False(security.IsTrusted(under));

            security.TrustedPaths = root + "\\...";
            Assert.True(security.IsTrusted(top));
            Assert.True(security.IsTrusted(under));
        }

        [Fact]
        public void EntmakeOfAPolyline_WithGroup410_PutsTheWholePolylineOnThatLayout()
        {
            CadCommandSession session = Layouts();

            Value(
                session,
                "(entmake '((0 . \"POLYLINE\") (66 . 1) (70 . 0) (10 0.0 0.0 0.0) (67 . 1) (410 . \"Second\")))"
            );
            Value(session, "(entmake '((0 . \"VERTEX\") (10 0.0 0.0 0.0)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (10 10.0 0.0 0.0)))");
            Value(session, "(entmake '((0 . \"SEQEND\")))");

            Assert.Equal("1", Value(session, "(sslength (ssget \"_X\" '((0 . \"POLYLINE\") (410 . \"Second\"))))"));
            Assert.Equal("nil", Value(session, "(ssget \"_X\" '((0 . \"POLYLINE\") (410 . \"Model\")))"));
            Assert.Equal("\"Model\"", Value(session, "(getvar \"CTAB\")"));
        }

        [Fact]
        public void EntmakeOfABlockReferenceWithAttributes_WithGroup410_PutsItOnThatLayout()
        {
            CadCommandSession session = Layouts();
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"BB\") (70 . 0) (10 0.0 0.0 0.0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");

            Value(session, "(entmake '((0 . \"INSERT\") (2 . \"BB\") (66 . 1) (10 5.0 5.0 0.0) (410 . \"Layout1\")))");
            Value(session, "(entmake '((0 . \"ATTRIB\") (1 . \"v\") (2 . \"T\") (10 5.0 5.0 0.0) (40 . 2.5)))");
            Value(session, "(entmake '((0 . \"SEQEND\")))");

            Assert.Equal("1", Value(session, "(sslength (ssget \"_X\" '((0 . \"INSERT\") (410 . \"Layout1\"))))"));
            Assert.Equal("nil", Value(session, "(ssget \"_X\" '((0 . \"INSERT\") (410 . \"Model\")))"));
        }

        #endregion

        #region layoutlist

        [Fact]
        public void Layoutlist_GivesThePaperLayoutsInTheOrderOfTheirTabs_NotModel()
        {
            CadCommandSession session = Layouts();

            // Documented behaviour; accoreconsole has no layoutlist (fp3 a3: "no function definition: LAYOUTLIST")
            Assert.Equal("(\"Layout1\" \"Second\" \"Alpha\")", Value(session, "(layoutlist)"));
        }

        [Fact]
        public void Layoutlist_TakesNoArgument()
        {
            CadCommandSession session = Layouts();

            Assert.Equal("error: too many arguments", Eval(session, "(layoutlist 1)"));
        }

        #endregion
    }
}
