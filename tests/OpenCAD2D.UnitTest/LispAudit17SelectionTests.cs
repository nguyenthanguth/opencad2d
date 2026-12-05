using System;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Lisp;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit17 findings in <c>LispDrawing.Selection.cs</c>, <c>LispSelectionFilter.cs</c>,
    /// <c>LispDrawing.Pickfirst.cs</c>, <c>LispDrawing.Input.cs</c> and <c>Editing/*</c>, each verified against
    /// AutoCAD 2021 (<c>accoreconsole.exe</c>).
    /// </summary>
    public sealed class LispAudit17SelectionTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Value(CadCommandSession session, string form) => LispEntityTests.Value(session, form);

        private static string Eval(CadCommandSession session, string code)
        {
            LispResult result = session.Lisp.Run(code);
            return result.Failed ? "error: " + result.Error : LispInterpreter.Print(result.Value, true);
        }

        [Fact]
        public void Row4_SsgetInvalidPointList_RaisesBadPointArgument_AndNonFinitePointReturnsNil()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021 (probe2): invalid point lists raise "bad point argument" (never internal Nullable crash).
            Assert.Equal("error: bad point argument", Eval(session, "(ssget '(1))"));
            Assert.Equal("error: bad point argument", Eval(session, "(ssget '(1 2 3 4))"));
            Assert.Equal("error: bad point argument", Eval(session, "(ssget '(1 \"a\"))"));
            Assert.Equal("error: bad point argument", Eval(session, "(ssget '(1 . 2))"));

            // AutoCAD 2021 (probe4): non-finite 2D point returns nil.
            Assert.Equal("nil", Eval(session, "(ssget (list (- (exp 1000) (exp 1000)) 0))"));
            Assert.Equal("nil", Eval(session, "(ssget (list (exp 1000) 0))"));
        }

        [Fact]
        public void Row9_InitgetLocalizedKeywords_GetstringDoesNotTranslate_AndNentselpSsgetAndSwappedUnderscoreMatchAutoCad()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021 (probe2): getstring ignores keyword translation and consumes initget.
            Run(session, "(progn (initget \"Oui Non _ Yes No\") (getstring \"S: \"))", "Oui");
            Assert.Equal("\"Oui\"", session.History.Last().Trim());

            // AutoCAD 2021 (probe3): interactive nentselp translates local keyword and clears initget.
            Run(session, "(progn (initget \"Oui Non _ Yes No\") (nentselp))", "Oui");
            Assert.Equal("\"Yes\"", session.History.Last().Trim());

            Run(session, "(progn (initget \"Oui Non _ Yes No\") (nentselp))", "_Yes");
            Assert.Equal("\"Yes\"", session.History.Last().Trim());

            Run(session, "(progn (initget \"Oui Non _ Yes No\") (nentselp) (getstring \"S: \"))", "", "Oui");
            Assert.Equal("\"Oui\"", session.History.Last().Trim());

            // Interactive ssget translates local initget keyword and clears KeywordMap.
            Run(session, "(progn (initget \"Oui Non _ Yes No\") (ssget))", "Oui");
            Assert.Equal("\"Yes\"", session.History.Last().Trim());

            Run(session, "(progn (initget \"Oui Non _ Yes No\") (ssget) (getkword \"K: \"))", "", "Oui", "");
            Assert.Equal("nil", session.History.Last().Trim());

            // AutoCAD 2021 (probe2/probe3): swapped local/global names distinguish plain local vs _global.
            Run(session, "(progn (initget \"No Yes _ Yes No\") (getkword \"Q: \"))", "_Yes");
            Assert.Equal("\"Yes\"", session.History.Last().Trim());

            Run(session, "(progn (initget \"No Yes _ Yes No\") (getkword \"Q: \"))", "Yes");
            Assert.Equal("\"No\"", session.History.Last().Trim());

            Run(session, "(progn (initget \"No Yes _ Yes No\") (getkword \"Q: \"))", "No");
            Assert.Equal("\"Yes\"", session.History.Last().Trim());

            Run(session, "(progn (initget \"No Yes _ Yes No\") (getkword \"Q: \"))", "_No");
            Assert.Equal("\"No\"", session.History.Last().Trim());

            Run(session, "(progn (initget \"No Yes _ Yes No\") (getkword \"Q: \"))", "_Y");
            Assert.Equal("\"Yes\"", session.History.Last().Trim());

            Run(session, "(progn (initget \"No Yes _ Yes No\") (getkword \"Q: \"))", "Y");
            Assert.Equal("\"No\"", session.History.Last().Trim());

            // AutoCAD 2021 (probe2): plain global name without underscore is rejected when localized names differ.
            Run(session, "(progn (initget \"Oui Non _ Yes No\") (getkword \"Q: \"))", "Yes", "Oui");
            Assert.Equal("\"Yes\"", session.History.Last().Trim());
            Assert.Contains("Invalid option keyword.", session.History);
        }

        [Fact]
        public void Row11_CmdactiveAndCmdnames_IgnoreInternalLispCarrierCommand()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021 (probe2): after getpoint at top level, CMDACTIVE is 0 and CMDNAMES is "".
            Run(session, "(progn (getpoint \"P: \") (list (getvar \"CMDACTIVE\") (getvar \"CMDNAMES\")))", "1,1");
            Assert.Equal("(0 \"\")", session.History.Last().Trim());

            // AutoCAD 2021 (probe2): transparently inside LINE, CMDACTIVE is 1 and CMDNAMES is "LINE".
            Run(session, "LINE");
            Run(session, "(progn (getpoint \"P: \") (list (getvar \"CMDACTIVE\") (getvar \"CMDNAMES\")))", "1,1");
            Assert.Contains("(1 \"LINE\")", session.History);
            session.Escape();
        }

        [Fact]
        public void Row20_SelectionFilterNotEqual_OnRepeatedGroups_MatchesWhenAnyGroupDiffers()
        {
            CadCommandSession session = Session(Blank());

            // Polyline 1 has bulges (0.0, 1.0, 0.0); polyline 2 has all bulges 0.0.
            Value(
                session,
                "(entmakex '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 3) (70 . 0) (10 0.0 0.0) (42 . 0.0) (10 5.0 0.0) (42 . 1.0) (10 10.0 0.0) (42 . 0.0)))"
            );
            Value(
                session,
                "(entmakex '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (70 . 0) (10 0.0 20.0) (42 . 0.0) (10 5.0 20.0) (42 . 0.0)))"
            );

            // AutoCAD 2021 (probe1): /=, !=, <> all select the polyline with at least one non-zero bulge.
            Assert.Equal(
                "1",
                Value(session, "(sslength (ssget \"X\" '((0 . \"LWPOLYLINE\") (-4 . \"/=\") (42 . 0.0))))")
            );
            Assert.Equal(
                "1",
                Value(session, "(sslength (ssget \"X\" '((0 . \"LWPOLYLINE\") (-4 . \"!=\") (42 . 0.0))))")
            );
            Assert.Equal(
                "1",
                Value(session, "(sslength (ssget \"X\" '((0 . \"LWPOLYLINE\") (-4 . \"<>\") (42 . 0.0))))")
            );

            // AutoCAD 2021 (probe5): /= on a point compares X only (0.0 /= 0.0 is false for both lines).
            Value(session, "(entmakex '((0 . \"LINE\") (10 0.0 5.0 0.0) (11 10.0 5.0 0.0)))");
            Value(session, "(entmakex '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0)))");
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((0 . \"LINE\") (-4 . \"/=\") (10 0.0 0.0 0.0)))"));
            Assert.Equal(
                "1",
                Value(session, "(sslength (ssget \"X\" '((0 . \"LINE\") (-4 . \"*,/=,*\") (10 0.0 0.0 0.0))))")
            );
        }

        [Fact]
        public void Row20_SelectionFilterSingleOperatorOnPoint_ComparesXOnly_WhileMultiCoordAndPlainPointKeepAllCoords()
        {
            // AutoCAD 2021 (rev-a17-acad probe.out): flat 2D drawing with z = 0.
            CadCommandSession flat = Session(Blank());
            Value(flat, "(entmakex '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0)))");
            Value(flat, "(entmakex '((0 . \"CIRCLE\") (10 5.0 5.0 0.0) (40 . 2.0)))");

            // [Fne-555]: (-4 . "/=") (10 5 5 0) -> 1 (the line at (0,0,0), even though both have Z = 0).
            Assert.Equal("1", Value(flat, "(sslength (ssget \"X\" '((-4 . \"/=\") (10 5 5 0))))"));
            Assert.Equal(
                "\"LINE\"",
                Value(flat, "(cdr (assoc 0 (entget (ssname (ssget \"X\" '((-4 . \"/=\") (10 5 5 0))) 0))))")
            );
            // [Fne-551]: (-4 . "/=") (10 4 4 1) -> 2 (both have X /= 4).
            Assert.Equal("2", Value(flat, "(sslength (ssget \"X\" '((-4 . \"/=\") (10 4 4 1))))"));

            // AutoCAD 2021 (rev-a17-acad probe2.out): lines at (0,0,3), (5,5,3), (0,7,0) tell X-only apart from all-coords.
            CadCommandSession mixed = Session(Blank());
            Value(mixed, "(entmakex '((0 . \"LINE\") (10 0.0 0.0 3.0) (11 1.0 0.0 3.0)))");
            Value(mixed, "(entmakex '((0 . \"LINE\") (10 5.0 5.0 3.0) (11 6.0 5.0 3.0)))");
            Value(mixed, "(entmakex '((0 . \"LINE\") (10 0.0 7.0 0.0) (11 1.0 7.0 0.0)))");

            // [ne-550]: (-4 . "/=") (10 5 5 0) -> (0,0,3) and (0,7,0).
            Assert.Equal("2", Value(mixed, "(sslength (ssget \"X\" '((-4 . \"/=\") (10 5 5 0))))"));
            // [ne-003]: (-4 . "/=") (10 0 0 3) -> (5,5,3) only ((0,7,0) excluded because X = 0).
            Assert.Equal("1", Value(mixed, "(sslength (ssget \"X\" '((-4 . \"/=\") (10 0 0 3))))"));
            // [eq-000]: (-4 . "=") (10 0 0 0) -> (0,0,3) and (0,7,0) (X = 0, Y and Z ignored).
            Assert.Equal("2", Value(mixed, "(sslength (ssget \"X\" '((-4 . \"=\") (10 0 0 0))))"));
            // [gt-m1]: (-4 . ">") (10 -1 -1 1) -> all three (X > -1, even though (0,7,0) has Z = 0 < 1).
            Assert.Equal("3", Value(mixed, "(sslength (ssget \"X\" '((-4 . \">\") (10 -1 -1 1))))"));

            // Multi-coordinate operators still check each coordinate independently.
            Assert.Equal("1", Value(mixed, "(sslength (ssget \"X\" '((-4 . \">,>,*\") (10 1 1 0))))"));
            Assert.Equal("2", Value(mixed, "(sslength (ssget \"X\" '((-4 . \"*,/=,*\") (10 0 0 0))))"));

            // Plain point match without -4 still requires every coordinate to match.
            Assert.Equal("1", Value(mixed, "(sslength (ssget \"X\" '((10 0.0 0.0 3.0))))"));
            Assert.Equal("nil", Value(mixed, "(ssget \"X\" '((10 0.0 0.0 0.0)))"));
        }

        [Fact]
        public void Row9_InitgetLocalizedKeywords_PromptKeywordsOmitUnderscoreGlobalEntries_AndSecondPointKeepsGlobal()
        {
            CadCommandSession session = Session(Blank());

            Run(session, "(progn (initget \"Oui Non _ Yes No\") (getkword \"Choice: \"))");
            Assert.Equal(new[] { "Oui", "Non" }, session.Prompt.Keywords);
            Run(session, "_Yes");
            Assert.Equal("\"Yes\"", session.History.Last().Trim());

            Run(session, "(progn (initget \"No Yes _ Yes No\") (getkword \"Choice: \"))");
            Assert.Equal(new[] { "No", "Yes" }, session.Prompt.Keywords);
            Run(session, "_Yes");
            Assert.Equal("\"Yes\"", session.History.Last().Trim());

            // At getdist's " Specify second point:", _Yes still resolves via the hidden global keywords.
            Run(session, "(progn (initget \"Oui Non _ Yes No\") (getdist \"D: \"))", "0,0", "_Yes");
            Assert.Equal("\"Yes\"", session.History.Last().Trim());
        }

        [Fact]
        public void Row21_SsdelAndSsadd_ResolveRenamedHandleAfterEntdelRestore()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021 (probe4): after entdel+entdel, ssmemb finds it, ssadd does not duplicate, ssdel removes it.
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))) ss (ssadd e))");
            Value(session, "(entdel e)");
            Value(session, "(entdel e)");
            Value(session, "(setq e2 (entlast))");

            Assert.Equal("T", Value(session, "(not (null (ssmemb e2 ss)))"));
            Assert.Equal("1", Value(session, "(sslength (ssadd e2 ss))"));
            Assert.Equal("T", Value(session, "(not (null (ssdel e2 ss)))"));
            Assert.Equal("0", Value(session, "(sslength ss)"));
        }

        [Fact]
        public void Row48_GetintAndGetreal_PreserveTypedNumberOverKeywordAbbrev_AndRefuseOverflowingIntegers()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021 (probe2): numeric keyword abbreviation "10,1" with typed "1" returns 1 / 1.0, not 10 / 10.0.
            Run(session, "(progn (initget \"10,1 20,2\") (getint \"N: \"))", "1");
            Assert.Equal("1", session.History.Last().Trim());

            Run(session, "(progn (initget \"10,1 20,2\") (getreal \"R: \"))", "1");
            Assert.Equal("1.0", session.History.Last().Trim());

            // AutoCAD 2021 (probe2): integers overflowing Int32 refuse with range message, not generic integer message.
            Run(session, "(getint \"N: \")", "9999999999", "5");
            Assert.Contains("Requires an integer between -32768 and 32767.", session.History);
            Assert.DoesNotContain("Requires an integer value.", session.History);
            Assert.Equal("5", session.History.Last().Trim());

            CadCommandSession neg = Session(Blank());
            Run(neg, "(getint \"N: \")", "-9999999999", "5");
            Assert.Contains("Requires an integer between -32768 and 32767.", neg.History);
            Assert.DoesNotContain("Requires an integer value.", neg.History);

            // AutoCAD 2021 (probe2): under (initget 128), out-of-range integers return as strings.
            Run(session, "(progn (initget 128) (getint \"N: \"))", "9999999999");
            Assert.Equal("\"9999999999\"", session.History.Last().Trim());

            Run(session, "(progn (initget 128) (getint \"N: \"))", "32768");
            Assert.Equal("\"32768\"", session.History.Last().Trim());
        }

        [Fact]
        public void Row66_SsgetColonModes_RejectMissingOrDoubleOrTrailingColons()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021 (probe2/probe5): each modifier letter must follow its own ':'.
            Assert.Equal("error: bad ssget mode string", Eval(session, "(ssget \":SL\")"));
            Assert.Equal("error: bad ssget mode string", Eval(session, "(ssget \"::S\")"));
            Assert.Equal("error: bad ssget mode string", Eval(session, "(ssget \":S:\")"));
            Assert.Equal("error: bad ssget mode string", Eval(session, "(ssget \"+.:SL\")"));
        }

        [Fact]
        public void Row67_SsgetInvalidFilterList_RaisesAutoCadErrors_WhileBadLogicalOpsReturnNil()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021 (probe2/probe3/probe5): malformed filter lists raise exact errors.
            Assert.Equal("error: bad point argument", Eval(session, "(ssget \"X\" '(1 2 3))"));
            Assert.Equal("error: bad point argument", Eval(session, "(ssget \"X\" \"notalist\")"));
            Assert.Equal("error: bad point argument", Eval(session, "(ssget \"X\" '((0 . \"LINE\") 5))"));
            Assert.Equal("error: bad SSGET list", Eval(session, "(ssget \"X\" '((\"a\" . \"b\")))"));
            Assert.Equal("error: bad SSGET list", Eval(session, "(ssget \"X\" '(nil))"));
            Assert.Equal("error: bad SSGET list value", Eval(session, "(ssget \"X\" '((0 . 5)))"));
            Assert.Equal("error: bad SSGET list value", Eval(session, "(ssget \"X\" '((40 . \"abc\")))"));
            Assert.Equal("error: bad SSGET list value", Eval(session, "(ssget \"X\" '((10 1)))"));
            Assert.Equal("error: bad SSGET list value", Eval(session, "(ssget \"X\" '((-4 . 5)))"));
            Assert.Equal("error: bad argument type: consp 5", Eval(session, "(ssget \"X\" '((0 . \"LINE\") . 5))"));
            Assert.Equal("error: bad SSGET list value", Eval(session, "(ssget '((0 . 5)))"));

            // AutoCAD 2021 (probe2): structurally invalid -4 logical operators still return nil.
            Assert.Equal("nil", Eval(session, "(ssget \"X\" '((-4 . \"<AND\") (0 . \"LINE\")))"));
            Assert.Equal("nil", Eval(session, "(ssget \"X\" '((-4 . \"BADOP\") (40 . 1.0)))"));
            Assert.Equal("nil", Eval(session, "(ssget \"X\" '((-4 . \"<NOT\") (-4 . \"NOT>\")))"));
        }

        [Fact]
        public void Row72_LispReactorFormTexts_SkipsBlockCommentsAndCarriageReturnLineComments()
        {
            CadCommandSession session = Session(Blank());

            Value(session, "(vl-load-com)");
            Value(session, "(setq starts nil)");
            Value(session, "(defun on-start (r d) (setq starts (cons (car d) starts)))");
            Value(session, "(setq lr (vlr-lisp-reactor nil '((:vlr-lispWillStart . on-start))))");

            session.Feed("(+ 1 2) ;| block comment |; (+ 3 4)");
            Assert.Equal("(\"(+ 3 4)\" \"(+ 1 2)\")", Eval(session, "starts"));

            Eval(session, "(setq starts nil)");
            session.Feed("(+ 1 2) ; line comment\r(+ 3 4)");
            Assert.Equal("(\"(+ 3 4)\" \"(+ 1 2)\")", Eval(session, "starts"));

            Eval(session, "(vlr-remove lr)");
        }
    }

    /// <summary>Speed guard for <c>ssadd</c> in a 3000-entity loop when no <c>entdel</c> renames exist.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class LispAudit17SelectionSpeedTests : IDisposable
    {
        private readonly ITestOutputHelper _output;

        public LispAudit17SelectionSpeedTests(ITestOutputHelper output) => _output = output;

        public void Dispose() => WaitingRoutines.EndAll();

        [Fact]
        public void Row21_SsaddThreeThousandEntities_WithoutRenames_StaysLinear()
        {
            string[] lines = Enumerable.Range(0, 3000).Select(i => TestDrawings.Line(0, i, 10, i)).ToArray();
            DxfDatabase database = TestDrawings.Drawing(string.Empty, string.Empty, lines);
            CadCommandSession session = Session(CadDocument.From(database, "many.dxf"));

            session.Lisp.Run(
                "(setq all (ssget \"X\") names nil i 0) "
                    + "(while (< i (sslength all)) (setq names (cons (ssname all i) names) i (1+ i)))"
            );

            // Warm up once, then measure 3000 ssadd calls into a fresh set.
            session.Lisp.Run("(setq w (ssadd)) (foreach e names (ssadd e w))");

            var watch = Stopwatch.StartNew();
            LispResult result = session.Lisp.Run("(setq s2 (ssadd)) (foreach e names (ssadd e s2)) (sslength s2)");
            watch.Stop();

            _output.WriteLine("3000 ssadd elapsed: " + watch.ElapsedMilliseconds + " ms");
            Assert.False(result.Failed);
            Assert.Equal(3000, result.Value);
            Assert.True(
                watch.ElapsedMilliseconds < 150,
                "3000 ssadd calls took " + watch.ElapsedMilliseconds + " ms (expected < 150 ms)."
            );
        }
    }
}
