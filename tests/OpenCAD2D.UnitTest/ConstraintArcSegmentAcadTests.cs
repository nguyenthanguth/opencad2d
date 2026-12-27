using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Constraints on an arc segment of a polyline, of ellipses, and what MOVE and STRETCH take along, with the numbers
    /// AutoCAD 2021 came to (accoreconsole, 2026-12-28). The polyline with an arc is (100, 0), an arc of bulge 0.5 to
    /// (140, 30), then (170, 0).
    /// </summary>
    public sealed class ConstraintArcSegmentAcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadDocument, CadCommandSession) Start()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return (document, session);
        }

        private static T Add<T>(CadDocument document, T entity)
            where T : DxfEntity
        {
            document.Database.ModelSpace.AppendEntity(entity);
            return entity;
        }

        private static DxfPolyline Arc(CadDocument document, double bulge = 0.5)
        {
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, P(100, 0), bulge, 0, 0);
            polyline.AddVertexAt(1, P(140, 30), 0.0, 0, 0);
            polyline.AddVertexAt(2, P(170, 0), 0.0, 0, 0);
            return Add(document, polyline);
        }

        private static DxfCircle Circle(CadDocument document, double x, double y, double radius) =>
            Add(document, new DxfCircle(new GeoPoint3(x, y, 0), GeoVector3.ZAxis, radius));

        private static DxfLine Line(CadDocument document, double x0, double y0, double x1, double y1) =>
            Add(document, new DxfLine(new GeoPoint3(x0, y0, 0), new GeoPoint3(x1, y1, 0)));

        private static DxfEllipse Ellipse(CadDocument document) =>
            Add(
                document,
                new DxfEllipse(
                    new GeoPoint3(0, 0, 0),
                    GeoVector3.ZAxis,
                    new GeoVector3(30, 0, 0),
                    0.5,
                    0.0,
                    2.0 * Math.PI
                )
            );

        // The middle of the arc, a quarter of its chord in from an end, and a point on the circle of 20 about (0, 0).
        private static readonly GeoPoint2 OnArc = P(115.0, 1.5);

        private static GeoPoint2 ArcPoint(DxfPolyline polyline)
        {
            GeoPoint3 at = polyline.GetPointAtParameter(0.3);
            return P(at.X, at.Y);
        }

        private static readonly GeoPoint2 OnCircle = P(17.3205, 10.0);

        private static void At(double x, double y, GeoPoint2 actual) => Near(P(x, y), actual, 2E-3);

        private static int Count(CadDocument document) =>
            CadConstraints.Open(document, document.ModelSpace).Set.Geometric.Count;

        [Fact]
        public void TangentOfACircleAndThenAnArcSegment_MovesTheArcWithItsRadius()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Arc(document);
            Circle(document, 0, 0, 20);
            Run(session, "GCTANGENT", OnCircle, ArcPoint(polyline));

            Assert.Equal(1, Count(document));
            At(40.6546, -16.3711, polyline.GetPoint2dAt(0));
            At(80.6546, 13.6289, polyline.GetPoint2dAt(1));
            At(170, 0, polyline.GetPoint2dAt(2));
            Assert.Equal(0.5, polyline.GetBulgeAt(0), 6);
        }

        [Fact]
        public void TangentOfAnArcSegmentAndThenALine_MovesTheLine()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Arc(document);
            DxfLine line = Line(document, 80, -60, 150, -20);
            Run(session, "GCTANGENT", ArcPoint(polyline), P(115, -40));

            Assert.Equal(1, Count(document));
            At(63.8120, -31.6711, P(line.StartPoint.X, line.StartPoint.Y));
            At(133.8120, 8.3289, P(line.EndPoint.X, line.EndPoint.Y));
        }

        [Fact]
        public void EqualRadiusOfAnArcAndThenAnArcSegment_GrowsTheSegmentAboutItsCentre()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Arc(document);
            Add(document, new DxfArc(new GeoPoint3(40, 80, 0), 15.0, 0.0, 2.0 * Math.PI / 3.0));
            Run(session, "GCEQUAL", P(47.5, 92.9904), ArcPoint(polyline));

            Assert.Equal(1, Count(document));
            At(104.55, 15.6, polyline.GetPoint2dAt(0));
            At(123.75, 30.0, polyline.GetPoint2dAt(1));
        }

        [Fact]
        public void AFixedArcSegment_StaysAndTheCircleComesToIt()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Arc(document);
            DxfCircle circle = Circle(document, 0, 0, 20);
            Run(session, "GCFIX", "O", ArcPoint(polyline));
            Run(session, "GCTANGENT", ArcPoint(polyline), OnCircle);

            Assert.Equal(2, Count(document));
            At(59.3454, 16.3711, P(circle.Center.X, circle.Center.Y));
            At(100, 0, polyline.GetPoint2dAt(0));
        }

        [Fact]
        public void TheConstraintOfAnArcSegment_IsReadAgainAndFollowsTheCircleMoved()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Arc(document);
            DxfCircle circle = Circle(document, 0, 0, 20);
            Run(session, "GCTANGENT", ArcPoint(polyline), OnCircle);

            // Read again from its own text.
            CadDocument read = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "read.dxf");
            Assert.Null(CadConstraints.Open(read, read.ModelSpace).Set.Refusal);
            Assert.Equal(1, Count(read));
            Run(Session(read), "MOVE", new[] { circle.Handle }, Enter, P(0, 0), P(7, -9));

            var moved = Entity<DxfPolyline>(read, polyline.Handle);
            At(102.8102, 1.4996, moved.GetPoint2dAt(0));
            At(142.8102, 31.4996, moved.GetPoint2dAt(1));
            Assert.Equal(1, Count(read));
        }

        [Fact]
        public void UndoAndRedoOfATangentOfAnArcSegment_PutTheBulgeAndTheConstraintBack()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Arc(document);
            Circle(document, 0, 0, 20);
            Run(session, "GCTANGENT", OnCircle, ArcPoint(polyline));

            Assert.True(document.Undo());
            Assert.Equal(0, Count(document));
            At(100, 0, Entity<DxfPolyline>(document, polyline.Handle).GetPoint2dAt(0));
            Assert.True(document.Redo());
            Assert.Equal(1, Count(document));
            At(40.6546, -16.3711, Entity<DxfPolyline>(document, polyline.Handle).GetPoint2dAt(0));
            AssertReopens(document);
        }

        [Fact]
        public void ACircleErased_TakesOnlyItsOwnTangentOfAnArcSegment()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Arc(document);
            DxfCircle circle = Circle(document, 0, 0, 20);
            Line(document, 80, -60, 150, -20);
            Run(session, "GCTANGENT", ArcPoint(polyline), OnCircle);
            Run(session, "GCTANGENT", ArcPoint(polyline), P(115, -40));
            Assert.Equal(2, Count(document));

            Run(session, "ERASE", new[] { circle.Handle }, Enter);

            Assert.Equal(1, Count(document));
        }

        [Fact]
        public void AnEllipseFixed_StaysAndTheLineComesToIt()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine line = Line(document, 80, -60, 150, -20);
            DxfEllipse ellipse = Ellipse(document);
            GeoPoint3 on = ellipse.GetPointAtParameter(0.74 * Math.PI);
            Run(session, "GCFIX", "O", P(on.X, on.Y));
            Run(session, "GCTANGENT", P(105.9, -45.2), P(on.X, on.Y));

            Assert.Equal(2, Count(document));
            At(44.2740, 2.5205, P(line.StartPoint.X, line.StartPoint.Y));
            At(114.2740, 42.5205, P(line.EndPoint.X, line.EndPoint.Y));
            At(0, 0, P(ellipse.Center.X, ellipse.Center.Y));
        }

        [Fact]
        public void ConcentricOfACircleAndThenAnEllipse_MovesTheEllipseBodily()
        {
            (CadDocument document, CadCommandSession session) = Start();
            Circle(document, 100, 10, 30);
            DxfEllipse ellipse = Ellipse(document);
            GeoPoint3 on = ellipse.GetPointAtParameter(0.74 * Math.PI);
            Run(session, "GCCONCENTRIC", P(79.5403, 31.9402), P(on.X, on.Y));

            At(100, 10, P(ellipse.Center.X, ellipse.Center.Y));
            At(30, 0, P(ellipse.MajorAxis.X, ellipse.MajorAxis.Y));
        }

        [Fact]
        public void ThreeCirclesMadeTangentInARing_CloseAsAutoCadClosesThem()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfCircle one = Circle(document, 0, 0, 20);
            DxfCircle two = Circle(document, 100, 10, 30);
            DxfCircle three = Circle(document, 40, 80, 10);
            Run(session, "GCTANGENT", P(-20, 0), P(130, 10));
            Run(session, "GCTANGENT", Rim(two), Rim(three));
            Run(session, "GCTANGENT", Rim(three), Rim(one));

            At(23.3936, 23.4175, P(one.Center.X, one.Center.Y));
            At(72.8947, 16.3717, P(two.Center.X, two.Center.Y));
            At(44.596, 44.6415, P(three.Center.X, three.Center.Y));

            GeoPoint2 Rim(DxfCircle c) => P(c.Center.X, c.Center.Y - c.Radius);
        }

        [Fact]
        public void AMovedLine_TakesTheLinesJoinedToItAndTheCircleTouchingThem()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine first = Line(document, 0, 0, 60, 10);
            DxfLine second = Line(document, 60, 10, 90, 55);
            DxfCircle circle = Circle(document, 120, 55, 30);
            Run(session, "GCCOINCIDENT", P(48, 8), P(66, 19));
            Run(session, "GCTANGENT", P(78, 37), P(90, 55));
            double x = circle.Center.X;
            double y = circle.Center.Y;

            Run(session, "MOVE", new[] { first.Handle }, Enter, P(0, 0), P(5, -6));

            At(65, 4, P(second.StartPoint.X, second.StartPoint.Y));
            At(95, 49, P(second.EndPoint.X, second.EndPoint.Y));
            At(x + 5, y - 6, P(circle.Center.X, circle.Center.Y));
        }

        [Fact]
        public void AStretchedEndOfALevelLine_KeepsTheLengthItWasStretchedTo()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine line = Line(document, 20, 30, 90, 30);
            Run(session, "GCHORIZONTAL", P(55, 30));

            Run(session, "STRETCH", "C", P(89, 29), P(91, 31), Enter, P(0, 0), P(4, 7));

            At(19.6697, 37, P(line.StartPoint.X, line.StartPoint.Y));
            At(94, 37, P(line.EndPoint.X, line.EndPoint.Y));
        }

        [Fact]
        public void AStretchedEndJoinedToAnotherLine_TurnsThatLineWithItsLength()
        {
            (CadDocument document, CadCommandSession session) = Start();
            Line(document, 20, 30, 90, 30);
            DxfLine other = Line(document, 90, 30, 150, 40);
            Run(session, "GCCOINCIDENT", P(76, 30), P(102, 32));
            Run(session, "GCHORIZONTAL", P(55, 30));
            double length = other.StartPoint.DistanceTo(other.EndPoint);

            Run(session, "STRETCH", "C", P(19, 29), P(21, 31), Enter, P(0, 0), P(4, 7));

            Assert.Equal(length, other.StartPoint.DistanceTo(other.EndPoint), 4);
        }
    }
}
