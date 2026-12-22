using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Dimension commands' Text/Mtext prompt default (<c>Enter dimension text &lt;measured&gt;:</c>), measured in
    /// AutoCAD 2021's accoreconsole across DIMLINEAR, DIMALIGNED, DIMRADIUS, DIMDIAMETER, DIMANGULAR, DIMARC,
    /// DIMORDINATE, DIMJOGGED and DIM, with default and non-default DIMLUNIT/DIMDEC/DIMZIN/DIMPOST/DIMLFAC/DIMDSEP/
    /// DIMRND/DIMALT/DIMAUNIT/DIMADEC/DIMAZIN and LUNITS/LUPREC/AUNITS/AUPREC.
    /// </summary>
    public class DimensionTextDefaultTests
    {
        private static CadCommandSession Drawing(Action<DxfDatabase> configure = null)
        {
            CadDocument document = Blank();
            StandardCurrent(document.Database);
            configure?.Invoke(document.Database);
            return Session(document);
        }

        private static string AddLine(CadCommandSession session, double x1, double y1, double x2, double y2)
        {
            Run(session, "LINE", P(x1, y1), P(x2, y2), Enter);
            return All<DxfLine>(session.Document.ModelSpace).Last().Handle;
        }

        private static string AddCircle(CadCommandSession session, double cx, double cy, double radius)
        {
            Run(session, "CIRCLE", P(cx, cy), radius.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return All<DxfCircle>(session.Document.ModelSpace).Last().Handle;
        }

        private static string AddArc(
            CadCommandSession session,
            double cx,
            double cy,
            double radius,
            double startDeg,
            double endDeg
        )
        {
            double s = startDeg * Math.PI / 180.0;
            double e = endDeg * Math.PI / 180.0;
            Run(
                session,
                "ARC",
                "C",
                P(cx, cy),
                P(cx + radius * Math.Cos(s), cy + radius * Math.Sin(s)),
                P(cx + radius * Math.Cos(e), cy + radius * Math.Sin(e))
            );
            return All<DxfArc>(session.Document.ModelSpace).Last().Handle;
        }

        [Fact]
        public void DimLinear_TextAndMtext_OfferMeasuredValueForHorizontalVerticalRotatedVerticalPairAndCircle()
        {
            CadCommandSession session = Drawing();
            string circle = AddCircle(session, 200, 0, 50);

            // Default horizontal pair (0,0)-(100,0): both Text and Mtext show <100.0000>.
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), "T");
            Assert.Equal("Enter dimension text <100.0000>:", session.PromptText);
            Run(session, "CUSTOM", "T");
            // Re-entering Text still offers the measurement, and pressing Enter restores associative measurement.
            Assert.Equal("Enter dimension text <100.0000>:", session.PromptText);
            Run(session, Enter, P(50, 20));
            DxfRotatedDimension first = Assert.Single(All<DxfRotatedDimension>(session.Document.ModelSpace));
            Assert.Equal(string.Empty, first.DimensionText);

            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), "M");
            Assert.Equal("Enter dimension text <100.0000>:", session.PromptText);
            session.Escape();

            // Slanted pair (0,0)-(100,60): unfixed -> horizontal 100, Horizontal -> 100, Vertical -> 60, Rotated 30 -> 116.6025.
            Run(session, "DIMLINEAR", P(0, 0), P(100, 60), "T");
            Assert.Equal("Enter dimension text <100.0000>:", session.PromptText);
            Run(session, Enter, "H", "T");
            Assert.Equal("Enter dimension text <100.0000>:", session.PromptText);
            session.Escape();

            Run(session, "DIMLINEAR", P(0, 0), P(100, 60), "V", "T");
            Assert.Equal("Enter dimension text <60.0000>:", session.PromptText);
            session.Escape();

            Run(session, "DIMLINEAR", P(0, 0), P(100, 60), "R", "30", "T");
            Assert.Equal("Enter dimension text <116.6025>:", session.PromptText);
            session.Escape();

            // Purely vertical pair (0,0)-(0,100) falls back to vertical projection 100.0000.
            Run(session, "DIMLINEAR", P(0, 0), P(0, 100), "T");
            Assert.Equal("Enter dimension text <100.0000>:", session.PromptText);
            session.Escape();

            // Select circle object: offers diameter 100.0000.
            Run(session, "DIMLINEAR", Enter, new[] { circle }, "T");
            Assert.Equal("Enter dimension text <100.0000>:", session.PromptText);
            session.Escape();
        }

        [Theory]
        [InlineData(0.0, 0.0, 10.0, 0.0, "R", "90", 5.0, 5.0, "10.0000", 180.0, 10.0)]
        [InlineData(0.0, 0.0, 10.0, 0.0, "R", "270", 5.0, 5.0, "10.0000", 0.0, 10.0)]
        [InlineData(0.0, 0.0, 0.0, 10.0, "R", "0", 5.0, 5.0, "10.0000", 90.0, 10.0)]
        [InlineData(0.0, 0.0, -10.0, 10.0, "R", "45", 5.0, 5.0, "14.1421", 135.0, 14.142135623730951)]
        [InlineData(0.0, 0.0, 10.0, 0.0, "V", null, 15.0, 5.0, "0.0000", 90.0, 0.0)]
        [InlineData(0.0, 0.0, 0.0, 10.0, "H", null, 5.0, 15.0, "0.0000", 0.0, 0.0)]
        public void DimLinear_ZeroProjectionRotatedAndExplicitAxis_OfferAutoCadMeasuredTextDefaults(
            double x1,
            double y1,
            double x2,
            double y2,
            string option,
            string angleArg,
            double locX,
            double locY,
            string expectedText,
            double expectedDegrees,
            double expectedMeasurement
        )
        {
            // AutoCAD 2021 (accoreconsole): LinearPromptMeasurement shares LinearDimensionAngle with LinearMade,
            // so Text before placement offers the same flipped Rotated span (10.0000 / 14.1421) or explicit H/V zero (0.0000).
            CadCommandSession session = Drawing();

            if (angleArg != null)
            {
                Run(session, "DIMLINEAR", P(x1, y1), P(x2, y2), option, angleArg, "T");
            }
            else
            {
                Run(session, "DIMLINEAR", P(x1, y1), P(x2, y2), option, "T");
            }

            Assert.Equal("Enter dimension text <" + expectedText + ">:", session.PromptText);
            Run(session, Enter, P(locX, locY));

            Assert.DoesNotContain(session.History, line => line.Contains("measures nothing"));
            Assert.Equal("Dimension text = " + expectedText, session.History.Last());
            DxfRotatedDimension made = Assert.Single(All<DxfRotatedDimension>(session.Document.ModelSpace));
            Assert.Equal(expectedDegrees, made.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(expectedMeasurement, made.Measurement, 6);
            Assert.Equal(string.Empty, made.DimensionText);
            Assert.Equal("\\A1;" + expectedText, made.DimBlock.OfType<DxfMText>().Single().Contents);
        }

        [Fact]
        public void DimAligned_DimRadius_DimDiameter_DimJogged_DimArc_AndDimOrdinate_OfferMeasuredValues()
        {
            CadCommandSession session = Drawing();
            string circle = AddCircle(session, 200, 0, 50);
            string arc = AddArc(session, 300, 0, 50, 0, 90);

            Run(session, "DIMALIGNED", P(0, 0), P(100, 100), "T");
            Assert.Equal("Enter dimension text <141.4214>:", session.PromptText);
            session.Escape();

            // DIMRADIUS and DIMDIAMETER offer the plain numeric measurement (no R or %%c prefix).
            Run(session, "DIMRADIUS", new[] { circle }, "T");
            Assert.Equal("Enter dimension text <50.0000>:", session.PromptText);
            session.Escape();

            Run(session, "DIMDIAMETER", new[] { circle }, "T");
            Assert.Equal("Enter dimension text <100.0000>:", session.PromptText);
            session.Escape();

            // DIMJOGGED offers the plain radius (no R prefix).
            Run(session, "DIMJOGGED", new[] { circle }, P(210, 10), "T");
            Assert.Equal("Enter dimension text <50.0000>:", session.PromptText);
            session.Escape();

            // DIMARC offers full arc length, complement when cursor is outside sweep, and partial arc length after Partial.
            Run(session, "DIMARC", new[] { arc }, "T");
            Assert.Equal("Enter dimension text <78.5398>:", session.PromptText);
            session.Cursor = P(250, -50);
            Run(session, Enter, "T");
            Assert.Equal("Enter dimension text <235.6194>:", session.PromptText);
            session.Cursor = null;
            Run(session, Enter, "P", P(350, 0), P(300 + 50 * Math.Cos(Math.PI / 4), 50 * Math.Sin(Math.PI / 4)), "T");
            Assert.Equal("Enter dimension text <39.2699>:", session.PromptText);
            session.Escape();

            // DIMORDINATE offers |X| after Xdatum and |Y| after Ydatum (including negative coordinates).
            Run(session, "DIMORDINATE", P(100, 50), "X", "T");
            Assert.Equal("Enter dimension text <100.0000>:", session.PromptText);
            session.Escape();

            Run(session, "DIMORDINATE", P(100, 50), "Y", "T");
            Assert.Equal("Enter dimension text <50.0000>:", session.PromptText);
            session.Escape();

            Run(session, "DIMORDINATE", P(-100, -50), "X", "T");
            Assert.Equal("Enter dimension text <100.0000>:", session.PromptText);
            session.Escape();

            Run(session, "DIMORDINATE", P(-100, -50), "Y", "T");
            Assert.Equal("Enter dimension text <50.0000>:", session.PromptText);
            session.Escape();
        }

        [Fact]
        public void Dim_CommandBranches_OfferMeasuredValuesForOriginsCircleArcLineAndOrdinate()
        {
            CadCommandSession session = Drawing();
            AddLine(session, 0, 0, 100, 0);
            AddCircle(session, 200, 0, 50);
            AddArc(session, 300, 0, 50, 0, 90);

            // Pick circle: diameter 100.0000, switch to Radius -> 50.0000.
            Run(session, "DIM", P(250, 0), "T");
            Assert.Equal("Enter dimension text <100.0000>:", session.PromptText);
            Run(session, Enter, "R", "T");
            Assert.Equal("Enter dimension text <50.0000>:", session.PromptText);
            session.Escape();

            // Pick arc: radius 50.0000, switch to Diameter -> 100.0000, switch to Angular -> 90.
            Run(session, "DIM", P(350, 0), "T");
            Assert.Equal("Enter dimension text <50.0000>:", session.PromptText);
            Run(session, Enter, "D", "T");
            Assert.Equal("Enter dimension text <100.0000>:", session.PromptText);
            Run(session, Enter, "A", "T");
            Assert.Equal("Enter dimension text <90>:", session.PromptText);
            session.Escape();

            // Pick line: length 100.0000.
            Run(session, "DIM", P(50, 0), "T");
            Assert.Equal("Enter dimension text <100.0000>:", session.PromptText);
            session.Escape();

            // DIM -> Ordinate -> Ydatum -> 50.0000.
            Run(session, "DIM", "O", P(100, 50), "Y", "T");
            Assert.Equal("Enter dimension text <50.0000>:", session.PromptText);
            session.Escape();

            // Two-origin linear branch measures what LinearMade places at the cursor (vertical 25.0000 at (300, 10),
            // matching AutoCAD 2021), and OpenCAD's horizontal fallback (190.0000) when no cursor is set.
            Run(session, "DIM", P(60, 25), P(250, 0));
            session.Cursor = P(300, 10);
            Run(session, "T");
            Assert.Equal("Enter dimension text <25.0000>:", session.PromptText);
            Run(session, Enter, P(300, 10));
            session.Escape();
            DxfRotatedDimension placed = Assert.Single(All<DxfRotatedDimension>(session.Document.ModelSpace));
            Assert.Equal(25.0, placed.Measurement, 4);

            session.Cursor = null;
            Run(session, "DIM", P(60, 25), P(250, 0), "T");
            Assert.Equal("Enter dimension text <190.0000>:", session.PromptText);
            session.Escape();
        }

        [Fact]
        public void LinearPromptDefault_FollowsDimStyleUnitsAndDimlfac_NotLunitsOrDimpostDimdsepDimrndDimalt()
        {
            // Non-default LUNITS/LUPREC do NOT affect the prompt when DIMLUNIT/DIMDEC stay at 2/4.
            CadCommandSession session = Drawing(db =>
            {
                db.Lunits = 4;
                db.Luprec = 2;
                db.Dimlunit = 2;
                db.Dimdec = 4;
                db.Dimzin = 0;
            });
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), "T");
            Assert.Equal("Enter dimension text <100.0000>:", session.PromptText);
            session.Escape();

            // Non-default DIMDEC=2, DIMZIN=8, DIMLFAC=2.5, DIMPOST="<> mm", DIMDSEP=',', DIMRND=0.5, DIMALT=true:
            // AutoCAD 2021 applies DIMLFAC, DIMLUNIT, DIMDEC and DIMZIN, and ignores DIMPOST, DIMDSEP, DIMRND and DIMALT.
            session.Document.Database.Lunits = 2;
            session.Document.Database.Luprec = 4;
            session.Document.Database.Dimlunit = 2;
            session.Document.Database.Dimdec = 2;
            session.Document.Database.Dimzin = 8;
            session.Document.Database.Dimlfac = 2.5;
            session.Document.Database.Dimpost = "<> mm";
            session.Document.Database.Dimdsep = ',';
            session.Document.Database.Dimrnd = 0.5;
            session.Document.Database.Dimalt = true;

            string circle = AddCircle(session, 200, 0, 50);
            string arc = AddArc(session, 300, 0, 50, 0, 90);

            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), "T");
            Assert.Equal("Enter dimension text <250>:", session.PromptText);
            session.Escape();

            Run(session, "DIMLINEAR", P(0, 0), P(33.33, 0), "T");
            Assert.Equal("Enter dimension text <83.33>:", session.PromptText);
            session.Escape();

            Run(session, "DIMRADIUS", new[] { circle }, "T");
            Assert.Equal("Enter dimension text <125>:", session.PromptText);
            session.Escape();

            Run(session, "DIMDIAMETER", new[] { circle }, "T");
            Assert.Equal("Enter dimension text <250>:", session.PromptText);
            session.Escape();

            Run(session, "DIMARC", new[] { arc }, "T");
            Assert.Equal("Enter dimension text <196.35>:", session.PromptText);
            session.Escape();

            Run(session, "DIMORDINATE", P(100, 50), "X", "T");
            Assert.Equal("Enter dimension text <250>:", session.PromptText);
            session.Escape();

            // Leading zero suppression (DIMZIN=4) and all DIMLUNIT modes (1, 3, 4, 5, 6).
            session.Document.Database.Dimlfac = 1.0;
            session.Document.Database.Dimrnd = 0.0;
            session.Document.Database.Dimpost = string.Empty;
            session.Document.Database.Dimdsep = '.';
            session.Document.Database.Dimalt = false;
            session.Document.Database.Dimzin = 4;
            Run(session, "DIMLINEAR", P(0, 0), P(0.5, 0), "T");
            Assert.Equal("Enter dimension text <.50>:", session.PromptText);
            session.Escape();

            session.Document.Database.Dimzin = 0;
            session.Document.Database.Dimlunit = 1;
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), "T");
            Assert.Equal("Enter dimension text <1.00E+02>:", session.PromptText);
            session.Escape();

            session.Document.Database.Dimlunit = 3;
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), "T");
            Assert.Equal("Enter dimension text <8'-4.00\">:", session.PromptText);
            session.Escape();

            session.Document.Database.Dimlunit = 4;
            session.Document.Database.Dimdec = 4;
            Run(session, "DIMLINEAR", P(0, 0), P(15.5, 0), "T");
            Assert.Equal("Enter dimension text <1'-3 1/2\">:", session.PromptText);
            session.Escape();

            session.Document.Database.Dimlunit = 5;
            session.Document.Database.Dimdec = 2;
            Run(session, "DIMLINEAR", P(0, 0), P(100.5, 0), "T");
            Assert.Equal("Enter dimension text <100 1/2>:", session.PromptText);
            session.Escape();

            session.Document.Database.Dimlunit = 6;
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), "T");
            Assert.Equal("Enter dimension text <100.00>:", session.PromptText);
            session.Escape();
        }

        [Fact]
        public void LinearPromptDefault_NegativeDimlfac_AppliesOnlyInPaperSpace()
        {
            CadCommandSession session = Drawing(db =>
            {
                db.Dimlunit = 2;
                db.Dimdec = 4;
                db.Dimzin = 0;
                db.Dimlfac = -2.5;
            });

            // Model space: negative DIMLFAC acts as 1.0.
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), "T");
            Assert.Equal("Enter dimension text <100.0000>:", session.PromptText);
            session.Escape();

            // Paper space: negative DIMLFAC applies its magnitude (2.5).
            CadSpace paper = session.Document.Spaces.First(s => !s.IsModel);
            session.Document.CurrentSpace = paper;
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), "T");
            Assert.Equal("Enter dimension text <250.0000>:", session.PromptText);
            session.Escape();
        }

        [Fact]
        public void DimAngular_PromptDefault_FollowsDimaunitDimadecAndDimzin_NotAunitsAuprecOrDimazin()
        {
            CadCommandSession session = Drawing(db =>
            {
                db.Aunits = 1;
                db.Auprec = 4;
                db.Dimaunit = 0;
                db.Dimadec = 0;
                db.Dimzin = 0;
                db.Dimazin = 0;
            });

            string line1 = AddLine(session, 0, 0, 100, 0);
            string line2 = AddLine(session, 0, 0, 100, 100);
            string arc = AddArc(session, 300, 0, 50, 0, 90);

            // Follows DIMAUNIT=0 / DIMADEC=0 despite AUNITS=1 / AUPREC=4 (no degree sign).
            Run(session, "DIMANGULAR", Enter, P(0, 0), P(100, 0), P(100, 100), "T");
            Assert.Equal("Enter dimension text <45>:", session.PromptText);
            session.Escape();

            // Two lines at 45 degrees and 90-degree arc.
            Run(session, "DIMANGULAR", new[] { line1 }, new[] { line2 }, "T");
            Assert.Equal("Enter dimension text <45>:", session.PromptText);
            session.Escape();

            Run(session, "DIMANGULAR", new[] { arc }, "T");
            Assert.Equal("Enter dimension text <90>:", session.PromptText);
            session.Escape();

            // DIMAZIN=2 with DIMZIN=0 keeps trailing zeros; DIMZIN=8 with DIMAZIN=0 drops them (matching AutoCAD 2021).
            session.Document.Database.Dimadec = 2;
            session.Document.Database.Dimzin = 0;
            session.Document.Database.Dimazin = 2;
            Run(session, "DIMANGULAR", Enter, P(0, 0), P(100, 0), P(100, 100), "T");
            Assert.Equal("Enter dimension text <45.00>:", session.PromptText);
            session.Escape();

            session.Document.Database.Dimzin = 8;
            session.Document.Database.Dimazin = 0;
            Run(session, "DIMANGULAR", Enter, P(0, 0), P(100, 0), P(100, 100), "T");
            Assert.Equal("Enter dimension text <45>:", session.PromptText);
            session.Escape();

            // DIMAUNIT 1 (DMS), 2 (Grads), 3 (Radians) and DIMADEC = -1 (uses DIMDEC).
            session.Document.Database.Dimzin = 0;
            session.Document.Database.Dimaunit = 1;
            session.Document.Database.Dimadec = 4;
            Run(session, "DIMANGULAR", Enter, P(0, 0), P(100, 0), P(100, 100), "T");
            Assert.Equal("Enter dimension text <45d0'0\">:", session.PromptText);
            session.Escape();

            session.Document.Database.Dimadec = 2;
            double rad = 45.5 * Math.PI / 180.0;
            Run(session, "DIMANGULAR", Enter, P(0, 0), P(100, 0), P(100 * Math.Cos(rad), 100 * Math.Sin(rad)), "T");
            Assert.Equal("Enter dimension text <45d30'>:", session.PromptText);
            session.Escape();

            session.Document.Database.Dimaunit = 2;
            session.Document.Database.Dimadec = 2;
            Run(session, "DIMANGULAR", Enter, P(0, 0), P(100, 0), P(100, 100), "T");
            Assert.Equal("Enter dimension text <50.00g>:", session.PromptText);
            session.Escape();

            session.Document.Database.Dimaunit = 3;
            session.Document.Database.Dimadec = 3;
            Run(session, "DIMANGULAR", Enter, P(0, 0), P(100, 0), P(100, 100), "T");
            Assert.Equal("Enter dimension text <0.785r>:", session.PromptText);
            session.Escape();

            session.Document.Database.Dimaunit = 0;
            session.Document.Database.Dimdec = 3;
            session.Document.Database.Dimadec = -1;
            Run(session, "DIMANGULAR", Enter, P(0, 0), P(100, 0), P(100, 100), "T");
            Assert.Equal("Enter dimension text <45.000>:", session.PromptText);
            session.Escape();
        }

        [Fact]
        public void DimEdit_New_KeepsAngleBracketDefaultBeforeSelection()
        {
            CadCommandSession session = Drawing();
            Run(session, "DIMEDIT", "N");
            Assert.Equal("Enter dimension text <<>>:", session.PromptText);
            session.Escape();
        }
    }
}
