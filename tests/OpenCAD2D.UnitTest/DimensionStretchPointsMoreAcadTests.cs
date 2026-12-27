using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// STRETCH of an arc length, a jogged radius and a 2-line angle by one of their points, as AutoCAD 2021 writes their
    /// records.
    /// </summary>
    public class DimensionStretchPointsMoreAcadTests
    {
        private static DxfDimension Last(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfDimension>().Last(d => !d.IsErased);

        private static void Stretch(CadCommandSession session, GeoPoint3 at, double dx, double dy) =>
            Run(
                session,
                "STRETCH",
                "C",
                P(at.X - 0.3, at.Y - 0.3),
                P(at.X + 0.3, at.Y + 0.3),
                Enter,
                P(0, 0),
                P(dx, dy)
            );

        private static (CadDocument Document, CadCommandSession Session) Drawing()
        {
            CadDocument document = Blank();
            StandardCurrent(document.Database);
            return (document, Session(document));
        }

        private static void Near(GeoPoint3 expected, GeoPoint3 actual)
        {
            Assert.InRange(actual.X, expected.X - 1E-2, expected.X + 1E-2);
            Assert.InRange(actual.Y, expected.Y - 1E-2, expected.Y + 1E-2);
        }

        [Fact]
        public void AnArcLengthHasItsStretchedEndMovedAndItsArcPointAThirdRound()
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            var center = new GeoPoint2(-13.3813, 17.9312);
            double radius = 36.9718;
            GeoPoint2 At(double degrees, double out_) =>
                P(
                    center.X + out_ * Math.Cos(degrees * Math.PI / 180.0),
                    center.Y + out_ * Math.Sin(degrees * Math.PI / 180.0)
                );
            Run(session, "ARC", "C", center, At(354.0856, radius), At(115.9987, radius));
            DxfArc arc = document.ModelSpace.Block.OfType<DxfArc>().Last();
            Run(session, "DIMARC", At(55.042, radius), P(14.2809, 57.49));
            Run(session, "ERASE", new[] { arc.Handle }, Enter);
            var made = (DxfArcDimension)Last(document);
            GeoPoint3 end = made.XLine1Point;

            Stretch(session, end, -5.9737, 1.4113);

            var moved = (DxfArcDimension)Last(document);
            Near(new GeoPoint3(17.42, 15.5328, 0), moved.XLine1Point);
            Near(new GeoPoint3(25.8258, 46.1022, 0), moved.ArcPoint);
        }

        [Fact]
        public void ATwoLineAngleStretchedByALineHasItsArcPointAThirdFromTheSecondLine()
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            Run(session, "LINE", P(13.1355, -4.7405), P(2.7344, 21.3892), Enter);
            string one = document.ModelSpace.Block.OfType<DxfLine>().Last().Handle;
            Run(session, "LINE", P(15.5964, -26.3127), P(11.3472, -54.1135), Enter);
            string two = document.ModelSpace.Block.OfType<DxfLine>().Last().Handle;
            Run(session, "DIMANGULAR", new[] { one }, new[] { two }, P(-9.6777, -23.1524));
            Run(session, "ERASE", new[] { one, two }, Enter);
            var made = (DxfLineAngularDimension2)Last(document);

            Stretch(session, new GeoPoint3(13.1355, -4.7405, 0), -5.8348, -2.8645);

            var moved = (DxfLineAngularDimension2)Last(document);
            Near(new GeoPoint3(-25.7649, -23.8776, 0), moved.ArcPoint);
        }

        [Fact]
        public void AJoggedRadiusStretchedByItsDrawnCentreHasItsJogHalfwayToTheChordPoint()
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            Run(session, "CIRCLE", P(-19.2303, -17.2656), "31.7351");
            DxfCircle circle = document.ModelSpace.Block.OfType<DxfCircle>().Last();
            Run(
                session,
                "DIMJOGGED",
                new[] { circle.Handle },
                P(-17.4163, -26.5956),
                P(-6.9477, -42.7049),
                P(-12.2771, -32.3822)
            );
            Run(session, "ERASE", new[] { circle.Handle }, Enter);
            var made = (DxfRadialDimensionLarge)Last(document);

            Stretch(session, made.OverrideCenter, 4.1119, -0.0105);

            var moved = (DxfRadialDimensionLarge)Last(document);
            Near(new GeoPoint3(-13.3044, -26.6061, 0), moved.OverrideCenter);
            Near(
                new GeoPoint3(
                    (moved.OverrideCenter.X + moved.ChordPoint.X) / 2.0,
                    (moved.OverrideCenter.Y + moved.ChordPoint.Y) / 2.0,
                    0
                ),
                moved.JogPoint
            );
        }
    }
}
