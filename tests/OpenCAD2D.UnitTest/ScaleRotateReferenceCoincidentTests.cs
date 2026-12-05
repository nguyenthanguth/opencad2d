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
    /// SCALE Reference, Grip Scale Reference and ROTATE Reference with coinciding points and non-positive lengths,
    /// including New length's and New angle's Points option, checked against AutoCAD 2021 (accoreconsole).
    /// </summary>
    public sealed class ScaleRotateReferenceCoincidentTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static string AddLine(CadDocument document, double x1, double y1, double x2, double y2)
        {
            var line = new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));
            document.Database.ModelSpace.AppendEntity(line);
            document.Regen();
            return line.Handle;
        }

        [Fact]
        public void ScaleReference_NegativeNumberAtTheFirstSecondPoint_IsADistanceAlongTheBandAsAutoCad()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);

            // AutoCAD 2021 (misc24 probe1d): R 1,0 -5 10 makes the reference 5, so the line ends at (20, 0).
            CadCommandSession session = Start(document, "SCALE", new[] { line }, Enter, P(0, 0), "R", "1,0", "-5");
            Assert.Equal("Specify new length or [Points] <1.0000>:", session.PromptText);

            Run(session, "10");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(20, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);
        }

        [Fact]
        public void ScaleReference_CoincidingTwoPoints_WritesPositiveNonzeroAndRestartsPairAsAutoCad()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);

            // Exact AutoCAD 2021 script: R 1,0 1,0 4,0 4,4 12 -> reference length 4, line ends at length 30.
            CadCommandSession session = Start(document, "SCALE", new[] { line }, Enter, P(0, 0), "R", "1,0");
            Assert.Equal(" Specify second point:", session.PromptText);
            Assert.Equal(P(1, 0), session.Prompt.BasePoint);

            Run(session, "1,0");
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal(" Specify second point:", session.PromptText);
            Assert.Null(session.Prompt.BasePoint);
            Assert.DoesNotContain("1.0000,0.0000", session.RecentInput);

            // Non-positive typed lengths at the restarted prompt are refused the same way.
            foreach (string bad in new[] { "0", "-5" })
            {
                Run(session, bad);
                Assert.True(session.IsRunning);
                Assert.Equal("Value must be positive and nonzero.", session.History.Last());
                Assert.Equal(" Specify second point:", session.PromptText);
                Assert.Null(session.Prompt.BasePoint);
            }

            // The next point (4, 0) starts a new pair, and (4, 4) gives reference length 4.
            Run(session, "4,0");
            Assert.Equal(" Specify second point:", session.PromptText);
            Assert.Equal(P(4, 0), session.Prompt.BasePoint);

            Run(session, "4,4");
            Assert.Equal("Specify new length or [Points] <1.0000>:", session.PromptText);

            Run(session, "12");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(30, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // Typing 0 at the second point before a coinciding pick also restarts the pair (4,0 -> 4,4 gives ref 4).
            string line2 = AddLine(document, 0, 20, 10, 20);
            Run(session, "SCALE", new[] { line2 }, Enter, P(0, 20), "R", "1,0", "0");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal(" Specify second point:", session.PromptText);
            Assert.Null(session.Prompt.BasePoint);
            Run(session, "4,0", "4,4", "12");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(30, 20, 0), Entity<DxfLine>(document, line2).EndPoint, 1E-6);

            // After picked coinciding points, a positive typed number answers directly (ref = 5, new = 20 -> length 40),
            // and Enter takes the remembered default reference length (5 -> new 20 -> length 40).
            string line3 = AddLine(document, 0, 40, 10, 40);
            Run(session, "SCALE", new[] { line3 }, Enter, P(0, 40), "R", P(2, 0), P(2, 0));
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal(" Specify second point:", session.PromptText);
            Assert.Null(session.Prompt.BasePoint);
            Run(session, "5", "20");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(40, 40, 0), Entity<DxfLine>(document, line3).EndPoint, 1E-6);

            string line4 = AddLine(document, 0, 60, 10, 60);
            Run(session, "SCALE", new[] { line4 }, Enter, P(0, 60), "R", "1,0", "1,0", Enter, "20");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(40, 60, 0), Entity<DxfLine>(document, line4).EndPoint, 1E-6);
        }

        [Fact]
        public void ScaleReference_ZeroOrNegativeTypedReferenceOrNewLength_WritesPositiveNonzeroAndReAsksSamePrompt()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(document, "SCALE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify reference length <1.0000>:", session.PromptText);

            foreach (string bad in new[] { "0", "-5" })
            {
                Run(session, bad);
                Assert.True(session.IsRunning);
                Assert.Equal("Value must be positive and nonzero.", session.History.Last());
                Assert.Equal("Specify reference length <1.0000>:", session.PromptText);
            }

            Run(session, "10");
            Assert.Equal("Specify new length or [Points] <1.0000>:", session.PromptText);

            // Zero, negative, or picking the base point (0, 0) at Specify new length all re-ask Specify new length.
            foreach (object bad in new object[] { "0", "-5", "0,0", P(0, 0) })
            {
                Run(session, bad);
                Assert.True(session.IsRunning);
                Assert.Equal("Value must be positive and nonzero.", session.History.Last());
                Assert.Equal("Specify new length or [Points] <1.0000>:", session.PromptText);
            }

            Run(session, "25");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(25, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);
        }

        [Fact]
        public void ScaleReference_NewLengthPointsOption_TypedLengthRefusalsAndCoincidingRestart()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);

            // At Points -> Specify first point:, 0 and -5 refuse with Value must be positive and nonzero., while a
            // positive typed number (25) answers directly as the new length (AutoCAD 2021).
            CadCommandSession direct = Start(document, "SCALE", new[] { line }, Enter, P(0, 0), "R", "10", "P");
            Assert.Equal("Specify first point:", direct.PromptText);

            foreach (string bad in new[] { "0", "-5" })
            {
                Run(direct, bad);
                Assert.True(direct.IsRunning);
                Assert.Equal("Value must be positive and nonzero.", direct.History.Last());
                Assert.Equal("Specify first point:", direct.PromptText);
            }

            Run(direct, "25");
            Assert.False(direct.IsRunning);
            Near(new GeoPoint3(25, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // Invalid text at Points' second point writes AutoCAD's "Requires numeric distance or two points.".
            string line2 = AddLine(document, 0, 20, 10, 20);
            CadCommandSession session = Start(
                document,
                "SCALE",
                new[] { line2 },
                Enter,
                P(0, 20),
                "R",
                "10",
                "P",
                P(1, 0)
            );
            Assert.Equal(" Specify second point:", session.PromptText);
            Assert.Equal(P(1, 0), session.Prompt.BasePoint);
            Assert.NotNull(session.Prompt.Preview);

            Run(session, "_LIST");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires numeric distance or two points.", session.History.Last());
            Assert.Equal(" Specify second point:", session.PromptText);

            // Coinciding second point writes Value must be positive and nonzero. and restarts the pair with no base point.
            Run(session, P(1, 0));
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal(" Specify second point:", session.PromptText);
            Assert.Null(session.Prompt.BasePoint);
            Assert.Null(session.Prompt.Preview);

            foreach (string bad in new[] { "0", "-5" })
            {
                Run(session, bad);
                Assert.Equal("Value must be positive and nonzero.", session.History.Last());
                Assert.Equal(" Specify second point:", session.PromptText);
                Assert.Null(session.Prompt.BasePoint);
            }

            // A point starts a new pair (with preview restored), and the next point 20 units away finishes SCALE.
            Run(session, P(4, 0));
            Assert.Equal(" Specify second point:", session.PromptText);
            Assert.Equal(P(4, 0), session.Prompt.BasePoint);
            Assert.NotNull(session.Prompt.Preview);

            Run(session, P(4, 20));
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(20, 20, 0), Entity<DxfLine>(document, line2).EndPoint, 1E-6);

            // A positive typed number after coinciding points in Points also finishes SCALE directly.
            CadCommandSession typed = Start(
                document,
                "SCALE",
                new[] { line2 },
                Enter,
                P(0, 20),
                "R",
                "10",
                "P",
                "1,0",
                "1,0"
            );
            Assert.Equal("Value must be positive and nonzero.", typed.History.Last());
            Assert.Equal(" Specify second point:", typed.PromptText);
            Assert.Null(typed.Prompt.BasePoint);
            Run(typed, "15");
            Assert.False(typed.IsRunning);
            Near(new GeoPoint3(30, 20, 0), Entity<DxfLine>(document, line2).EndPoint, 1E-6);
        }

        [Fact]
        public void RotateReference_CoincidingPointsAndPointsTypedAngle_MatchAutoCad()
        {
            // AutoCAD 2021 accepts coinciding points in both ROTATE Reference angle and New angle -> Points as 0 deg (East),
            // and accepts a typed angle at New angle -> Points' "Specify first point:".
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession refCoincident = Start(document, "ROTATE", new[] { line }, Enter, P(0, 0), "R", "1,0");
            Assert.Equal(" Specify second point:", refCoincident.PromptText);
            Run(refCoincident, "1,0");
            Assert.Equal("Specify the new angle or [Points] <0>:", refCoincident.PromptText);
            Assert.DoesNotContain("Value must be positive and nonzero.", refCoincident.History);
            Run(refCoincident, "90");
            Assert.False(refCoincident.IsRunning);
            Near(new GeoPoint3(0, 10, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // New angle -> Points with coinciding points turns back to 0 deg (East) with no error.
            CadCommandSession newCoincident = Start(
                document,
                "ROTATE",
                new[] { line },
                Enter,
                P(0, 0),
                "R",
                "90",
                "P",
                "1,0"
            );
            Assert.Equal(" Specify second point:", newCoincident.PromptText);
            Run(newCoincident, "1,0");
            Assert.False(newCoincident.IsRunning);
            Assert.DoesNotContain("Value must be positive and nonzero.", newCoincident.History);
            Near(new GeoPoint3(10, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // New angle -> Points accepts a typed angle directly at Specify first point: (AutoCAD 2021).
            CadCommandSession typedAngle = Start(
                document,
                "ROTATE",
                new[] { line },
                Enter,
                P(0, 0),
                "R",
                "0",
                "P",
                "45"
            );
            Assert.False(typedAngle.IsRunning);
            double s = 10.0 / Math.Sqrt(2.0);
            Near(new GeoPoint3(s, s, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // With ANGBASE=90 and ANGDIR=1 (clockwise from North), coinciding points still give world 0 deg (East),
            // both for the reference angle and for New angle -> Points (AutoCAD 2021 rot_angbase.out: R 45 P 1,0 1,0
            // turns (10, 0) by -45 deg to (7.0711, -7.0711)).
            document.Database.Angbase = Math.PI / 2.0;
            document.Database.Angdir = true;
            CadCommandSession angbase = Start(
                document,
                "ROTATE",
                new[] { line },
                Enter,
                P(0, 0),
                "R",
                "1,0",
                "1,0",
                "45"
            );
            Assert.False(angbase.IsRunning);
            Near(new GeoPoint3(0, 10, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            string line2 = AddLine(document, 0, 0, 10, 0);
            CadCommandSession pointsAngbase = Start(
                document,
                "ROTATE",
                new[] { line2 },
                Enter,
                P(0, 0),
                "R",
                "45",
                "P",
                "1,0",
                "1,0"
            );
            Assert.False(pointsAngbase.IsRunning);
            Assert.DoesNotContain("Value must be positive and nonzero.", pointsAngbase.History);
            Near(new GeoPoint3(s, -s, 0), Entity<DxfLine>(document, line2).EndPoint, 1E-6);

            // Non-coinciding Points under ANGBASE=90, ANGDIR=1: ref 45 (world 45 deg) to North (world 90 deg) turns +45 deg.
            string line3 = AddLine(document, 0, 0, 10, 0);
            CadCommandSession pointsAngbaseTurn = Start(
                document,
                "ROTATE",
                new[] { line3 },
                Enter,
                P(0, 0),
                "R",
                "45",
                "P",
                "0,0",
                "0,10"
            );
            Assert.False(pointsAngbaseTurn.IsRunning);
            Near(new GeoPoint3(s, s, 0), Entity<DxfLine>(document, line3).EndPoint, 1E-6);
        }

        [Fact]
        public void GripScaleReference_NonPositiveAndCoincidingLengths_MatchScaleReference()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);
            document.Selection.Set(new[] { line });

            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(line, 0) }));
            Run(session, "SC", "R");
            Assert.Equal("Specify reference length <1.0000>:", session.PromptText);

            // Reference length: 0, -5 refused at prompt; coinciding points restart the pair (4,0 -> 4,4 gives ref 4).
            foreach (string bad in new[] { "0", "-5" })
            {
                Run(session, bad);
                Assert.Equal("Value must be positive and nonzero.", session.History.Last());
                Assert.Equal("Specify reference length <1.0000>:", session.PromptText);
            }

            Run(session, "1,0", "1,0");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal(" Specify second point:", session.PromptText);
            Assert.Null(session.Prompt.BasePoint);
            Run(session, "4,0", "4,4");
            Assert.Equal("Specify new length or [Points] <1.0000>:", session.PromptText);

            // New length: 0, -5 and picking the base point (0, 0) refuse immediately at the prompt.
            foreach (object bad in new object[] { "0", "-5", "0,0", P(0, 0) })
            {
                Run(session, bad);
                Assert.Equal("Value must be positive and nonzero.", session.History.Last());
                Assert.Equal("Specify new length or [Points] <1.0000>:", session.PromptText);
            }

            // Points option: 0/-5 refused at Specify first point:, coinciding points restart the pair, 2,0 -> 2,12 gives 12.
            Run(session, "P", "0");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify first point:", session.PromptText);

            Run(session, "1,0", "1,0");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal(" Specify second point:", session.PromptText);
            Assert.Null(session.Prompt.BasePoint);
            Run(session, "2,0", "2,12");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(30, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // Points option in Grip Scale also accepts a positive typed length directly at Specify first point:.
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(line, 0) }));
            Run(session, "SC", "R", "10", "P", "20");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(60, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);
        }
    }
}
