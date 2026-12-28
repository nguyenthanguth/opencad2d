using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Radius, diameter and jogged radius words under DIMJUST and DIMTAD, and STRETCH of a jog, with the numbers of AutoCAD
    /// 2021: Arial 2.5 high, DIMASZ 2.5, DIMGAP 0.625.
    /// </summary>
    public class DimensionRadialJustTests
    {
        private static readonly GeoVector2 Along = new GeoVector2(Math.Cos(Math.PI / 6.0), 0.5);

        private static CadCommandSession InArial(params (string Name, string Value)[] variables)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            CadDocument document = CadDocument.From(database, "probe.dxf");
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Probe", FileName = "arial.ttf" });
            CadCommandSession session = Session(document);
            Run(session, "DIMTXSTY", "Probe", "DIMDSEP", ".");

            foreach (
                (string name, string value) in new[]
                {
                    ("DIMTXT", "2.5"),
                    ("DIMASZ", "2.5"),
                    ("DIMGAP", "0.625"),
                    ("DIMDEC", "2"),
                    ("DIMZIN", "8"),
                    ("DIMTAD", "0"),
                    ("DIMTIH", "0"),
                    ("DIMTOH", "0"),
                    ("DIMTOFL", "1"),
                    ("DIMATFIT", "3"),
                    ("DIMTMOVE", "0"),
                    ("DIMJUST", "0"),
                }.Concat(variables)
            )
            {
                Run(session, name, value);
            }

            return session;
        }

        private static GeoPoint2 Polar(GeoPoint2 from, double degrees, double distance) =>
            new GeoPoint2(
                from.X + distance * Math.Cos(degrees * Math.PI / 180.0),
                from.Y + distance * Math.Sin(degrees * Math.PI / 180.0)
            );

        private static double T(GeoPoint3 point) => point.X * Along.X + point.Y * Along.Y;

        /// <summary>A radius or a diameter of a circle about the origin, picked at 30 degrees, its line put along it.</summary>
        private static DxfDimension Round(CadCommandSession session, string command, double radius, double put)
        {
            Run(session, "CIRCLE", P(0, 0), radius.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Run(session, command, Polar(P(0, 0), 30, radius), Polar(P(0, 0), 30, put));
            return session.Document.ModelSpace.Block.OfType<DxfDimension>().Last(d => !d.IsErased);
        }

        private static DxfMText Words(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfMText>().Single(m => !m.IsErased);

        private static List<DxfLine> Lines(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfLine>().Where(l => !l.IsErased).ToList();

        private static int Arrows(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfSolid>().Count(s => !s.IsErased);

        [Theory]
        [InlineData("_.DIMRADIUS", "1", "0", 30, 6.733)]
        [InlineData("_.DIMRADIUS", "2", "0", 30, 23.267)]
        [InlineData("_.DIMRADIUS", "1", "1", 8, 5.25)]
        [InlineData("_.DIMRADIUS", "2", "1", 8, 2.75)]
        [InlineData("_.DIMRADIUS", "1", "1", 20, 6.73)]
        [InlineData("_.DIMDIAMETER", "1", "1", 20, -13.1)]
        [InlineData("_.DIMDIAMETER", "2", "1", 20, 13.1)]
        [InlineData("_.DIMDIAMETER", "1", "1", 8, -1.1)]
        public void WordsTheFitPlaces_StandByTheCentreUnderDimjust1_AndByTheRimUnderDimjust2(
            string command,
            string just,
            string tad,
            double radius,
            double along
        )
        {
            CadCommandSession session = InArial(("DIMATFIT", "1"), ("DIMJUST", just), ("DIMTAD", tad));

            DxfDimension made = Round(session, command.Substring(2), radius, 0.4 * radius);

            Assert.Equal(along, T(Words(made).Location), 2);
        }

        [Theory]
        [InlineData("_.DIMRADIUS", "3", "0", 5, 1.25)]
        [InlineData("_.DIMRADIUS", "4", "0", 9.5, 3.5)]
        [InlineData("_.DIMDIAMETER", "3", "0", 5, 0)]
        [InlineData("_.DIMDIAMETER", "4", "0", 6.6, 0)]
        public void UnderDimjust3And4_TheFitKeepsTheWordsInside(
            string command,
            string just,
            string tad,
            double radius,
            double along
        )
        {
            CadCommandSession session = InArial(("DIMATFIT", "0"), ("DIMJUST", just), ("DIMTAD", tad));

            DxfDimension made = Round(session, command.Substring(2), radius, 0.4 * radius);

            Assert.Equal(along, T(Words(made).Location), 2);
        }

        [Theory]
        [InlineData("DIMRADIUS", "3", 1)]
        [InlineData("DIMDIAMETER", "4", 2)]
        public void UnderDimjust3And4_WordsPushedPastTheRimHaveOnlyTheArrowheadsShortLine(
            string command,
            string just,
            int lines
        )
        {
            CadCommandSession session = InArial(("DIMJUST", just));

            DxfDimension made = Round(session, command, 8, 12);

            Assert.Equal(lines, Lines(made).Count(l => T(l.StartPoint) <= 8.001 && T(l.EndPoint) <= 8.001));
            // Past the rim, only from the back of the arrowhead there to twice its length out.
            DxfLine stub = Assert.Single(Lines(made), l => Math.Max(T(l.StartPoint), T(l.EndPoint)) > 8.001);
            Assert.Equal(10.5, Math.Min(T(stub.StartPoint), T(stub.EndPoint)), 3);
            Assert.Equal(13.0, Math.Max(T(stub.StartPoint), T(stub.EndPoint)), 3);
        }

        [Theory]
        [InlineData("2", "0", 30, 45, 0)]
        [InlineData("0", "0", 8, 12, 0)]
        [InlineData("3", "0", 5, 2, 0)]
        [InlineData("3", "0", 8, 3.2, 0)]
        public void UnderDimjust1_ARadiusLeavesOutItsArrowheadWhereAutoCadDoes(
            string tmove,
            string tad,
            double radius,
            double put,
            int arrows
        )
        {
            CadCommandSession session = InArial(
                ("DIMJUST", "1"),
                ("DIMTMOVE", tmove == "3" ? "0" : tmove),
                ("DIMTAD", tad)
            );

            DxfDimension made = Round(session, "DIMRADIUS", radius, put);

            Assert.Equal(arrows, Arrows(made));
        }

        /// <summary>A jogged radius of 40 about (11, -7), the centre drawn 16 along its line and 6 off it, its words put 28 along.</summary>
        private static DxfDimension Jog(CadCommandSession session, double degrees)
        {
            var center = P(11, -7);
            GeoPoint2 At(double along, double off) => Polar(Polar(center, degrees, along), degrees + 90.0, off);
            Run(session, "CIRCLE", center, "40");
            string circle = session.Document.ModelSpace.Block.OfType<DxfCircle>().Last(c => !c.IsErased).Handle;
            Run(session, "DIMJOGGED", new[] { circle }, At(16, 6), At(28, 0), At(16, 3));
            return session.Document.ModelSpace.Block.OfType<DxfRadialDimensionLarge>().Last(d => !d.IsErased);
        }

        [Theory]
        [InlineData("2", "0", 30, 1.9)]
        [InlineData("2", "0", 210, 1.9)]
        [InlineData("2", "0", 260, 1.9)]
        [InlineData("2", "0", 300, -1.9)]
        [InlineData("2", "0", 0, -1.9)]
        [InlineData("2", "1", 30, 3.45)]
        [InlineData("2", "1", 120, -4.07)]
        [InlineData("3", "1", 210, -3.45)]
        [InlineData("2", "1", 210, 3.45)]
        public void AJoggedRadiussWordsOffItsLine_StandOnTheSideAndAsFarAsAutoCadPutsThem(
            string tad,
            string level,
            double degrees,
            double off
        )
        {
            CadCommandSession session = InArial(("DIMTAD", tad), ("DIMTIH", level), ("DIMTOH", level));

            DxfDimension made = Jog(session, degrees);

            double radians = degrees * Math.PI / 180.0;
            GeoPoint3 at = Words(made).Location;
            Assert.Equal(off, -(at.X - 11) * Math.Sin(radians) + (at.Y + 7) * Math.Cos(radians), 2);
        }

        /// <summary>The jog AutoCAD's STRETCH probes drew: 40 about the origin, its words 30 out at 30 degrees.</summary>
        private static string StretchJog(CadCommandSession session)
        {
            Run(session, "CIRCLE", P(0, 0), "40");
            string circle = session.Document.ModelSpace.Block.OfType<DxfCircle>().Last(c => !c.IsErased).Handle;
            Run(session, "DIMJOGGED", new[] { circle }, P(-10, 12), P(25.98076211, 15), P(16.58075145, 11.18385807));
            return session.Document.ModelSpace.Block.OfType<DxfRadialDimensionLarge>().Last(d => !d.IsErased).Handle;
        }

        [Fact]
        public void StretchOfAJoggedRadiussChordPointAlone_MovesItAsItsGripDoes()
        {
            CadCommandSession session = InArial();
            string handle = StretchJog(session);
            CadDocument document = session.Document;

            Run(session, "STRETCH", "C", P(34.59, 19.95), P(34.69, 20.05), Enter, P(0, 0), P(-1.5, 2));

            var jog = Entity<DxfRadialDimensionLarge>(document, handle);
            Near(new GeoPoint3(0, 0, 0), jog.Center, 1E-3);
            Near(new GeoPoint3(-10, 12, 0), jog.OverrideCenter, 1E-3);
            Near(new GeoPoint3(33.3256, 22.1225, 0), jog.ChordPoint, 1E-3);
            Near(new GeoPoint3(23.5698, 15.6463, 0), jog.TextPosition, 1E-3);
            AssertReopens(document);
        }

        [Theory]
        [InlineData(12, 16, 37, 22)]
        [InlineData(20, 14, 37, 22)]
        public void StretchOfAJoggedRadiussChordPointWithAnotherOfItsPoints_MovesItWhole(
            double x0,
            double y0,
            double x1,
            double y1
        )
        {
            CadCommandSession session = InArial();
            string handle = StretchJog(session);
            CadDocument document = session.Document;

            Run(session, "STRETCH", "C", P(x0, y0), P(x1, y1), Enter, P(0, 0), P(-1.5, 2));

            var jog = Entity<DxfRadialDimensionLarge>(document, handle);
            Near(new GeoPoint3(-1.5, 2, 0), jog.Center, 1E-3);
            Near(new GeoPoint3(33.141, 22, 0), jog.ChordPoint, 1E-3);
        }

        [Theory]
        [InlineData("1", "0", 40.0)]
        [InlineData("1", "1", 37.5)]
        public void WordsATenthBringsInsideTheDefaultDistance_AreDefaultWordsAgain(
            string tmove,
            string level,
            double put
        )
        {
            CadCommandSession session = InArial(("DIMTMOVE", tmove), ("DIMTIH", level), ("DIMTOH", level));
            DxfDimension made = Round(session, "DIMRADIUS", 30, put);
            CadDocument document = session.Document;
            GeoPoint3 chord = ((DxfRadialDimension)made).ChordPoint;

            Run(
                session,
                "STRETCH",
                "C",
                P(chord.X - 0.05, chord.Y - 0.05),
                P(chord.X + 0.05, chord.Y + 0.05),
                Enter,
                P(0, 0),
                P(-1, 1.7320508)
            );

            Assert.True(Entity<DxfRadialDimension>(document, made.Handle).UsingDefaultTextPosition);
            AssertReopens(document);
        }

        [Theory]
        [InlineData("0", 20, 15, -1.9)]
        [InlineData("0", 75, 29.8, -1.9)]
        [InlineData("0", 110, 30.5, 1.9)]
        [InlineData("0", 320, 45, 1.9)]
        [InlineData("1", 75, 15, -3.69)]
        [InlineData("1", 230, 45, 6.05)]
        public void AnArcLengthsWordsMovedUnderDimtad2_StandOnTheSideAwayFromTheArcMeasured(
            string level,
            double degrees,
            double put,
            double off
        )
        {
            CadCommandSession session = InArial(("DIMTAD", "2"), ("DIMTIH", level), ("DIMTOH", level));
            Run(session, "ARC", "C", P(0, 0), Polar(P(0, 0), 30, 30), Polar(P(0, 0), 130, 30));
            Run(session, "DIMARC", Polar(P(0, 0), 80, 30), Polar(P(0, 0), 80, 40));
            string handle = session.Document.ModelSpace.Block.OfType<DxfArcDimension>().Last().Handle;

            Run(session, "DIMTEDIT", new[] { handle }, Polar(P(0, 0), degrees, put));

            GeoPoint3 at = Words(Entity<DxfArcDimension>(session.Document, handle)).Location;
            double radians = degrees * Math.PI / 180.0;
            Assert.Equal(off, at.X * Math.Cos(radians) + at.Y * Math.Sin(radians) - put, 2);
        }

        [Fact]
        public void AnArcLengthsWordsMovedUnderDimtmove2_TakeItsArcPointTwoThirdsRound()
        {
            CadCommandSession session = InArial(("DIMTAD", "2"), ("DIMTOH", "1"), ("DIMJUST", "1"), ("DIMTMOVE", "2"));
            var center = P(-2.8187, 15.8163);
            Run(session, "ARC", "C", center, Polar(center, 200.0053, 26.2948), Polar(center, 308.3837, 26.2948));
            Run(session, "DIMARC", Polar(center, 254.1945, 26.2948), P(-13.1151, -20.5569));
            string handle = session.Document.ModelSpace.Block.OfType<DxfArcDimension>().Last().Handle;

            Run(session, "DIMTEDIT", new[] { handle }, P(-15.7276, -14.0736));

            var arc = Entity<DxfArcDimension>(session.Document, handle);
            Near(new GeoPoint3(-1.33, -21.957, 0), arc.ArcPoint, 2E-2);
        }

        [Theory]
        [InlineData("1", "1", 6.318, 10.086)]
        [InlineData("1", "2", 6.318, 10.086)]
        [InlineData("2", "1", 10.086, 6.318)]
        public void AnAngleOfTwoLinesUnderDimjust1And2_HasItsWordsByTheRayAsAutoCadPutsThem(
            string just,
            string tad,
            double x,
            double y
        )
        {
            CadCommandSession session = InArial(("DIMTAD", tad), ("DIMJUST", just), ("DIMADEC", "0"));
            Run(session, "LINE", P(20, 0), P(60, 0), Enter);
            string one = session.Document.ModelSpace.Block.OfType<DxfLine>().Last().Handle;
            Run(session, "LINE", P(0, 20), P(0, 60), Enter);
            string two = session.Document.ModelSpace.Block.OfType<DxfLine>().Last().Handle;

            Run(session, "DIMANGULAR", new[] { one }, new[] { two }, P(8.358074, 5.490228));

            var angle = session.Document.ModelSpace.Block.OfType<DxfLineAngularDimension2>().Last();
            Near(new GeoPoint3(x, y, 0), angle.TextPosition, 2E-3);
        }

        /// <summary>A radius or a diameter picked at an angle, its line put along it, and the way along it.</summary>
        private static (DxfDimension Made, Func<GeoPoint3, double> At) Picked(
            CadCommandSession session,
            string command,
            double radius,
            double degrees,
            double put
        )
        {
            Run(session, "CIRCLE", P(0, 0), radius.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Run(session, command, Polar(P(0, 0), degrees, radius), Polar(P(0, 0), degrees, put));
            GeoPoint2 u = Polar(P(0, 0), degrees, 1.0);
            DxfDimension made = session.Document.ModelSpace.Block.OfType<DxfDimension>().Last(d => !d.IsErased);
            return (made, p => p.X * u.X + p.Y * u.Y);
        }

        private static void Spans(DxfDimension made, Func<GeoPoint3, double> at, double from, double to) =>
            Assert.Contains(Lines(made), l =>
                Math.Abs(Math.Min(at(l.StartPoint), at(l.EndPoint)) - from) < 2e-3
                && Math.Abs(Math.Max(at(l.StartPoint), at(l.EndPoint)) - to) < 2e-3
            );

        [Theory]
        [InlineData("DIMRADIUS", "1", 14, 7.0)]
        [InlineData("DIMRADIUS", "1", 30, 7.233)]
        [InlineData("DIMRADIUS", "2", 30, 22.767)]
        [InlineData("DIMDIAMETER", "1", 9, -1.597)]
        [InlineData("DIMDIAMETER", "2", 9, 1.597)]
        public void UnderTicks_JustifiedWordsStandByAnArrowheadTwiceTheTick(
            string command,
            string just,
            double radius,
            double along
        )
        {
            CadCommandSession session = InArial(
                ("DIMATFIT", "1"),
                ("DIMJUST", just),
                ("DIMTAD", "1"),
                ("DIMTSZ", "1.5")
            );

            var (made, at) = Picked(session, command, radius, 40, 0.5 * radius);

            Assert.Equal(along, at(Words(made).Location), 2);
        }

        [Theory]
        [InlineData(14, 6.05, 8.975, 11.5)]
        [InlineData(12, 6.05, 8.975, 9.5)]
        [InlineData(7, 3.5, 6.417, 7)]
        public void LevelWordsUnderDimjust1_ClearTheCentreByTheChordOfTheirBox(
            double radius,
            double along,
            double from,
            double to
        )
        {
            CadCommandSession session = InArial(("DIMATFIT", "1"), ("DIMJUST", "1"), ("DIMTIH", "1"), ("DIMTOH", "1"));

            var (made, at) = Picked(session, "DIMRADIUS", radius, 40, 0.5 * radius);

            Assert.Equal(along, at(Words(made).Location), 2);
            Spans(made, at, from, to);
        }

        [Theory]
        [InlineData("DIMRADIUS", "3", "0", 2.4, 11.49)]
        [InlineData("DIMRADIUS", "3", "1", 2.4, 1.2)]
        [InlineData("DIMRADIUS", "4", "2", 3.6, 12.70)]
        [InlineData("DIMDIAMETER", "3", "0", 2.8, 12.06)]
        [InlineData("DIMDIAMETER", "3", "0", 3.2, 0)]
        public void UnderDimjust3And4_WordsGoOutOfACircleTooSmallForItsArrowheads(
            string command,
            string just,
            string atfit,
            double radius,
            double along
        )
        {
            CadCommandSession session = InArial(("DIMATFIT", atfit), ("DIMJUST", just));

            var (made, at) = Picked(session, command, radius, 38, 0.5 * radius);

            Assert.Equal(along, at(Words(made).Location), 2);
        }

        [Theory]
        [InlineData("3")]
        [InlineData("4")]
        public void UnderDimjust3And4_BothDimensionLinesOffLeaveThemDrawn(string just)
        {
            CadCommandSession session = InArial(("DIMJUST", just), ("DIMSD1", "1"), ("DIMSD2", "1"));

            var (made, at) = Picked(session, "DIMRADIUS", 20, 30, 10);

            Assert.Equal(1, Arrows(made));
            Spans(made, at, 13.608, 17.5);
        }

        [Fact]
        public void UnderDimjust1AndDimtmove2_ARadiussWordsOutsideHaveNoArrowhead()
        {
            CadCommandSession session = InArial(("DIMJUST", "1"), ("DIMTMOVE", "2"));

            var (made, at) = Picked(session, "DIMRADIUS", 4, 30, 6.4);

            Assert.Equal(0, Arrows(made));
            Spans(made, at, 0, 4);
            Assert.Single(Lines(made), l => Math.Abs(at(l.StartPoint) - at(l.EndPoint)) > 1e-6);
        }

        [Fact]
        public void UnderDimjust1AndDimtmove2_ATickStays()
        {
            CadCommandSession session = InArial(
                ("DIMJUST", "1"),
                ("DIMTMOVE", "2"),
                ("DIMTAD", "2"),
                ("DIMTIH", "1"),
                ("DIMTOH", "1"),
                ("DIMATFIT", "0"),
                ("DIMTSZ", "1.5"),
                ("DIMSD2", "1")
            );

            var (made, at) = Picked(session, "DIMRADIUS", 8.522, 174.6, 13.976);

            Spans(made, at, 7.022, 10.022);
        }

        [Fact]
        public void UnderDimjust3_LevelWordsAcrossASlantingLineBreakIt()
        {
            CadCommandSession session = InArial(("DIMJUST", "3"), ("DIMATFIT", "2"), ("DIMTIH", "1"), ("DIMTOH", "1"));

            var (made, at) = Picked(session, "DIMRADIUS", 9.917, 121.5, 7.26);

            Assert.Equal(3.708, at(Words(made).Location), 2);
            Spans(made, at, 0, 1.48);
            Spans(made, at, 5.937, 9.917);
        }

        [Theory]
        [InlineData("3", "1", 54.763, 26.132)]
        [InlineData("4", "1", 4.439, 0.97)]
        [InlineData("4", "2", 48.113, 22.807)]
        public void UnderDimjust3And4_DimtixKeepsTheWordsWhereTheFitPutsThem(
            string just,
            string tmove,
            double radius,
            double along
        )
        {
            CadCommandSession session = InArial(
                ("DIMJUST", just),
                ("DIMTMOVE", tmove),
                ("DIMTIX", "1"),
                ("DIMTIH", "1"),
                ("DIMTOH", "1")
            );

            var (made, at) = Picked(session, "DIMRADIUS", radius, 0, 0.6 * radius);

            Assert.Equal(along, at(Words(made).Location), 2);
        }

        [Theory]
        [InlineData("DIMDIAMETER", "3", 3.2, -0.7, 0.7)]
        [InlineData("DIMDIAMETER", "4", 6, -3.5, -3.202)]
        public void UnderDimjust3And4_ADiameterThatHoldsItsArrowheadsKeepsThemIn(
            string command,
            string just,
            double radius,
            double from,
            double to
        )
        {
            CadCommandSession session = InArial(("DIMJUST", just), ("DIMATFIT", "2"), ("DIMTIH", "1"), ("DIMTOH", "1"));

            var (made, at) = Picked(session, command, radius, 38, 0.5 * radius);

            Spans(made, at, from, to);
            Assert.DoesNotContain(Lines(made), l =>
                Math.Max(Math.Abs(at(l.StartPoint)), Math.Abs(at(l.EndPoint))) > radius + 1e-3
            );
        }

        [Theory]
        [InlineData("1", "0", 2)]
        [InlineData("0", "1", 1)]
        public void UnderDimjust1_Dimsd2TakesTheArrowheadsLineAndDimsd1Nothing(string sd1, string sd2, int lines)
        {
            CadCommandSession session = InArial(("DIMJUST", "1"), ("DIMATFIT", "1"), ("DIMSD1", sd1), ("DIMSD2", sd2));

            var (made, at) = Picked(session, "DIMRADIUS", 36, 50, 21.6);

            Assert.Equal(lines, Lines(made).Count);
            Assert.Equal(lines - 1, Arrows(made));
            Spans(made, at, 0, 3.125);
        }

        [Theory]
        [InlineData(4, 2)]
        [InlineData(6, 2)]
        [InlineData(3.6, 0)]
        public void UnderDimjust3_ADiametersArrowheadsGoOutOnlyWhereItsWordsLeaveThemNoRoom(double radius, int stubs)
        {
            CadCommandSession session = InArial(("DIMJUST", "3"), ("DIMATFIT", "0"));

            var (made, at) = Picked(session, "DIMDIAMETER", radius, 38, 0.5 * radius);

            Assert.Equal(
                stubs,
                Lines(made).Count(l => Math.Max(Math.Abs(at(l.StartPoint)), Math.Abs(at(l.EndPoint))) > radius + 1e-3)
            );
        }

        [Fact]
        public void UnderDimjust4_DimtixWordsOffTheLineHaveNoLine()
        {
            CadCommandSession session = InArial(("DIMJUST", "4"), ("DIMTIX", "1"), ("DIMTAD", "1"));

            var (made, at) = Picked(session, "DIMRADIUS", 54.763, 190.2, 33.43);

            Assert.Equal(26.132, at(Words(made).Location), 2);
            Assert.Empty(Lines(made));
        }

        [Theory]
        [InlineData("DIMRADIUS", "3", "0", "1", "2", 7.4188, 92.4158, 17.474)]
        [InlineData("DIMDIAMETER", "3", "3", "0", "3", 7.6693, 30, 18.6)]
        public void UnderDimjust3AndDimtmove1AndDimatfit2Or3_WordsPushedPastTheRimHaveNothingToThem(
            string command,
            string just,
            string tad,
            string level,
            string atfit,
            double radius,
            double degrees,
            double put
        )
        {
            CadCommandSession session = InArial(
                ("DIMJUST", just),
                ("DIMTMOVE", "1"),
                ("DIMTAD", tad),
                ("DIMTIH", level),
                ("DIMATFIT", atfit)
            );

            var (made, at) = Picked(session, command, radius, degrees, put);

            Assert.DoesNotContain(Lines(made), l =>
                Math.Max(Math.Abs(at(l.StartPoint)), Math.Abs(at(l.EndPoint))) > radius + 1e-3
            );
        }

        [Fact]
        public void AnArcLengthsLeaderUnderDimtmove1_LandsBeforeTheSymbolOfItsWords()
        {
            CadCommandSession session = InArial(("DIMTAD", "1"), ("DIMTMOVE", "1"));
            var center = P(-21.3279, 0.1557);
            Run(session, "ARC", "C", center, Polar(center, 320.1565, 28.2861), Polar(center, 37.9178, 28.2861));
            Run(session, "DIMARC", Polar(center, 359.0372, 28.2861), P(15.2808, -0.4596));
            string handle = session.Document.ModelSpace.Block.OfType<DxfArcDimension>().Last().Handle;

            Run(session, "DIMTEDIT", new[] { handle }, P(23.421, 10.3676));

            var arc = Entity<DxfArcDimension>(session.Document, handle);
            Assert.Contains(Lines(arc), l => (l.EndPoint - new GeoPoint3(11.478, 10.3676, 0)).Length < 0.01);
        }
    }
}
