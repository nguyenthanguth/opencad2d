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
    /// ROTATE and SCALE Reference remember the last reference and new angle or length per drawing across commands and
    /// format them in the current AUNITS/LUNITS, matching AutoCAD 2021.
    /// </summary>
    public class RotateScaleReferenceRememberedTests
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
        public void RotateReference_RemembersReferenceAndNewAnglesAcrossCommands_AndEnterReusesThem()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(document, "ROTATE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify the reference angle <0>:", session.PromptText);
            Run(session, "30");
            Assert.Equal("Specify the new angle or [Points] <0>:", session.PromptText);
            Run(session, "45");
            Near(
                new GeoPoint3(10.0 * Math.Cos(Math.PI / 12.0), 10.0 * Math.Sin(Math.PI / 12.0), 0),
                Entity<DxfLine>(document, line).EndPoint,
                1E-6
            );

            // An intervening command leaves both remembered Reference angles intact.
            Run(session, "MOVE", new[] { line }, Enter, P(0, 0), P(0, 0));

            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify the reference angle <30>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify the new angle or [Points] <45>:", session.PromptText);
            Run(session, "60");
            double s = 10.0 / Math.Sqrt(2.0);
            Near(new GeoPoint3(s, s, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // Two-point reference (45 deg) and Enter at new angle (reuses 60 deg -> +15 deg, total 60 deg).
            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify the reference angle <30>:", session.PromptText);
            Run(session, P(0, 0), P(10, 10));
            Assert.Equal("Specify the new angle or [Points] <60>:", session.PromptText);
            Run(session, Enter);
            Near(new GeoPoint3(5.0, 5.0 * Math.Sqrt(3.0), 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // A normal ROTATE without Reference leaves the remembered Reference angles untouched.
            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "10");

            // Points for new angle (90 deg) is also remembered.
            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify the reference angle <45>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify the new angle or [Points] <60>:", session.PromptText);
            Run(session, "P", P(0, 0), P(0, 10));

            // Single point for new angle (45 deg from base (0,0)) is also remembered.
            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify the reference angle <45>:", session.PromptText);
            Run(session, "10");
            Assert.Equal("Specify the new angle or [Points] <90>:", session.PromptText);
            Run(session, P(10, 10));

            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify the reference angle <10>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify the new angle or [Points] <45>:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void RotateReference_RememberedAnglesFollowAunitsAuprecAngbaseAndAngdir()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);

            // Establish raw 45 deg reference and raw 60 deg new angle.
            CadCommandSession session = Start(document, "ROTATE", new[] { line }, Enter, P(0, 0), "R", "45", "60");

            // Switch to grads (AUNITS 2, AUPREC 2): 45 deg -> 50.00g, 60 deg -> 66.67g.
            document.Database.Aunits = 2;
            document.Database.Auprec = 2;
            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify the reference angle <50.00g>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify the new angle or [Points] <66.67g>:", session.PromptText);
            Run(session, "100");

            // Switch to AUNITS 0, AUPREC 2, ANGBASE 90 deg ccw: raw 45 deg -> 315.00, raw 90 deg -> 0.00.
            document.Database.Aunits = 0;
            document.Database.Auprec = 2;
            document.Database.Angbase = Math.PI / 2.0;
            document.Database.Angdir = false;
            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify the reference angle <315.00>:", session.PromptText);
            Run(session, "30");
            Assert.Equal("Specify the new angle or [Points] <0.00>:", session.PromptText);
            Run(session, "60");

            // Same ANGBASE 90 ccw: typed 30 -> raw 120 (<30.00>), typed 60 -> raw 150 (<60.00>).
            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify the reference angle <30.00>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify the new angle or [Points] <60.00>:", session.PromptText);
            Run(session, "90");

            // Reset ANGBASE to 0: raw 120 -> <120.00>, raw 180 -> <180.00>.
            document.Database.Angbase = 0.0;
            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify the reference angle <120.00>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify the new angle or [Points] <180.00>:", session.PromptText);
            Run(session, "120");

            // Grads with ANGBASE 100g (90 deg), ANGDIR clockwise: raw 120 deg -> (90 - 120) mod 360 = 330 deg = 366.67g.
            document.Database.Aunits = 2;
            document.Database.Auprec = 2;
            document.Database.Angbase = Math.PI / 2.0;
            document.Database.Angdir = true;
            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify the reference angle <366.67g>:", session.PromptText);
            Run(session, "50");
            Assert.Equal("Specify the new angle or [Points] <366.67g>:", session.PromptText);
            Run(session, "80");

            GeoPoint3 before = Entity<DxfLine>(document, line).EndPoint;
            double beforeAngle = Math.Atan2(before.Y, before.X);
            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify the reference angle <50.00g>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify the new angle or [Points] <80.00g>:", session.PromptText);
            Run(session, Enter);

            // 50g -> 80g clockwise = -27 degrees.
            double expected = beforeAngle - 27.0 * Math.PI / 180.0;
            Near(
                new GeoPoint3(10.0 * Math.Cos(expected), 10.0 * Math.Sin(expected), 0),
                Entity<DxfLine>(document, line).EndPoint,
                1E-6
            );
        }

        [Fact]
        public void RotateReference_CancelledAfterReferenceAngle_StillRemembersReferenceAngle()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(document, "ROTATE", new[] { line }, Enter, P(0, 0), "R", "20", "40");

            // Enter a new reference angle 77, then cancel before giving the new angle.
            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "R", "77");
            Assert.Equal("Specify the new angle or [Points] <40>:", session.PromptText);
            Run(session, Esc);

            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0));
            Assert.Equal("Specify rotation angle or [Copy/Reference] <20>:", session.PromptText);
            Run(session, "R");
            Assert.Equal("Specify the reference angle <77>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify the new angle or [Points] <40>:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void ScaleReference_RemembersReferenceAndNewLengthsAcrossCommands_AndFollowsLunits()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(document, "SCALE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify reference length <1.0000>:", session.PromptText);
            Run(session, "2");
            Assert.Equal("Specify new length or [Points] <1.0000>:", session.PromptText);
            Run(session, "5");
            Near(new GeoPoint3(25, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // An intervening command leaves both remembered Reference lengths intact.
            Run(session, "MOVE", new[] { line }, Enter, P(0, 0), P(0, 0));

            Run(session, "SCALE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify reference length <2.0000>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify new length or [Points] <5.0000>:", session.PromptText);
            Run(session, "4");
            Near(new GeoPoint3(50, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // Pressing Enter at both prompts reuses 2 and 4 (factor 2 -> 100).
            Run(session, "SCALE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify reference length <2.0000>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify new length or [Points] <4.0000>:", session.PromptText);
            Run(session, Enter);
            Near(new GeoPoint3(100, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // Normal SCALE without Reference leaves the remembered Reference lengths untouched.
            Run(session, "SCALE", new[] { line }, Enter, P(0, 0), "0.5");
            Near(new GeoPoint3(50, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // Switch to Architectural units (LUNITS 4, LUPREC 4): 2 -> <0'-2">, 4 -> <0'-4">.
            document.Database.Lunits = 4;
            document.Database.Luprec = 4;
            Run(session, "SCALE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify reference length <0'-2\">:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify new length or [Points] <0'-4\">:", session.PromptText);
            Run(session, "4");
            Near(new GeoPoint3(100, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // Two-point reference (3) and Points new length (6) are remembered.
            document.Database.Lunits = 2;
            document.Database.Luprec = 2;
            Run(session, "SCALE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify reference length <2.00>:", session.PromptText);
            Run(session, P(0, 0), P(0, 3));
            Assert.Equal("Specify new length or [Points] <4.00>:", session.PromptText);
            Run(session, "P", P(0, 0), P(0, 6));

            // Single point at new length (distance 12 from base (0,0)) is also remembered.
            Run(session, "SCALE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify reference length <3.00>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify new length or [Points] <6.00>:", session.PromptText);
            Run(session, P(0, 12));

            Run(session, "SCALE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify reference length <3.00>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify new length or [Points] <12.00>:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void ScaleReference_CancelledOrNonPositiveInput_ReAsksAndKeepsValidDefaults()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(document, "SCALE", new[] { line }, Enter, P(0, 0), "R", "2", "5");
            Near(new GeoPoint3(25, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);

            // Cancel after entering reference length 9: 9 is remembered, new length stays 5.
            Run(session, "SCALE", new[] { line }, Enter, P(0, 0), "R", "9");
            Assert.Equal("Specify new length or [Points] <5.0000>:", session.PromptText);
            Run(session, Esc);

            Run(session, "SCALE", new[] { line }, Enter, P(0, 0), "R");
            Assert.Equal("Specify reference length <9.0000>:", session.PromptText);

            // Non-positive reference lengths say AutoCAD's words and re-ask without replacing the default.
            Run(session, "0");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify reference length <9.0000>:", session.PromptText);

            Run(session, "-5");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify reference length <9.0000>:", session.PromptText);

            Run(session, P(0, 0), P(0, 0));
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal(" Specify second point:", session.PromptText);
            Assert.Null(session.Prompt.BasePoint);

            Run(session, "2");
            Assert.Equal("Specify new length or [Points] <5.0000>:", session.PromptText);

            // Non-positive new lengths say AutoCAD's words and re-ask without replacing the default.
            Run(session, "0");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify new length or [Points] <5.0000>:", session.PromptText);

            Run(session, "-5");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify new length or [Points] <5.0000>:", session.PromptText);

            Run(session, "P", P(0, 0), P(0, 0));
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal(" Specify second point:", session.PromptText);
            Assert.Null(session.Prompt.BasePoint);

            Run(session, "4");
            Near(new GeoPoint3(50, 0, 0), Entity<DxfLine>(document, line).EndPoint, 1E-6);
        }

        [Fact]
        public void RotateAndScaleReference_RememberedDefaultsArePerDrawing()
        {
            CadDocument first = Blank();
            string firstLine = AddLine(first, 0, 0, 10, 0);
            CadCommandSession firstSession = Start(
                first,
                "ROTATE",
                new[] { firstLine },
                Enter,
                P(0, 0),
                "R",
                "30",
                "45",
                "SCALE",
                new[] { firstLine },
                Enter,
                P(0, 0),
                "R",
                "2",
                "5"
            );

            CadDocument second = Blank();
            string secondLine = AddLine(second, 0, 0, 10, 0);
            CadCommandSession secondSession = Start(second, "ROTATE", new[] { secondLine }, Enter, P(0, 0), "R");
            Assert.Equal("Specify the reference angle <0>:", secondSession.PromptText);
            Run(secondSession, Enter);
            Assert.Equal("Specify the new angle or [Points] <0>:", secondSession.PromptText);
            Run(secondSession, Esc);

            Run(secondSession, "SCALE", new[] { secondLine }, Enter, P(0, 0), "R");
            Assert.Equal("Specify reference length <1.0000>:", secondSession.PromptText);
            Run(secondSession, Enter);
            Assert.Equal("Specify new length or [Points] <1.0000>:", secondSession.PromptText);
            Run(secondSession, Esc);

            // First drawing retains its own defaults.
            Run(firstSession, "ROTATE", new[] { firstLine }, Enter, P(0, 0), "R");
            Assert.Equal("Specify the reference angle <30>:", firstSession.PromptText);
            Run(firstSession, Enter);
            Assert.Equal("Specify the new angle or [Points] <45>:", firstSession.PromptText);
            Run(firstSession, Esc);

            Run(firstSession, "SCALE", new[] { firstLine }, Enter, P(0, 0), "R");
            Assert.Equal("Specify reference length <2.0000>:", firstSession.PromptText);
            Run(firstSession, Enter);
            Assert.Equal("Specify new length or [Points] <5.0000>:", firstSession.PromptText);
            Run(firstSession, Esc);
        }

        [Theory]
        [InlineData(1, "30d", "75d", 45.0, "45d0'", "30d0'", "75d0'")]
        [InlineData(2, "50g", "100g", 45.0, "50.00g", "50.00g", "100.00g")]
        [InlineData(3, "0.5r", "1r", 28.6479, "0.50r", "0.50r", "1.00r")]
        [InlineData(4, "N30E", "N60E", 330.0, "S 60d0' E", "N 30d0' E", "N 60d0' E")]
        public void RotateReference_ReadsTheAnglesInTheirUnitsAndOffersThemAgainInThoseUnits(
            int aunits,
            string reference,
            string target,
            double degrees,
            string offeredRotation,
            string offeredReference,
            string offeredTarget
        )
        {
            // AutoCAD 2021 (accoreconsole, AUPREC 2): ROTATE Reference typed in the units of AUNITS turns by the difference, and the next
            // ROTATE offers the angle turned, the reference and the new angle in the same units.
            CadDocument document = Blank();
            document.Database.Aunits = aunits;
            document.Database.Auprec = 2;
            string line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(
                document,
                "ROTATE",
                new[] { line },
                Enter,
                P(0, 0),
                "R",
                reference,
                target
            );
            DxfLine turned = Entity<DxfLine>(document, line);
            double angle = Math.Atan2(turned.EndPoint.Y, turned.EndPoint.X) * 180.0 / Math.PI;
            Assert.Equal(degrees, (angle + 360.0) % 360.0, 3);

            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0));
            Assert.Equal("Specify rotation angle or [Copy/Reference] <" + offeredRotation + ">:", session.PromptText);
            Run(session, "R");
            Assert.Equal("Specify the reference angle <" + offeredReference + ">:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify the new angle or [Points] <" + offeredTarget + ">:", session.PromptText);
        }
    }
}
