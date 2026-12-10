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
    /// Parity tests with AutoCAD 2021 for audit66 package li66c (rows 6, 7, 11, 13, 16, 17):
    /// <c>initget</c> bit 128/129 combinations, keyword matching and ambiguity clarification, get-function re-prompt
    /// wording, <c>getstring</c> re-entry and argument handling, bits-only <c>initget</c> preserving keywords, and
    /// argument validation error messages.
    /// </summary>
    public sealed class LispAudit66Li66cTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Typed(params object[] inputs) => Run(Session(Blank()), inputs);

        private static string[] Lines(CadCommandSession session) => session.History.Select(l => l.TrimEnd()).ToArray();

        private static string Eval(CadCommandSession session, string form)
        {
            Run(session, form);
            return session.History.Last().TrimEnd();
        }

        private static string ErrorOf(CadCommandSession session, string form) =>
            Eval(
                session,
                "(let ((r (vl-catch-all-apply (function (lambda () "
                    + form
                    + ")) nil))) (if (vl-catch-all-error-p r) (vl-catch-all-error-message r) r))"
            );

        private static string CatchMessage(CadCommandSession session, string fn, string argsList) =>
            Eval(session, "(vl-catch-all-error-message (vl-catch-all-apply '" + fn + " " + argsList + "))");

        #region Row 6: initget bit 128/129 combinations

        [Theory]
        [InlineData("(progn (initget 129 \"Yes No\") (getkword \"K: \"))")]
        [InlineData("(progn (initget 129) (getkword \"K: \"))")]
        [InlineData("(progn (initget 129) (getint \"I: \"))")]
        [InlineData("(progn (initget 129) (getreal \"R: \"))")]
        [InlineData("(progn (initget 129) (getpoint \"P: \"))")]
        [InlineData("(progn (initget 129) (getcorner '(0 0) \"C: \"))")]
        [InlineData("(progn (initget 129) (getdist \"D: \"))")]
        [InlineData("(progn (initget 129) (getangle \"A: \"))")]
        [InlineData("(progn (initget 129) (getorient \"O: \"))")]
        public void Row6_InitgetBit129WithEnter_ReturnsEmptyStringAcrossGetFunctions(string form)
        {
            // AutoCAD 2021 (audit66/08 L263-405, measure2 L47-76): bit 1 + bit 128 on Enter returns "".
            CadCommandSession session = Typed(form, Enter);

            Assert.False(session.IsRunning);
            Assert.Equal("\"\"", Lines(session).Last());
        }

        [Fact]
        public void Row6_InitgetBit128OnGetpointAndGetcornerWithBasePoint_ReturnsNumericTextInsteadOfDirectDistance()
        {
            // AutoCAD 2021 (audit66/08 L413-422, measure2 L77-148): bit 128 returns "10" as string, while polar/relative
            // coordinates still parse as points and keywords still match first.
            CadCommandSession point = Typed("(progn (initget 128) (getpoint '(0 0) \"P: \"))", "10");
            Assert.False(point.IsRunning);
            Assert.Equal("\"10\"", Lines(point).Last());

            CadCommandSession corner = Typed("(progn (initget 128) (getcorner '(0 0) \"C: \"))", "10");
            Assert.False(corner.IsRunning);
            Assert.Equal("\"10\"", Lines(corner).Last());

            CadCommandSession withKwNum = Typed("(progn (initget 128 \"Yes No\") (getpoint '(0 0) \"P: \"))", "10");
            Assert.False(withKwNum.IsRunning);
            Assert.Equal("\"10\"", Lines(withKwNum).Last());

            CadCommandSession withKwMatch = Typed("(progn (initget 128 \"Yes No\") (getpoint '(0 0) \"P: \"))", "y");
            Assert.False(withKwMatch.IsRunning);
            Assert.Equal("\"Yes\"", Lines(withKwMatch).Last());

            CadCommandSession polar = Typed("(progn (initget 128) (getpoint '(0 0) \"P: \"))", "10<45");
            Assert.False(polar.IsRunning);
            Assert.Equal("(7.07107 7.07107 0.0)", Lines(polar).Last());

            CadCommandSession rel = Typed("(progn (initget 128) (getpoint '(0 0) \"P: \"))", "@5,6");
            Assert.False(rel.IsRunning);
            Assert.Equal("(5.0 6.0 0.0)", Lines(rel).Last());
        }

        #endregion

        #region Row 7: initget keyword matching, capitals, commas, display-only, underscore, ambiguity

        [Theory]
        [InlineData("aBcD", "b", "\"aBcD\"")]
        [InlineData("aBcD", "ab", "\"aBcD\"")]
        [InlineData("aBcD", "abc", "\"aBcD\"")]
        [InlineData("aBCdE", "b", "\"aBCdE\"")]
        [InlineData("aBCdE", "bc", "\"aBCdE\"")]
        [InlineData("aBCdE", "bcd", "\"aBCdE\"")]
        [InlineData("aBCdE", "abc", "\"aBCdE\"")]
        [InlineData("aBCdE", "abcd", "\"aBCdE\"")]
        [InlineData("PLine", "p", "\"PLine\"")]
        [InlineData("ALLUPPER", "a", "\"ALLUPPER\"")]
        [InlineData("LTYPE,LT", "l", "\"LTYPE\"")]
        [InlineData("Alpha,AL Beta", "a", "\"Alpha\"")]
        [InlineData("Alpha,AL Aardvark", "a", "\"Aardvark\"")]
        [InlineData("Alpha,AL Aardvark", "al", "\"Alpha\"")]
        [InlineData("PLine Point", "p", "\"Point\"")]
        [InlineData("PLine Point", "pl", "\"PLine\"")]
        [InlineData("LTYPE,LT Line", "l", "\"Line\"")]
        [InlineData("LTYPE,LT Line", "lt", "\"LTYPE\"")]
        [InlineData("Line LAyer", "l", "\"Line\"")]
        [InlineData("LIne Layer", "l", "\"Layer\"")]
        [InlineData("First,F1 Second,S2", "f", "\"First\"")]
        [InlineData("First,F1 Second,S2", "fi", "\"First\"")]
        [InlineData("Alpha,AL,A", "a", "\"Alpha\"")]
        [InlineData("Red Blue, Hidden", "b", "\"Blue\"")]
        [InlineData("Red Blue, Hidden", "h", "\"Hidden\"")]
        [InlineData("A-B C_D", "a", "\"D\"")]
        [InlineData("A-B C_D", "a-b", "\"D\"")]
        [InlineData("A-B C_D", "c", "\"\"")]
        [InlineData("A-B C_D", "_d", "\"D\"")]
        [InlineData("A-B C_D E", "c", "\"E\"")]
        [InlineData("A-B C_D E", "_e", "\"E\"")]
        [InlineData("_Yes _No", "__n", "\"_No\"")]
        [InlineData("_Yes No", "_n", "\"No\"")]
        public void Row7_InitgetKeywords_MatchCapitalsPrefixesCommasAndMidWordUnderscoreAsAutoCad(
            string keywords,
            string typed,
            string expected
        )
        {
            // AutoCAD 2021 (audit66/07, 10, 11; measure1, measure2, measure4, measure7).
            CadCommandSession session = Typed("(progn (initget \"" + keywords + "\") (getkword \"P: \"))", typed);

            Assert.False(session.IsRunning);
            Assert.Equal(expected, Lines(session).Last());
        }

        [Theory]
        [InlineData("aBcD", "bd")]
        [InlineData("aBCdE", "bce")]
        [InlineData("aBCdE", "a")]
        [InlineData("aBCdE", "ab")]
        [InlineData("aBCdE", "e")]
        [InlineData("Red Blue , Hidden", "h")]
        [InlineData("Red Blue , Hidden", "hidden")]
        [InlineData("Red Blue ,Hidden", "h")]
        [InlineData("Yes Alpha,Z No", "a")]
        [InlineData("Yes Alpha,Z No", "alpha")]
        [InlineData("Yes Alpha,Z No", "z")]
        [InlineData("Alpha,Beta Gamma", "a")]
        [InlineData("Red Blue,Hidden", "b")]
        [InlineData("Red Blue,Hidden", "blue")]
        [InlineData("Red Blue,Hidden", "h")]
        [InlineData("First,F1 Second,S2", "f1")]
        [InlineData("ltype,lt", "l")]
        [InlineData("ltype,lt", "lt")]
        [InlineData("ltype,lt", "ltype")]
        [InlineData("A-B C_D", "c_d")]
        [InlineData("_Yes _No", "_n")]
        public void Row7_InitgetKeywords_RejectInvalidAbbreviationsDisplayOnlyAndBrokenEntriesAsAutoCad(
            string keywords,
            string typed
        )
        {
            // AutoCAD 2021 (audit66/07, 10, 11; measure1, measure2, measure4, measure7).
            CadCommandSession session = Typed("(progn (initget \"" + keywords + "\") (getkword \"P: \"))", typed);

            Assert.True(session.IsRunning);
            Assert.Equal("Invalid option keyword.", Lines(session).Last());
        }

        [Fact]
        public void Row7_InitgetAmbiguousPrefix_PromptsClarificationAndResolvesOrReturnsToOriginalPrompt()
        {
            // AutoCAD 2021 (audit66/07 L677-692, measure1 L134-166, measure3 L46-133):
            // 2-way ambiguity prints "Ambiguous response, please clarify..." then "LIne or LAyer? ".
            CadCommandSession twoWay = Typed("(progn (initget \"LIne LAyer\") (getkword \"P: \"))", "l");
            Assert.True(twoWay.IsRunning);
            Assert.Equal("Ambiguous response, please clarify...", Lines(twoWay).Last());
            Assert.Equal("LIne or LAyer? ", twoWay.PromptText);

            // Enter at the clarification prompt writes "Invalid option keyword." and stays at "LIne or LAyer? ".
            Run(twoWay, Enter);
            Assert.True(twoWay.IsRunning);
            Assert.Equal("Invalid option keyword.", Lines(twoWay).Last());
            Assert.Equal("LIne or LAyer? ", twoWay.PromptText);

            Run(twoWay, "la");
            Assert.False(twoWay.IsRunning);
            Assert.Equal("\"LAyer\"", Lines(twoWay).Last());

            // Non-matching word at clarification writes "Invalid option keyword." and returns to original prompt "P: ".
            CadCommandSession bad = Typed("(progn (initget \"LIne LAyer\") (getkword \"P: \"))", "l", "zzz");
            Assert.True(bad.IsRunning);
            Assert.Equal("Invalid option keyword.", Lines(bad).Last());
            Assert.Equal("P: ", bad.PromptText);
            Run(bad, "li");
            Assert.False(bad.IsRunning);
            Assert.Equal("\"LIne\"", Lines(bad).Last());

            // 3-way ambiguity joins all candidates with " or ".
            CadCommandSession threeWay = Typed("(progn (initget \"LIne LAyer LOck\") (getkword \"P: \"))", "l");
            Assert.True(threeWay.IsRunning);
            Assert.Equal("LIne or LAyer or LOck? ", threeWay.PromptText);
            Run(threeWay, "li");
            Assert.False(threeWay.IsRunning);
            Assert.Equal("\"LIne\"", Lines(threeWay).Last());

            // Ambiguity works on getint, getpoint, and localized/global keyword lists too.
            CadCommandSession onInt = Typed("(progn (initget \"LIne LAyer\") (getint \"I: \"))", "l");
            Assert.Equal("LIne or LAyer? ", onInt.PromptText);
            Run(onInt, "li");
            Assert.Equal("\"LIne\"", Lines(onInt).Last());

            CadCommandSession onPoint = Typed("(progn (initget \"LIne LAyer\") (getpoint \"P: \"))", "l");
            Assert.Equal("LIne or LAyer? ", onPoint.PromptText);
            Run(onPoint, "la");
            Assert.Equal("\"LAyer\"", Lines(onPoint).Last());

            CadCommandSession onLocal = Typed("(progn (initget \"LIgne LArge _ LIne LAyer\") (getkword \"K: \"))", "l");
            Assert.Equal("LIne or LAyer? ", onLocal.PromptText);
            Run(onLocal, "li");
            Assert.Equal("\"LIne\"", Lines(onLocal).Last());

            CadCommandSession onGlobal = Typed(
                "(progn (initget \"LIgne LArge _ LIne LAyer\") (getkword \"K: \"))",
                "_l"
            );
            Assert.Equal("LIne or LAyer? ", onGlobal.PromptText);
            Run(onGlobal, "_li");
            Assert.Equal("\"LIne\"", Lines(onGlobal).Last());
        }

        [Theory]
        [InlineData("(progn (initget \"10 12\") (getdist \"D: \"))", "1", "1.0")]
        [InlineData("(progn (initget \"10 12\") (getangle \"A: \"))", "1", "0.0174533")]
        [InlineData("(progn (initget \"10 12\") (getorient \"O: \"))", "1", "0.0174533")]
        [InlineData("(progn (initget \"10 12\") (getint \"I: \"))", "1", "1")]
        [InlineData("(progn (initget \"10 12\") (getreal \"R: \"))", "1", "1.0")]
        [InlineData("(progn (initget \"10 12\") (getpoint '(0 0) \"P: \"))", "1", "(1.0 0.0 0.0)")]
        [InlineData("(progn (initget \"10 12\") (getpoint \"P: \"))", "1", "(1.0 0.0 0.0)")]
        public void Row7_NumericPrefixOfTwoNumericKeywords_TakesValueWithoutAmbiguityPrompt(
            string form,
            string typed,
            string expected
        )
        {
            // AutoCAD 2021 (accoreconsole, .claude/tmp/rv66-acad/probe.txt): with (initget "10 12"), typing "1" returns
            // the numeric value / direct distance rather than opening "Ambiguous response, please clarify...".
            CadCommandSession session = Typed(form, typed);

            Assert.False(session.IsRunning);
            Assert.Equal(expected, Lines(session).Last());
            Assert.DoesNotContain(session.History, l => l.Contains("Ambiguous response"));
        }

        [Fact]
        public void Row7_NumericPrefixOfTwoNumericKeywords_StillClarifiesOnGetkword_AndTakesDirectDistanceAtSecondPoint()
        {
            CadCommandSession kword = Typed("(progn (initget \"10 12\") (getkword \"K: \"))", "1");

            Assert.True(kword.IsRunning);
            Assert.Equal("Ambiguous response, please clarify...", Lines(kword).Last());
            Assert.Equal("10 or 12? ", kword.PromptText);
            Run(kword, "12");
            Assert.False(kword.IsRunning);
            Assert.Equal("\"12\"", Lines(kword).Last());

            CadCommandSession second = Typed("(progn (initget \"10 12\") (getdist \"D: \"))", "0,0", "1");

            Assert.False(second.IsRunning);
            Assert.Equal("1.0", Lines(second).Last());
            Assert.DoesNotContain(second.History, l => l.Contains("Ambiguous response"));
        }

        [Fact]
        public void Row7_GetpointWithoutBasePoint_TakesDirectDistanceFromLastPoint_AndHonoursBit128()
        {
            // AutoCAD 2021 (accoreconsole, rv66-acad/probe.txt AMB-GP and nit39/probe_gp3, probe_gp4):
            // getpoint with no base point measures direct distance from LASTPOINT (leaving LASTPOINT unchanged),
            // prefers direct distance over an ambiguous numeric initget prefix ("10 12" + "1"), keeps exact numeric
            // keyword matches ("1 2 3" + "2"), and still treats "1" as text / ambiguity under initget bit 128.
            CadCommandSession session = Session(Blank());
            Run(session, "(setvar \"LASTPOINT\" '(10 20 0))");
            Run(session, "(progn (initget \"10 12\") (getpoint \"P: \"))", "1");

            Assert.False(session.IsRunning);
            Assert.Equal("(11.0 20.0 0.0)", Lines(session).Last());
            Assert.DoesNotContain(session.History, l => l.Contains("Ambiguous response"));
            Assert.Equal(new GeoPoint2(10.0, 20.0), session.LastPoint);

            session.Cursor = new GeoPoint2(10.0, 25.0);
            Run(session, "(getpoint \"P: \")", "5");

            Assert.False(session.IsRunning);
            Assert.Equal("(10.0 25.0 0.0)", Lines(session).Last());
            Assert.Equal(new GeoPoint2(10.0, 20.0), session.LastPoint);

            CadCommandSession exact = Typed("(progn (initget \"1 2 3\") (getpoint \"P: \"))", "2");
            Assert.False(exact.IsRunning);
            Assert.Equal("\"2\"", Lines(exact).Last());

            CadCommandSession bit128Plain = Typed("(progn (initget 128) (getpoint \"P: \"))", "1");
            Assert.False(bit128Plain.IsRunning);
            Assert.Equal("\"1\"", Lines(bit128Plain).Last());

            CadCommandSession bit128Amb = Typed("(progn (initget 128 \"10 12\") (getpoint \"P: \"))", "1");
            Assert.True(bit128Amb.IsRunning);
            Assert.Equal("10 or 12? ", bit128Amb.PromptText);
        }

        [Fact]
        public void Row7_DirectDistanceAtGetpointAndLine_WithNonZeroLastPointZ_StepsIn3DTowardCursorElevation()
        {
            // AutoCAD 2021 (nit40-acad/probe-gp-z, probe-gp-z2, probe-gp-z3): direct distance steps along the 3D ray
            // from the origin (LASTPOINT or explicit base point) toward (cursor.X, cursor.Y, ELEVATION) in UCS,
            // leaving LASTPOINT unchanged for getpoint; when ORTHOMODE=1 with a base point (or no cursor), Z stays at origin Z.
            CadCommandSession session = Session(Blank());

            // Exact AutoCAD accoreconsole cursor (~(-4.9896, -4.9896)): Q1/Q2/Q3/Q4/Q7/Q9.
            var acadCursor = new GeoPoint2(-4.9896, -4.9896);
            session.Cursor = acadCursor;

            // Q1: LASTPOINT=(10,20,5), ELEVATION=0, type 5 -> (7.46504 15.774 4.15448), LASTPOINT unchanged.
            Run(session, "(setvar \"ELEVATION\" 0.0)");
            Run(session, "(setvar \"LASTPOINT\" '(10.0 20.0 5.0))");
            Run(session, "(setq p1 (getpoint \"Q1: \"))", "5");
            AssertPointNear(session, "p1", 7.46504, 15.774, 4.15448, 1E-3);
            Assert.Equal(new GeoPoint3(10.0, 20.0, 5.0), session.LastPoint3);

            // Q2: negative distance -5 steps opposite along the same 3D ray -> (12.535 24.226 5.84552).
            Run(session, "(setq p2 (getpoint \"Q2: \"))", "-5");
            AssertPointNear(session, "p2", 12.535, 24.226, 5.84552, 1E-3);

            // Q3: explicit 3D base point '(10 20 7), ELEVATION=0, type 5 -> (7.49913 15.8308 5.8322).
            Run(session, "(setq p3 (getpoint '(10.0 20.0 7.0) \"Q3: \"))", "5");
            AssertPointNear(session, "p3", 7.49913, 15.8308, 5.8322, 1E-3);

            // Q4: ELEVATION=3.0, LASTPOINT=(10,20,5), type 5 -> (7.43403 15.7223 4.65766).
            Run(session, "(setvar \"ELEVATION\" 3.0)");
            Run(session, "(setq p4 (getpoint \"Q4: \"))", "5");
            AssertPointNear(session, "p4", 7.43403, 15.7223, 4.65766, 1E-3);

            // O5: ELEVATION=5.0 == LASTPOINT.Z=5.0 -> planar step keeping Z=5.0.
            Run(session, "(setvar \"ELEVATION\" 5.0)");
            Run(session, "(setq p5 (getpoint \"O5: \"))", "5");
            AssertPointNear(session, "p5", 7.42799, 15.7123, 5.0, 1E-3);

            // Q7: LINE from 10,20,5 with ELEVATION=0 and direct distance 5 matches getpoint Q1 identically.
            Run(session, "(setvar \"ELEVATION\" 0.0)");
            Run(session, "LINE", "10,20,5", "5", Enter);
            DxfLine line = Assert.Single(All<DxfLine>(session.Document.ModelSpace));
            Near(new GeoPoint3(10.0, 20.0, 5.0), line.StartPoint, 1E-6);
            Near(new GeoPoint3(7.46504, 15.774, 4.15448), line.EndPoint, 1E-3);

            // A3: cursor XY directly under LASTPOINT (10,20,5) with ELEVATION=0 -> steps straight down in Z to (10,20,0).
            session.Cursor = new GeoPoint2(10.0, 20.0);
            Run(session, "(setvar \"LASTPOINT\" '(10.0 20.0 5.0))");
            Run(session, "(setq pa3 (getpoint \"A3: \"))", "5");
            AssertPointNear(session, "pa3", 10.0, 20.0, 0.0, 1E-6);

            // Q9: UCS origin (0,0,2), ELEVATION=0, LASTPOINT=(10,20,5) in UCS -> same UCS result as WCS Q1.
            session.Cursor = acadCursor;
            session.Document.Ucs.SetCurrent(
                new CadUcs(new GeoPoint3(0.0, 0.0, 2.0), GeoVector3.XAxis, GeoVector3.YAxis)
            );
            Run(session, "(setvar \"LASTPOINT\" '(10.0 20.0 5.0))");
            Run(session, "(setq pq9 (getpoint \"Q9: \"))", "5");
            AssertPointNear(session, "pq9", 7.46504, 15.774, 4.15448, 1E-3);
            session.Document.Ucs.SetCurrent(CadUcs.World);

            // O3: ORTHOMODE=1 with explicit base point keeps Z at base point Z (planar).
            session.Document.Database.Orthomode = true;
            session.Cursor = new GeoPoint2(10.0, 10.0);
            Run(session, "(setq po3 (getpoint '(10.0 20.0 7.0) \"O3: \"))", "5");
            AssertPointNear(session, "po3", 10.0, 15.0, 7.0, 1E-6);
            session.Document.Database.Orthomode = false;

            // No cursor yet: steps east horizontally at LASTPOINT.Z=5.0 -> (15, 20, 5).
            session.Cursor = null;
            Run(session, "(setvar \"LASTPOINT\" '(10.0 20.0 5.0))");
            Run(session, "(setq pnull (getpoint \"N: \"))", "5");
            AssertPointNear(session, "pnull", 15.0, 20.0, 5.0, 1E-6);

            // Nit 6: tiny cursor offsets below ~1e-146 must not underflow to zero and fall back to east.
            Run(session, "(setvar \"ELEVATION\" 0.0)");
            Run(session, "(setvar \"LASTPOINT\" '(0.0 0.0 0.0))");
            session.Cursor = new GeoPoint2(0.0, 1E-200);
            Run(session, "(setq ptiny2 (getpoint \"T2: \"))", "5");
            AssertPointNear(session, "ptiny2", 0.0, 5.0, 0.0, 1E-6);

            session.SetLastPoint(new GeoPoint3(0.0, 0.0, 4E-200));
            session.Cursor = new GeoPoint2(0.0, 3E-200);
            Run(session, "(setq ptiny3 (getpoint \"T3: \"))", "5");
            AssertPointNear(session, "ptiny3", 0.0, 3.0, -4.0, 1E-6);
        }

        [Fact]
        public void Row7_DirectDistanceAtCommandPrompt_WhenBasePointDiffersFromLastPoint_UsesBasePointZ()
        {
            // AutoCAD 2021 (nit40-acad/probe-basez.utf8.txt):
            // C1: COPY base 10,20,7 -> 1st copy 50,60,2 -> 2nd copy direct distance 5 -> (-2.50087 -4.16916 -1.1678).
            // C2: LINE from 10,20,7 -> LASTPOINT moved elsewhere -> direct distance 5 -> (7.49913 15.8308 5.8322).
            CadCommandSession session = Session(Blank());
            var acadCursor = new GeoPoint2(-4.9896, -4.9896);
            session.Cursor = acadCursor;

            // C1: COPY second copy has BasePoint (10,20) at Z=7 while LASTPOINT moved to (50,60,2).
            Run(session, "POINT", "0,0,0");
            DxfDBPoint original = Assert.Single(All<DxfDBPoint>(session.Document.ModelSpace));
            Run(session, "COPY", new[] { original.Handle }, Enter, "10,20,7", "50,60,2", "5", Enter);
            List<DxfDBPoint> points = All<DxfDBPoint>(session.Document.ModelSpace);
            Assert.Equal(3, points.Count);
            Near(new GeoPoint3(-2.50087, -4.16916, -1.1678), points[2].Position, 1E-3);

            // C2: LINE from 10,20,7 -> transparent 'SETVAR LASTPOINT 50,60,2 -> direct distance 5 -> (7.49913 15.8308 5.8322).
            Run(session, "LINE", "10,20,7", "'_SETVAR", "LASTPOINT", "50,60,2", "5", Enter);
            DxfLine lineC2 = Assert.Single(All<DxfLine>(session.Document.ModelSpace));
            Near(new GeoPoint3(10.0, 20.0, 7.0), lineC2.StartPoint, 1E-6);
            Near(new GeoPoint3(7.49913, 15.8308, 5.8322), lineC2.EndPoint, 1E-3);

            // AutoCAD 2021: LINE 10,20,7 -> TT 50,60,2 keeps LASTPOINT at (10, 20, 7), then direct distance 5 draws to
            // (7.49913 15.8308 5.8322) and leaves LASTPOINT at (7.49913 15.8308 5.8322); relative @5,0 after TT 50,60,2
            // draws to (15, 20, 7) and leaves LASTPOINT at (15, 20, 7).
            Run(session, "LINE", "10,20,7", "TT", "50,60,2");
            Near(
                new GeoPoint3(10.0, 20.0, 7.0),
                new GeoPoint3(session.LastPoint.X, session.LastPoint.Y, session.LastPointZ),
                1E-6
            );
            Run(session, "5", Enter);
            List<DxfLine> lines = All<DxfLine>(session.Document.ModelSpace);
            Assert.Equal(2, lines.Count);
            Near(new GeoPoint3(10.0, 20.0, 7.0), lines[1].StartPoint, 1E-6);
            Near(new GeoPoint3(7.49913, 15.8308, 5.8322), lines[1].EndPoint, 1E-3);
            Near(
                new GeoPoint3(7.49913, 15.8308, 5.8322),
                new GeoPoint3(session.LastPoint.X, session.LastPoint.Y, session.LastPointZ),
                1E-3
            );

            Run(session, "LINE", "10,20,7", "TT", "50,60,2", "@5,0", Enter);
            lines = All<DxfLine>(session.Document.ModelSpace);
            Assert.Equal(3, lines.Count);
            Near(new GeoPoint3(10.0, 20.0, 7.0), lines[2].StartPoint, 1E-6);
            Near(new GeoPoint3(15.0, 20.0, 7.0), lines[2].EndPoint, 1E-6);
            Near(
                new GeoPoint3(15.0, 20.0, 7.0),
                new GeoPoint3(session.LastPoint.X, session.LastPoint.Y, session.LastPointZ),
                1E-6
            );

            // Nit 2: session.Tolerance (not Tolerance.Default) decides whether a prompt base point matches LASTPOINT.
            var loose = new CadCommandSession(Blank()) { Tolerance = new Tolerance(1E-2, 1E-6), Cursor = acadCursor };
            GeoPoint3? captured = null;
            loose.Registry.Add(new CadCommand("TESTBASEZ", c =>
                {
                    IEnumerable<CadPrompt> Body()
                    {
                        yield return CadPrompt.ForPoint("Pick", new GeoPoint2(10.001, 20.0));
                        captured = new GeoPoint3(
                            c.Input.Point.X,
                            c.Input.Point.Y,
                            CadCommands.PointElevation(c.Session, c.Input)
                        );
                    }

                    return Body();
                }));
            Run(loose, "(setvar \"LASTPOINT\" '(10.0 20.0 5.0))");
            Run(loose, "TESTBASEZ", "5");
            Assert.True(captured.HasValue);
            Near(new GeoPoint3(7.46504, 15.774, 4.15448), captured.Value, 1E-2);
        }

        private static void AssertPointNear(
            CadCommandSession session,
            string symbol,
            double x,
            double y,
            double z,
            double tol
        )
        {
            double px = Convert.ToDouble(session.Lisp.Run($"(car {symbol})").Value);
            double py = Convert.ToDouble(session.Lisp.Run($"(cadr {symbol})").Value);
            double pz = Convert.ToDouble(session.Lisp.Run($"(caddr {symbol})").Value);
            Assert.True(Math.Abs(px - x) <= tol, $"{symbol}.X expected {x}, got {px}");
            Assert.True(Math.Abs(py - y) <= tol, $"{symbol}.Y expected {y}, got {py}");
            Assert.True(Math.Abs(pz - z) <= tol, $"{symbol}.Z expected {z}, got {pz}");
        }

        #endregion

        #region Row 11: re-prompt wording of getint, getreal, getpoint, getcorner, getangle, getorient

        [Fact]
        public void Row11_GetintAndGetrealWithKeywords_IncludeOptionKeywordInAllRefusals()
        {
            // AutoCAD 2021 (audit66/03 L126-144, L239-253):
            CadCommandSession gi = Typed("(progn (initget 1 \"Yes No\") (getint \"I: \"))", Enter, "abc", "32768", "5");
            Assert.Equal(
                new[]
                {
                    "I:",
                    "Requires an integer value or option keyword.",
                    "I: abc",
                    "Requires an integer value or option keyword.",
                    "I: 32768",
                    "Requires an integer between -32768 and 32767, or option keyword.",
                    "I: 5",
                    "5",
                },
                Lines(gi).Skip(1)
            );

            CadCommandSession gr = Typed("(progn (initget 1 \"Yes No\") (getreal \"R: \"))", Enter, "abc", "2.5");
            Assert.Equal(
                new[]
                {
                    "R:",
                    "Requires numeric value or option keyword.",
                    "R: abc",
                    "Requires numeric value or option keyword.",
                    "R: 2.5",
                    "2.5",
                },
                Lines(gr).Skip(1)
            );
        }

        [Fact]
        public void Row11_GetpointAndGetcornerBit1WithoutKeywords_RefuseEnterWithInvalidPoint()
        {
            // AutoCAD 2021 (audit66/04 L124-153, L228-256):
            CadCommandSession gpNoKw = Typed("(progn (initget 1) (getpoint \"P: \"))", Enter, "1,2");
            Assert.Equal("Invalid point.", Lines(gpNoKw)[2]);

            CadCommandSession gpWithKw = Typed("(progn (initget 1 \"Yes No\") (getpoint \"P: \"))", Enter, "1,2");
            Assert.Equal("Point or option keyword required.", Lines(gpWithKw)[2]);

            CadCommandSession gcNoKw = Typed("(progn (initget 1) (getcorner '(0 0) \"C: \"))", Enter, "1,2");
            Assert.Equal("Invalid point.", Lines(gcNoKw)[2]);

            CadCommandSession gcWithKw = Typed(
                "(progn (initget 1 \"Yes No\") (getcorner '(0 0) \"C: \"))",
                Enter,
                "1,2"
            );
            Assert.Equal("Point or option keyword required.", Lines(gcWithKw)[2]);
        }

        [Theory]
        [InlineData("(progn (initget 1) (getangle \"A: \"))", "Requires valid numeric angle or two points.")]
        [InlineData("(progn (initget 1) (getangle '(0 0) \"A: \"))", "Requires valid numeric angle or second point.")]
        [InlineData(
            "(progn (initget 1 \"Yes No\") (getangle \"A: \"))",
            "Requires valid numeric angle, two points, or option keyword."
        )]
        [InlineData(
            "(progn (initget 1 \"Yes No\") (getangle '(0 0) \"A: \"))",
            "Requires valid numeric angle, second point, or option keyword."
        )]
        [InlineData("(progn (initget 1) (getorient \"O: \"))", "Requires valid numeric angle or two points.")]
        [InlineData("(progn (initget 1) (getorient '(0 0) \"O: \"))", "Requires valid numeric angle or second point.")]
        [InlineData(
            "(progn (initget 1 \"Yes No\") (getorient '(0 0) \"O: \"))",
            "Requires valid numeric angle, second point, or option keyword."
        )]
        public void Row11_GetangleAndGetorientBit1OnEnter_UseBasePointAndKeywordSpecificRefusal(
            string form,
            string expectedRefusal
        )
        {
            // AutoCAD 2021 (audit66/03 L781-836, audit66/08 L576-615, audit66/12 L138-188):
            CadCommandSession session = Typed(form, Enter, "10");

            Assert.False(session.IsRunning);
            Assert.Equal(expectedRefusal, Lines(session)[2]);
        }

        #endregion

        #region Row 13: getstring re-entry and argument handling

        [Fact]
        public void Row13_GetstringWithCrUnderTexteval0_ReturnsParenAndBangWithoutReentryMessage()
        {
            // AutoCAD 2021 (audit66/04 L378-420, audit66/08 L735-792):
            CadCommandSession paren = Typed("(getstring T \"S: \")", "(+ 1 2)");
            Assert.Equal(new[] { "Command: (getstring T \"S: \")", "S: (+ 1 2)", "\"(+ 1 2)\"" }, Lines(paren));

            CadCommandSession bang = Typed("(getstring T \"S: \")", "!_os");
            Assert.Equal(new[] { "Command: (getstring T \"S: \")", "S: !_os", "\"!_os\"" }, Lines(bang));

            // Without T (cr = nil), Can't reenter LISP. is still written.
            CadCommandSession noT = Typed("(getstring \"S: \")", "!_os");
            Assert.Equal(
                new[] { "Command: (getstring \"S: \")", "S: !_os", "Can't reenter LISP.", "\"!_os\"" },
                Lines(noT)
            );

            // With TEXTEVAL=1, (getstring T ...) writes Can't reenter LISP. too.
            CadCommandSession textEval = Typed("(setvar \"TEXTEVAL\" 1)", "(getstring T \"S: \")", "(+ 1 2)");
            Assert.Equal(
                new[] { "Command: (getstring T \"S: \")", "S: (+ 1 2)", "Can't reenter LISP.", "\"(+ 1 2)\"" },
                Lines(textEval).Skip(2)
            );
        }

        [Fact]
        public void Row13_GetstringArgumentOrderAndNonStringArguments_MatchAutoCad()
        {
            // AutoCAD 2021 (audit66/08 L128-132, L709-733; measure6 L39-148):
            CadCommandSession twoStrings = Typed("(getstring \"PromptA: \" \"PromptB: \")");
            Assert.Equal("PromptA: ", twoStrings.PromptText);
            Assert.True(twoStrings.Prompt.TakesSpaces);
            Run(twoStrings, "hello world");
            Assert.Equal("\"hello world\"", Lines(twoStrings).Last());

            CadCommandSession msgThenNil = Typed("(getstring \"PromptA: \" nil)");
            Assert.Equal("PromptA: ", msgThenNil.PromptText);
            Assert.False(msgThenNil.Prompt.TakesSpaces);
            Run(msgThenNil, "hello world");
            Assert.Contains("PromptA: hello \"hello\"", Lines(msgThenNil));

            CadCommandSession msgThenT = Typed("(getstring \"PromptA: \" T)");
            Assert.Equal("PromptA: ", msgThenT.PromptText);
            Assert.True(msgThenT.Prompt.TakesSpaces);
            Run(msgThenT, "hello world");
            Assert.Equal("\"hello world\"", Lines(msgThenT).Last());

            CadCommandSession twoInts = Typed("(getstring 1 2)");
            Assert.Equal(string.Empty, twoInts.PromptText);
            Assert.True(twoInts.Prompt.TakesSpaces);
            Run(twoInts, "hello world");
            Assert.Equal("\"hello world\"", Lines(twoInts).Last());

            CadCommandSession twoNils = Typed("(getstring nil nil)");
            Assert.Equal(string.Empty, twoNils.PromptText);
            Assert.False(twoNils.Prompt.TakesSpaces);
            Run(twoNils, "hello");
            Assert.Equal("\"hello\"", Lines(twoNils).Last());
        }

        #endregion

        #region Row 16: bits-only initget preserves previous keywords

        [Fact]
        public void Row16_InitgetWithBitsOnly_PreservesPreviousKeywordsAndReplacesBits()
        {
            // AutoCAD 2021 (audit66/11 L118-131, audit66/12 L248-265, measure1 L516-569):
            CadCommandSession keepKw = Typed("(initget 1 \"Yes No\")", "(initget 2)", "(getint \"I: \")", "0", "y");
            Assert.False(keepKw.IsRunning);
            Assert.Contains("Value must be nonzero.", Lines(keepKw));
            Assert.Equal("\"Yes\"", Lines(keepKw).Last());

            // Bit 1 was replaced by bit 2, so Enter returns nil.
            CadCommandSession replacedBits = Typed("(initget 1 \"Yes No\")", "(initget 2)", "(getint \"I: \")", Enter);
            Assert.False(replacedBits.IsRunning);
            Assert.Equal("nil", Lines(replacedBits).Last());

            // (initget 0) also preserves previous keywords.
            CadCommandSession zeroBits = Typed("(initget 1 \"Yes No\")", "(initget 0)", "(getint \"I: \")", "y");
            Assert.False(zeroBits.IsRunning);
            Assert.Equal("\"Yes\"", Lines(zeroBits).Last());

            // Calling (initget "Alpha Beta") with keywords only resets bits to 0 and replaces keywords.
            CadCommandSession kwOnly = Typed(
                "(initget 2 \"Yes No\")",
                "(initget \"Alpha Beta\")",
                "(getint \"I: \")",
                "0"
            );
            Assert.False(kwOnly.IsRunning);
            Assert.Equal("0", Lines(kwOnly).Last());
        }

        #endregion

        #region Row 17: initget, getcorner, exit, quit argument checks and error strings

        [Fact]
        public void Row17_InitgetGetcornerExitQuit_ArgumentChecksAndErrorMessagesMatchAutoCad()
        {
            // AutoCAD 2021 (audit66/01 L64-75, audit66/08 L53-147, measure1 L570-599):
            CadCommandSession session = Session(Blank());

            Assert.Equal("\"bad argument type: stringp: nil\"", CatchMessage(session, "initget", "(list 1 nil)"));
            Assert.Equal("\"bad argument type: stringp: 2\"", CatchMessage(session, "initget", "(list 1 2)"));
            Assert.Equal("\"bad argument type: fixnump: nil\"", CatchMessage(session, "initget", "(list nil)"));
            Assert.Equal("\"bad argument type: fixnump: nil\"", CatchMessage(session, "initget", "(list \"a\" nil)"));
            Assert.Equal("\"base point is required\"", CatchMessage(session, "getcorner", "(list \"msg\")"));
            Assert.Equal(
                "\"bad argument type: point: \\\"b\\\"\"",
                CatchMessage(session, "getcorner", "(list \"a\" \"b\")")
            );
            Assert.Equal("\"quit / exit abort\"", CatchMessage(session, "exit", "(list 1)"));
            Assert.Equal("\"quit / exit abort\"", CatchMessage(session, "quit", "(list 1)"));
            Assert.Equal("\"quit / exit abort\"", CatchMessage(session, "exit", "(list 1 2)"));
            Assert.Equal("\"quit / exit abort\"", CatchMessage(session, "quit", "(list 1 2)"));
        }

        #endregion

        #region Row 18: initget bit 32 (dashed rubber band) on CadPrompt

        [Theory]
        [InlineData("(progn (initget 32) (getpoint '(0 0) \"P: \"))", false)]
        [InlineData("(progn (initget 32) (getcorner '(0 0) \"Other: \"))", true)]
        [InlineData("(progn (initget 32) (getdist '(0 0) \"D: \"))", false)]
        [InlineData("(progn (initget 32) (getangle '(0 0) \"A: \"))", false)]
        [InlineData("(progn (initget 32) (getorient '(0 0) \"O: \"))", false)]
        public void Row18_InitgetBit32_SetsDashedBandOnGetPrompts_AndGetcornerSetsAsksCorner(
            string form,
            bool expectsCorner
        )
        {
            CadCommandSession session = Typed(form);

            Assert.True(session.IsRunning);
            Assert.True(session.Prompt.DashedBand);
            Assert.Equal(expectsCorner, session.Prompt.AsksCorner);
        }

        [Fact]
        public void Row18_InitgetBit32_PropagatesDashedBandToSecondPointPrompt_AndIsOffWithoutBit32()
        {
            CadCommandSession plain = Typed("(getpoint '(0 0) \"P: \")");
            Assert.False(plain.Prompt.DashedBand);

            CadCommandSession twoPointDist = Typed("(progn (initget 32) (getdist \"D: \"))", "0,0");
            Assert.Equal(" Specify second point:", twoPointDist.PromptText);
            Assert.True(twoPointDist.Prompt.DashedBand);

            CadCommandSession twoPointAngle = Typed("(progn (initget 32) (getangle \"A: \"))", "0,0");
            Assert.Equal(" Specify second point:", twoPointAngle.PromptText);
            Assert.True(twoPointAngle.Prompt.DashedBand);
        }

        #endregion
    }
}
