using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Dimensions AutoCAD 2021 tied to a POLYLINE drawn as one (PLINETYPE 0): each reference names the polyline and the vertex
    /// its segment starts at, as a 3D polyline's does. The polyline is (0,0) (20,30) (50,10) arc to (70,40) (90,0), and the
    /// points asserted are AutoCAD's (accoreconsole).
    /// </summary>
    public sealed class DimensionHeavyTieTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadCommandSession, string) Start()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "PLINETYPE", "0");
            Run(session, "PLINE", P(0, 0), P(20, 30), P(50, 10), "A", P(70, 40), "L", P(90, 0), Enter);
            DxfEntity made = document.ModelSpace.Block.Last(e => !e.IsErased);
            Assert.IsType<DxfPolyline2d>(made);
            return (session, made.Handle);
        }

        /// <summary>A dimension tied as AutoCAD ties it: each end to the end of the segment a vertex of the list starts.</summary>
        private static string Tied(CadCommandSession session, string polyline, int from, int to)
        {
            CadDocument document = session.Document;
            var path = Entity<DxfPolyline2d>(document, polyline);
            var vertices = path.ToList();
            DxfOsnapPointRef Reference(int point, int vertex) =>
                CadDimAssociation.OnVertex(
                    point,
                    DxfOsnapType.Endpoint,
                    path.Handle,
                    vertices[vertex].Handle,
                    vertex + 1,
                    1.0,
                    path.VertexPosition(vertices[vertex + 1])
                );

            GeoPoint3 a = path.VertexPosition(vertices[from + 1]);
            GeoPoint3 b = path.VertexPosition(vertices[to + 1]);
            Run(session, "DIMALIGNED", new GeoPoint2(a.X, a.Y), new GeoPoint2(b.X, b.Y), P(45, -20 - 8 * from));
            DxfAlignedDimension made = document.ModelSpace.Block.OfType<DxfAlignedDimension>().Last(d => !d.IsErased);
            CadDimAssociation.SetAssoc(made, new[] { Reference(0, from), Reference(1, to) });
            return made.Handle;
        }

        private static void Points(CadCommandSession session, string handle, double x1, double y1, double x2, double y2)
        {
            var dimension = Entity<DxfAlignedDimension>(session.Document, handle);
            Near(new GeoPoint3(x1, y1, 0), dimension.XLine1Point, 1E-3);
            Near(new GeoPoint3(x2, y2, 0), dimension.XLine2Point, 1E-3);
        }

        private static void Move(CadCommandSession session, string handle, double x, double y) =>
            Run(session, "MOVE", new[] { handle }, Enter, P(0, 0), P(x, y));

        [Fact]
        public void MoveAndStretch_TakeTheTiedPointsAlong()
        {
            (CadCommandSession session, string polyline) = Start();
            string dimension = Tied(session, polyline, 0, 1);

            Move(session, polyline, 1, 2);
            Points(session, dimension, 21, 32, 51, 12);
            Run(session, "U");
            Points(session, dimension, 20, 30, 50, 10);
            Run(session, "REDO");
            Points(session, dimension, 21, 32, 51, 12);
            AssertReopens(session.Document);
        }

        [Fact]
        public void PeditInsert_LeavesEachPointOnTheSegmentOfItsVertex()
        {
            (CadCommandSession session, string polyline) = Start();
            string dimension = Tied(session, polyline, 0, 1);

            Run(session, "PEDIT", new[] { polyline }, "E", "I", P(8, 25), "X", Enter);

            // The first segment ends at the vertex put in; the second vertex's still ends at (50,10).
            Points(session, dimension, 8, 25, 50, 10);
        }

        [Fact]
        public void PeditMoveOfAVertex_TakesTheTiedPointWithIt()
        {
            (CadCommandSession session, string polyline) = Start();
            string dimension = Tied(session, polyline, 0, 1);

            Run(session, "PEDIT", new[] { polyline }, "E", "N", "N", "M", P(52, 6), "X", Enter);

            Points(session, dimension, 20, 30, 52, 6);
            Assert.Equal(2, Entity<DxfAlignedDimension>(session.Document, dimension).DimAssoc.PointReferences.Count);
        }

        [Fact]
        public void PeditSpline_KeepsOnlyTheTieOfTheFirstVertex()
        {
            (CadCommandSession session, string polyline) = Start();
            string dimension = Tied(session, polyline, 0, 1);

            Run(session, "PEDIT", new[] { polyline }, "S", Enter);

            Points(session, dimension, 0, 0, 50, 10);
            Assert.Single(Entity<DxfAlignedDimension>(session.Document, dimension).DimAssoc.PointReferences);
            AssertReopens(session.Document);
        }

        [Fact]
        public void TiesOfASplinedPolylinesVertices_FollowTheCurve()
        {
            (CadCommandSession session, string polyline) = Start();
            Run(session, "PEDIT", new[] { polyline }, "D", "S", Enter);
            string dimension = Tied(session, polyline, 1, 5);

            Move(session, polyline, 1, 2);

            Points(session, dimension, 8.2705, 11.4775, 33.251, 24.1924);
        }

        [Fact]
        public void TiesOfACurveFittedPolyline_FollowTheFit()
        {
            (CadCommandSession session, string polyline) = Start();
            Run(session, "PEDIT", new[] { polyline }, "D", "F", Enter);
            string dimension = Tied(session, polyline, 0, 2);
            var before = Entity<DxfAlignedDimension>(session.Document, dimension);
            (GeoPoint3 a, GeoPoint3 b) = (before.XLine1Point, before.XLine2Point);

            Move(session, polyline, 1, 2);

            Points(session, dimension, a.X + 1, a.Y + 2, b.X + 1, b.Y + 2);
        }

        private static int Ties(CadCommandSession session, string handle) =>
            Entity<DxfAlignedDimension>(session.Document, handle).DimAssoc?.PointReferences.Count ?? 0;

        private static DxfPolyline2d Polyline(CadCommandSession session, double x, double y) =>
            session
                .Document.ModelSpace.Block.OfType<DxfPolyline2d>()
                .Single(p =>
                    !p.IsErased
                    && p.Any(v =>
                        Math.Abs(p.VertexPosition(v).X - x) < 1E-3 && Math.Abs(p.VertexPosition(v).Y - y) < 1E-3
                    )
                );

        [Fact]
        public void BreakAtAPoint_KeepsBothEndsOfTheCutSegmentTied()
        {
            (CadCommandSession session, string polyline) = Start();
            string dimension = Tied(session, polyline, 0, 1);
            string other = Tied(session, polyline, 1, 2);

            Run(session, "BREAK", new[] { polyline }, "F", P(35, 20), "@");

            // AutoCAD 2021 (accoreconsole, BREAK F (35,20) @): the point at (50,10), the end of the cut segment, goes with
            // the piece that starts at the break.
            Assert.Equal(2, Ties(session, dimension));
            Assert.Equal(2, Ties(session, other));
            Points(session, dimension, 20, 30, 50, 10);
            Move(session, Polyline(session, 0, 0).Handle, 1, 2);
            Points(session, dimension, 21, 32, 50, 10);
            Move(session, Polyline(session, 90, 0).Handle, 0, 5);
            Points(session, dimension, 21, 32, 50, 15);
            Points(session, other, 50, 15, 70, 45);
            AssertReopens(session.Document);
        }

        [Fact]
        public void BreakOfAGapUpToAVertex_UntiesTheEndTakenAway()
        {
            (CadCommandSession session, string polyline) = Start();
            string dimension = Tied(session, polyline, 0, 1);

            Run(session, "BREAK", new[] { polyline }, "F", P(35, 20), P(50, 10));

            // The second segment's end went with the gap: the second piece starts there, but the point is tied no more.
            Assert.Equal(1, Ties(session, dimension));
            Move(session, Polyline(session, 90, 0).Handle, 0, 5);
            Points(session, dimension, 20, 30, 50, 10);
        }

        [Fact]
        public void JoinOfAPolylineToThePolyline_DropsEveryTie()
        {
            (CadCommandSession session, string polyline) = Start();
            string dimension = Tied(session, polyline, 0, 1);
            Run(session, "PLINE", P(90, 0), P(110, 30), Enter);
            string other = session.Document.ModelSpace.Block.OfType<DxfPolyline2d>().Last(l => !l.IsErased).Handle;

            Run(session, "JOIN", new[] { polyline }, Enter, new[] { other }, Enter);

            Assert.Equal(0, Ties(session, dimension));
            Move(session, Polyline(session, 0, 0).Handle, 1, 2);
            Points(session, dimension, 20, 30, 50, 10);
            AssertReopens(session.Document);

            // U of the move and of the JOIN gives the ties back.
            Run(session, "U");
            Run(session, "U");
            Assert.Equal(2, Ties(session, dimension));
            Move(session, polyline, 1, 2);
            Points(session, dimension, 21, 32, 51, 12);
        }

        [Fact]
        public void PeditJoinOfALine_KeepsEveryTie()
        {
            (CadCommandSession session, string polyline) = Start();
            string dimension = Tied(session, polyline, 0, 1);
            Run(session, "LINE", P(90, 0), P(110, 30), Enter);
            string line = session.Document.ModelSpace.Block.OfType<DxfLine>().Last(l => !l.IsErased).Handle;

            Run(session, "PEDIT", new[] { polyline }, "J", new[] { line }, Enter, Enter);

            Assert.Equal(2, Ties(session, dimension));
            Move(session, Polyline(session, 0, 0).Handle, 1, 2);
            Points(session, dimension, 21, 32, 51, 12);
            Run(session, "U");
            Run(session, "U");
            Points(session, dimension, 20, 30, 50, 10);
            Move(session, polyline, 1, 2);
            Points(session, dimension, 21, 32, 51, 12);
            AssertReopens(session.Document);
        }

        [Fact]
        public void TrimOfTheStart_KeepsTheTieAtTheEndOfTheCutSegment()
        {
            (CadCommandSession session, string polyline) = Start();
            string dimension = Tied(session, polyline, 1, 2);
            Run(session, "LINE", P(30, -5), P(30, 45), Enter);
            string edge = session.Document.ModelSpace.Block.OfType<DxfLine>().Last(l => !l.IsErased).Handle;

            Run(session, "TRIM", "O", "S", "T", new[] { edge }, Enter, P(5, 7.5), Enter);

            // The segment to (50,10) is cut and its vertex goes with what is left of it: its end stays tied.
            Assert.Equal(2, Ties(session, dimension));
            Move(session, Polyline(session, 90, 0).Handle, 0, 5);
            Points(session, dimension, 50, 15, 70, 45);
        }

        [Fact]
        public void TrimOfTheMiddle_UntiesWhatWasTakenOut()
        {
            (CadCommandSession session, string polyline) = Start();
            string first = Tied(session, polyline, 0, 1);
            string second = Tied(session, polyline, 1, 2);
            Run(session, "LINE", P(30, -5), P(30, 45), Enter);
            Run(session, "LINE", P(62, -5), P(62, 45), Enter);
            string[] edges = session
                .Document.ModelSpace.Block.OfType<DxfLine>()
                .Where(l => !l.IsErased)
                .Select(l => l.Handle)
                .ToArray();

            Run(session, "TRIM", "O", "S", "T", edges, Enter, P(40, 16.666667), Enter);

            // (20,30) ends a segment left whole and (70,40) one too; (50,10) went with the middle.
            Assert.Equal(1, Ties(session, first));
            Assert.Equal(1, Ties(session, second));
            Move(session, Polyline(session, 90, 0).Handle, 0, 5);
            Points(session, second, 50, 10, 70, 45);
            Points(session, first, 20, 30, 50, 10);
        }

        [Fact]
        public void JoinOfALineToThePolyline_KeepsEveryTie()
        {
            (CadCommandSession session, string polyline) = Start();
            string dimension = Tied(session, polyline, 0, 1);
            Run(session, "LINE", P(-10, -10), P(0, 0), Enter);
            string line = session.Document.ModelSpace.Block.OfType<DxfLine>().Last(l => !l.IsErased).Handle;

            Run(session, "JOIN", new[] { polyline }, Enter, new[] { line }, Enter);

            Assert.Equal(2, Ties(session, dimension));
            Move(session, Polyline(session, 90, 0).Handle, 1, 2);
            Points(session, dimension, 21, 32, 51, 12);
            AssertReopens(session.Document);
        }

        [Fact]
        public void CopyOfThePolylineAndItsDimension_TiesTheCopyToTheCopy()
        {
            (CadCommandSession session, string polyline) = Start();
            string dimension = Tied(session, polyline, 0, 1);

            Run(session, "COPY", new[] { polyline, dimension }, Enter, P(0, 0), P(200, 0), Enter);
            CadDocument document = session.Document;
            var copy = document.ModelSpace.Block.OfType<DxfAlignedDimension>().Last(d => !d.IsErased);
            var path = document.ModelSpace.Block.OfType<DxfPolyline2d>().Last(d => !d.IsErased);
            Move(session, path.Handle, 0, 7);

            Points(session, copy.Handle, 220, 37, 250, 17);
            Points(session, dimension, 20, 30, 50, 10);
        }
    }
}
