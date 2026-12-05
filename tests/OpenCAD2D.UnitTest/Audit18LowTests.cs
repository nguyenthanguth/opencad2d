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
    /// Regression tests for LOW audit18 findings in <c>CadCommandSession*</c> and <c>CadUnits*</c>.
    /// </summary>
    public sealed class Audit18LowTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession NewSession() => Session(Blank());

        #region LOW #74 — PICKADD = 0 Undo restores replaced selection; RemovePrompt preserves hidden keywords

        [Fact]
        public void Audit18_Row74_PickAdd0UndoRestoresReplacedSelection_AndRemovePreservesInitgetKeywords()
        {
            CadCommandSession s = NewSession();
            Run(s, "LINE", "0,0", "100,0", Enter);
            Run(s, "LINE", "0,20", "100,20", Enter);
            s.Document.PickAdd = 0;

            Run(s, "ERASE", "50,0", "50,20", "U", Enter);
            // U restored line 1 (Y=0) and removed line 2 (Y=20) from selection, so line 1 was erased and line 2 remains.
            DxfLine remaining = Assert.Single(All<DxfLine>(s.Document.ModelSpace));
            Assert.Equal(20.0, remaining.StartPoint.Y, 6);

            // Hidden initget keywords on ssget remain accepted after entering Remove objects:.
            CadCommandSession s2 = NewSession();
            Run(s2, "(progn (initget \"Yes No\") (setq k (ssget)))", "R", "Yes");
            Assert.Equal("Yes", s2.Lisp.Run("k").Value);
        }

        #endregion

        #region LOW #75 — StartGripEdit / StartGripAction / Begin / Start(CadCommand) clear pending _lispText

        [Fact]
        public void Audit18_Row75_StartCommandAndGripEdit_ClearPendingIncompleteLispInput()
        {
            CadCommandSession s = NewSession();
            Run(s, "LINE", "0,0", "100,0", Enter);
            string lineHandle = Assert.Single(All<DxfLine>(s.Document.ModelSpace)).Handle;

            // Leave an open LISP form pending at the command line.
            s.Feed("(+ 1");
            Assert.Equal("(_>", s.PromptText);

            Assert.True(s.StartGripEdit(new[] { new KeyValuePair<string, int>(lineHandle, 0) }));
            Assert.NotEqual("(_>", s.PromptText);
            Assert.True(s.Feed("10,0"));
            s.Escape();

            // Same for Start(CadCommand).
            s.Feed("(+ 2");
            Assert.Equal("(_>", s.PromptText);
            var cmd = new CadCommand("SIMPLE", c =>
            {
                IEnumerable<CadPrompt> Body()
                {
                    yield return CadPrompt.ForPoint("Pt:");
                }

                return Body();
            });
            Assert.True(s.Start(cmd));
            Assert.NotEqual("(_>", s.PromptText);
            Assert.True(s.Feed("5,5"));
            Assert.False(s.IsRunning);
        }

        #endregion

        #region LOW #76 — TakeSecondObject refusal inside W/C/F selection option

        [Fact]
        public void Audit18_Row76_TakeSecondObjectMissInsideWindowSelection_WritesInvalidWindowSpecification()
        {
            CadCommandSession s = NewSession();
            s.SnapAperture = 5.0;
            Run(s, "LINE", "0,0", "100,0", Enter);
            Run(s, "ERASE", "W", "0,0");
            s.SnapOverride = CadSnapModes.Intersection;
            Run(s, "50,0", "99,99");

            Assert.Contains("No Intersection found for specified point.", s.History);
            Assert.Equal("Invalid window specification.", s.History.Last());
        }

        #endregion

        #region LOW #77 — Implied window at Command: refuses with Invalid window specification and filters to visible view

        [Fact]
        public void Audit18_Row77_ImpliedWindowAtCommandPrompt_WritesInvalidWindowAndRespectsViewBounds()
        {
            CadCommandSession s = NewSession();
            Run(s, "LINE", "0,0", "10,0", Enter);
            Run(s, "LINE", "500,0", "510,0", Enter);
            var view = new CadView(800, 600);
            view.ZoomTo(new DisplayBox(-10, -10, 50, 50), 0.0);
            s.View = view;

            Assert.True(s.StartWindow(new GeoPoint2(-5, -5)));
            Assert.False(s.Feed("foo"));
            Assert.Equal("Invalid window specification.", s.History.Last());

            // Window spanning both lines selects only the one visible in the view.
            Assert.True(s.Feed("600,10"));
            Assert.Single(s.Document.Selection.Handles);
        }

        #endregion

        #region LOW #78 — ScriptWordLength O(N) scan on long parenthesized LISP forms

        [Fact]
        public void Audit18_Row78_ScriptWordLength_HandlesDeepNestedParenthesesInLinearTime()
        {
            CadCommandSession s = NewSession();
            string body = "(progn " + string.Concat(Enumerable.Repeat("(+ 1 1) ", 2000)) + ")";
            Assert.True(s.FeedLine(body));
            Assert.False(s.IsRunning);
            Assert.Equal("2", s.History.Last().Trim());
        }

        #endregion

        #region LOW #101 — CadUnits.FromDirection and TryAngles keep huge angles in [0, 2*pi)

        [Fact]
        public void Audit18_Row101_FromDirectionAndTryAngles_KeepLargeAnglesNonNegativeInRange()
        {
            double angle = CadUnits.FromDirection(1.3E17, 0.0, false);
            Assert.True(angle >= 0.0 && angle < 2.0 * Math.PI, "Got " + angle);

            double negAngle = CadUnits.FromDirection(-1.3E17, 0.0, false);
            Assert.True(negAngle >= 0.0 && negAngle < 2.0 * Math.PI, "Got " + negAngle);

            Assert.True(CadUnits.TryAngles("1.3e17r", 3, out double[] parsed));
            Assert.Single(parsed);
            Assert.True(parsed[0] >= 0.0 && parsed[0] < 2.0 * Math.PI, "Got " + parsed[0]);
        }

        #endregion
    }
}
