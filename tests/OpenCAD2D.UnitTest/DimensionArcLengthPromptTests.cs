using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The words DIMARC asks its location in, and its placement at the arc's centre, as AutoCAD 2021 does.</summary>
    public class DimensionArcLengthPromptTests
    {
        [Fact]
        public void TheLocationPromptOfAnArcLengthDimension_SaysOrOnce_AsAutoCadDoes()
        {
            // AutoCAD 2021: "Specify arc length dimension location, or [Mtext/Text/Angle/Partial/Leader]:" for an arc of 90
            // degrees or more; below that the Leader option is left out.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "ARC", "C", P(0, 0), P(100, 0), "A", "180");

            Run(session, "DIMARC", P(0, 100));

            Assert.Equal(
                "Specify arc length dimension location, or [Mtext/Text/Angle/Partial/Leader]:",
                session.Prompt.Text
            );
            session.Escape();
        }

        [Theory]
        [InlineData(0.0, 0.0, 0.0, 90.0, "47.1239", 47.12388980384689)]
        [InlineData(0.0, 0.0, 45.0, 135.0, "47.1239", 47.12388980384689)]
        [InlineData(0.0, 0.0, 0.0, 179.0, "31.5905", 31.59045946109736)]
        [InlineData(0.0, 0.0, 0.0, 180.0, "31.4159", 31.41592653589793)]
        [InlineData(0.0, 0.0, 0.0, 181.0, "31.5905", 31.59045946109736)]
        [InlineData(0.0, 0.0, 0.0, 270.0, "47.1239", 47.12388980384689)]
        [InlineData(0.0, 0.0, 45.0, 315.0, "47.1239", 47.12388980384689)]
        // AutoCAD 2021 prints 47.1239 here too but stores group 42 = 15.708 (its stored value follows the angle of the
        // absolute point from the WCS origin); ours follows the command line in both.
        [InlineData(50.0, 50.0, 0.0, 90.0, "47.1239", 47.12388980384689)]
        [InlineData(50.0, 50.0, 45.0, 135.0, "47.1239", 47.12388980384689)]
        public void DimArc_PlacedOnArcCentre_MeasuresComplementBelowHalfTurnAndKeepsHalfTurnOrMore(
            double cx,
            double cy,
            double startDeg,
            double endDeg,
            string expectedText,
            double expectedLength
        )
        {
            // Measured in AutoCAD 2021 (accoreconsole): DIMARC with location on the arc's centre (0,0 or _CEN)
            // accepts the pick, measures the complement (270 deg = 47.1239 at r=10) for both 0-90 and 45-135 arcs
            // (and 181 deg = 31.5905 for 0-179), and keeps 180+ degree arcs (0-180, 0-181, 0-270, 45-315).
            CadDocument document = Blank();
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            double r = 10.0;
            double s = startDeg * Math.PI / 180.0;
            double e = endDeg * Math.PI / 180.0;
            var arc = new DxfArc(new GeoPoint3(cx, cy, 0.0), r, s, e);
            document.ModelSpace.Block.AppendEntity(arc);

            Run(session, "DIMARC", new[] { arc.Handle });
            session.Cursor = P(cx, cy);
            Run(session, "T");
            Assert.Equal("Enter dimension text <" + expectedText + ">:", session.PromptText);
            Run(session, Enter, P(cx, cy));

            Assert.False(session.IsRunning);
            Assert.Equal("Dimension text = " + expectedText, session.History.Last());
            DxfArcDimension made = Assert.Single(All<DxfArcDimension>(document.ModelSpace));
            Assert.Equal(expectedLength, made.Measurement, 4);
            Assert.Equal("\\A1;" + expectedText, made.DimBlock.OfType<DxfMText>().Single().Contents);
            AssertReopens(document);
        }

        [Fact]
        public void DimArc_PartialPlacedOnArcCentre_MeasuresComplement()
        {
            // Measured in AutoCAD 2021 (accoreconsole): Partial 0-45 on a 0-90 r=10 arc placed at (0,0) writes
            // Dimension text = 54.9779 (315 deg complement).
            CadDocument document = Blank();
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            var arc = new DxfArc(new GeoPoint3(0.0, 0.0, 0.0), 10.0, 0.0, Math.PI / 2.0);
            document.ModelSpace.Block.AppendEntity(arc);

            double d = 10.0 / Math.Sqrt(2.0);
            Run(session, "DIMARC", new[] { arc.Handle }, "P", P(10.0, 0.0), P(d, d), P(0.0, 0.0));

            Assert.False(session.IsRunning);
            Assert.Equal("Dimension text = 54.9779", session.History.Last());
            DxfArcDimension made = Assert.Single(All<DxfArcDimension>(document.ModelSpace));
            Assert.Equal(54.97787143782138, made.Measurement, 4);
            Assert.Equal("\\A1;54.9779", made.DimBlock.OfType<DxfMText>().Single().Contents);
        }
    }
}
