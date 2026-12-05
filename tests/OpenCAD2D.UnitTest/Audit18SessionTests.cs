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

        #region HIGH #2 — FeedLispAsk space splitting and quoted token with trailing text

        [Fact]
        public void Audit18_Row02_FeedLispAsk_DoesNotSplitNonSpaceEndingPromptsAndRespectsQuotedStringWithTrailingText()
        {
            CadCommandSession pt = NewSession();
            Run(pt, "(setq p (getpoint \"P: \"))", " 10,20");
            Assert.False(pt.IsRunning);
            Assert.Contains("(10.0 20.0 0.0)", pt.History);

            CadCommandSession ang = NewSession();
            ang.Document.Database.Aunits = 4;
            Run(ang, "(setq a (getangle \"A: \"))", "S 30d W");
            Assert.False(ang.IsRunning);
            double radians = Convert.ToDouble(ang.Lisp.Run("a").Value);
            Assert.True(Math.Abs(radians - 240.0 * Math.PI / 180.0) < 1E-6, "Expected 240 deg, got " + radians);

            CadCommandSession dist = NewSession();
            dist.Document.Database.Lunits = 4;
            Run(dist, "(setq d (getdist \"D: \"))", "1' 6\"");
            Assert.False(dist.IsRunning);
            double inches = Convert.ToDouble(dist.Lisp.Run("d").Value);
            Assert.True(Math.Abs(inches - 18.0) < 1E-6, "Expected 18.0, got " + inches);

            CadCommandSession str = NewSession();
            Run(str, "(setq s (getstring \"S: \"))", "\"ab cd\" ef");
            Assert.False(str.IsRunning);
            Assert.Equal("ab cd", str.Lisp.Run("s").Value);
            Assert.Contains(str.History, l => l.Contains("Unknown command \"EF\""));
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

            CadCalcValue ang3 = CadCalculator.Evaluate("ang([0,0],[1e200,1e200],[1e200,1e200])");
            Assert.False(double.IsNaN(ang3.Number));
            Assert.True(Math.Abs(ang3.Number) < 1E-9);

            CadCalcValue ang4 = CadCalculator.Evaluate("ang([0,0],[1e200,0,0],[0,1e200,0],[0,0,1e200])");
            Assert.False(double.IsNaN(ang4.Number));
            Assert.True(Math.Abs(ang4.Number - 90.0) < 1E-9);

            CadCalcValue vec1 = CadCalculator.Evaluate("vec1([0,0],[1.5e308,1.5e308])");
            double half = Math.Sqrt(0.5);
            Assert.True(Math.Abs(vec1.X - half) < 1E-9 && Math.Abs(vec1.Y - half) < 1E-9);

            CadCalcValue nor2 = CadCalculator.Evaluate("nor([1.5e308,1.5e308])");
            Assert.True(Math.Abs(nor2.X + half) < 1E-9 && Math.Abs(nor2.Y - half) < 1E-9);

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
