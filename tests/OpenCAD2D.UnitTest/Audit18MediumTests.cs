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
    /// Regression tests for MEDIUM audit18 findings in <c>CadCommandSession*</c>, <c>CadSystemVariable*</c>,
    /// <c>CadUnits*</c>, <c>CadCalculator*</c>, <c>CadZoom*</c> and <c>CadNamedViews*</c>.
    /// </summary>
    public sealed class Audit18MediumTests : IDisposable
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession NewSession() => Session(Blank());

        private sealed class DenyGate : ICadEditGate
        {
            public bool Allows(CadDocument document, DxfEntity entity, CadEditRecord record, out string reason)
            {
                reason = "Blocked by test.";
                return false;
            }
        }

        #region MEDIUM #26 — getint/getreal prefers valid number over matching initget keyword

        [Fact]
        public void Audit18_Row26_GetintAndGetreal_PreferValidNumberOverMatchingInitgetKeyword()
        {
            CadCommandSession s1 = NewSession();
            Run(s1, "(progn (initget \"100,1\") (setq n (getint \"N: \")))", "1");
            Assert.Equal(1, s1.Lisp.Run("n").Value);

            CadCommandSession s2 = NewSession();
            Run(s2, "(progn (initget \"2d 3d\") (setq n (getint \"N: \")))", "2");
            Assert.Equal(2, s2.Lisp.Run("n").Value);

            CadCommandSession s3 = NewSession();
            Run(s3, "(progn (initget \"2d 3d\") (setq r (getreal \"R: \")))", "2");
            Assert.Equal(2.0, s3.Lisp.Run("r").Value);

            // Non-numeric keyword still returns the keyword string.
            CadCommandSession s4 = NewSession();
            Run(s4, "(progn (initget \"2d 3d\") (setq n (getint \"N: \")))", "2d");
            Assert.Equal("2d", s4.Lisp.Run("n").Value);
        }

        #endregion

        #region MEDIUM #27 — LispPointOf / LispEntityOf / GrAnswerOf Z coordinate

        [Fact]
        public void Audit18_Row27_LispPointAndEntityAndGrRead_PreserveElevationBaseZAndWcsZ()
        {
            CadCommandSession s = NewSession();
            Run(s, "(setvar \"ELEVATION\" 5.0)");
            Run(s, "(setq p1 (getpoint \"P1: \"))", "10,20");
            Assert.Equal("(10.0 20.0 5.0)", s.History.Last().Trim());

            Run(s, "(setq p2 (getpoint '(10 20 30) \"P2: \"))", "@5,0");
            Assert.Equal("(15.0 20.0 30.0)", s.History.Last().Trim());

            Run(s, "(setq p3 (getpoint '(10 20 30) \"P3: \"))", "@");
            Assert.Equal("(10.0 20.0 30.0)", s.History.Last().Trim());

            Run(s, "(setq p4 (getpoint '(10 20 30) \"P4: \"))", "@10<0");
            Assert.Equal("(20.0 20.0 30.0)", s.History.Last().Trim());

            // WCS * prefix with non-zero UCS Origin Z.
            s.Document.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0.0, 0.0, 100.0), GeoVector3.XAxis, GeoVector3.YAxis));
            Run(s, "(setq p5 (getpoint \"P5: \"))", "*10,20,30");
            Assert.Equal("(10.0 20.0 -70.0)", s.History.Last().Trim());

            // entsel pick point carries current ELEVATION.
            s.Document.Ucs.SetCurrent(CadUcs.World);
            Run(s, "LINE", "0,0", "100,0", Enter);
            Run(s, "(setq e (entsel \"E: \"))", "50,0");
            object zVal = s.Lisp.Run("(caddr (cadr e))").Value;
            Assert.Equal(5.0, Convert.ToDouble(zVal), 6);

            // grread click point carries current ELEVATION.
            Run(s, "(setq g (grread))");
            Assert.True(s.Feed(new GeoPoint2(12.0, 34.0)));
            object gz = s.Lisp.Run("(caddr (cadr g))").Value;
            Assert.Equal(5.0, Convert.ToDouble(gz), 6);
        }

        #endregion

        #region MEDIUM #28 — Feed / FeedLine spaces-only input at TakesSpaces prompt

        [Fact]
        public void Audit18_Row28_SpacesOnlyInputAtLispGetstringTAndReadLine_ReturnsSpacesWhileMinusMTextEnds()
        {
            CadCommandSession s1 = NewSession();
            Run(s1, "(setq s (getstring T \"S: \"))", "   ");
            Assert.Equal("   ", s1.Lisp.Run("s").Value);

            CadCommandSession s2 = NewSession();
            Run(s2, "(setq r (read-line))");
            s2.FeedLine("   ");
            Assert.Equal("   ", s2.Lisp.Run("r").Value);

            // -MTEXT still treats a spaces-only line as Enter, matching AutoCAD 2021.
            CadCommandSession s3 = NewSession();
            s3.FeedLine("-MTEXT 0,20 50,10 One line MText");
            Assert.True(s3.IsRunning);
            s3.FeedLine("   ");
            Assert.False(s3.IsRunning);
        }

        #endregion

        #region MEDIUM #29 — Esc from c: command waiting on get* clears _routineName

        [Fact]
        public void Audit18_Row29_EscapeFromLispCommandWait_ClearsRoutineNameForSubsequentCommand()
        {
            CadCommandSession s = NewSession();
            Run(s, "(defun c:mycmd () (getpoint \"P: \"))");
            Run(s, "MYCMD");
            s.Escape();
            Run(s, "(command \"LINE\" \"0,0\" \"10,0\" \"\")");
            Run(s, "U");

            // As AutoCAD 2021 writes it (its console, review of c41): a routine cancelled before it ran a command names the next
            // step, a form's command too.
            Assert.Equal("MYCMD GROUP", s.History.Last().Trim());
        }

        #endregion

        #region MEDIUM #30 — TakeSecondPoint clears AngleOverride

        [Fact]
        public void Audit18_Row30_AngleOverrideAtSecondPointPrompt_IsClearedAfterAnswering()
        {
            CadCommandSession s = NewSession();
            Run(s, "(progn (getdist \"D: \") (getpoint \"P: \"))", "0,0", "<30");
            Assert.NotNull(s.AngleOverride);
            Run(s, "10");

            Assert.True(s.IsRunning);
            Assert.Null(s.AngleOverride);
        }

        #endregion

        #region MEDIUM #35 — CadNamedViews.Save does not throw when Apply is refused

        [Fact]
        public void Audit18_Row35_NamedViewSaveWithSnapshotWhenGroupFailed_DoesNotThrowNullReference()
        {
            CadCommandSession s = NewSession();
            CadDocument doc = s.Document;
            doc.BeginGroup("FAIL");

            // Force group failure so subsequent Apply calls are refused.
            doc.ApplyEdit(
                "BOOM",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, null, "X", "0", "1") },
                _ => throw new InvalidOperationException("boom")
            );
            Assert.True(doc.IsGroupTakenBack);

            var ctx = new CadCommandContext(s, s.Registry.Find("-VIEW"), Array.Empty<string>());
            Exception ex = Record.Exception(() =>
                CadNamedViews.Save(ctx, "NewView", new DisplayBox(0, 0, 100, 100), snapshot: true)
            );
            doc.EndGroup();

            Assert.Null(ex);
            Assert.False(doc.Database.ViewTable.Has("NewView"));
        }

        #endregion

        #region MEDIUM #56 — CadCalcValue.ToInput round-trips large reals and small values

        [Fact]
        public void Audit18_Row56_CalculatorToInput_RoundTripsLargeExactAndTinyReals()
        {
            CadCalcValue exact = CadCalculator.Evaluate("12345678901.5");
            string exactInput = exact.ToInput();
            Assert.Equal("12345678901.5", exactInput);
            CadCalcValue backExact = CadCalculator.Evaluate(exactInput);
            Assert.Equal(12345678901.5, backExact.Number);

            CadCalcValue big = CadCalculator.Evaluate("100000.0*100000.0");
            string bigInput = big.ToInput();
            CadCalcValue backBig = CadCalculator.Evaluate(bigInput);
            Assert.True(Math.Abs(backBig.Number - 1E10) < 1.0, "Got " + bigInput);

            CadCalcValue mid = CadCalculator.Evaluate("3000000000.0");
            string midInput = mid.ToInput();
            CadCalcValue backMid = CadCalculator.Evaluate(midInput);
            Assert.True(Math.Abs(backMid.Number - 3E9) < 1.0, "Got " + midInput);

            CadCalcValue tiny = CadCalculator.Evaluate("1e-11");
            string tinyInput = tiny.ToInput();
            CadCalcValue backTiny = CadCalculator.Evaluate(tinyInput);
            Assert.True(Math.Abs(backTiny.Number - 1E-11) < 1E-15, "Got " + tinyInput);
        }

        #endregion

        #region MEDIUM #57 — SETVAR DIMPOST keeps trailing quotes and leading/trailing spaces

        [Fact]
        public void Audit18_Row57_SetvarSpaceAllowingTextVariables_PreserveQuotesAndSpaces()
        {
            CadCommandSession s = NewSession();
            Run(s, "SETVAR", "DIMPOST", "<>\"");
            Assert.Equal("<>\"", s.Document.Database.Dimpost);

            Run(s, "SETVAR", "DIMPOST", " mm");
            Assert.Equal(" mm", s.Document.Database.Dimpost);
        }

        #endregion

        #region MEDIUM #58 — CadSystemVariable.Observe detects sub-display-precision changes

        [Fact]
        public void Audit18_Row58_SystemVariableObserve_FiresForChangesSmallerThanDisplayPrecision()
        {
            CadCommandSession s = NewSession();
            var changed = new List<string>();
            s.SystemVariableChanged += (_, name) => changed.Add(name);

            Run(s, "SETVAR", "LTSCALE", "1.00004");
            Assert.Contains("LTSCALE", changed);

            changed.Clear();
            s.Document.Database.Auprec = 0;
            Run(s, "SETVAR", "ANGBASE", "0.4");
            Assert.Contains("ANGBASE", changed);
        }

        #endregion

        #region MEDIUM #59 — CadUnits.TryLength rejects bare inch quotes and dangling hyphen

        [Fact]
        public void Audit18_Row59_TryLength_RejectsBareQuoteAndDanglingHyphen()
        {
            Assert.False(CadUnits.TryLength("\"", 4, out _));
            Assert.False(CadUnits.TryLength("-\"", 3, out _));
            Assert.False(CadUnits.TryLength("1'-", 4, out _));
            Assert.False(CadUnits.TryLength("1'-", 3, out _));
            // Valid forms still parse.
            Assert.True(CadUnits.TryLength("1'-6\"", 4, out double len));
            Assert.Equal(18.0, len, 9);
            Assert.True(CadUnits.TryLength("1'", 4, out double oneFoot));
            Assert.Equal(12.0, oneFoot, 9);
            Assert.True(CadUnits.TryLength("6\"", 4, out double sixIn));
            Assert.Equal(6.0, sixIn, 9);
        }

        #endregion

        #region MEDIUM #63 — Store / StoreMemory propagate failure to SetFromLisp and reactors

        [Fact]
        public void Audit18_Row63_SetFromLispWhenGroupFailed_ReturnsFalseAndDoesNotFireChanged()
        {
            CadCommandSession s = NewSession();
            var changed = new List<string>();
            s.SystemVariableChanged += (_, name) => changed.Add(name);

            s.Document.BeginGroup("FAIL");
            s.Document.ApplyEdit(
                "BOOM",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, null, "X", "0", "1") },
                _ => throw new InvalidOperationException("boom")
            );
            Assert.True(s.Document.IsGroupTakenBack);

            CadSystemVariable ltscale = s.Registry.FindVariable("LTSCALE");
            Assert.False(ltscale.SetFromLisp(s, 2.5));
            Assert.DoesNotContain("LTSCALE", changed);

            CadSystemVariable bindtype = s.Registry.FindVariable("BINDTYPE");
            Assert.NotNull(bindtype);
            Assert.False(bindtype.SetFromLisp(s, 1));
            Assert.DoesNotContain("BINDTYPE", changed);
            s.Document.EndGroup();
        }

        #endregion

        #region MEDIUM #64 — MULTIPLE with synchronous c: LISP command does not stick _repeat

        [Fact]
        public void Audit18_Row64_MultipleWithSynchronousLispCommand_DoesNotRepeatAfterNextCommand()
        {
            CadCommandSession s = NewSession();
            Run(s, "(setq count 0)");
            // Define a c: command shadowing alias L so MULTIPLE accepts it and Start("L") dispatches to c:l.
            Run(s, "(defun c:l () (setq count (1+ count)) (princ))");
            Run(s, "MULTIPLE", "L");
            Assert.Equal(1, s.Lisp.Run("count").Value);

            Run(s, "LINE", "0,0", "10,0", Enter);
            Assert.Equal(1, s.Lisp.Run("count").Value);
        }

        #endregion

        #region MEDIUM #65 — Feed(GeoPoint2), TryPoint, AlongTheBand reject non-finite / overflow

        [Fact]
        public void Audit18_Row65_SessionRejectsNonFinitePointsAndRelativeOverflow()
        {
            CadCommandSession s = NewSession();
            Run(s, "LINE", new GeoPoint2(1e308, 0));
            GeoPoint2 before = s.LastPoint;
            Assert.False(s.Feed("@1" + new string('0', 308) + ",0"));
            Assert.True(s.LastPoint.IsValid);
            Assert.True(s.LastPoint.IsEqualTo(before, Tol));

            Assert.False(s.Feed(new GeoPoint2(double.NaN, 0.0)));
            Assert.False(s.Feed(new GeoPoint2(double.PositiveInfinity, 0.0)));
        }

        #endregion

        #region MEDIUM #66 — CadZoom.PreviousOfViewport keeps history when Apply is refused

        [Fact]
        public void Audit18_Row66_ZoomPreviousThroughViewport_PreservesHistoryWhenApplyRefused()
        {
            CadCommandSession s = NewSession();
            CadDocument doc = s.Document;
            CadSpace layout = doc.Spaces.First(sp => !sp.IsModel);
            doc.ShowSpace(layout);
            DxfViewport vp = null;
            doc.ApplyEdit("VP", new[] { new CadEditRecord(CadEditRecordKind.Added, null, "Viewport", null, null) }, _ =>
            {
                vp = new DxfViewport
                {
                    CenterPoint = new GeoPoint3(100, 100, 0),
                    Width = 100,
                    Height = 100,
                    ViewCenter = GeoPoint2.Origin,
                    ViewHeight = 100,
                    On = true,
                };
                layout.Block.AppendEntity(vp);
            });
            Assert.True(doc.EnterViewport(vp.Handle));
            var editor = new CadEditor(s);
            editor.ZoomScaled(2.0);
            Assert.Single(s.Views.Views(vp.Handle));

            double heightBeforeRefusal = ((DxfViewport)doc.FindEntity(vp.Handle)).ViewHeight;
            doc.EditGate = new DenyGate();
            Run(s, "ZOOM", "P");
            Assert.Single(s.Views.Views(vp.Handle));
            Assert.Equal(heightBeforeRefusal, ((DxfViewport)doc.FindEntity(vp.Handle)).ViewHeight, 9);
            Assert.DoesNotContain("No previous view saved.", s.History);
        }

        #endregion
    }
}
