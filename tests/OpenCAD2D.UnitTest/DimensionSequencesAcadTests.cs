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
    /// Radii, angles, arc lengths and jogged radii after DIMTEDIT and grips, and as their commands make them, against what
    /// AutoCAD 2021 drew. Words of arial.ttf 2.5 high, DIMASZ 2.5, DIMGAP 0.625.
    /// </summary>
    public class DimensionSequencesAcadTests
    {
        private static CadCommandSession Probe(int tad = 0, int just = 0, int tmove = 0, bool level = false)
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;
            style.Dimexo = 0.625;
            style.Dimexe = 1.25;
            style.Dimcen = 2.5;
            style.Dimdec = 2;
            style.Dimzin = 8;
            style.Dimtad = (short)tad;
            style.Dimjust = (short)just;
            style.Dimtmove = (short)tmove;
            style.Dimtih = level;
            style.Dimtoh = level;
            style.Dimtofl = true;
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            return Session(document);
        }

        private static GeoPoint2 Polar(GeoPoint2 center, double radius, double degrees) =>
            new GeoPoint2(
                center.X + radius * Math.Cos(degrees * Math.PI / 180.0),
                center.Y + radius * Math.Sin(degrees * Math.PI / 180.0)
            );

        private static T Last<T>(CadCommandSession session)
            where T : DxfEntity => session.Document.ModelSpace.Block.OfType<T>().Last(e => !e.IsErased);

        private static DxfMText Words(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfMText>().First(t => !t.IsErased);

        private static void Near(double x, double y, GeoPoint3 actual)
        {
            Assert.InRange(actual.X, x - 0.003, x + 0.003);
            Assert.InRange(actual.Y, y - 0.003, y + 0.003);
        }

        private static DxfDimension Radius(
            CadCommandSession session,
            string command,
            GeoPoint2 center,
            double radius,
            double degrees,
            GeoPoint2 location
        )
        {
            Run(session, "CIRCLE", center, radius.ToString(CultureInfo.InvariantCulture));
            DxfCircle circle = Last<DxfCircle>(session);
            Run(session, command, Polar(center, radius, degrees), location);
            Run(session, "ERASE", new[] { circle.Handle }, Enter);
            return Last<DxfDimension>(session);
        }

        private static DxfArcDimension ArcLength(
            CadCommandSession session,
            GeoPoint2 center,
            double radius,
            double start,
            double end,
            GeoPoint2 location
        )
        {
            Run(session, "ARC", "C", center, Polar(center, radius, start), Polar(center, radius, end));
            DxfArc arc = Last<DxfArc>(session);
            double sweep = (end - start + 360.0) % 360.0;
            Run(session, "DIMARC", Polar(center, radius, start + sweep / 2.0), location);
            Run(session, "ERASE", new[] { arc.Handle }, Enter);
            return Last<DxfArcDimension>(session);
        }

        private static DxfDimension Jogged(CadCommandSession session, double radius, double along)
        {
            var center = P(0, 0);
            Run(session, "CIRCLE", center, radius.ToString(CultureInfo.InvariantCulture));
            DxfCircle circle = Last<DxfCircle>(session);
            Run(
                session,
                "DIMJOGGED",
                new[] { circle.Handle },
                Polar(center, radius * 0.4, 25),
                Polar(center, along, 5),
                Polar(center, radius * 0.55, -5)
            );
            Run(session, "ERASE", new[] { circle.Handle }, Enter);
            return Last<DxfDimension>(session);
        }

        [Fact]
        public void WordsTheFitMovesAlongTheLineUnderDimtmove1AreRecordedWhereTheyStand()
        {
            CadCommandSession session = Probe(tad: 1, tmove: 1);

            DxfDimension diameter = Radius(
                session,
                "DIMDIAMETER",
                P(18.2751, -9.2658),
                10.2933,
                278.8514,
                P(19.2426, -15.4789)
            );

            Near(18.1347, -8.3643, diameter.TextPosition);
        }

        [Fact]
        public void TheWordsGripOfARadiusRecordsWordsTheFitPushesOutByTheirMiddle()
        {
            CadCommandSession session = Probe(tad: 1);
            DxfDimension radius = Radius(
                session,
                "DIMRADIUS",
                P(1.5827, 29.8983),
                14.6097,
                297.1876,
                P(14.9242, 3.9248)
            );
            GeoPoint3 words = radius.TextPosition;
            int grip = CadGrips
                .Of(radius)
                .Select((g, i) => (g, i))
                .OrderBy(p => Math.Pow(p.g.Point.X - words.X, 2) + Math.Pow(p.g.Point.Y - words.Y, 2))
                .First()
                .i;

            Assert.True(CadGrips.Drag(session.Document, radius.Handle, grip, P(-17.7404, 26.8163)).Succeeded);

            Near(-23.8074, 27.7741, radius.TextPosition);
        }

        [Theory]
        // A 3-point angle of 60 degrees at 30: the first point round the sweep 40 out puts the words of either ray inside
        // the arc (28.099), 20 out puts them outside (31.901); over the second extension line with the first point 20 out,
        // the second 40 out, they stand 25.736 out at 74.24 degrees.
        [InlineData(40.0, 20.0, 1, 28.099, 59.33)]
        [InlineData(20.0, 40.0, 1, 31.901, 59.33)]
        [InlineData(40.0, 40.0, 2, 28.099, 20.67)]
        [InlineData(20.0, 40.0, 4, 25.736, 74.24)]
        public void AnAnglesWordsUnderDimtad2GoByTheFirstPointRoundTheSweep(
            double first,
            double second,
            int just,
            double distance,
            double degrees
        )
        {
            CadCommandSession session = Probe(tad: 2, just: just);
            var vertex = P(0, 0);

            Run(
                session,
                "DIMANGULAR",
                Enter,
                vertex,
                Polar(vertex, first, 10),
                Polar(vertex, second, 70),
                Polar(vertex, 30, 40)
            );

            GeoPoint2 at = Polar(vertex, distance, degrees);
            GeoPoint3 words = Words(Last<DxfDimension>(session)).Location;
            Assert.InRange(words.X, at.X - 0.01, at.X + 0.01);
            Assert.InRange(words.Y, at.Y - 0.01, at.Y + 0.01);
        }

        [Fact]
        public void LevelWordsByAnExtensionLineStandClearByTheirBoxAlongTheLine()
        {
            CadCommandSession session = Probe(tad: 2, just: 1, level: true);
            var origin = P(0, 0);
            double turn = 80.0 * Math.PI / 180.0;
            GeoPoint2 location = P(
                20 * Math.Cos(turn) - 15 * Math.Sin(turn),
                20 * Math.Sin(turn) + 15 * Math.Cos(turn)
            );

            Run(session, "DIMALIGNED", origin, Polar(origin, 40, 80), location);

            GeoPoint3 words = Words(Last<DxfDimension>(session)).Location;
            Assert.InRange(words.X * Math.Cos(turn) + words.Y * Math.Sin(turn), 5.052, 5.060);
        }

        [Fact]
        public void DimteditPutsAnArcLengthsArcAsFarAsThePointOnTheWayOfTheOldArcPoint()
        {
            CadCommandSession session = Probe();
            DxfArcDimension length = ArcLength(session, P(0, 0), 40, 70, 110, P(0, 52));

            Run(session, "DIMTEDIT", new[] { length.Handle }, P(0, 24));

            // The dimension's arc is the arc of 40 moved 16.0378 down the middle, not 16.
            DxfArc arc = length.DimBlock.OfType<DxfArc>().First(a => !a.IsErased && Math.Abs(a.Radius - 40) < 0.01);
            Assert.InRange(arc.Center.Y, -16.040, -16.035);
        }

        [Fact]
        public void DimteditTurnsAnArcLengthsWordsAboutTheCentreOfTheArcMeasured()
        {
            CadCommandSession session = Probe();
            DxfArcDimension length = ArcLength(session, P(0, 0), 40, 70, 110, P(0, 52));
            GeoPoint2 to = Polar(P(0, 0), 25, 75);

            Run(session, "DIMTEDIT", new[] { length.Handle }, to);

            double turn = Words(length).Rotation * 180.0 / Math.PI;
            Assert.InRange(turn, 344.9, 345.1);
        }

        [Fact]
        public void AnArcLengthsWordsUnderItsArcKeepTheirArrowheadsBetweenItsExtensionLines()
        {
            CadCommandSession session = Probe(tad: 4);

            DxfArcDimension length = ArcLength(
                session,
                P(-5.6262, 2.7644),
                20.0595,
                242.4130,
                298.4932,
                P(-5.3946, -26.5169)
            );

            // The dimension's arc and the symbol, no arcs run on outside the extension lines.
            Assert.Equal(2, length.DimBlock.OfType<DxfArc>().Count(a => !a.IsErased));
        }

        [Theory]
        // Of a circle of 21.12, the jog's end 11.09 out: words put 16.896 out reach over both ends and stand in the middle;
        // put 17.248 out they are clear of the jog's end and stay.
        [InlineData(16.896, 14.853)]
        [InlineData(17.248, 17.248)]
        public void JogWordsTooLongForTheirRunStandInItsMiddle(double along, double stands)
        {
            CadCommandSession session = Probe(tad: 1);

            DxfDimension jogged = Jogged(session, 21.12, along);

            double turn = 5.0 * Math.PI / 180.0;
            double at = jogged.TextPosition.X * Math.Cos(turn) + jogged.TextPosition.Y * Math.Sin(turn);
            Assert.InRange(at, stands - 0.01, stands + 0.01);
        }

        [Theory]
        [InlineData(0, 27.729)]
        [InlineData(1, 27.104)]
        public void DimteditBringsWordsShortOfTheJogPastItsEnd(int tad, double stands)
        {
            CadCommandSession session = Probe(tad: tad);
            DxfDimension jogged = Jogged(session, 40, 32);

            Run(session, "DIMTEDIT", new[] { jogged.Handle }, Polar(P(0, 0), 9, 5));

            double turn = 5.0 * Math.PI / 180.0;
            double at = jogged.TextPosition.X * Math.Cos(turn) + jogged.TextPosition.Y * Math.Sin(turn);
            Assert.InRange(at, stands - 0.01, stands + 0.01);
        }
    }
}
