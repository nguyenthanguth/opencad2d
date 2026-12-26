using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// DIMSD1 or DIMSD2 on an angle past half a turn whose words stand off the arc: AutoCAD 2021 in accoreconsole leaves
    /// the arc whole, or only a piece an arrowhead long at one end, by where the middle of the angle points.
    /// </summary>
    public class DimensionReflexSuppressedArcAcadTests
    {
        // The angle starts at `start` degrees and sweeps `sweep`, its arc `away` from the vertex; the arc drawn, in degrees.
        [Theory]
        [InlineData("DIMSD1", 100.0, 200.0, 25.0, 288.54, 294.27)]
        [InlineData("DIMSD2", 100.0, 200.0, 25.0, 105.73, 294.27)]
        [InlineData("DIMSD1", 300.0, 250.0, 60.0, 302.39, 187.61)]
        [InlineData("DIMSD2", 300.0, 250.0, 60.0, 302.39, 304.77)]
        public void TheArcIsWholeOrAnArrowheadLong(
            string variable,
            double start,
            double sweep,
            double away,
            double from,
            double to
        )
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "reflex.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);

            foreach (
                (string name, string value) in new[]
                {
                    ("DIMTXT", "2.5"),
                    ("DIMASZ", "2.5"),
                    ("DIMGAP", "0.625"),
                    ("DIMTAD", "1"),
                    ("DIMTIH", "0"),
                    ("DIMTOH", "0"),
                    ("DIMTOFL", "1"),
                    (variable, "1"),
                }
            )
            {
                Run(session, name, value);
            }

            string Point(double degrees, double radius) =>
                string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:0.000000},{1:0.000000}",
                    radius * Math.Cos(degrees * Math.PI / 180.0),
                    radius * Math.Sin(degrees * Math.PI / 180.0)
                );

            Run(
                session,
                "DIMANGULAR",
                Enter,
                "0,0",
                Point(start, 20),
                Point(start + sweep, 20),
                Point(start + sweep / 2, away)
            );
            DxfArc arc = document
                .ModelSpace.Block.OfType<DxfDimension>()
                .Single()
                .DimBlock.OfType<DxfArc>()
                .Single(a => !a.IsErased);

            Assert.Equal(from, arc.StartAngle * 180.0 / Math.PI, 1);
            Assert.Equal(to, arc.EndAngle * 180.0 / Math.PI, 1);
        }

        // An angle of 270 degrees whose middle lies level, its arc 40 from the vertex at (3200, 400): pointing right it counts
        // as not above the vertex, pointing left as above, whatever a last digit of the sum makes of its sine.
        [Theory]
        [InlineData("DIMSD1", 0.0, 127.85, 131.42)]
        [InlineData("DIMSD2", 0.0, 228.58, 131.42)]
        [InlineData("DIMSD1", 180.0, 48.58, 311.42)]
        [InlineData("DIMSD2", 180.0, 48.58, 52.15)]
        public void ALevelMiddleIsAboveOnTheLeftOnly(string variable, double middle, double from, double to)
        {
            for (int i = 0; i < 20; i++)
            {
                DxfArc arc = ArcOf(variable, 3200.0 + 100.3 * i, 400.0 + 7.7 * i, middle - 135.0, 270.0, 40.0);

                Assert.Equal(from, arc.StartAngle * 180.0 / Math.PI, 1);
                Assert.Equal(to, arc.EndAngle * 180.0 / Math.PI, 1);
            }
        }

        // Exactly half a turn is not past it: DIMSD1 takes a half of the arc wherever the vertex stands, though the angles
        // of two opposite rays differ by more than pi in the last digit at some places.
        [Fact]
        public void HalfATurnIsNotPastIt()
        {
            for (int i = 0; i < 40; i++)
            {
                DxfArc arc = ArcOf("DIMSD1", 100.0 * i + 0.3, 7.7 * i, 30.0, 180.0, 40.0);
                double drawn = (arc.EndAngle - arc.StartAngle + 2.0 * Math.PI) % (2.0 * Math.PI) * 180.0 / Math.PI;

                Assert.InRange(drawn, 45.0, 135.0);
            }
        }

        // The arc drawn for an angle about (x, y) under one of DIMSD1 and DIMSD2, its words off the arc.
        private static DxfArc ArcOf(string variable, double x, double y, double start, double sweep, double away)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "reflex.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);

            foreach (
                (string name, string value) in new[]
                {
                    ("DIMTXT", "2.5"),
                    ("DIMASZ", "2.5"),
                    ("DIMGAP", "0.625"),
                    ("DIMTAD", "1"),
                    ("DIMTIH", "0"),
                    ("DIMTOH", "0"),
                    ("DIMTOFL", "1"),
                    (variable, "1"),
                }
            )
            {
                Run(session, name, value);
            }

            string Point(double degrees, double radius) =>
                string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:0.000000},{1:0.000000}",
                    x + radius * Math.Cos(degrees * Math.PI / 180.0),
                    y + radius * Math.Sin(degrees * Math.PI / 180.0)
                );

            Run(
                session,
                "DIMANGULAR",
                Enter,
                string.Format(CultureInfo.InvariantCulture, "{0},{1}", x, y),
                Point(start, 20),
                Point(start + sweep, 20),
                Point(start + sweep / 2, away)
            );
            return document
                .ModelSpace.Block.OfType<DxfDimension>()
                .Single()
                .DimBlock.OfType<DxfArc>()
                .Single(a => !a.IsErased);
        }
    }
}
