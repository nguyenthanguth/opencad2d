using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// STRETCH of angular, radial and diametric dimensions by their definition points, and of a linear one by words put
    /// where it put them itself, as AutoCAD 2021 does it (accoreconsole, each window about one point; the records are its).
    /// </summary>
    public class DimensionStretchByPointsAcadTests
    {
        private static DxfDimension Made(CadCommandSession session, params object[] inputs)
        {
            Run(session, inputs);
            return session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();
        }

        /// <summary>Takes away the circle a dimension was made on: an associative dimension would go back to it.</summary>
        private static void EraseCircle(CadCommandSession session) =>
            Run(
                session,
                "ERASE",
                new[] { session.Document.ModelSpace.Block.OfType<DxfCircle>().Single().Handle },
                Enter
            );

        private static void Stretch(
            CadCommandSession session,
            double x0,
            double y0,
            double x1,
            double y1,
            double dx,
            double dy
        ) => Run(session, "STRETCH", "C", P(x0, y0), P(x1, y1), Enter, P(0, 0), P(dx, dy));

        private static void Near(double x, double y, GeoPoint3 at) =>
            Assert.True(
                System.Math.Abs(at.X - x) < 1E-3 && System.Math.Abs(at.Y - y) < 1E-3,
                $"expected ({x}, {y}), got ({at.X}, {at.Y})"
            );

        private static DxfPoint3AngularDimension Angle(
            CadCommandSession session,
            GeoPoint2 vertex,
            GeoPoint2 first,
            GeoPoint2 second,
            GeoPoint2 arc
        ) => (DxfPoint3AngularDimension)Made(session, "DIMANGULAR", Enter, vertex, first, second, arc);

        [Fact]
        public void TheVertexOfAnAngleMoved_KeepsTheArcThroughItsPoint_AThirdRoundTheNewAngle()
        {
            CadCommandSession session = Session(Blank());
            DxfPoint3AngularDimension angle = Angle(
                session,
                P(14.5740, 14.6901),
                P(6.9862, 59.7066),
                P(-37.6262, 54.8767),
                P(4.5190, 31.8397)
            );
            Run(session, "DIMTEDIT", new[] { angle.Handle }, P(11.7218, 60.4592));

            Stretch(session, -2.1786, 13.6901, 15.5740, 27.8173, 0.0, 24.5969);

            Near(14.5740, 39.2870, angle.CenterPoint);
            Near(6.9862, 59.7066, angle.XLine1Point);
            Near(-37.6262, 54.8767, angle.XLine2Point);
            Near(-4.2550, 63.3463, angle.ArcPoint);
        }

        [Fact]
        public void TheArcOfAnAngleMovedOutOfIt_MeasuresTheRestOfTheTurn()
        {
            CadCommandSession session = Session(Blank());
            DxfPoint3AngularDimension angle = Angle(
                session,
                P(-10.6637, -13.4321),
                P(-55.1889, -3.0461),
                P(-61.1761, -18.3191),
                P(-26.5294, -13.2403)
            );

            Stretch(session, -28.4928, -14.3382, -24.4928, -10.3382, 0.0, -20.5887);

            Near(1.9853, -35.9656, angle.ArcPoint);
            Assert.True(angle.UsingDefaultTextPosition);
        }

        [Fact]
        public void AWindowAboutTheWordsOfAnAngleAlone_MovesNothing()
        {
            CadCommandSession session = Session(Blank());
            DxfPoint3AngularDimension angle = Angle(session, P(0, 0), P(40, 0), P(0, 40), P(20, 20));
            Run(session, "DIMTEDIT", new[] { angle.Handle }, P(30, 30));
            GeoPoint3 words = angle.TextPosition;

            Stretch(session, 28, 28, 32, 32, 5, 7);

            Near(words.X, words.Y, angle.TextPosition);
            Near(0, 0, angle.CenterPoint);
            Near(40, 0, angle.XLine1Point);
        }

        [Fact]
        public void TheCentreOfARadiusAlone_KeepsTheRadius()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "CIRCLE", P(-20.7415, -17.4620), "6.5332");
            var radius = (DxfRadialDimension)Made(session, "DIMRADIUS", P(-27.0465, -19.1738), P(-29.2965, -19.7847));
            EraseCircle(session);

            Stretch(session, -22.7415, -19.4620, -18.7415, -15.4620, -8.0445, -2.1527);

            Near(-28.7860, -19.6147, radius.Center);
            Near(-35.0846, -21.3496, radius.ChordPoint);
        }

        [Fact]
        public void TheFarEndOfADiameterAlone_TakesTheNearOneTheOtherWayAboutTheSameMiddle()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "CIRCLE", P(7.8885, 7.4988), "17.6165");
            var diameter = (DxfDiametricDimension)Made(
                session,
                "DIMDIAMETER",
                P(-9.0000, 12.5110),
                P(-1.9750, 10.4259)
            );

            Stretch(session, 22.7771, 0.4871, 26.7771, 4.4871, -24.5137, 0.0);

            Near(0.2634, 2.4870, diameter.FarChordPoint);
            Near(15.5136, 12.5106, diameter.ChordPoint);
        }

        [Fact]
        public void AWindowAboutTheDefaultWordsOfALinearDimension_PutsThemThereAndRunsTheLineThroughThem()
        {
            CadCommandSession session = Session(Blank());
            var linear = (DxfRotatedDimension)Made(session, "DIMLINEAR", P(0, 0), P(40, 0), P(20, 10));
            GeoPoint3 words = linear.DimBlock.OfType<DxfMText>().Single().Location;

            Stretch(session, words.X - 0.1, words.Y - 0.1, words.X + 0.1, words.Y + 0.1, 0, 5);

            Assert.False(linear.UsingDefaultTextPosition);
            Near(words.X, words.Y + 5, linear.TextPosition);
            Near(40, words.Y + 5, linear.DimLinePoint);
        }
    }
}
