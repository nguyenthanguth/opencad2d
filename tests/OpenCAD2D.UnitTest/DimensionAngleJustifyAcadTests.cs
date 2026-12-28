using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words of an angle under DIMJUST 1 to 4, as AutoCAD 2021 puts them (accoreconsole, 2026-12-28): arrowheads and words
    /// 2.5, DIMGAP 0.625, DIMEXE 1.25, words in Arial, DIMTIH and DIMTOH off but where said.
    /// </summary>
    public sealed class DimensionAngleJustifyAcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Start(int just, int tad, bool level = false)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            CadDocument document = CadDocument.From(database, "justify.dxf");
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Probe", FileName = "arial.ttf" });
            string start = CadDimStyleEditor.Current(database);
            var values = CadDimStyleEditor.Read(database.DimStyleTable[start]).ToDictionary(v => v.Key, v => v.Value);
            values["Dimtxsty"] = "Probe";
            values["Dimasz"] = 2.5;
            values["Dimtxt"] = 2.5;
            values["Dimgap"] = 0.625;
            values["Dimexo"] = 0.625;
            values["Dimexe"] = 1.25;
            values["Dimscale"] = 1.0;
            values["Dimadec"] = 0;
            values["Dimazin"] = 0;
            values["Dimtofl"] = true;
            values["Dimtmove"] = 0;
            values["Dimjust"] = Convert.ChangeType(just, values["Dimjust"].GetType(), CultureInfo.InvariantCulture);
            values["Dimtad"] = Convert.ChangeType(tad, values["Dimtad"].GetType(), CultureInfo.InvariantCulture);
            values["Dimtih"] = level;
            values["Dimtoh"] = level;
            CadDimStyleEditor.Add(document, "Probe", start, values);
            CadDimStyleEditor.SetCurrent(document, "Probe");
            return Session(document);
        }

        private static GeoPoint2 Polar(double degrees, double distance) =>
            P(distance * Math.Cos(degrees * Math.PI / 180.0), distance * Math.Sin(degrees * Math.PI / 180.0));

        // An angle of three points about (0, 0), its rays 60 long, the arc through a point a distance out.
        private static DxfPoint3AngularDimension Angle(
            CadCommandSession session,
            double first,
            double sweep,
            double out_
        )
        {
            Run(
                session,
                "DIMANGULAR",
                Enter,
                P(0, 0),
                Polar(first, 60),
                Polar(first + sweep, 60),
                Polar(first + sweep * 0.37, out_)
            );
            return session.Document.ModelSpace.Block.OfType<DxfPoint3AngularDimension>().Single();
        }

        private static DxfMText Words(DxfDimension dimension) => dimension.DimBlock.OfType<DxfMText>().Single();

        private static void Near(double x, double y, GeoPoint3 at, double within = 0.002)
        {
            Assert.InRange(at.X, x - within, x + within);
            Assert.InRange(at.Y, y - within, y + within);
        }

        [Theory]
        // just, tad, first ray, sweep, arc out, words, turned (degrees), arc point.
        [InlineData(3, 1, 0, 90, 30, 25.673, 1.901, 0, 15.0, 25.981)]
        [InlineData(3, 1, 100, 150, 30, -6.182, 24.112, 280, -28.191, -10.261)]
        [InlineData(4, 2, 100, 150, 80, -27.347, -80.694, 70, -69.282, 40.0)]
        public void WordsOverAnExtensionLine(
            int just,
            int tad,
            double first,
            double sweep,
            double out_,
            double x,
            double y,
            double turned,
            double arcX,
            double arcY
        )
        {
            DxfPoint3AngularDimension made = Angle(Start(just, tad), first, sweep, out_);

            Near(x, y, Words(made).Location);
            Assert.Equal(turned, Words(made).Rotation * 180.0 / Math.PI, 2);
            Near(arcX, arcY, made.ArcPoint);
        }

        [Fact]
        public void WordsOverAnExtensionLine_RunItOnToTheirFarEnd()
        {
            DxfPoint3AngularDimension made = Angle(Start(3, 1), 0, 90, 30);

            DxfLine first = made.DimBlock.OfType<DxfLine>().Single(l => Math.Abs(l.StartPoint.Y) < 1e-6);
            Near(23.221, 0, first.EndPoint);
        }

        [Theory]
        // DIMSD1 alone takes neither an arrowhead nor its half of the arc from under words over an extension line.
        [InlineData("DIMSD1")]
        [InlineData("DIMSD2")]
        public void WordsOverAnExtensionLine_LeaveTheArcWholeUnderOneHalfSuppressed(string half)
        {
            CadCommandSession session = Start(3, 1);
            Run(session, half, "1");
            DxfPoint3AngularDimension made = Angle(session, 20, 90, 30);

            Assert.Equal(2, made.DimBlock.OfType<DxfSolid>().Count());
            DxfArc arc = Assert.Single(made.DimBlock.OfType<DxfArc>());
            Assert.Equal(24.8, arc.StartAngle * 180.0 / Math.PI, 1);
            Assert.Equal(105.2, arc.EndAngle * 180.0 / Math.PI, 1);
        }

        [Theory]
        // Lines from 20 to 60 out on the X and Y axes, the arc 40 out: the words run the way the first line of the dimension
        // (13 to 14, the second picked) was drawn for DIMJUST 3, the other way for 4.
        [InlineData(3, false, 44.327, 1.901)]
        [InlineData(3, true, 35.673, 1.901)]
        [InlineData(4, false, -1.901, 35.673)]
        [InlineData(4, true, -1.901, 44.327)]
        public void WordsOverALineOfAnAngleOfTwoLines(int just, bool reversed, double x, double y)
        {
            CadCommandSession session = Start(just, 1);
            CadDocument document = session.Document;
            Run(session, "LINE", P(20, 0), P(60, 0), Enter);
            string one = document.ModelSpace.Block.OfType<DxfLine>().Last().Handle;
            Run(session, "LINE", P(0, reversed ? 60 : 20), P(0, reversed ? 20 : 60), Enter);
            string two = document.ModelSpace.Block.OfType<DxfLine>().Last().Handle;

            Run(session, "DIMANGULAR", new[] { one }, new[] { two }, Polar(33.3, 40));

            Near(x, y, Words(document.ModelSpace.Block.OfType<DxfLineAngularDimension2>().Single()).Location);
        }

        [Theory]
        // Words by a ray (DIMJUST 1): on the arc, level and off it, and off it for DIMTAD 2 over a wide angle.
        [InlineData(0, true, 0, 90, 30, 7.202, 29.123)]
        [InlineData(2, true, 0, 90, 30, 5.281, 25.948)]
        [InlineData(2, false, 100, 150, 30, -15.010, -23.754)]
        [InlineData(0, false, 0, 90, 30, 6.771, 29.226)]
        public void WordsByARay(int tad, bool level, double first, double sweep, double out_, double x, double y)
        {
            DxfPoint3AngularDimension made = Angle(Start(1, tad, level), first, sweep, out_);

            Near(x, y, Words(made).Location, 0.01);
        }
    }
}
