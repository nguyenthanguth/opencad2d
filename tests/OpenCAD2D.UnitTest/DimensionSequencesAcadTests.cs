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
        private static CadCommandSession Probe(
            int tad = 0,
            int just = 0,
            int tmove = 0,
            bool level = false,
            int fit = 3,
            bool tix = false
        )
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
            style.Dimatfit = (short)fit;
            style.Dimtix = tix;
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

        /// <summary>
        /// Words the fit moves out under DIMTMOVE 1 and 2 stand over the middle of the arc, level ones (DIMTOH) as turned ones:
        /// an angle between points 40 out, or the arc length of a radius of 30, 10 units high (DIMSCALE 4).
        /// </summary>
        [Theory]
        // arc length, DIMTMOVE, DIMTOH, the sweep's start and length, the location, where the words stand (distance, angle)
        [InlineData(false, 1, true, 80, 20, 30, 93, 68.732, 100.389)]
        [InlineData(false, 1, true, 50, 20, 60, 63, 93.113, 54.655)]
        [InlineData(false, 2, true, 0, 25, 30, 15, 53.747, 12.5)]
        [InlineData(false, 2, false, 80, 20, 30, 93, 50.0, 90.0)]
        [InlineData(true, 1, true, 0, 25, 45, 15, 85.079, 13.772)]
        [InlineData(true, 1, false, 80, 20, 20, 90, 57.492, 90.0)]
        [InlineData(true, 2, true, 0, 25, 45, 15, 79.089, 12.5)]
        [InlineData(false, 1, true, 350, 20, 60, 3, 92.790, 5.782)]
        public void WordsMovedOutUnderDimtmove_StandOverTheArc(
            bool arcLength,
            int tmove,
            bool level,
            double start,
            double sweep,
            double location,
            double toward,
            double distance,
            double angle
        )
        {
            CadCommandSession session = Probe(tad: 1, tmove: tmove);
            DxfDimStyleTableRecord style = session.Document.Database.DimStyleTable["Standard"];
            style.Dimscale = 4.0;
            style.Dimtoh = level;
            StandardCurrent(session.Document.Database);
            GeoPoint2 center = P(0, 0);
            DxfDimension made;

            if (arcLength)
            {
                made = ArcLength(session, center, 30, start, start + sweep, Polar(center, location, toward));
            }
            else
            {
                Run(
                    session,
                    "DIMANGULAR",
                    Enter,
                    center,
                    Polar(center, 40, start),
                    Polar(center, 40, start + sweep),
                    Polar(center, location, toward)
                );
                made = Last<DxfDimension>(session);
            }

            GeoPoint2 words = Polar(center, distance, angle);
            Near(words.X, words.Y, made.TextPosition);
        }

        /// <summary>
        /// Under DIMTIX an angle of 8 degrees 10 out, its arrowheads longer than its arc, draws the arc from the first
        /// arrowhead's back round to the second's with DIMSD1 or DIMSD2 alone too, as with neither.
        /// </summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AnArcTooShortForItsArrowheadsUnderDimtix_StaysWithOneHalfSuppressed(bool first)
        {
            CadCommandSession session = Probe(tad: 1);
            DxfDimStyleTableRecord style = session.Document.Database.DimStyleTable["Standard"];
            style.Dimtix = true;
            style.Dimsd1 = first;
            style.Dimsd2 = !first;
            StandardCurrent(session.Document.Database);
            GeoPoint2 center = P(0, 0);

            Run(
                session,
                "DIMANGULAR",
                Enter,
                center,
                Polar(center, 40, 60),
                Polar(center, 40, 68),
                Polar(center, 10, 64.8)
            );

            DxfArc arc = Assert.Single(Last<DxfDimension>(session).DimBlock.OfType<DxfArc>());
            double turn = 2.0 * Math.Asin(2.5 / 20.0);
            Assert.InRange(Math.Abs(arc.StartAngle - (60.0 * Math.PI / 180.0 + turn)), 0.0, 1E-3);
            Assert.InRange(Math.Abs(arc.EndAngle - (68.0 * Math.PI / 180.0 - turn)), 0.0, 1E-3);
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

        /// <summary>
        /// Free words (DIMTMOVE 2) of an angle put by DIMTEDIT stand level under DIMTIH, inside the arc or outside it; else
        /// they turn about the vertex.
        /// </summary>
        [Theory]
        [InlineData(true, 45, 80, true)]
        [InlineData(true, 22, 100, true)]
        [InlineData(true, 45, -70, true)]
        [InlineData(false, 45, 80, false)]
        public void FreeAngleWordsStandLevelUnderDimtih(bool level, double location, double degrees, bool flat)
        {
            CadCommandSession session = Probe(tad: 1, tmove: 2, level: level);
            var o = new GeoPoint2(0.0, 0.0);
            Run(session, "DIMANGULAR", Enter, o, Polar(o, 30, 30), Polar(o, 30, 150), Polar(o, 30, 90));
            DxfDimension angle = Last<DxfDimension>(session);
            GeoPoint2 to = Polar(o, location, degrees);

            Run(session, "DIMTEDIT", new[] { angle.Handle }, to);

            Near(to.X, to.Y, angle.TextPosition);
            Assert.Equal(flat, Math.Abs(Math.Sin(Words(angle).Rotation)) < 1E-6);
        }

        /// <summary>Words put on the bisector of an angle are nearer neither ray: the arc point goes a third of the way round.</summary>
        [Fact]
        public void AngleWordsPutOnItsBisectorTakeTheFirstThird()
        {
            CadCommandSession session = Probe(tad: 1, tmove: 2);
            var o = new GeoPoint2(0.0, 0.0);
            Run(session, "DIMANGULAR", Enter, o, Polar(o, 30, 30), Polar(o, 30, 150), Polar(o, 30, 90));
            var angle = Last<DxfPoint3AngularDimension>(session);

            Run(session, "DIMTEDIT", new[] { angle.Handle }, new GeoPoint2(0.0, 12.0));

            Near(10.261, 28.191, angle.ArcPoint);
        }

        /// <summary>
        /// Words put past an extension line under DIMATFIT 0 or 1 turn the arrowheads out under every DIMTMOVE, and with
        /// DIMTIX too: the dimension line of 60 is carried on 2.5 past each arrowhead.
        /// </summary>
        [Theory]
        // DIMTMOVE, DIMATFIT, DIMTIX, the words' place and the end of the line past the second arrowhead: under DIMTMOVE 0
        // it runs on under the words.
        [InlineData(1, 0, false, -12, 65.0)]
        [InlineData(2, 0, false, -12, 65.0)]
        [InlineData(2, 1, true, 72, 65.0)]
        [InlineData(0, 0, true, 72, 74.418)]
        public void WordsPutPastAnExtensionLineTurnTheArrowheadsOut(int tmove, int fit, bool tix, double x, double end)
        {
            CadCommandSession session = Probe(tad: 1, tmove: tmove, fit: fit, tix: tix);
            Run(session, "DIMALIGNED", new GeoPoint2(0, 0), new GeoPoint2(60, 0), new GeoPoint2(30, 20));
            DxfDimension aligned = Last<DxfDimension>(session);

            Run(session, "DIMTEDIT", new[] { aligned.Handle }, new GeoPoint2(x, 45));

            // Under DIMTMOVE 0 the line runs through the words.
            double y = tmove == 0 ? ((DxfAlignedDimension)aligned).DimLinePoint.Y : 20.0;
            var lines = aligned.DimBlock.OfType<DxfLine>().Where(l => !l.IsErased).ToList();
            Assert.Contains(lines, l => Spans(l, -5.0, -2.5, y));
            Assert.Contains(lines, l => Spans(l, 62.5, end, y));
        }

        private static bool Spans(DxfLine line, double from, double to, double y) =>
            Math.Abs(line.StartPoint.Y - y) < 1E-3
            && Math.Abs(line.EndPoint.Y - y) < 1E-3
            && Math.Abs(Math.Min(line.StartPoint.X, line.EndPoint.X) - from) < 1E-3
            && Math.Abs(Math.Max(line.StartPoint.X, line.EndPoint.X) - to) < 1E-3;

        /// <summary>
        /// The words' grip of a jogged radius brings words put wholly short of the jog's end past it, and leaves the others:
        /// on a radius of 40 words dragged 4 or 8 out stand 20 out, those dragged 12, 16 or 38 out stay.
        /// </summary>
        [Theory]
        [InlineData(4, 20.0)]
        [InlineData(8, 20.0)]
        [InlineData(12, 12.0)]
        [InlineData(38, 38.0)]
        public void TheWordsGripOfAJoggedRadiusBringsWordsShortOfTheJogPastIt(double along, double stands)
        {
            CadCommandSession session = Probe(tad: 1);
            var o = new GeoPoint2(0.0, 0.0);
            Run(session, "CIRCLE", o, "40");
            DxfCircle circle = Last<DxfCircle>(session);
            Run(
                session,
                "DIMJOGGED",
                new[] { circle.Handle },
                new GeoPoint2(5.0, -8.0),
                new GeoPoint2(25.0, 0.0),
                new GeoPoint2(20.0, -3.0)
            );
            var jogged = Last<DxfRadialDimensionLarge>(session);

            Assert.True(session.Document.GripDrag(jogged.Handle, 3, Polar(o, along, 20.0)).Succeeded);

            GeoPoint2 expected = Polar(o, stands, 20.0);
            Assert.InRange(jogged.TextPosition.X, expected.X - 0.02, expected.X + 0.02);
            Assert.InRange(jogged.TextPosition.Y, expected.Y - 0.02, expected.Y + 0.02);
        }

        /// <summary>
        /// An angle's words put by DIMTEDIT under DIMTAD 2 stand off the arc on the side away from the points measured along
        /// it: toward the vertex where the first is 40 out and the arc 30, outward where the points are 20 out.
        /// </summary>
        [Theory]
        [InlineData(40, 4.879, 27.672)]
        [InlineData(20, 5.54, 31.417)]
        public void AnglePutWordsUnderDimtad2StandAwayFromThePointsMeasured(double points, double x, double y)
        {
            CadCommandSession session = Probe(tad: 2);
            var o = new GeoPoint2(0.0, 0.0);
            Run(session, "DIMANGULAR", Enter, o, Polar(o, points, 30), Polar(o, points, 150), Polar(o, 30, 90));
            DxfDimension angle = Last<DxfDimension>(session);

            Run(session, "DIMTEDIT", new[] { angle.Handle }, Polar(o, 30, 80));

            Near(x, y, Words(angle).Location);
        }

        private static void Grip(CadCommandSession session, DxfDimension dimension, GeoPoint2 from, GeoPoint2 to)
        {
            var grips = CadGrips.Of(dimension);
            int best = Enumerable
                .Range(0, grips.Count)
                .OrderBy(i => Math.Pow(grips[i].Point.X - from.X, 2) + Math.Pow(grips[i].Point.Y - from.Y, 2))
                .First();
            Assert.True(CadGrips.Drag(session.Document, dimension.Handle, best, to).Succeeded);
        }

        // Radius 30 about the origin: chord point at 0 degrees, the centre drawn at (10,4), words at (22,1), jog at (18,2).
        private static DxfDimension JoggedByChord(CadCommandSession session)
        {
            Run(session, "CIRCLE", P(0, 0), "30");
            DxfCircle circle = Last<DxfCircle>(session);
            Run(session, "DIMJOGGED", new[] { circle.Handle }, P(10, 4), P(22, 1), P(18, 2));
            Run(session, "ERASE", new[] { circle.Handle }, Enter);
            return Last<DxfDimension>(session);
        }

        [Theory]
        // The centre drawn dragged brings the words a tenth of the way to the end of the jog on the radius, 13.37 from the
        // chord point for (10,-6): 7.98 from it goes to 8.52. Words put past that end (15 from the chord point for x = 15)
        // come back to the chord point's side of it.
        [InlineData(null, 10.0, -6.0, 21.4618, 0.9755)]
        [InlineData(23.27, 10.0, -6.0, 22.643, 0.0)]
        [InlineData(15.0, 10.0, -6.0, 18.8, 0.0)]
        public void TheDrawnCentreOfAJoggedRadiusDraggedBringsItsWordsTowardsTheJog(
            double? putAt,
            double x,
            double y,
            double wordsX,
            double wordsY
        )
        {
            CadCommandSession session = Probe(tmove: 0);
            DxfDimension jogged = JoggedByChord(session);

            if (putAt is double put)
            {
                Run(session, "DIMTEDIT", new[] { jogged.Handle }, P(put, 0));
            }

            Grip(session, jogged, P(10, 4), P(x, y));

            Near(wordsX, wordsY, jogged.TextPosition);
        }

        [Theory]
        // The chord point taken round the circle: the words go a tenth of the way to the jog's end first, past it or short of
        // it on their own side, by their distance from it on a line or off it, and then turn with the radius.
        [InlineData(0, null, null, 28.0, 9.0, 20.423, 6.565)]
        [InlineData(1, 17.0, 0.0, 28.0, 9.0, 16.408, 5.274)]
        [InlineData(0, 13.0, 0.0, 0.0, 30.0, 0.0, 13.24)]
        public void TheChordPointOfAJoggedRadiusDraggedBringsItsWordsTowardsTheJog(
            int tmove,
            double? putX,
            double? putY,
            double x,
            double y,
            double wordsX,
            double wordsY
        )
        {
            CadCommandSession session = Probe(tmove: tmove);
            DxfDimension jogged = JoggedByChord(session);
            var radial = (DxfRadialDimensionLarge)jogged;

            if (putX is double put)
            {
                Run(session, "DIMTEDIT", new[] { jogged.Handle }, P(put, putY.Value));
            }

            Grip(session, jogged, new GeoPoint2(radial.ChordPoint.X, radial.ChordPoint.Y), P(x, y));

            Near(wordsX, wordsY, jogged.TextPosition);
        }

        [Fact]
        public void WordsOfAJoggedRadiusPutClearOfItsLineLeaveItWhole()
        {
            CadCommandSession session = Probe(tmove: 1);
            DxfDimension jogged = JoggedByChord(session);

            Run(session, "DIMTEDIT", new[] { jogged.Handle }, P(17, 7));

            // The line from the centre drawn, the jog, and the radius from the jog to the chord point in one piece.
            Assert.Equal(3, jogged.DimBlock.OfType<DxfLine>().Count(l => !l.IsErased));
        }

        [Fact]
        public void AnArcLengthsWordsTurnWithTheBisectorWhereItsEndsStandAtTwoDistances()
        {
            CadCommandSession session = Probe(tmove: 1);
            var center = P(-4.773, -25.4934);
            DxfArcDimension dimension = ArcLength(session, center, 17.108, 131.2945, 181.3867, P(-37.4931, -11.1579));
            Run(session, "MOVE", new[] { dimension.Handle }, Enter, P(0, 0), P(-17.6839, 14.0775));

            Grip(session, dimension, P(-33.7469, 1.4377), P(-36.9923, 5.1718));

            // AutoCAD 2021 turns them 66.29 degrees, along the bisector of the ends; where they stand is 154.57 round.
            Assert.InRange(Words(dimension).Rotation, 1.156, 1.158);
        }

        [Fact]
        public void AnArcLengthsArcPointGoesByTheEndsOfItsOwnArc()
        {
            CadCommandSession session = Probe(tad: 2, tmove: 2, level: true);
            var center = P(-23.2413, -23.65);
            DxfArcDimension dimension = ArcLength(session, center, 27.0636, 1.4775, 97.354, P(1.5719, 5.316));

            Grip(session, dimension, P(-26.7054, 3.1909), P(-22.5592, 5.032));

            // Two thirds of the way: the words, 45.89 degrees round, are nearer the first end of the drawn arc.
            Near(-1.9791, 8.0146, dimension.ArcPoint);
        }
    }
}
