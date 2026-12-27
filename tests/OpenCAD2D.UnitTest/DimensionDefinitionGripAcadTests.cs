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
    /// The grips of the definition points of dimensions and DIMLINEAR of a picked line, as AutoCAD 2021 does them
    /// (accoreconsole, 2026-12-28).
    /// </summary>
    public sealed class DimensionDefinitionGripAcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static T Last<T>(CadDocument document)
            where T : DxfEntity => document.ModelSpace.Block.OfType<T>().Last(e => !e.IsErased);

        private static GeoPoint2 Flat(GeoPoint3 p) => new GeoPoint2(p.X, p.Y);

        private static void Near(double x, double y, GeoPoint3 at, double within = 2e-3)
        {
            Assert.InRange(at.X, x - within, x + within);
            Assert.InRange(at.Y, y - within, y + within);
        }

        // The grip at a point dragged to another.
        private static void Drag(CadDocument document, DxfDimension dimension, GeoPoint2 from, GeoPoint2 to)
        {
            IReadOnlyList<CadGrip> grips = CadGrips.Of(dimension);
            int at = Enumerable.Range(0, grips.Count).OrderBy(i => (grips[i].Point - from).Length).First();
            Assert.True((grips[at].Point - from).Length < 0.01, "no grip at " + from);
            Assert.True(CadGrips.Drag(document, dimension.Handle, at, to).Succeeded);
        }

        private static (CadDocument, DxfPoint3AngularDimension) Angle()
        {
            CadDocument document = Blank();
            Run(Session(document), "DIMANGULAR", Enter, P(0, 0), P(40, 0), P(20, 30), P(20, 10));
            return (document, Last<DxfPoint3AngularDimension>(document));
        }

        [Theory]
        // An extension line's origin.
        [InlineData(40, 0, 33, 4, 20.525, 8.872)]
        // The vertex.
        [InlineData(0, 0, 33, 4, 20.861, 2.338)]
        public void AnAngleWithADefinitionPointDragged_HasItsArcPointAThirdRound(
            double fromX,
            double fromY,
            double toX,
            double toY,
            double x,
            double y
        )
        {
            (CadDocument document, DxfPoint3AngularDimension angle) = Angle();

            Drag(document, angle, P(fromX, fromY), P(toX, toY));

            Near(x, y, angle.ArcPoint);
        }

        [Fact]
        public void AnAngleWithItsArcDragged_HasItsArcPointAThirdRound()
        {
            (CadDocument document, DxfPoint3AngularDimension angle) = Angle();

            Drag(document, angle, Flat(angle.ArcPoint), P(-12, 22));

            Near(-23.159, 9.574, angle.ArcPoint);
        }

        [Fact]
        public void AnAngleOfTwoLinesWithAnEndDragged_HasItsArcPointAThirdRound()
        {
            CadDocument document = Blank();
            CadCommandSession session = Run(Session(document), "LINE", P(10, 0), P(40, 0), Enter);
            string one = Last<DxfLine>(document).Handle;
            Run(session, "LINE", P(8, 6), P(32, 24), Enter);
            Run(session, "DIMANGULAR", new[] { one }, new[] { Last<DxfLine>(document).Handle }, P(20, 7));
            DxfLineAngularDimension2 angle = Last<DxfLineAngularDimension2>(document);

            Drag(document, angle, P(8, 6), P(33, 4));

            Near(26.178, 11.278, angle.ArcPoint);
        }

        private static (CadDocument, DxfArcDimension) ArcLength()
        {
            CadDocument document = Blank();
            GeoPoint2 At(double degrees) =>
                P(30 * Math.Cos(degrees * Math.PI / 180.0), 30 * Math.Sin(degrees * Math.PI / 180.0));
            CadCommandSession session = Run(Session(document), "ARC", "C", P(0, 0), At(20), At(100));
            Run(session, "DIMARC", At(60), P(25, 30));
            Run(session, "ERASE", new[] { Last<DxfArc>(document).Handle }, Enter);
            return (document, Last<DxfArcDimension>(document));
        }

        [Theory]
        // The first origin, the second, the arc.
        [InlineData(0, 33, 4, 30.798, 24.011)]
        [InlineData(1, 33, 4, -27.919, 27.305)]
        [InlineData(2, 33, 4, -32.346, -7.666)]
        public void AnArcLengthWithAGripDragged_HasItsArcPointAThirdRound(
            int grip,
            double toX,
            double toY,
            double x,
            double y
        )
        {
            (CadDocument document, DxfArcDimension arc) = ArcLength();
            GeoPoint3[] points = { arc.XLine1Point, arc.XLine2Point, arc.ArcPoint };

            Drag(document, arc, Flat(points[grip]), P(toX, toY));

            Near(x, y, arc.ArcPoint);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RadialWordsDraggedInside_AreRecordedOnTheLine(bool diameter)
        {
            CadDocument document = Blank();
            CadCommandSession session = Run(Session(document), "CIRCLE", P(0, 0), "20");
            Run(session, diameter ? "DIMDIAMETER" : "DIMRADIUS", P(17.3205, 10), P(30, 18));
            DxfDimension dimension = Last<DxfDimension>(document);
            int words = CadGrips.Of(dimension).Count - 1;

            // Past where the words fit: they are drawn short of the point, and recorded there, on the line.
            Assert.True(CadGrips.Drag(document, dimension.Handle, words, P(14, 4)).Succeeded);

            GeoPoint2 chord = Flat(
                diameter ? ((DxfDiametricDimension)dimension).ChordPoint : ((DxfRadialDimension)dimension).ChordPoint
            );
            GeoVector2 along = (chord - P(0, 0)) / 20.0;
            GeoVector2 recorded = Flat(dimension.TextPosition) - P(0, 0);
            GeoVector2 drawn = Flat(dimension.DimBlock.OfType<DxfMText>().Single(t => !t.IsErased).Location) - P(0, 0);

            Assert.InRange(recorded.X * along.Y - recorded.Y * along.X, -1e-6, 1e-6);
            double reach = recorded.X * along.X + recorded.Y * along.Y;
            Assert.InRange(reach - (drawn.X * along.X + drawn.Y * along.Y), -1e-6, 1e-6);
        }

        [Fact]
        public void OrdinateWordsDraggedToTheOtherSide_TakeTheLeaderTowardThem()
        {
            CadDocument document = Blank();
            Run(Session(document), "DIMORDINATE", P(10, 10), P(16, 30));
            DxfOrdinateDimension ordinate = Last<DxfOrdinateDimension>(document);
            int words = CadGrips.Of(ordinate).Count - 1;

            Assert.True(CadGrips.Drag(document, ordinate.Handle, words, P(3, 2)).Succeeded);

            // Below the point now: the leader runs down to the words and ends short of them.
            Assert.True(ordinate.LeaderEndPoint.Y > 2.0 && ordinate.LeaderEndPoint.Y < 10.0);
            Assert.All(ordinate.DimBlock.OfType<DxfLine>().Where(l => !l.IsErased), l =>
                Assert.True(Math.Max(l.StartPoint.Y, l.EndPoint.Y) <= 10.0)
            );
        }

        [Fact]
        public void TheOriginOfAnOrdinateWithPlacedWordsDraggedPastThem_TurnsTheLeader()
        {
            CadDocument document = Blank();
            CadCommandSession session = Run(Session(document), "DIMORDINATE", P(10, 10), P(16, 30));
            DxfOrdinateDimension ordinate = Last<DxfOrdinateDimension>(document);
            Run(session, "DIMTEDIT", new[] { ordinate.Handle }, P(16, 30));
            ordinate = Last<DxfOrdinateDimension>(document);

            Drag(document, ordinate, P(10, 10), P(10, 45));

            // The words at (16, 30) stand below the point now: the leader ends between the two, above them.
            Assert.True(ordinate.LeaderEndPoint.Y > ordinate.TextPosition.Y);
            Assert.True(ordinate.LeaderEndPoint.Y < 45.0);
        }

        [Fact]
        public void TheCentreDrawnOfAJoggedRadiusDragged_PutsTheJogHalfWayToTheRim()
        {
            CadDocument document = Blank();
            CadCommandSession session = Run(Session(document), "CIRCLE", P(0, 0), "30");
            Run(session, "DIMJOGGED", new[] { Last<DxfCircle>(document).Handle }, P(4, 14), P(20, 12), P(12, 8));
            DxfRadialDimensionLarge jogged = Last<DxfRadialDimensionLarge>(document);

            Drag(document, jogged, Flat(jogged.OverrideCenter), P(-12, 22));

            GeoVector2 along = (Flat(jogged.ChordPoint) - P(0, 0)) / 30.0;
            double Reach(GeoPoint3 p) => p.X * along.X + p.Y * along.Y;
            Assert.InRange(Reach(jogged.JogPoint) - (Reach(jogged.OverrideCenter) + 30.0) / 2.0, -1e-6, 1e-6);
        }

        [Theory]
        [InlineData(0.1, 0, 40)]
        [InlineData(0.5, 0, 40)]
        [InlineData(0.9, 40, 0)]
        public void DimlinearOfAPickedLine_StartsAtTheEndNearerThePick(double pick, double first, double second)
        {
            CadDocument document = Blank();
            CadCommandSession session = Run(Session(document), "LINE", P(0, 0), P(40, 0), Enter);
            Run(session, "DIMLINEAR", Enter, P(40 * pick, 0), P(20, 8));

            DxfRotatedDimension dimension = Last<DxfRotatedDimension>(document);

            Near(first, 0, dimension.XLine1Point);
            Near(second, 0, dimension.XLine2Point);
        }
    }
}
