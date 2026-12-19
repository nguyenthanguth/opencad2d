using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Audit50 (fix3-in50b) parity tests against AutoCAD 2021 (accoreconsole): nested point filters (Row 3),
    /// -UNITS direction table, ANGBASE under ANGDIR 1 and invalid fraction denominator wording (Row 5),
    /// typed fractions and feet-inch / leading plus in every LUNITS and DMS (Row 6),
    /// (angtof) and CadUnits.TryAngle surveyor bearing cases (Row 9),
    /// and CadUnits.Angle normalization and rounding (Row 14).
    /// </summary>
    public class Audit50InquiryUnitsParityTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-6, 1E-6);

        #region Row 3 — Nested point filters (.X -> .Y -> Z, .X -> .Z -> Y, .X -> .YZ, overwrite, replacement)

        [Fact]
        public void Row3_NestedPointFilters_XThenYThenScalarZ_PromptsNeedZAndAcceptsScalar()
        {
            // AutoCAD 2021 (04-coord-input.utf8.txt:603-614):
            // ID -> .x -> 10,20 -> (need YZ): .y -> of 30,40 -> (need Z): 50 -> (10.0 40.0 50.0)
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "ID", ".x", "10,20");
            Assert.Equal("(need YZ):", session.PromptText);
            Run(session, ".y");
            Assert.Equal("of", session.PromptText);
            Run(session, "30,40");
            Assert.Equal("(need Z):", session.PromptText);
            Run(session, "50");

            Assert.False(session.IsRunning);
            Assert.True(session.LastPoint.IsEqualTo(new GeoPoint2(10.0, 40.0), Tol));
        }

        [Fact]
        public void Row3_NestedPointFilters_AccumulateRemainingAxesAndFinishWhenAllCollected()
        {
            // AutoCAD 2021 (in50b-probe.utf8.txt:32-148):
            // .x 10,20 -> .z 0,0,50 -> (need Y): 40 -> (10, 40)
            // .y 10,20 -> .z 0,0,50 -> (need X): 30 -> (30, 20)
            // .x 10,20 -> .yz 30,40,50 -> finishes immediately with (10, 40)
            // .x 10,20 -> .y 30,40 -> .z 0,0,50 -> finishes immediately with (10, 40)
            // .xy 10,20 -> .z 0,0,50 -> finishes immediately with (10, 20)
            // .x 10,20 -> .xy 30,40 -> (need Z): 50 -> (30, 40) (inner overwrites X)
            // .x -> of .y -> of 30,40 -> (need XZ): 70,80 -> (70, 40) (replacement at "of")
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "POINT", ".x", "10,20", ".z", "0,0,50");
            Assert.Equal("(need Y):", session.PromptText);
            Run(session, "40");
            Assert.False(session.IsRunning);

            Run(session, "POINT", ".y", "10,20", ".z", "0,0,50");
            Assert.Equal("(need X):", session.PromptText);
            Run(session, "30");
            Assert.False(session.IsRunning);

            Run(session, "POINT", ".x", "10,20", ".yz", "30,40,50");
            Assert.False(session.IsRunning);

            Run(session, "POINT", ".x", "10,20", ".y", "30,40", ".z", "0,0,50");
            Assert.False(session.IsRunning);

            Run(session, "POINT", ".xy", "10,20", ".z", "0,0,50");
            Assert.False(session.IsRunning);

            Run(session, "POINT", ".x", "10,20", ".xy", "30,40");
            Assert.Equal("(need Z):", session.PromptText);
            Run(session, "50");
            Assert.False(session.IsRunning);

            Run(session, "POINT", ".x", ".y", "30,40");
            Assert.Equal("(need XZ):", session.PromptText);
            Run(session, "70,80");
            Assert.False(session.IsRunning);

            var points = All<DxfDBPoint>(document.ModelSpace);
            Assert.Equal(7, points.Count);
            // The Z of each is the one the filter took (AutoCAD 2021, accoreconsole, 2026-12-19): 50 where .z or (need Z) gave it.
            Assert.True(points[0].Position.IsEqualTo(new GeoPoint3(10, 40, 50), Tol));
            Assert.True(points[1].Position.IsEqualTo(new GeoPoint3(30, 20, 50), Tol));
            Assert.True(points[2].Position.IsEqualTo(new GeoPoint3(10, 40, 50), Tol));
            Assert.True(points[3].Position.IsEqualTo(new GeoPoint3(10, 40, 50), Tol));
            Assert.True(points[4].Position.IsEqualTo(new GeoPoint3(10, 20, 50), Tol));
            Assert.True(points[5].Position.IsEqualTo(new GeoPoint3(30, 40, 50), Tol));
            Assert.True(points[6].Position.IsEqualTo(new GeoPoint3(70, 40, 0), Tol));
        }

        #endregion

        #region Row 5 — -UNITS ANGBASE with ANGDIR 1, dynamic direction table, invalid denominator message

        [Fact]
        public void Row5_UnitsTyped_WithAngdirClockwise_FormatsDirectionTableAndNegatesTypedAngbase()
        {
            // AutoCAD 2021 (01-dist-id-units.utf8.txt:681-693):
            // ANGDIR=1, -UNITS -> LUNITS=3, LUPREC=3, AUNITS=2 (DMS), AUPREC=4 ->
            // Direction for angle 0d0'0": East=0d0'0", North=270d0'0", West=180d0'0", South=90d0'0"
            // Enter direction for angle 0d0'0" <0d0'0">: 90 -> ANGBASE = 4.7124 (3*pi/2, South)
            CadDocument document = Blank();
            document.Database.Angdir = true;
            CadCommandSession session = Session(document);

            Run(session, "-UNITS", "3", "3", "2", "4");

            Assert.Contains("Direction for angle 0d0'0\":", session.History);
            Assert.Contains("   East    3 o'clock  =  0d0'0\"", session.History);
            Assert.Contains("   North  12 o'clock  =  270d0'0\"", session.History);
            Assert.Contains("   West    9 o'clock  =  180d0'0\"", session.History);
            Assert.Contains("   South   6 o'clock  =  90d0'0\"", session.History);
            Assert.Equal("Enter direction for angle 0d0'0\" <0d0'0\">:", session.PromptText);

            Run(session, "90", "Y");

            Assert.False(session.IsRunning);
            Assert.Equal(1.5 * Math.PI, document.Database.Angbase, 6);
            Assert.True(document.Database.Angdir);
        }

        [Fact]
        public void Row5_UnitsTyped_WithAngdirClockwiseAndExistingAngbase_ShowsClockwiseDefaultAndSupportsGradsSurveyorAndTwoPoints()
        {
            // AutoCAD 2021 (01:726-738, in50b-probe.utf8.txt:319-381, 467-528):
            // With ANGBASE=3*pi/2 (South) and ANGDIR=1, Grads prec 2 shows <100.00g>, East=0.00g, North=300.00g, South=100.00g.
            // Picking 0,0 -> 0,10 (North) under ANGDIR=1 sets ANGBASE = pi/2 (geometric angle in UCS, not negated).
            // Surveyor prec 0 under ANGDIR=1 prints N 90d E / S 0d E / S 90d W / N 0d W and typing N sets ANGBASE = 3*pi/2.
            CadDocument document = Blank();
            document.Database.Dimzin = 0;
            document.Database.Angbase = 1.5 * Math.PI;
            document.Database.Angdir = true;
            CadCommandSession session = Session(document);

            Run(session, "-UNITS", "5", "8", "3", "2");
            Assert.Contains("Direction for angle 0.00g:", session.History);
            Assert.Contains("   North  12 o'clock  =  300.00g", session.History);
            Assert.Contains("   South   6 o'clock  =  100.00g", session.History);
            Assert.Equal("Enter direction for angle 0.00g <100.00g>:", session.PromptText);
            Run(session, "100", "N");
            Assert.Equal(1.5 * Math.PI, document.Database.Angbase, 6);
            Assert.False(document.Database.Angdir);

            // Negative angle under CCW normalizes into [0, 2*pi).
            Run(session, "-UNITS", "2", "4", "1", "4", "-90", "N");
            Assert.Equal(1.5 * Math.PI, document.Database.Angbase, 6);

            // Two-point pick under ANGDIR=1 sets geometric North (pi/2).
            document.Database.Angbase = 0.0;
            document.Database.Angdir = true;
            Run(session, "-UNITS", "2", "4", "1", "4", "0,0", "0,10", "Y");
            Assert.Equal(Math.PI / 2.0, document.Database.Angbase, 6);

            // Surveyor precision 0 under ANGDIR=1: typing "N" negates pi/2 to 3*pi/2.
            document.Database.Angbase = 0.0;
            Run(session, "-UNITS", "2", "4", "5", "0");
            Assert.Contains("Direction for angle N 90d E:", session.History);
            Assert.Contains("   North  12 o'clock  =  S 0d E", session.History);
            Assert.Contains("   South   6 o'clock  =  N 0d W", session.History);
            Assert.Equal("Enter direction for angle N 90d E <N 90d E>:", session.PromptText);
            Run(session, "N", "Y");
            Assert.Equal(1.5 * Math.PI, document.Database.Angbase, 6);
        }

        [Fact]
        public void Row5_UnitsTyped_InvalidFractionDenominator_PrintsInvalidChoice()
        {
            // AutoCAD 2021 (01-dist-id-units.utf8.txt:804-808): entering 7 prints "Invalid choice."
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "-UNITS", "4", "7");

            Assert.Equal("Invalid choice.", session.History.Last());
            Assert.Equal("(1, 2, 4, 8, 16, 32, 64, 128, or 256) <16>:", session.PromptText);
            Run(session, "16", "1", "4", "0", "N");
            Assert.False(session.IsRunning);
        }

        [Theory]
        // AutoCAD 2021 (in50b-r2-probe.utf8.txt:431-753):
        // Table lines never apply DIMZIN; "Enter direction for angle <zero> <<default>>:" honours DIMZIN.
        [InlineData(0, 0, 4, 0.5, "Direction for angle 0.0000:", "Enter direction for angle 0.0000 <0.5000>:")]
        [InlineData(4, 0, 4, 0.5, "Direction for angle 0.0000:", "Enter direction for angle .0000 <.5000>:")]
        [InlineData(8, 0, 4, 0.5, "Direction for angle 0.0000:", "Enter direction for angle 0 <0.5>:")]
        [InlineData(12, 0, 4, 0.5, "Direction for angle 0.0000:", "Enter direction for angle 0 <.5>:")]
        [InlineData(8, 2, 4, 0.0, "Direction for angle 0.0000g:", "Enter direction for angle 0g <0g>:")]
        [InlineData(8, 3, 4, 0.0, "Direction for angle 0.0000r:", "Enter direction for angle 0r <0r>:")]
        [InlineData(8, 1, 4, 0.0, "Direction for angle 0d0'0\":", "Enter direction for angle 0d0'0\" <0d0'0\">:")]
        [InlineData(8, 4, 4, 0.0, "Direction for angle E:", "Enter direction for angle E <E>:")]
        public void Row5_UnitsTyped_EnterDirectionPromptHonoursDimzinWhileTableDoesNot(
            int dimzin,
            int aunits,
            int auprec,
            double angbaseDegrees,
            string expectedTableHeader,
            string expectedPrompt
        )
        {
            CadDocument document = Blank();
            document.Database.Dimzin = dimzin;
            document.Database.Angbase = angbaseDegrees * Math.PI / 180.0;
            document.Database.Angdir = false;
            CadCommandSession session = Session(document);

            Run(
                session,
                "-UNITS",
                "2",
                "4",
                (aunits + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                auprec.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );

            Assert.Contains(expectedTableHeader, session.History);
            Assert.Equal(expectedPrompt, session.PromptText);
            Run(session, Enter, "N");
            Assert.False(session.IsRunning);
        }

        #endregion

        #region Row 6 — Typed fractions and feet-inch / leading plus in every LUNITS and DMS

        [Theory]
        // AutoCAD 2021 (08-status-massprop-coord.utf8.txt:271-320, in50b-probe.utf8.txt:588-743)
        [InlineData("1/2", 1, 0.5)]
        [InlineData("1-1/2", 1, 1.5)]
        [InlineData("1/2", 2, 0.5)]
        [InlineData("1-1/2", 2, 1.5)]
        [InlineData("-3/4", 2, -0.75)]
        [InlineData("+1/2", 2, 0.5)]
        [InlineData("+1-1/2", 2, 1.5)]
        [InlineData("1/2", 3, 0.5)]
        [InlineData("1-1/2", 3, 1.5)]
        [InlineData("+1'2\"", 3, 14.0)]
        [InlineData("+1/2\"", 3, 0.5)]
        [InlineData("+1'-2.5\"", 3, 14.5)]
        [InlineData("+1'2\"", 4, 14.0)]
        [InlineData("+1/2\"", 4, 0.5)]
        [InlineData("+1/2", 4, 0.5)]
        [InlineData("+1-1/2", 4, 1.5)]
        [InlineData("+1/2", 5, 0.5)]
        [InlineData("+1-1/2", 5, 1.5)]
        public void Row6_TryLength_AcceptsFractionsInAllLunitsAndLeadingPlus(string text, int lunits, double expected)
        {
            Assert.True(CadUnits.TryLength(text, lunits, out double actual));
            Assert.Equal(expected, actual, 9);
        }

        [Theory]
        // AutoCAD 2021 (in50b-probe.utf8.txt:646-739)
        [InlineData("1'2\"", 1)]
        [InlineData("1'2\"", 2)]
        [InlineData("1'2\"", 5)]
        [InlineData("2\"", 2)]
        [InlineData("2\"", 5)]
        [InlineData("+-1'2\"", 4)]
        [InlineData("1 -1/2", 4)]
        [InlineData("1- 1/2", 2)]
        public void Row6_TryLength_RejectsFeetInchesOutsideModes3And4AndMalformedSigns(string text, int lunits)
        {
            Assert.False(CadUnits.TryLength(text, lunits, out _));
        }

        [Fact]
        public void Row6_CommandLineId_AcceptsFractionsInDecimalAndLeadingPlusInFeetInchAndDms()
        {
            // AutoCAD 2021 (08:271-320, in50b-probe.utf8.txt:676-695)
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            document.Database.Lunits = 2;
            Run(session, "ID", "1/2,3/4");
            Assert.True(session.LastPoint.IsEqualTo(new GeoPoint2(0.5, 0.75), Tol));

            Run(session, "ID", "1-1/2,-3/4");
            Assert.True(session.LastPoint.IsEqualTo(new GeoPoint2(1.5, -0.75), Tol));

            document.Database.Lunits = 1;
            Run(session, "ID", "1/2,1-1/2");
            Assert.True(session.LastPoint.IsEqualTo(new GeoPoint2(0.5, 1.5), Tol));

            document.Database.Lunits = 4;
            Run(session, "ID", "+1'2\",+1/2\"");
            Assert.True(session.LastPoint.IsEqualTo(new GeoPoint2(14.0, 0.5), Tol));

            document.Database.Lunits = 2;
            Run(session, "ID", "0,0");
            Run(session, "ID", "@10<+45d30'");
            double rad = 45.5 * Math.PI / 180.0;
            Assert.True(session.LastPoint.IsEqualTo(new GeoPoint2(10.0 * Math.Cos(rad), 10.0 * Math.Sin(rad)), Tol));
        }

        #endregion

        #region Row 9 — (angtof) and CadUnits.TryAngle surveyor cases

        [Theory]
        // AutoCAD 2021 (05-lisp-units.utf8.txt:842, 850; in50b-probe.utf8.txt:764-798; in50b-probe2.utf8.txt:35-52)
        [InlineData("N-45dE", 0, 135.0)]
        [InlineData("N-45dE", 1, 135.0)]
        [InlineData("N-45dE", 2, 135.0)]
        [InlineData("N-45dE", 3, 135.0)]
        [InlineData("N-45dE", 4, 135.0)]
        [InlineData("N-90dE", 4, 180.0)]
        [InlineData("N-91dE", 4, 181.0)]
        [InlineData("N+45dE", 4, 45.0)]
        [InlineData("S-45dW", 4, 315.0)]
        [InlineData("S-45dE", 4, 225.0)]
        [InlineData("N-45dW", 4, 45.0)]
        [InlineData("N45E", 0, 45.0)]
        [InlineData("N45E", 1, 45.0)]
        [InlineData("N45E", 2, 49.5)]
        [InlineData("N45E", 4, 45.0)]
        [InlineData("N50E", 2, 45.0)]
        [InlineData("N-50E", 2, 135.0)]
        [InlineData("N1E", 3, 90.0 - 180.0 / Math.PI)]
        [InlineData("N1.5E", 3, 90.0 - 1.5 * 180.0 / Math.PI)]
        [InlineData("N-1E", 3, 90.0 + 180.0 / Math.PI)]
        [InlineData("N45d30'E", 4, 44.5)]
        public void Row9_AngtofAndTryAngle_SurveyorNegativeAndBareUnitModes_MatchAutoCad2021(
            string text,
            int mode,
            double expectedDegrees
        )
        {
            double expectedRad = CadUnits.NormalizeAngle(expectedDegrees * Math.PI / 180.0);

            double? lisp = LispUnits.Angtof(text, mode);
            Assert.NotNull(lisp);
            Assert.Equal(expectedRad, lisp.Value, 6);

            Assert.True(CadUnits.TryAngle(text, mode, out double core));
            Assert.Equal(expectedRad, CadUnits.NormalizeAngle(core), 6);
        }

        [Theory]
        // AutoCAD 2021 (05:842, 852; in50b-probe.utf8.txt:769-795; in50b-probe2.utf8.txt:36-47)
        [InlineData("N45E", 3)]
        [InlineData("N1.6E", 3)]
        [InlineData("N100E", 2)]
        [InlineData("N91dE", 4)]
        [InlineData("N+91dE", 4)]
        [InlineData("N50gE", 0)]
        [InlineData("N1rE", 0)]
        [InlineData("N-45d30'E", 4)]
        [InlineData("N+45d30'15\"E", 4)]
        public void Row9_AngtofAndTryAngle_SurveyorInvalidCases_ReturnNullAndFalse(string text, int mode)
        {
            Assert.Null(LispUnits.Angtof(text, mode));
            Assert.False(CadUnits.TryAngle(text, mode, out _));
        }

        #endregion

        #region Row 14 — CadUnits.Angle normalization and rounding

        [Theory]
        // AutoCAD 2021 (05-lisp-units.utf8.txt:512-601, in50b-probe.utf8.txt:870-884)
        [InlineData(-45.0, 0, 4, "315.0000")]
        [InlineData(-45.0, 1, 4, "315d0'0\"")]
        [InlineData(-45.0, 2, 4, "350.0000g")]
        [InlineData(-45.0, 3, 4, "5.4978r")]
        [InlineData(-45.0, 4, 4, "S 45d0'0\" E")]
        [InlineData(405.0, 0, 4, "45.0000")]
        [InlineData(405.0, 1, 4, "45d0'0\"")]
        [InlineData(405.0, 2, 4, "50.0000g")]
        [InlineData(405.0, 3, 4, "0.7854r")]
        [InlineData(359.99999, 0, 4, "0.0000")]
        [InlineData(359.99999, 1, 4, "0d0'0\"")]
        [InlineData(359.99999, 1, 2, "0d0'")]
        [InlineData(359.99999, 1, 0, "0d")]
        [InlineData(0.0, 4, 0, "N 90d E")]
        [InlineData(90.0, 4, 0, "N 0d W")]
        [InlineData(180.0, 4, 0, "S 90d W")]
        [InlineData(270.0, 4, 0, "S 0d E")]
        public void Row14_CadUnitsAngle_NormalizesAndRoundsAsAutoCad2021(
            double degrees,
            int aunits,
            int auprec,
            string expected
        )
        {
            Assert.Equal(expected, CadUnits.Angle(degrees * Math.PI / 180.0, aunits, auprec));
        }

        [Theory]
        // AutoCAD 2021 (in50b-r2-probe.utf8.txt:57-339): LENGTHEN DE A keeps the sign and full magnitude across AUNITS.
        [InlineData(0, 0, 0, false, "-30", "Enter delta angle <-30>:")]
        [InlineData(0, 4, 0, false, "-30", "Enter delta angle <-30.0000>:")]
        [InlineData(0, 4, 8, false, "-30", "Enter delta angle <-30.0000>:")]
        [InlineData(1, 4, 0, false, "-30d30'", "Enter delta angle <-30d30'0\">:")]
        [InlineData(2, 2, 0, false, "-50g", "Enter delta angle <-50.00g>:")]
        [InlineData(3, 4, 0, false, "-1r", "Enter delta angle <-1.0000r>:")]
        [InlineData(4, 4, 0, false, "-30", "Enter delta angle <-30d0'0\">:")]
        [InlineData(0, 2, 0, false, "-390", "Enter delta angle <-390.00>:")]
        [InlineData(0, 2, 0, false, "-0.0001", "Enter delta angle <0.00>:")]
        [InlineData(0, 0, 0, true, "-30", "Enter delta angle <30>:")]
        public void Row14_LengthenDeltaAngle_PreservesSignAcrossAunitsAndDoesNotWrap(
            int aunits,
            int auprec,
            int dimzin,
            bool angdir,
            string typedDelta,
            string expectedPrompt
        )
        {
            CadDocument document = Blank();
            document.Database.Aunits = aunits;
            document.Database.Auprec = auprec;
            document.Database.Dimzin = dimzin;
            document.Database.Angdir = angdir;
            CadCommandSession session = Session(document);

            Run(session, "LENGTHEN", "DE", "A", typedDelta, Esc);
            Run(session, "LENGTHEN", "DE", "A");

            Assert.Equal(expectedPrompt, session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void Row14_RecentInputAtTurningPrompt_KeepsSignedDeltaAndLengthenShortensArc()
        {
            // AutoCAD 2021: LENGTHEN DE A -30 keeps "-30" in default and Recent Input; feeding Recent Input shortens by 30 deg.
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 10, 0, Math.PI / 2);
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(arc);
            CadDocument document = CadDocument.From(db, "arc.dxf");
            CadCommandSession session = Session(document);

            Run(session, "LENGTHEN", "DE", "A", "-30", Esc);
            Run(session, "LENGTHEN", "DE", "A");

            Assert.Equal("Enter delta angle <-30>:", session.PromptText);
            Assert.Equal("-30", session.RecentInput[0]);
            Assert.True(session.FeedRecentInput(0));
            Assert.Equal("Select an object to change or [Undo]:", session.PromptText);

            Run(session, P(1, 10), Enter);

            DxfArc shortened = Entity<DxfArc>(document, arc.Handle);
            Assert.Equal(0.0, shortened.StartAngle, 6);
            Assert.Equal(Math.PI / 3.0, shortened.EndAngle, 6);
        }

        [Fact]
        public void Row14_RecentInputAtPolarArrayFillAngle_KeepsNegativeAndFullTurn()
        {
            // Turning prompts like polar ARRAY fill angle must keep "-90" and "360" instead of wrapping to "270" and "0".
            var line = new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(20, 0, 0));
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(line);
            CadDocument document = CadDocument.From(db, "array.dxf");
            CadCommandSession session = Session(document);

            Run(session, "-ARRAY", new[] { line.Handle }, Enter, "P", "0,0", "4", "-90", "Y");
            Run(session, "-ARRAY", new[] { line.Handle }, Enter, "P", "0,0", "4", "360", "Y");
            Run(session, "-ARRAY", new[] { line.Handle }, Enter, "P", "0,0", "4");

            Assert.Equal("360", session.RecentInput[0]);
            Assert.Equal("-90", session.RecentInput[1]);
            Run(session, Esc);
        }

        #endregion
    }
}
