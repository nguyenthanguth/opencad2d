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
    /// What an edit leaves of an object GCFIX holds whole, with the numbers AutoCAD 2021 came to (accoreconsole,
    /// 2026-12-28): an edit that leaves the object on what is fixed stands, a line moved along itself or an arc turned about
    /// its centre; one that takes it off is put back exactly.
    /// </summary>
    public sealed class ConstraintFixKeptAcadTests : IDisposable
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

        private static (CadDocument, CadCommandSession, DxfLine) FixedLine()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine line = Add(document, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(60, 10, 0)));
            Run(session, "GCFIX", "Object", P(30, 5));
            Assert.Single(CadConstraints.Open(document, document.ModelSpace).Set.Geometric);
            return (document, session, line);
        }

        private static void Runs(DxfLine line, double x0, double y0, double x1, double y1)
        {
            Near(P(x0, y0), P(line.StartPoint.X, line.StartPoint.Y), 1E-7);
            Near(P(x1, y1), P(line.EndPoint.X, line.EndPoint.Y), 1E-7);
        }

        private static void Edit(CadCommandSession session, string command, DxfEntity entity, params object[] inputs) =>
            Run(
                session,
                new object[] { command, new[] { entity.Handle }, Enter }
                    .Concat(inputs)
                    .ToArray()
            );

        private static void Stretch(CadCommandSession session, double x, double y, double dx, double dy) =>
            Run(session, "STRETCH", "C", P(x - 1, y - 1), P(x + 1, y + 1), Enter, P(0, 0), P(dx, dy));

        [Fact]
        public void Move_OfAFixedLine_PutsItBack()
        {
            (_, CadCommandSession session, DxfLine line) = FixedLine();

            Edit(session, "MOVE", line, P(0, 0), P(5, -6));

            Runs(line, 0, 0, 60, 10);
        }

        [Fact]
        public void TheEditThatIsPutBack_UndoesAndRedoes()
        {
            (CadDocument document, CadCommandSession session, DxfLine line) = FixedLine();
            Stretch(session, 60, 10, 12, 2);
            Edit(session, "MOVE", line, P(0, 0), P(5, -6));
            Runs(document.ModelSpace.Block.OfType<DxfLine>().Single(), 0, 0, 72, 12);

            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Runs(document.ModelSpace.Block.OfType<DxfLine>().Single(), 0, 0, 60, 10);

            Assert.True(document.Redo());
            Runs(document.ModelSpace.Block.OfType<DxfLine>().Single(), 0, 0, 72, 12);
        }

        [Fact]
        public void Move_OfAFixedLineAlongItself_Stands()
        {
            (_, CadCommandSession session, DxfLine line) = FixedLine();

            Edit(session, "MOVE", line, P(0, 0), P(12, 2));

            Runs(line, 12, 2, 72, 12);
        }

        [Fact]
        public void Stretch_OfAFixedLinesEndOffIt_PutsItBack()
        {
            (_, CadCommandSession session, DxfLine line) = FixedLine();

            Stretch(session, 60, 10, 4, 7);

            Runs(line, 0, 0, 60, 10);
        }

        [Fact]
        public void Stretch_OfAFixedLinesEndAlongIt_Stands()
        {
            (_, CadCommandSession session, DxfLine line) = FixedLine();

            Stretch(session, 60, 10, 12, 2);

            Runs(line, 0, 0, 72, 12);
        }

        [Fact]
        public void Rotate_OfAFixedLine_PutsItBack_AndScaleAboutAPointOfItStands()
        {
            (_, CadCommandSession session, DxfLine line) = FixedLine();

            Edit(session, "ROTATE", line, P(0, 0), "30");
            Runs(line, 0, 0, 60, 10);

            Edit(session, "SCALE", line, P(30, 5), "1.5");
            Runs(line, -15, -2.5, 75, 12.5);
        }

        [Fact]
        public void Move_AndScale_OfAFixedCircle_PutItBack()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfCircle circle = Add(document, new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 20));
            Run(session, "GCFIX", "Object", P(20, 0));

            Edit(session, "MOVE", circle, P(0, 0), P(5, -6));
            Edit(session, "SCALE", circle, P(0, 0), "1.5");

            Near(P(0, 0), P(circle.Center.X, circle.Center.Y), 1E-7);
            Assert.Equal(20.0, circle.Radius, 7);
        }

        [Fact]
        public void AFixedArc_TurnsAboutItsCentre_AndIsPutBackWhereItLeavesItsCircle()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfArc arc = Add(document, new DxfArc(new GeoPoint3(40, 80, 0), 15, 0, 2 * Math.PI / 3));
            Run(session, "GCFIX", "Object", P(47.5, 92.9904));

            void Stands(double from, double to)
            {
                Near(P(40, 80), P(arc.Center.X, arc.Center.Y), 1E-7);
                Assert.Equal(15.0, arc.Radius, 7);
                Assert.Equal(from, arc.StartAngle * 180 / Math.PI, 6);
                Assert.Equal(to, arc.EndAngle * 180 / Math.PI, 6);
            }

            Edit(session, "MOVE", arc, P(0, 0), P(5, -6));
            Stands(0, 120);
            Edit(session, "SCALE", arc, P(40, 80), "1.5");
            Stands(0, 120);
            Stretch(session, 55, 80, 4, 7);
            Stands(0, 120);
            Edit(session, "ROTATE", arc, P(40, 80), "30");
            Stands(30, 150);
        }

        [Fact]
        public void Move_AndRotate_OfAFixedEllipse_PutItBack()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfEllipse ellipse = Add(
                document,
                new DxfEllipse(
                    new GeoPoint3(0, 0, 0),
                    GeoVector3.ZAxis,
                    new GeoVector3(30, 0, 0),
                    0.5,
                    0.0,
                    2 * Math.PI
                )
            );
            Run(session, "GCFIX", "Object", P(0, 15));

            Edit(session, "MOVE", ellipse, P(0, 0), P(5, -6));
            Edit(session, "ROTATE", ellipse, P(0, 0), "30");

            Near(P(0, 0), P(ellipse.Center.X, ellipse.Center.Y), 1E-7);
            Near(P(30, 0), P(ellipse.MajorAxis.X, ellipse.MajorAxis.Y), 1E-7);
        }

        private static DxfPolyline Polyline(CadDocument document, params (double X, double Y, double Bulge)[] at)
        {
            var polyline = new DxfPolyline();

            for (int i = 0; i < at.Length; i++)
            {
                polyline.AddVertexAt(i, P(at[i].X, at[i].Y), at[i].Bulge, 0, 0);
            }

            return Add(document, polyline);
        }

        private static void Vertices(DxfPolyline polyline, params (double X, double Y)[] at)
        {
            Assert.Equal(at.Length, polyline.NumberOfVertices);

            for (int i = 0; i < at.Length; i++)
            {
                Near(P(at[i].X, at[i].Y), polyline.GetPoint2dAt(i), 1E-7);
            }
        }

        [Fact]
        public void AFixedSegment_IsPutBack_AndTheOtherVerticesGoAsEdited()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Polyline(document, (0, 0, 0), (60, 0, 0), (90, 40, 0), (150, 40, 0));
            Run(session, "GCFIX", "Object", P(75, 20));

            Edit(session, "MOVE", polyline, P(0, 0), P(5, -6));
            Vertices(polyline, (5, -6), (60, 0), (90, 40), (155, 34));

            Stretch(session, 60, 0, 4, 7);
            Vertices(polyline, (5, -6), (60, 0), (90, 40), (155, 34));

            Stretch(session, 90, 40, 6, 8);
            Vertices(polyline, (5, -6), (60, 0), (96, 48), (155, 34));
        }

        [Fact]
        public void AFixedArcSegment_IsPutBack()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Polyline(document, (100, 0, 0.5), (140, 30, 0), (170, 0, 0));
            Run(session, "GCFIX", "Object", P(127.5, 5));

            Edit(session, "MOVE", polyline, P(0, 0), P(5, -6));
            Vertices(polyline, (100, 0), (140, 30), (175, -6));
            Assert.Equal(0.5, polyline.GetBulgeAt(0), 7);

            Stretch(session, 100, 0, 4, 7);
            Vertices(polyline, (100, 0), (140, 30), (175, -6));
            Assert.Equal(0.5, polyline.GetBulgeAt(0), 7);
        }

        [Fact]
        public void Move_OfAFixedLineAndTheOneJoinedToIt_LeavesTheJointAndTakesTheFreeEnd()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine first = Add(document, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(60, 10, 0)));
            DxfLine second = Add(document, new DxfLine(new GeoPoint3(60, 10, 0), new GeoPoint3(90, 55, 0)));
            Run(session, "GCCOINCIDENT", P(48, 8), P(66, 19));
            Run(session, "GCFIX", "Object", P(30, 5));

            Run(session, "MOVE", new[] { first.Handle, second.Handle }, Enter, P(0, 0), P(5, -6));

            Runs(first, 0, 0, 60, 10);
            Runs(second, 60, 10, 95, 49);
        }
    }
}
