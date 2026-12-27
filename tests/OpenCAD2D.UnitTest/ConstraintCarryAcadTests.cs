using System;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What MOVE and STRETCH of joined objects leave where it is, with the numbers AutoCAD 2021 came to (accoreconsole,
    /// 2026-12-28): what is on a locked layer and what GCFIX holds. Three lines run from (0, 0) by (60, 10) and (90, 55)
    /// to (150, 70), joined where they meet.
    /// </summary>
    public sealed class ConstraintCarryAcadTests : IDisposable
    {
        private static readonly GeoPoint2[] Corners = { P(0, 0), P(60, 10), P(90, 55), P(150, 70) };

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

        private static GeoPoint2 Mix(GeoPoint2 a, GeoPoint2 b, double t) =>
            P(a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y));

        // The first lines of the chain, each joined to the one before. All are drawn before the first pick.
        private static DxfLine[] Chain(CadDocument document, CadCommandSession session, int count)
        {
            var lines = new DxfLine[count];

            for (int i = 0; i < count; i++)
            {
                GeoPoint2 a = Corners[i];
                GeoPoint2 b = Corners[i + 1];
                lines[i] = Add(document, new DxfLine(new GeoPoint3(a.X, a.Y, 0), new GeoPoint3(b.X, b.Y, 0)));
            }

            for (int i = 1; i < count; i++)
            {
                Run(
                    session,
                    "GCCOINCIDENT",
                    Mix(Corners[i - 1], Corners[i], 0.8),
                    Mix(Corners[i], Corners[i + 1], 0.2)
                );
            }

            Assert.Equal(count - 1, CadConstraints.Open(document, document.ModelSpace).Set.Geometric.Count);
            return lines;
        }

        private static void Layer(CadDocument document, DxfEntity entity, bool locked, bool frozen = false)
        {
            document.Database.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "HELD",
                    IsLocked = locked,
                    IsFrozen = frozen,
                }
            );
            entity.Layer = "HELD";
        }

        private static void Runs(DxfLine line, double x0, double y0, double x1, double y1)
        {
            Near(P(x0, y0), P(line.StartPoint.X, line.StartPoint.Y), 2E-3);
            Near(P(x1, y1), P(line.EndPoint.X, line.EndPoint.Y), 2E-3);
        }

        private static void Move(CadCommandSession session, DxfEntity entity) =>
            Run(session, "MOVE", new[] { entity.Handle }, Enter, P(0, 0), P(5, -6));

        private static void Stretch(CadCommandSession session) =>
            Run(session, "STRETCH", "C", P(59, 9), P(61, 11), Enter, P(0, 0), P(4, 7));

        [Fact]
        public void Move_JoinedToALineOnALockedLayer_GivesWayItself()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine[] lines = Chain(document, session, 2);
            Layer(document, lines[1], locked: true);

            Move(session, lines[0]);

            Runs(lines[0], 5, -6, 60, 10);
            Runs(lines[1], 60, 10, 90, 55);
        }

        [Fact]
        public void Move_ALockedLineFurtherOn_StaysAndTheOneBetweenReachesIt()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine[] lines = Chain(document, session, 3);
            Layer(document, lines[2], locked: true);

            Move(session, lines[0]);

            Runs(lines[0], 5, -6, 65, 4);
            Runs(lines[1], 65, 4, 90, 55);
            Runs(lines[2], 90, 55, 150, 70);
        }

        [Fact]
        public void Stretch_OfACornerHeldByALockedLine_ChangesNothing()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine[] lines = Chain(document, session, 2);
            Layer(document, lines[1], locked: true);

            Stretch(session);

            Runs(lines[0], 0, 0, 60, 10);
            Runs(lines[1], 60, 10, 90, 55);
        }

        [Fact]
        public void Stretch_BesideALockedLine_LeavesItWhereItIs()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine[] lines = Chain(document, session, 3);
            Layer(document, lines[2], locked: true);

            Stretch(session);

            Runs(lines[0], 0, 0, 64, 17);
            Runs(lines[1], 64, 17, 90, 55);
            Runs(lines[2], 90, 55, 150, 70);
        }

        [Fact]
        public void Move_TakesALineOnAFrozenLayerAlong()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine[] lines = Chain(document, session, 2);
            Layer(document, lines[1], locked: false, frozen: true);

            Move(session, lines[0]);

            Runs(lines[0], 5, -6, 65, 4);
            Runs(lines[1], 65, 4, 95, 49);
        }

        [Fact]
        public void Move_ThroughAFixedCorner_TakesAlongOnlyWhatHangsOnTheFreeOne()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine[] lines = Chain(document, session, 3);
            Run(session, "GCFIX", P(48, 8));

            Move(session, lines[1]);

            Runs(lines[0], 0, 0, 60, 10);
            Runs(lines[1], 60, 10, 95, 49);
            Runs(lines[2], 95, 49, 155, 64);
        }

        [Fact]
        public void Move_OfALineFixedAtTheCornerItShares_TakesNothingAlong()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine[] lines = Chain(document, session, 3);
            Run(session, "GCFIX", P(54, 9));

            Move(session, lines[0]);

            Runs(lines[0], 5, -6, 60, 10);
            Runs(lines[1], 60, 10, 90, 55);
            Runs(lines[2], 90, 55, 150, 70);
        }

        [Fact]
        public void Move_OfAFixedCircle_ChangesNothing()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfCircle inner = Add(document, new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 13));
            DxfCircle outer = Add(document, new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 21));
            DxfLine line = Add(document, new DxfLine(new GeoPoint3(-25, 21, 0), new GeoPoint3(25, 21, 0)));
            DxfCircle above = Add(document, new DxfCircle(new GeoPoint3(10, 31, 0), GeoVector3.ZAxis, 10));
            // Added as they stand: AutoCAD takes both fixes by command, where the second is refused here as inconsistent.
            CadConstraints.Work work = CadConstraints.Open(document, document.ModelSpace);
            CadRef Whole(DxfEntity e) => new CadRef(e.Handle, -1, CadPart.Whole);

            foreach (DxfEntity e in new DxfEntity[] { inner, outer, line, above })
            {
                work.Take(e.Handle);
            }

            foreach (DxfEntity e in new DxfEntity[] { inner, outer })
            {
                var held = new CadRef(e.Handle, -1, CadPart.Whole);
                work.Set.Geometric.Add(
                    new CadGeoConstraint(CadGeoKind.Fix, new[] { held })
                    {
                        Place = CadConstraints.FixPlace(work.Shapes[e.Handle], held),
                    }
                );
            }

            work.Set.Geometric.Add(new CadGeoConstraint(CadGeoKind.Concentric, new[] { Whole(inner), Whole(outer) }));
            work.Set.Geometric.Add(
                new CadGeoConstraint(CadGeoKind.Tangent, new[] { Whole(outer), Whole(line) }) { Side = 1 }
            );
            work.Set.Geometric.Add(
                new CadGeoConstraint(CadGeoKind.Tangent, new[] { Whole(line), Whole(above) }) { Side = -1 }
            );
            document.ApplyEdit(
                "CONSTRAINT",
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.PropertyChanged, inner.Handle, CadConstraints.OwnProperty),
                },
                s => CadConstraints.Write(work)
            );
            Assert.Equal(5, CadConstraints.Open(document, document.ModelSpace).Set.Geometric.Count);

            Move(session, inner);

            Near(P(0, 0), P(inner.Center.X, inner.Center.Y), 2E-3);
            Assert.Equal(13.0, inner.Radius, 3);
            Near(P(0, 0), P(outer.Center.X, outer.Center.Y), 2E-3);
            Assert.Equal(21.0, outer.Radius, 3);
            Runs(line, -25, 21, 25, 21);
            Near(P(10, 31), P(above.Center.X, above.Center.Y), 2E-3);
            Assert.Equal(10.0, above.Radius, 3);
        }

        [Fact]
        public void ANetworkWithAnArcSegmentThatNoPlaceMeets_IsLeftAsItWas_AndSaysSo()
        {
            (CadDocument document, CadCommandSession session) = Start();
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, P(100, 0), 0.5, 0, 0);
            polyline.AddVertexAt(1, P(140, 30), 0.0, 0, 0);
            polyline.AddVertexAt(2, P(170, 2), 0.0, 0, 0);
            Add(document, polyline);
            Add(document, new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 20));
            Run(session, "GCTANGENT", P(17.3205, 10), P(127.5, 5));

            // Two constraints that contradict each other, as a file from elsewhere may hold them.
            CadConstraints.Work work = CadConstraints.Open(document, document.ModelSpace);
            work.Take(polyline.Handle);
            var straight = new CadRef(polyline.Handle, 1, CadPart.Whole);
            work.Set.Geometric.Add(new CadGeoConstraint(CadGeoKind.Horizontal, new[] { straight }));
            work.Set.Geometric.Add(new CadGeoConstraint(CadGeoKind.Vertical, new[] { straight }));
            document.ApplyEdit(
                "CONSTRAINT",
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.PropertyChanged, polyline.Handle, CadConstraints.OwnProperty),
                },
                s => CadConstraints.Write(work)
            );
            string before = document.Database.ToText();

            Move(session, polyline);

            Assert.Contains(session.History, h => h.Contains(CadConstraints.CannotSatisfy, StringComparison.Ordinal));
            Assert.Equal(before, document.Database.ToText());
        }

        // AutoCAD 2021 takes every constraint off a polyline a segment of which was straightened.
        [Fact]
        public void StraighteningAConstrainedArcSegment_TakesThePolylinesConstraintsAway()
        {
            (CadDocument document, CadCommandSession session) = Start();
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, P(100, 0), 0.5, 0, 0);
            polyline.AddVertexAt(1, P(140, 30), 0.0, 0, 0);
            polyline.AddVertexAt(2, P(170, 0), 0.0, 0, 0);
            Add(document, polyline);
            Add(document, new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 20));
            Run(session, "GCTANGENT", P(17.3205, 10), P(127.5, 5));
            Assert.Single(CadConstraints.Open(document, document.ModelSpace).Set.Geometric);
            GeoPoint2 at = polyline.GetPoint2dAt(0);

            Run(session, "PEDIT", new[] { polyline.Handle }, "Edit", "Straighten", "Next", "Go", "eXit", Enter);

            Assert.Equal(0.0, polyline.GetBulgeAt(0));
            Near(at, polyline.GetPoint2dAt(0));
            CadConstraintSet set = CadConstraints.Open(document, document.ModelSpace).Set;
            Assert.Null(set.Refusal);
            Assert.Empty(set.Geometric);
            Run(session, "U");
            Assert.Single(CadConstraints.Open(document, document.ModelSpace).Set.Geometric);
        }

        // AutoCAD 2021 writes GCCOINCIDENT with its Object picked first as the curve and then the point.
        [Fact]
        public void APointOnACurveWrittenCurveFirst_AsAutoCadWritesIt_IsRead()
        {
            (CadDocument document, CadCommandSession session) = Start();
            Add(document, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            Add(document, new DxfLine(new GeoPoint3(30, 0, 0), new GeoPoint3(40, 50, 0)));
            Run(session, "GCCOINCIDENT", "Object", P(70, 0), P(30, 0), Enter);

            // The two nodes the constraint ties, the point's (2) and the curve's (6), in the other order.
            var tied = new Regex(@"(\n *90\r?\n *11\r?\n *90\r?\n *2)(\r?\n *90\r?\n *2)(\r?\n *90\r?\n *6)(?=\r?\n)");
            string text = document.Database.ToText();
            Assert.Single(tied.Matches(text));
            CadDocument read = CadDocument.From(DxfDatabase.Parse(tied.Replace(text, "$1$3$2")), "d.dxf");

            CadConstraintSet set = CadConstraints.Open(read, read.ModelSpace).Set;
            Assert.Null(set.Refusal);
            CadGeoConstraint on = Assert.Single(set.Geometric);
            Assert.Equal(CadGeoKind.PointOnCurve, on.Kind);
            Assert.True(on.Refs[0].IsPoint);
            Assert.False(on.Refs[1].IsPoint);
        }
    }
}
