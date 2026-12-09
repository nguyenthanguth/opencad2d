using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 parity for audit66 rows 3, 4, 9, 14 and 15: <c>command-s</c> with <c>PAUSE</c>, <c>(ename pt)</c>
    /// lists in <c>command</c>/<c>vl-cmdf</c>/<c>command-s</c>, transparent <c>'defun c:</c> commands, <c>vl-cmdf</c>
    /// argument errors and 0-arg <c>(command)</c>/<c>(vl-cmdf)</c>/<c>(command-s)</c>, and <c>command-s</c> while a
    /// <c>(command)</c> is still open.
    /// </summary>
    public sealed class LispAudit66CommandTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession NewSession() => Session(Blank());

        private static string[] Lines(CadCommandSession session) => session.History.Select(l => l.TrimEnd()).ToArray();

        private static string[] Written(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return session.History.Skip(before + 1).Select(l => l.TrimEnd()).ToArray();
        }

        #region Row 3 — command-s with PAUSE

        [Fact]
        public void Row03_CommandSWithPause_PausesForUserInputThenFeedsFollowingArguments()
        {
            // AutoCAD 2021 (audit66 05 L284-289, probe1 R3-1): (command-s "_.LINE" PAUSE '(10 30) "")
            // pauses at Specify first point:, takes 0,30, then feeds '(10 30) and "" to draw (0,30)-(10,30).
            CadCommandSession session = NewSession();

            session.Feed("(command-s \"_.LINE\" PAUSE '(10 30) \"\")");

            Assert.True(session.IsLispWaiting);
            Assert.True(session.IsRunning);
            Assert.Equal("Specify first point:", session.PromptText);

            session.Feed("0,30");

            Assert.False(session.IsLispWaiting);
            Assert.False(session.IsRunning);
            DxfLine line = Assert.Single(All<DxfLine>(session.Document.ModelSpace));
            Near(new GeoPoint3(0, 30, 0), line.StartPoint);
            Near(new GeoPoint3(10, 30, 0), line.EndPoint);
        }

        [Fact]
        public void Row03_CommandSWithTwoPausesAndInvalidInput_WaitsAtEachPauseUntilAnswered()
        {
            // AutoCAD 2021 (probe1 R3-2, R3-3): two PAUSEs pause twice; invalid input at PAUSE re-prompts and stays paused.
            CadCommandSession session = NewSession();

            session.Feed("(command-s \"_.LINE\" PAUSE PAUSE \"\")");
            Assert.True(session.IsLispWaiting);
            session.Feed("0,32");
            Assert.True(session.IsLispWaiting);
            session.Feed("10,32");
            Assert.False(session.IsLispWaiting);
            DxfLine line = Assert.Single(All<DxfLine>(session.Document.ModelSpace));
            Near(new GeoPoint3(0, 32, 0), line.StartPoint);
            Near(new GeoPoint3(10, 32, 0), line.EndPoint);

            session.Feed("(command-s \"_.CIRCLE\" PAUSE 3)");
            Assert.True(session.IsLispWaiting);
            session.Feed("badpt");
            Assert.True(session.IsLispWaiting);
            session.Feed("5,35");
            Assert.False(session.IsLispWaiting);
            DxfCircle circle = Assert.Single(All<DxfCircle>(session.Document.ModelSpace));
            Near(new GeoPoint3(5, 35, 0), circle.Center);
            Assert.Equal(3.0, circle.Radius, 6);
        }

        [Fact]
        public void Row03_CommandSWithPauseThenUnfinishedCommand_StillWaitsUntilCommandEnds()
        {
            // AutoCAD 2021 (probe1 R3-4): (command-s "_.LINE" PAUSE '(10 38)) pauses at first point,
            // feeds '(10 38), and keeps waiting until the user finishes LINE.
            CadCommandSession session = NewSession();

            session.Feed("(command-s \"_.LINE\" PAUSE '(10 38))");
            Assert.True(session.IsLispWaiting);
            session.Feed("0,38");
            Assert.True(session.IsLispWaiting);
            session.Feed("20,38");
            Assert.True(session.IsLispWaiting);
            session.Feed(string.Empty);

            Assert.False(session.IsLispWaiting);
            Assert.False(session.IsRunning);
            DxfLine[] lines = All<DxfLine>(session.Document.ModelSpace).ToArray();
            Assert.Equal(2, lines.Length);
            Near(new GeoPoint3(0, 38, 0), lines[0].StartPoint);
            Near(new GeoPoint3(10, 38, 0), lines[0].EndPoint);
            Near(new GeoPoint3(10, 38, 0), lines[1].StartPoint);
            Near(new GeoPoint3(20, 38, 0), lines[1].EndPoint);
        }

        [Fact]
        public void Row03_CommandSWithTrailingPauseAfterCommandEnds_DropsPause_AndCmdecho0EchoesOnlyAnswer()
        {
            // AutoCAD 2021 (probe1 R3-5, R3-6, R3-7): trailing PAUSE after command ends is dropped;
            // (command-s PAUSE) fails; CMDECHO 0 echoes only the answer at PAUSE.
            CadCommandSession session = NewSession();

            session.Feed("(command-s \"_.LINE\" '(0 40) '(10 40) \"\" PAUSE)");
            Assert.False(session.IsLispWaiting);
            Assert.False(session.IsRunning);

            Assert.Equal(new[] { "; error: Unknown (command-s) failure." }, Written(session, "(command-s PAUSE)"));

            session.Feed("(setvar \"CMDECHO\" 0)");
            int before = session.History.Count;
            session.Feed("(command-s \"_.LINE\" PAUSE '(10 42) \"\")");
            session.Feed("0,42");
            Assert.False(session.IsLispWaiting);
            Assert.Equal(new[] { "0,42", "nil" }, Lines(session).Skip(before + 1).ToArray());
        }

        [Fact]
        public void Row03_CommandSEscapeDuringPause_CancelsAndReturnsNilWithoutFunctionCancelled()
        {
            CadCommandSession session = NewSession();
            session.Feed("(setvar \"CMDECHO\" 0)");

            session.Feed("(progn (command-s \"_.LINE\" PAUSE '(10 30) \"\") (princ \"after\"))");
            Assert.True(session.IsLispWaiting);
            session.Escape();

            Assert.False(session.IsLispWaiting);
            Assert.False(session.IsRunning);
            Assert.Contains(session.History, l => l.Contains("after"));
            Assert.DoesNotContain(session.History, l => l.Contains("Function cancelled"));
        }

        #endregion

        #region Row 4 — (ename pt) lists in command / vl-cmdf / command-s

        [Fact]
        public void Row04_OffsetAcceptsEntityPointListInCommandVlCmdfAndCommandS()
        {
            // AutoCAD 2021 (audit66 09 L315-345, probe1 R4-1, R4-2): (list ename pt) works in command, vl-cmdf, command-s.
            CadCommandSession session = NewSession();
            session.Feed("(command \"_.LINE\" '(0 80) '(10 80) \"\")");
            session.Feed("(setq _e (entlast))");

            session.Feed("(command \"_.OFFSET\" 2 (list _e '(5 80)) '(5 85) \"\")");
            DxfLine off1 = All<DxfLine>(session.Document.ModelSpace).Last();
            Near(new GeoPoint3(0, 82, 0), off1.StartPoint);
            Near(new GeoPoint3(10, 82, 0), off1.EndPoint);

            Assert.Equal(
                "Command: T",
                Written(session, "(vl-cmdf \"_.OFFSET\" 2 (list _e '(5 80 0)) '(5 75) \"\")").Last()
            );
            DxfLine off2 = All<DxfLine>(session.Document.ModelSpace).Last();
            Near(new GeoPoint3(0, 78, 0), off2.StartPoint);
            Near(new GeoPoint3(10, 78, 0), off2.EndPoint);

            session.Feed("(command-s \"_.OFFSET\" 4 (list _e '(5 80)) '(5 90) \"\")");
            DxfLine off3 = All<DxfLine>(session.Document.ModelSpace).Last();
            Near(new GeoPoint3(0, 84, 0), off3.StartPoint);
            Near(new GeoPoint3(10, 84, 0), off3.EndPoint);
        }

        [Fact]
        public void Row04_TrimUsesPickPointOfEntityPointList_AndRespectsUcs_AndOffsetUsesEnameNotPoint()
        {
            // AutoCAD 2021 (probe1 R4-3, R4-4, R4-9): TRIM trims the side indicated by pt in UCS;
            // OFFSET picks the entity in car even when pt lies on another entity.
            CadCommandSession session = NewSession();
            session.Feed("(setvar \"TRIMEXTENDMODE\" 0)");
            session.Feed("(command \"_.LINE\" '(0 100) '(10 100) \"\")");
            session.Feed("(setq _l1 (entlast))");
            session.Feed("(command \"_.LINE\" '(5 95) '(5 105) \"\")");
            session.Feed("(setq _l2 (entlast))");

            session.Feed("(command \"_.TRIM\" _l2 \"\" (list _l1 '(8 100)) \"\")");
            DxfLine trimmed = All<DxfLine>(session.Document.ModelSpace).First();
            Near(new GeoPoint3(0, 100, 0), trimmed.StartPoint);
            Near(new GeoPoint3(5, 100, 0), trimmed.EndPoint);

            // R4-4: car entity wins over pt location.
            session.Feed("(command \"_.LINE\" '(0 110) '(10 110) \"\")");
            session.Feed("(setq _l3 (entlast))");
            session.Feed("(command \"_.LINE\" '(0 120) '(10 120) \"\")");
            session.Feed("(command \"_.OFFSET\" 2 (list _l3 '(5 120)) '(5 115) \"\")");
            DxfLine offsetL3 = All<DxfLine>(session.Document.ModelSpace).Last();
            Near(new GeoPoint3(0, 112, 0), offsetL3.StartPoint);

            // R4-9: pt in (ename pt) is in current UCS.
            session.Feed("(command \"_.UCS\" \"_O\" '(100 100 0))");
            session.Feed("(command \"_.LINE\" '(0 0) '(10 0) \"\")");
            session.Feed("(setq _uh (entlast))");
            session.Feed("(command \"_.LINE\" '(5 -5) '(5 5) \"\")");
            session.Feed("(setq _uv (entlast))");
            session.Feed("(command \"_.TRIM\" _uv \"\" (list _uh '(8 0)) \"\")");
            session.Feed("(command \"_.UCS\" \"_W\")");

            DxfLine ucsTrimmed = All<DxfLine>(session.Document.ModelSpace)
                .First(l => Math.Abs(l.StartPoint.X - 100.0) < 1e-6 && Math.Abs(l.StartPoint.Y - 100.0) < 1e-6);
            Near(new GeoPoint3(105, 100, 0), ucsTrimmed.EndPoint);
        }

        [Fact]
        public void Row04_EntityPointListWorksInErase_RefusesAtPointPrompt_AndRejectsMalformedPairs()
        {
            // AutoCAD 2021 (probe1 R4-5, R4-6, R4-7, R4-8, probe2 P2-3d): ERASE accepts (ename pt), deleted gives 0 found,
            // point prompt refuses with Invalid point., malformed shapes are rejected, NOMUTT writes two spaces.
            CadCommandSession session = NewSession();
            session.Feed("(command \"_.LINE\" '(0 130) '(10 130) \"\")");
            session.Feed("(setq _l5 (entlast))");

            session.Feed("(command \"_.ERASE\" (list _l5 '(5 130)) \"\")");
            Assert.Empty(All<DxfLine>(session.Document.ModelSpace));

            // R4-8: erased entity gives 0 found, no error.
            session.Feed("(command-s \"_.ERASE\" (list _l5 '(5 130)) \"\")");
            Assert.False(session.IsRunning);

            // R4-7: (ename pt) at point prompt is refused with Invalid point.
            session.Feed("(command \"_.LINE\" '(0 140) '(10 140) \"\")");
            session.Feed("(setq _l6 (entlast))");
            string[] ptRefusal = Written(session, "(vl-cmdf \"_.LINE\" (list _l6 '(5 140)) '(10 140) \"\")");
            Assert.Contains("Invalid point.", ptRefusal);
            Assert.Equal("T", ptRefusal.Last().Trim());
            Assert.True(session.IsRunning);
            session.Feed("(command)");

            // R4-6: malformed shapes rejected in vl-cmdf (prints error, returns nil) and command-s (throws).
            Assert.Equal(
                new[] { "Application ERROR: Invalid entity/point list.", "nil" },
                Written(session, "(vl-cmdf \"_.OFFSET\" 2 (cons _l6 '(5 140)) '(5 145) \"\")")
            );
            Assert.Equal(
                new[] { "Application ERROR: Invalid entity/point list.", "nil" },
                Written(session, "(vl-cmdf \"_.OFFSET\" 2 (list _l6 '(5 140) 99) '(5 145) \"\")")
            );
            Assert.Equal(
                new[] { "Application ERROR: Invalid entity/point list.", "nil" },
                Written(session, "(vl-cmdf \"_.OFFSET\" 2 (list _l6) '(5 145) \"\")")
            );
            Assert.Equal(
                new[] { "Application ERROR: Invalid entity/point list.", "; error: Unknown (command-s) failure." },
                Written(session, "(command-s \"_.OFFSET\" 2 (cons _l6 '(5 140)) '(5 145) \"\")")
            );

            // P2-3d: NOMUTT=1 writes two spaces for (ename pt).
            session.Feed("(setvar \"NOMUTT\" 1)");
            Assert.Equal(
                new[] { "_.OFFSET 2   nil" },
                Written(session, "(command \"_.OFFSET\" 2 (list _l6 '(5 140)) '(5 145) \"\")")
            );
        }

        #endregion

        #region Row 9 — Transparent 'defun c: commands

        [Fact]
        public void Row09_TransparentDefunC_RunsInsideActiveCommandWithCmdactive1AndNoResumingLine()
        {
            // AutoCAD 2021 (audit66 09 L485-499, 10 L413-431, probe1 R9-6, R9-7):
            // 't_transp, '_t_transp, '_.t_transp run inside LINE with CMDACTIVE=1, CMDNAMES="LINE", no Resuming line.
            CadCommandSession session = NewSession();
            session.Feed(
                "(defun c:t_check () (setq _ca (getvar \"CMDACTIVE\") _cn (getvar \"CMDNAMES\")) (princ \"\\nTRANSP-C-RAN\\n\") (princ))"
            );

            session.Feed("_.LINE");
            session.Feed("0,0");
            int before = session.History.Count;
            session.Feed("'t_check");

            string[] during = Lines(session).Skip(before).ToArray();
            Assert.Contains("TRANSP-C-RAN", during);
            Assert.DoesNotContain(during, l => l.Contains("Resuming"));
            Assert.DoesNotContain(during, l => l.Contains("Point or option keyword required."));
            Assert.True(session.IsRunning);
            Assert.Equal("Specify next point or [Undo]:", session.PromptText);

            // Prefix variants also work transparently.
            session.Feed("'_t_check");
            session.Feed("'_.t_check");
            session.Feed("10,0");
            session.Feed(string.Empty);

            Assert.False(session.IsRunning);
            Assert.Equal(1, session.Lisp.GetValue("_ca"));
            Assert.Equal("LINE", session.Lisp.GetValue("_cn"));
            DxfLine line = Assert.Single(All<DxfLine>(session.Document.ModelSpace));
            Near(new GeoPoint3(0, 0, 0), line.StartPoint);
            Near(new GeoPoint3(10, 0, 0), line.EndPoint);

            // R9-6: 't_check at Command prompt also runs c:t_check.
            int beforeIdle = session.History.Count;
            session.Feed("'t_check");
            Assert.Contains("TRANSP-C-RAN", Lines(session).Skip(beforeIdle));
        }

        [Fact]
        public void Row09_TransparentDefunC_FeedsReturnValueToInterruptedPromptAndSupportsGetFunctions()
        {
            // AutoCAD 2021 (probe1 R9-1, R9-2, R9-3, R9-4): returned point/number/string answers the prompt;
            // getint inside 'c: suspends and resumes LINE cleanly without Resuming line.
            CadCommandSession session = NewSession();
            session.Feed("(defun c:t_pt () '(5 5))");
            session.Feed("(defun c:t_num () 42)");
            session.Feed("(defun c:t_ask () (setq _got (getint \"\\nAskInt: \")) (princ))");

            Run(session, "_.LINE", "0,0", "'t_pt", "10,0", Enter);
            Assert.Equal(2, All<DxfLine>(session.Document.ModelSpace).Count);
            DxfLine second = All<DxfLine>(session.Document.ModelSpace).Last();
            Near(new GeoPoint3(5, 5, 0), second.StartPoint);
            Near(new GeoPoint3(10, 0, 0), second.EndPoint);

            Run(session, "_.CIRCLE", "0,0", "'t_num");
            DxfCircle circle = Assert.Single(All<DxfCircle>(session.Document.ModelSpace));
            Assert.Equal(42.0, circle.Radius, 6);

            Run(session, "_.LINE", "0,0", "'t_ask", "77", "10,5", Enter);
            Assert.Equal(77, session.Lisp.GetValue("_got"));
            DxfLine third = All<DxfLine>(session.Document.ModelSpace).Last();
            Near(new GeoPoint3(10, 5, 0), third.EndPoint);
        }

        [Fact]
        public void Row09_TransparentDefunC_Precedence_TextLiteral_ErrorRecovery_AndNoReentryInCommand()
        {
            // AutoCAD 2021 (probe1 R9-8, R9-9, probe2 P2-2a, P2-2b, P2-2c):
            // - transparent built-in ('id) wins over c:id
            // - non-transparent built-in ('circle) yields to c:circle
            // - TEXT prompt takes 't_transp literally
            // - error inside 't_err leaves outer LINE active
            // - (command "_.LINE" '(0 0) "'t_transp" ...) refuses reentry
            CadCommandSession session = NewSession();
            session.Feed("(defun c:id () (princ \"\\nMY-ID\\n\") (princ))");
            session.Feed("(defun c:circle () (princ \"\\nMY-CIRCLE\\n\") (princ))");
            session.Feed("(defun c:t_transp () (princ \"\\nTRANSP-C-RAN\\n\") (princ))");
            session.Feed("(defun c:t_err () (/ 1 0))");

            // Built-in transparent ID wins over c:id.
            int beforeId = session.History.Count;
            Run(session, "_.LINE", "0,0", "'id", "1,2", "10,0", Enter);
            string[] idLines = Lines(session).Skip(beforeId).ToArray();
            Assert.Contains(idLines, l => l.Contains("Resuming LINE command."));
            Assert.DoesNotContain("MY-ID", idLines);

            // Non-transparent built-in CIRCLE yields to c:circle.
            int beforeCircle = session.History.Count;
            Run(session, "_.LINE", "0,0", "'circle", "10,9", Enter);
            string[] circleLines = Lines(session).Skip(beforeCircle).ToArray();
            Assert.Contains("MY-CIRCLE", circleLines);
            Assert.DoesNotContain(circleLines, l => l.Contains("may not be invoked transparently"));

            // Error inside 't_err leaves LINE active.
            Run(session, "_.LINE", "0,30", "'t_err", "10,30", Enter);
            DxfLine afterErr = All<DxfLine>(session.Document.ModelSpace).Last();
            Near(new GeoPoint3(0, 30, 0), afterErr.StartPoint);
            Near(new GeoPoint3(10, 30, 0), afterErr.EndPoint);

            // TEXT prompt takes 't_transp as literal text.
            Run(session, "_.-TEXT", "0,20", "2.5", "0", "'t_transp");
            DxfDBText text = Assert.Single(All<DxfDBText>(session.Document.ModelSpace));
            Assert.Equal("'t_transp", text.TextString);

            // Inside (command ...), "'t_transp" cannot reenter LISP.
            string[] cmdLines = Written(session, "(command \"_.LINE\" '(0 0) \"'t_transp\" '(10 8) \"\")");
            Assert.Contains(cmdLines, l => l.Contains("Function cancelled"));
            Assert.DoesNotContain("TRANSP-C-RAN", cmdLines);
            session.Feed("(command)");
        }

        #endregion

        #region Row 14 — vl-cmdf argument errors and 0-arg (command) / (vl-cmdf) / (command-s)

        [Fact]
        public void Row14_VlCmdfArgumentErrors_MatchAutoCad2021MessagesAndReturnValues()
        {
            // AutoCAD 2021 (audit66 09 L88-98, probe1 R14, probe2 P2-3b):
            // - symbol / function throws "invalid data type or data overflow: <printed>"
            // - invalid list prints "Application ERROR: Invalid entity/point list." and returns nil without starting command
            // - T prints "Application ERROR: Invalid type sent as command input" and returns nil without starting command
            CadCommandSession session = NewSession();

            Assert.Equal(
                new[] { "\"invalid data type or data overflow: FOO\"" },
                Written(session, "(vl-catch-all-error-message (vl-catch-all-apply 'vl-cmdf (list 'foo)))")
            );
            Assert.Equal(
                new[] { "\"invalid data type or data overflow: BAD\"" },
                Written(
                    session,
                    "(vl-catch-all-error-message (vl-catch-all-apply 'vl-cmdf (list \"_.CIRCLE\" '(0 0) 'bad)))"
                )
            );
            Assert.False(session.IsRunning);

            Assert.Equal(
                new[] { "Application ERROR: Invalid entity/point list.", "nil" },
                Written(session, "(vl-cmdf '(1 2 3 4))")
            );
            Assert.Equal(
                new[] { "Application ERROR: Invalid entity/point list.", "nil" },
                Written(session, "(vl-cmdf \"_.LINE\" '(1 2 3 4))")
            );
            Assert.False(session.IsRunning);

            Assert.Equal(
                new[] { "Application ERROR: Invalid entity/point list.", "nil" },
                Written(session, "(vl-cmdf '(1))")
            );
            Assert.Equal(
                new[] { "Application ERROR: Invalid entity/point list.", "nil" },
                Written(session, "(vl-cmdf '(\"a\" \"b\"))")
            );
            Assert.Equal(
                new[] { "Application ERROR: Invalid entity/point list.", "nil" },
                Written(session, "(vl-cmdf '(1 . 2))")
            );

            Assert.Equal(
                new[] { "Application ERROR: Invalid type sent as command input", "nil" },
                Written(session, "(vl-cmdf \"_.POINT\" '(0 0) T)")
            );
            Assert.Empty(All<DxfDBPoint>(session.Document.ModelSpace));
        }

        [Fact]
        public void Row14_ZeroArgCommandAndVlCmdfWriteCancelWhenIdle_AndCommandSIsNoOp()
        {
            // AutoCAD 2021 (audit66 05 L71-90, probe1 R14-0ARG):
            // - Idle CMDECHO 1: (command) -> *Cancel* / Command: nil; (vl-cmdf) -> *Cancel* / Command: T; (command-s) -> nil
            // - Idle CMDECHO 0: (command) -> *Cancel* / nil; (vl-cmdf) -> *Cancel* / T; (command-s) -> nil
            // - Active: (command) and (vl-cmdf) cancel without *Cancel*; (command-s) leaves command active!
            CadCommandSession session = NewSession();

            Assert.Equal(new[] { "*Cancel*", "Command: nil" }, Written(session, "(command)"));
            Assert.Equal(new[] { "*Cancel*", "Command: T" }, Written(session, "(vl-cmdf)"));
            Assert.Equal(new[] { "nil" }, Written(session, "(command-s)"));

            session.Feed("(setvar \"CMDECHO\" 0)");
            Assert.Equal(new[] { "*Cancel*", "nil" }, Written(session, "(command)"));
            Assert.Equal(new[] { "*Cancel*", "T" }, Written(session, "(vl-cmdf)"));
            Assert.Equal(new[] { "nil" }, Written(session, "(command-s)"));

            session.Feed("(setvar \"CMDECHO\" 1)");
            session.Feed("(command \"_.LINE\" '(0 0))");
            Assert.True(session.IsRunning);
            Assert.Equal(new[] { "Command: T" }, Written(session, "(vl-cmdf)"));
            Assert.False(session.IsRunning);

            session.Feed("(command \"_.LINE\" '(0 0))");
            Assert.True(session.IsRunning);
            session.Feed("(command-s)");
            Assert.True(session.IsRunning);
            session.Feed("(command)");
            Assert.False(session.IsRunning);
        }

        #endregion

        #region Row 15 — command-s while a (command) is still open

        [Fact]
        public void Row15_CommandSWhileCommandIsOpenAtPrompt_RunsNewCommandCleanly()
        {
            // AutoCAD 2021 (audit66 09 L187-202, probe2 P2-1b, P2-1c, P2-1d):
            // after (command "_.LINE" '(0 52)), (command-s "_.CIRCLE" '(0 0) 1) runs CIRCLE completely and returns nil;
            // failing (command-s "NOSUCHCMD") throws Unknown (command-s) failure. and leaves LINE open.
            CadCommandSession session = NewSession();

            session.Feed("(command \"_.LINE\" '(0 52))");
            Assert.True(session.IsRunning);

            // Unknown command fails without disturbing active LINE.
            session.Feed(
                "(progn (setq _err (vl-catch-all-error-message (vl-catch-all-apply 'command-s (list \"NOSUCHCMD\")))) (princ))"
            );
            Assert.Equal("Unknown (command-s) failure.", session.Lisp.GetValue("_err"));
            Assert.True(session.IsRunning);

            // Valid command-s runs CIRCLE completely.
            session.Feed("(command-s \"_.CIRCLE\" '(0 0) 1)");
            Assert.False(session.IsRunning);
            DxfCircle circle = Assert.Single(All<DxfCircle>(session.Document.ModelSpace));
            Near(new GeoPoint3(0, 0, 0), circle.Center);
            Assert.Equal(1.0, circle.Radius, 6);
        }

        [Fact]
        public void Row15_CommandSInsideSamePrognWhileCommandIsOpen_RunsCircleAndResumesLine()
        {
            // AutoCAD 2021 (probe2 P2-1): inside one progn, (command "_.LINE" '(0 52)),
            // (command-s "_.CIRCLE" '(0 0) 1), (command '(10 52) "") draws both the circle and the line.
            CadCommandSession session = NewSession();

            session.Feed(
                "(progn (command \"_.LINE\" '(0 52)) (command-s \"_.CIRCLE\" '(0 0) 1) (command '(10 52) \"\"))"
            );

            Assert.False(session.IsRunning);
            DxfCircle circle = Assert.Single(All<DxfCircle>(session.Document.ModelSpace));
            Near(new GeoPoint3(0, 0, 0), circle.Center);
            Assert.Equal(1.0, circle.Radius, 6);

            DxfLine line = Assert.Single(All<DxfLine>(session.Document.ModelSpace));
            Near(new GeoPoint3(0, 52, 0), line.StartPoint);
            Near(new GeoPoint3(10, 52, 0), line.EndPoint);
        }

        #endregion
    }
}
