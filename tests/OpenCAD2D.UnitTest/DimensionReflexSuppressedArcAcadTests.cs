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
    }
}
