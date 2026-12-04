using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// SCALE Reference and ROTATE Reference with coinciding points and non-positive lengths, including New length's
    /// Points option, checked against AutoCAD 2021 (accoreconsole).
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
        public void ScaleReference_CoincidingTwoPoints_WritesPositiveNonzeroAndReAsksSecondPointKeepingFirst()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);

            // Typed coinciding points at Specify reference length: writes "Value must be positive and nonzero." and
            // stays on "Specify second point:" keeping (1, 0) as the first point.
            CadCommandSession session = Start(document, "SCALE", new[] { line }, Enter, P(0, 0), "R", "1,0");
            Assert.Equal("Specify second point:", session.PromptText);
            Assert.Equal(P(1, 0), session.Prompt.BasePoint);

            Run(session, "1,0");
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify second point:", session.PromptText);
            Assert.Equal(P(1, 0), session.Prompt.BasePoint);
            Assert.DoesNotContain("1.0000,0.0000", session.RecentInput);

            // Non-positive typed lengths at Specify second point are refused the same way, keeping (1, 0).
            foreach (string bad in new[] { "0", "-5" })
            {
                Run(session, bad);
                Assert.True(session.IsRunning);
                Assert.Equal("Value must be positive and nonzero.", session.History.Last());
                Assert.Equal("Specify second point:", session.PromptText);
                Assert.Equal(P(1, 0), session.Prompt.BasePoint);
            }

            // A second point apart from (1, 0) gives distance 3 and advances to Specify new length.
            Run(session, "4,0");
            Assert.Equal("Specify new length or [Points] <1.0000>:", session.PromptText);

            Run(session, "12");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(40, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // Picked coinciding points also re-ask only Specify second point, and a positive number recovers cleanly.
            CadCommandSession picked = Start(document, "SCALE", new[] { line }, Enter, P(0, 0), "R", P(2, 0), P(2, 0));
            Assert.Equal("Value must be positive and nonzero.", picked.History.Last());
            Assert.Equal("Specify second point:", picked.PromptText);
            Assert.Equal(P(2, 0), picked.Prompt.BasePoint);

            Run(picked, "8", "4");
            Assert.False(picked.IsRunning);
            Near(new GeoPoint3(20, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);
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
        public void ScaleReference_NewLengthPointsOption_CoincidingSecondPoint_ReAsksSecondPointKeepingFirst()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(
                document,
                "SCALE",
                new[] { line },
                Enter,
                P(0, 0),
                "R",
                "10",
                "P",
                P(1, 0)
            );
            Assert.Equal("Specify second point:", session.PromptText);
            Assert.Equal(P(1, 0), session.Prompt.BasePoint);
            Assert.NotNull(session.Prompt.Preview);

            // Coinciding second point (picked or typed) and non-positive numbers stay on Specify second point with (1, 0).
            foreach (object bad in new object[] { P(1, 0), "1,0", "0", "-5" })
            {
                Run(session, bad);
                Assert.True(session.IsRunning);
                Assert.Equal("Value must be positive and nonzero.", session.History.Last());
                Assert.Equal("Specify second point:", session.PromptText);
                Assert.Equal(P(1, 0), session.Prompt.BasePoint);
                Assert.NotNull(session.Prompt.Preview);
            }

            // A point 20 units from (1, 0) finishes SCALE with new length 20.
            Run(session, P(21, 0));
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(20, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // A positive typed number after coinciding points in Points option also finishes SCALE.
            CadCommandSession typed = Start(
                document,
                "SCALE",
                new[] { line },
                Enter,
                P(0, 0),
                "R",
                "10",
                "P",
                "1,0",
                "1,0"
            );
            Assert.Equal("Value must be positive and nonzero.", typed.History.Last());
            Assert.Equal("Specify second point:", typed.PromptText);
            Run(typed, "15");
            Assert.False(typed.IsRunning);
            Near(new GeoPoint3(30, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);
        }

        [Fact]
        public void RotateReference_CoincidingPoints_AreAcceptedAsZeroAngleWithoutError()
        {
            // AutoCAD 2021 accepts coinciding points in both ROTATE Reference angle and New angle -> Points as 0 deg (East).
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession refCoincident = Start(
                document,
                "ROTATE",
                new[] { line },
                Enter,
                P(0, 0),
                "R",
                "1,0",
                "1,0"
            );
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
                "1,0",
                "1,0"
            );
            Assert.False(newCoincident.IsRunning);
            Assert.DoesNotContain("Value must be positive and nonzero.", newCoincident.History);
            Near(new GeoPoint3(10, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // With ANGBASE=90 and ANGDIR=1 (clockwise from North), coinciding points still give world 0 deg (East).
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
            double s = 10.0 / Math.Sqrt(2.0);
            Near(new GeoPoint3(s, s, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);
        }
    }
}
