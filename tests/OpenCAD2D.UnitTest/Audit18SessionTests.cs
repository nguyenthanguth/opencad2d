using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Plugins;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit18 findings in <c>CadCommandSession*</c>, <c>CadSystemVariable*</c>,
    /// <c>CadUnits*</c>, <c>CadCalculator*</c>, <c>CadZoom*</c> and <c>CadNamedViews*</c>.
    /// </summary>
    public sealed class Audit18SessionTests : IDisposable
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession NewSession() => Session(Blank());

        private static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        #region HIGH #1 — RetireLispCarrier undo group leak after transparent command during get* wait

        [Fact]
        public void Audit18_Row01_TransparentZoomDuringLispGetpointFollowedByCommand_DoesNotLeakUndoGroupAtCommandPrompt()
        {
            CadCommandSession session = NewSession();
            session.View = new CadView(800, 600);
            Run(session, "LINE", "0,0", "100,100", Enter);
            Run(session, "(progn (getpoint \"P: \") (command))", "'ZOOM", "E", "0,0");

            Assert.False(session.IsRunning);
            Assert.False(session.Document.IsInGroup);
        }

        [Fact]
        public void Audit18_Row01_TransparentZoomDuringLispGetpointInsideLineFollowedByCommand_DoesNotLeakUndoGroup()
        {
            CadCommandSession session = NewSession();
            session.View = new CadView(800, 600);
            Run(session, "LINE", "0,0", "100,100", Enter);
            Run(session, "LINE", "(progn (getpoint \"P: \") (command))", "'ZOOM", "E", "0,0");

            Assert.False(session.IsRunning);
            Assert.False(session.Document.IsInGroup);
        }

        #endregion

        #region HIGH #2 — FeedLispAsk quoted token with trailing text (and base space-splitting matching AutoCAD 2021)

        [Fact]
        public void Audit18_Row02_FeedLispAsk_SplitsAtSpaceAsAutoCadAndKeepsQuotedTokenWithTrailingTextIntact()
        {
            // AutoCAD 2021 (probe1-lisp): space ends getpoint/getangle/getdist answers and feeds the rest next.
            CadCommandSession pt = NewSession();
            Run(pt, "(setq p (getpoint \"P1: \"))", " 10,20");
            Assert.False(pt.IsRunning);
            Assert.Null(pt.Lisp.Run("p").Value);
            Assert.Contains(pt.History, l => l.Contains("Unknown command \"10,20\""));

            // AutoCAD 2021 (fu-acad/p6_lispask): "S 30d W" answers getangle with S (270 deg), then runs "30d" and "W"
            // as two separate commands (in accoreconsole without acad.pgp both are unknown; in OpenCAD2D's default
            // registry "30d" is unknown and "W" runs the WBLOCK alias).
            CadCommandSession ang = NewSession();
            ang.Document.Database.Aunits = 4;
            Run(ang, "(setq a (getangle \"A1: \"))", "S 30d W");
            Assert.Equal("WBLOCK", ang.Current?.Name);
            ang.Escape();
            Assert.False(ang.IsRunning);
            double radians = Convert.ToDouble(ang.Lisp.Run("a").Value);
            Assert.True(Math.Abs(radians - 3.0 * Math.PI / 2.0) < 1E-6, "Expected 270 deg (S), got " + radians);
            Assert.Contains(ang.History, l => l.Contains("A1: S 4.71239"));
            Assert.Contains(ang.History, l => l.Contains("Unknown command \"30D\""));
            Assert.DoesNotContain(ang.History, l => l.Contains("Unknown command \"30D W\""));

            // With two non-alias trailing words, both print separate "Unknown command" lines as AutoCAD 2021 does.
            CadCommandSession angTwo = NewSession();
            angTwo.Document.Database.Aunits = 4;
            Run(angTwo, "(setq a (getangle \"A1: \"))", "S 30d WW");
            Assert.False(angTwo.IsRunning);
            Assert.Contains(angTwo.History, l => l.Contains("Unknown command \"30D\""));
            Assert.Contains(angTwo.History, l => l.Contains("Unknown command \"WW\""));
            Assert.DoesNotContain(angTwo.History, l => l.Contains("Unknown command \"30D WW\""));

            CadCommandSession dist = NewSession();
            dist.Document.Database.Lunits = 4;
            Run(dist, "(setq d (getdist \"D1: \"))", "1' 6\"");
            Assert.False(dist.IsRunning);
            double inches = Convert.ToDouble(dist.Lisp.Run("d").Value);
            Assert.True(Math.Abs(inches - 12.0) < 1E-6, "Expected 12.0 (1'), got " + inches);
            Assert.Contains(dist.History, l => l.Contains("Unknown command \"6\"\""));

            // Real fault fixed (probe1-lisp & probe2-misc; fu-acad/p6_lispask): "ab cd" ef gh returns "ab cd" (len 5)
            // and runs "ef" and "gh" as two separate commands.
            CadCommandSession str = NewSession();
            Run(str, "(setq s (getstring \"S1: \"))", "\"ab cd\" ef gh");
            Assert.False(str.IsRunning);
            Assert.Equal("ab cd", str.Lisp.Run("s").Value);
            Assert.Contains(str.History, l => l.Contains("Unknown command \"EF\""));
            Assert.Contains(str.History, l => l.Contains("Unknown command \"GH\""));
            Assert.DoesNotContain(str.History, l => l.Contains("Unknown command \"EF GH\""));
        }

        #endregion

        #region HIGH #17 — Suspended.Restore leaves _grouped true after nested command closed undo group

        [Fact]
        public void Audit18_Row17_NestedCommandClosingUndoGroup_DoesNotThrowDoubleEndGroupWhenOuterFinishes()
        {
            CadCommandSession session = NewSession();
            var inner = new CadCommand("INNERCLOSE", c =>
            {
                c.CloseUndoStep();
                return Array.Empty<CadPrompt>();
            });
            CadCommand outer = null;
            outer = new CadCommand("OUTERHOST", c =>
            {
                IEnumerable<CadPrompt> Body()
                {
                    c.OpenUndoStep();
                    yield return CadPrompt.ForKeyword("Done:", new[] { "Ok" });
                }

                return Body();
            });

            Assert.True(session.Start(outer));
            Assert.True(session.Document.IsInGroup);
            Assert.True(session.BeginNested(outer, inner));
            Assert.False(session.Document.IsInGroup);

            // Outer command resumes and completes; Finish() must not throw "No group of edits is open."
            session.Feed("Ok");
            Assert.False(session.IsRunning);
            Assert.False(session.Document.IsInGroup);
        }

        #endregion

        #region HIGH #18 — SnapOverride/CustomSnapOverride on Distance/Angle, Finish/Clear/Suspended, and SnapFrom

        [Fact]
        public void Audit18_Row18_SnapOverrideAppliesAtDistanceAndAnglePrompts_AndClearsOnFinish()
        {
            CadCommandSession session = NewSession();
            session.SnapAperture = 50.0;
            Run(session, "LINE", "0,0", "100,0", Enter);

            Run(session, "CIRCLE", "0,0");
            session.SnapOverride = CadSnapModes.Endpoint;
            Assert.True(session.Feed("70,1"));

            DxfCircle circle = Assert.Single(All<DxfCircle>(session.Document.ModelSpace));
            Assert.True(Math.Abs(circle.Radius - 100.0) < Tol.EqualPoint, "Expected radius 100, got " + circle.Radius);
            Assert.Null(session.SnapOverride);

            // Angle prompt also honors SnapOverride.
            Run(session, "LINE", "0,0", "0,100", Enter);
            Run(session, "(setq a (getangle '(0 0) \"A: \"))");
            session.SnapOverride = CadSnapModes.Endpoint;
            Assert.True(session.Feed("1,70"));
            double angle = Convert.ToDouble(session.Lisp.Run("a").Value);
            Assert.True(Math.Abs(angle - Math.PI / 2.0) < 1E-6, "Expected pi/2, got " + angle);
            Assert.Null(session.SnapOverride);

            // SnapOverride is cleared when a command ends by Esc and isolated across transparent commands.
            Run(session, "LINE", "0,0");
            session.SnapOverride = CadSnapModes.Midpoint;
            session.View = new CadView(800, 600);
            Run(session, "'ZOOM");
            Assert.Null(session.SnapOverride);
            Run(session, "E");
            Assert.Equal(CadSnapModes.Midpoint, session.SnapOverride);
            session.Escape();
            Assert.Null(session.SnapOverride);
        }

        [Fact]
        public void Audit18_Row18_CustomSnapTyped_ReceivesSnapFromWhenBasePointIsNull()
        {
            CadCommandSession session = NewSession();
            session.SnapAperture = 20.0;
            Run(session, "LINE", "0,0", "100,0", Enter);

            GeoPoint2? seenBase = null;
            var custom = new CadCustomSnap("FromTest", "FROMTEST", request =>
            {
                seenBase = request.BasePoint;
                return request.BasePoint.HasValue ? new[] { request.BasePoint.Value } : Array.Empty<GeoPoint2>();
            });
            var cmd = new CadCommand("SNAPFROMCMD", c =>
            {
                IEnumerable<CadPrompt> Body()
                {
                    yield return CadPrompt.ForPoint("Pick:").SnappingFrom(new GeoPoint2(42.0, 13.0));
                }

                return Body();
            });

            Assert.True(session.Start(cmd));
            session.CustomSnapOverride = custom;
            Assert.True(session.Feed("50,0"));
            Assert.True(seenBase.HasValue);
            Assert.True(seenBase.Value.IsEqualTo(new GeoPoint2(42.0, 13.0), Tol));
            Assert.Null(session.CustomSnapOverride);
        }

        #endregion

        #region HIGH #23 — CadCalculator overflow / NaN guards

        [Fact]
        public void Audit18_Row23_CalculatorGuardsOverflowAndNaN()
        {
            Assert.Throws<CadCalcException>(() => CadCalculator.Evaluate("vec([-1e308,0,0],[1e308,0,0])"));
            Assert.Throws<CadCalcException>(() => CadCalculator.Evaluate("1e309"));

            // AutoCAD 2021 (probe3-rest & probe6-ang): coincident points in 3-arg ANG give coincide error.
            CadCalcException coincide = Assert.Throws<CadCalcException>(() =>
                CadCalculator.Evaluate("ang([0,0],[1e200,1e200],[1e200,1e200])")
            );
            Assert.Equal("The 2D points in ANG(apex,p1,p2) function coincide", coincide.Message);

            // AutoCAD 2021 (probe6-ang): distinct collinear 1e200 points return 0 (not NaN).
            CadCalcValue ang3 = CadCalculator.Evaluate("ang([0,0],[1e200,1e200],[2e200,2e200])");
            Assert.False(double.IsNaN(ang3.Number));
            Assert.True(Math.Abs(ang3.Number) < 1E-9);

            // AutoCAD 2021 (probe3-rest): vec1([0,0],[1.5e308,1.5e308]) returns 0,0,0.
            CadCalcValue vec1 = CadCalculator.Evaluate("vec1([0,0],[1.5e308,1.5e308])");
            Assert.Equal("0,0,0", vec1.ToString());

            // MEE overflow: midpoint of (-1e308, 0) and (-1e308, 0) must stay finite (-1e308, 0).
            CadCalcValue mee = CadCalculator.Evaluate(
                "mee",
                new[] { new GeoPoint3(-1E308, 0.0, 0.0), new GeoPoint3(-1E308, 0.0, 0.0) }
            );
            Assert.True(IsFinite(mee.X) && Math.Abs(mee.X + 1E308) < 1E296);

            // VEE overflow must throw CadCalcException instead of returning Infinity.
            Assert.Throws<CadCalcException>(() =>
                CadCalculator.Evaluate("vee", new[] { new GeoPoint3(-1E308, 0.0, 0.0), new GeoPoint3(1E308, 0.0, 0.0) })
            );
        }

        #endregion

        #region HIGH #24 — CadZoom.OnPaper twist/degenerate guard and ScaleViewport/SetViewport overflow guard

        [Fact]
        public void Audit18_Row24_ZoomOnPaperHonorsTwistAndGuardsDegenerateViewHeight_AndScaleViewportGuardsOverflow()
        {
            var vp = new DxfViewport
            {
                Width = 100.0,
                Height = 50.0,
                ViewHeight = 100.0,
                TwistAngle = Math.PI / 2.0,
            };
            GeoVector2 moved = CadZoom.OnPaper(vp, new GeoVector2(10.0, 0.0));
            Assert.True(Math.Abs(moved.X) < 1E-9 && Math.Abs(moved.Y - 5.0) < 1E-9, "Got " + moved);

            var uninit = new DxfViewport { Width = 100.0, Height = 50.0 };
            GeoVector2 degenerate = CadZoom.OnPaper(uninit, new GeoVector2(10.0, 0.0));
            Assert.True(IsFinite(degenerate.X) && IsFinite(degenerate.Y));

            // ScaleViewport / SetViewport must not write +Infinity or 0.0 into ViewHeight.
            CadCommandSession session = NewSession();
            CadDocument doc = session.Document;
            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            doc.ShowSpace(layout);
            DxfViewport created = null;
            doc.ApplyEdit("VP", new[] { new CadEditRecord(CadEditRecordKind.Added, null, "Viewport", null, null) }, s =>
            {
                created = new DxfViewport
                {
                    CenterPoint = new GeoPoint3(100, 100, 0),
                    Width = 100,
                    Height = 100,
                    ViewCenter = GeoPoint2.Origin,
                    ViewHeight = 100,
                    On = true,
                };
                layout.Block.AppendEntity(created);
            });
            Assert.True(doc.EnterViewport(created.Handle));
            var editor = new CadEditor(session);
            editor.ZoomScaled(1E-308);
            DxfViewport afterHuge = (DxfViewport)doc.FindEntity(created.Handle);
            Assert.True(
                IsFinite(afterHuge.ViewHeight) && afterHuge.ViewHeight > 0.0,
                "ViewHeight became " + afterHuge.ViewHeight
            );

            editor.ZoomScaled(1E308);
            DxfViewport afterTiny = (DxfViewport)doc.FindEntity(created.Handle);
            Assert.True(
                IsFinite(afterTiny.ViewHeight) && afterTiny.ViewHeight > 0.0,
                "ViewHeight became " + afterTiny.ViewHeight
            );
        }

        #endregion
    }
}
