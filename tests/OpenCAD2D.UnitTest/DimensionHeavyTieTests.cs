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
