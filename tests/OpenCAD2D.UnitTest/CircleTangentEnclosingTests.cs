using System;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// CIRCLE Ttr and CIRCLE 3P with Tan, where the circle drawn encloses a circle it touches (fix3-fb3a, CMD-10 and CMD-11): the
    /// circle that goes round three circles of 10 about (0, 0), (40, 0) and (20, 34.641) is of radius 33.094, where the circle
    /// between them, of 13.094, was all that was found. Where several circles touch, the one drawn is that whose points of
    /// touching lie the least squared distance from the picks in all. Every centre and radius is AutoCAD 2021's (accoreconsole,
    /// 2026-12-19, the same picks, each given as an angle round the circle it is on). Parallel lines 20 apart with a radius of 10
    /// are no circle in AutoCAD ("Circle does not exist."), and none here. FILLET, which AutoCAD takes only outside or inside the
    /// shapes, is left as it was. Millimetres.
    /// </summary>
    public sealed class CircleTangentEnclosingTests
    {
        private static readonly GeoPoint2 Top = new GeoPoint2(20, 34.641016151377546);

        private static GeoPoint2 Rim(GeoPoint2 centre, double radius, double degrees) =>
            P(
                centre.X + radius * Math.Cos(degrees * Math.PI / 180.0),
                centre.Y + radius * Math.Sin(degrees * Math.PI / 180.0)
            );

        private static CadDocument ThreeCircles(out CadCommandSession session)
        {
            CadDocument document = Blank();
            session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "CIRCLE", P(0, 0), "10", "CIRCLE", P(40, 0), "10", "CIRCLE", Top, "10");
            return document;
        }

        private static CadDocument TwoCircles(out CadCommandSession session)
        {
            CadDocument document = Blank();
            session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "CIRCLE", P(0, 0), "10", "CIRCLE", P(30, 0), "10");
            return document;
        }

        private static DxfCircle Made(CadDocument document, int existing) =>
            All<DxfCircle>(document.ModelSpace).Skip(existing).Single();

        [Theory]
        [InlineData(30, 150, 270, 20, 11.547005, 13.094011)]
        [InlineData(210, 330, 90, 20, 11.547005, 33.094011)]
        [InlineData(200, 330, 100, 20, 11.547005, 33.094011)]
        [InlineData(250, 30, 95, 20, 11.547005, 33.094011)]
        [InlineData(100, 20, 200, 20, -6.339746, 30.980762)]
        [InlineData(-60, -120, 90, 4.509619, 20.490381, 30.980762)]
        public void TanTanTan_OfThreeCircles_IsTheCircleAutoCadDrawsForThePicks(
            double a,
            double b,
            double c,
            double cx,
            double cy,
            double radius
        )
        {
            CadDocument document = ThreeCircles(out CadCommandSession session);

            Run(
                session,
                "CIRCLE",
                "3P",
                "_tan",
                Rim(P(0, 0), 10, a),
                "_tan",
                Rim(P(40, 0), 10, b),
                "_tan",
                Rim(Top, 10, c)
            );

            DxfCircle circle = Made(document, 3);
            Near(new GeoPoint3(cx, cy, 0), circle.Center, 1E-5);
            Assert.Equal(radius, circle.Radius, 5);
        }

        [Theory]
        [InlineData(175, 10, 30, 15, -13.228757)]
        [InlineData(20, 170, 30, -5, -19.364917)]
        [InlineData(-30, -100, 30, 15, -37.080992)]
        [InlineData(100, 50, 30, 15, -13.228757)]
        [InlineData(175, 10, 20, 28.333333, -9.860133)]
        [InlineData(-10, 200, 12, 15, -16.093477)]
        public void TtrOfTwoCircles_WithARadiusPastTheirs_IsTheCircleAutoCadDrawsForThePicks(
            double a,
            double b,
            double radius,
            double cx,
            double cy
        )
        {
            CadDocument document = TwoCircles(out CadCommandSession session);

            Run(
                session,
                "CIRCLE",
                "T",
                Rim(P(0, 0), 10, a),
                Rim(P(30, 0), 10, b),
                radius.ToString(CultureInfo.InvariantCulture)
            );

            DxfCircle circle = Made(document, 2);
            Near(new GeoPoint3(cx, cy, 0), circle.Center, 1E-5);
            Assert.Equal(radius, circle.Radius, 9);
        }

        [Theory]
        [InlineData(30, 80, 6.437197)]
        [InlineData(-120, -100, -6.437197)]
        public void TtrOfACircleInsideAnother_WithARadiusPastTheInnerOne_EnclosesTheInnerOne(
            double a,
            double b,
            double cy
        )
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "CIRCLE", P(0, 0), "5", "CIRCLE", P(2, 0), "20");

            // About (0, 0) of 5 and (2, 0) of 20, radius 13: 8 from the first (round it), 7 from the second (inside it).
            Run(session, "CIRCLE", "T", Rim(P(0, 0), 5, a), Rim(P(2, 0), 20, b), "13");

            DxfCircle circle = Made(document, 2);
            Near(new GeoPoint3(4.75, cy, 0), circle.Center, 1E-5);
            Assert.Equal(13.0, circle.Radius, 9);
        }

        [Fact]
        public void TtrOfTwoLinesTwiceTheRadiusApart_IsNoCircle_AsInAutoCad()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(100, 0), Enter, "LINE", P(0, 20), P(100, 20), Enter);

            Run(session, "CIRCLE", "T", P(30, 0), P(70, 20), "10");

            Assert.Empty(All<DxfCircle>(document.ModelSpace));
            Assert.Contains("Circle does not exist.", session.History);
        }

        [Fact]
        public void FilletOfTwoCircles_WithARadiusPastTheirs_StillTouchesThemOutside()
        {
            CadDocument document = TwoCircles(out CadCommandSession session);

            Run(session, "FILLET", "R", "30", "FILLET", P(-10, 0), P(40, 0));

            DxfArc arc = All<DxfArc>(document.ModelSpace).Single();
            // AutoCAD 2021 draws this one (15, -37.0810) of 30 for these picks, outside both circles.
            Near(new GeoPoint3(15, -37.080992, 0), arc.Center, 1E-5);
            Assert.Equal(30.0, arc.Radius, 9);
        }
    }
}
