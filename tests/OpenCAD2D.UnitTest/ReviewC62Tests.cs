using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What the review of C62 found, each as AutoCAD 2021's console answered it.</summary>
    public sealed class ReviewC62Tests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static DxfPolyline2d Heavy(CadDocument document, params (double X, double Y)[] points)
        {
            var light = new DxfPolyline();

            for (int i = 0; i < points.Length; i++)
            {
                light.AddVertexAt(i, new GeoPoint2(points[i].X, points[i].Y), 0, 0, 0);
            }

            document.Database.ModelSpace.AppendEntity(light);
            return light.ConvertTo(true) as DxfPolyline2d;
        }

        private static DxfEntity Add(CadDocument document, DxfEntity entity)
        {
            document.Database.ModelSpace.AppendEntity(entity);
            return entity;
        }

        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        // An aligned dimension between the two ends of a line or of a light polyline's first segment, tied to them.
        private static string Tied(CadCommandSession session, DxfEntity entity)
        {
            var curve = (DxfCurve)entity;
            GeoPoint3 a = curve.StartPoint;
            GeoPoint3 b = entity is DxfPolyline light ? light.GetPoint3dAt(1) : curve.EndPoint;
            Run(session, "DIMALIGNED", P(a.X, a.Y), P(b.X, b.Y), P(a.X - 5, b.Y + 5));
            var made = session.Document.ModelSpace.Block.OfType<DxfAlignedDimension>().Last(d => !d.IsErased);
            CadDimAssociation.SetAssoc(
                made,
                entity is DxfPolyline path
                    ? new[]
                    {
                        CadDimAssociation.Renumbered(CadDimAssociation.VertexOf(path, 0), 0),
                        CadDimAssociation.Renumbered(CadDimAssociation.VertexOf(path, 1), 1),
                    }
                    : new[]
                    {
                        new DxfOsnapPointRef(0, DxfOsnapType.StartPoint, entity.Handle, 0, 0.0, a, null),
                        new DxfOsnapPointRef(1, DxfOsnapType.Endpoint, entity.Handle, 0, 1.0, b, null),
                    }
            );
            return made.Handle;
        }

        private static void Points(CadDocument document, string handle, double x1, double y1, double x2, double y2)
        {
            var d = Entity<DxfAlignedDimension>(document, handle);
            Near(new GeoPoint3(x1, y1, 0), d.XLine1Point, 1E-6);
            Near(new GeoPoint3(x2, y2, 0), d.XLine2Point, 1E-6);
        }

        private static string[] Curves(CadDocument document) =>
            document.ModelSpace.Block.Where(e => !e.IsErased && e is DxfCurve).Select(e => e.Handle).ToArray();

        // The line runs from (30,20) down to (30,0), where the polyline ends: it is taken the other way round, and each point
        // of its dimension stays at the end it was on.
        [Fact]
        public void PeditJoinOfAPolylineLeftOne_KeepsThePointsOfALineItTakesBackwards()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            DxfPolyline2d seed = Heavy(document, (0, 0), (30, 0));
            DxfEntity line = Add(document, Line(30, 20, 30, 0));
            string dimension = Tied(session, line);
            Run(session, "PLINETYPE", "0");

            Run(session, "PEDIT", new[] { seed.Handle }, "J", new[] { line.Handle }, Enter, Enter);

            Points(document, dimension, 30, 20, 30, 0);
            Run(session, "MOVE", Curves(document), Enter, P(0, 0), P(7, 1000));
            Points(document, dimension, 37, 1020, 37, 1000);
            AssertReopens(document);
            Run(session, "U");
            Points(document, dimension, 30, 20, 30, 0);
        }

        // AutoCAD 2021, PLINETYPE 0: a POLYLINE that JOIN gives a light one keeps no tie, its own or the other's.
        [Fact]
        public void JoinIntoAPolylineLeftOne_KeepsNoTie()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            DxfPolyline2d seed = Heavy(document, (0, 0), (30, 0));
            var light = new DxfPolyline();
            light.AddVertexAt(0, new GeoPoint2(30, 0), 0, 0, 0);
            light.AddVertexAt(1, new GeoPoint2(30, 20), 0, 0, 0);
            Add(document, light);
            string dimension = Tied(session, light);
            Run(session, "PLINETYPE", "0");

            Run(session, "JOIN", new[] { seed.Handle }, Enter, new[] { light.Handle }, Enter);

            Run(session, "MOVE", Curves(document), Enter, P(0, 0), P(7, 1000));
            Points(document, dimension, 30, 0, 30, 20);
        }

        // AutoCAD 2021, PLINETYPE 0: PEDIT makes a POLYLINE of the line picked; what it then takes is tied no more. A
        // POLYLINE picked keeps what was tied to a light one it takes.
        [Theory]
        [InlineData(false, 1000)]
        [InlineData(true, 0)]
        public void PeditJoinLeftAPolyline_HandsOnTiesOnlyToOnePicked(bool fromALine, double moved)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            DxfEntity seed = fromALine ? Add(document, Line(0, 0, 30, 0)) : Heavy(document, (0, 0), (30, 0));
            var light = new DxfPolyline();
            light.AddVertexAt(0, new GeoPoint2(30, 0), 0, 0, 0);
            light.AddVertexAt(1, new GeoPoint2(30, 20), 0, 0, 0);
            Add(document, light);
            string dimension = Tied(session, light);
            Run(session, "PLINETYPE", "0");

            if (fromALine)
            {
                Run(session, "PEDIT", new[] { seed.Handle }, "Y", "J", new[] { light.Handle }, Enter, Enter);
            }
            else
            {
                Run(session, "PEDIT", new[] { seed.Handle }, "J", new[] { light.Handle }, Enter, Enter);
            }

            Assert.Single(Curves(document));
            Run(session, "MOVE", Curves(document), Enter, P(0, 0), P(0, 1000));
            Points(document, dimension, 30, 0 + moved, 30, 20 + moved);
        }

        // An end at 2 pi stays 2 pi in the file, as AutoCAD 2021 writes it, where the arc only moves.
        [Fact]
        public void AnEllipticalArcMovedByAConstraint_KeepsItsEndAtTwoPi()
        {
            CadDocument document = Blank();
            var arc = new DxfEllipse(
                new GeoPoint3(30, 40, 0),
                GeoVector3.ZAxis,
                new GeoVector3(25, 0, 0),
                0.5,
                Math.PI,
                2 * Math.PI
            );
            Add(document, arc);
            Add(document, Line(0, 0, 60, 20));
            CadCommandSession session = Session(document);

            Run(session, "GCCOINCIDENT", P(54, 18), P(54.7, 38.13));

            var moved = Entity<DxfEllipse>(document, arc.Handle);
            Near(new GeoPoint3(35, 20, 0), moved.Center, 1E-6);
            Assert.Equal(2 * Math.PI, moved.EndAngle, 9);
        }

        // AutoCAD 2021 adds nothing at an end, or at a knot that stands as many times as the degree: of a spline of degree 1
        // through (0,0) (10,20) (30,20), at its middle point and at its end.
        [Theory]
        [InlineData(10, 20)]
        [InlineData(30, 20)]
        public void SplineEditAdd_WhereNoKnotCanStand_LeavesTheSpline(double x, double y)
        {
            CadDocument document = Blank();
            var points = new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 20, 0), new GeoPoint3(30, 20, 0) };
            var spline = new DxfSpline(1, false, false, false, points, new[] { 0.0, 0, 1, 2, 2 }, null, 1E-7, 1E-9);
            Add(document, spline);
            CadCommandSession session = Session(document);

            Run(session, "SPLINEDIT", new[] { spline.Handle }, "E", "A", P(x, y), Enter, "X", "X");

            DxfNurbsData after = Entity<DxfSpline>(document, spline.Handle).NurbsData;
            Assert.Equal(new[] { 0.0, 0, 1, 2, 2 }, after.GetKnots());
            Assert.Equal(3, after.GetControlPoints().Count);
        }

        // AutoCAD 2021's console: the line's end (33.6,-10.1) picked first, then the start of the arc of centre (57.1,64.0):
        // the arc is moved whole to it, its axes and ends as they were. The solve drew it out to a major axis of 191.
        [Fact]
        public void CoincidentAtTheLineFirst_MovesASlantedEllipticalArcWhole()
        {
            CadDocument document = Blank();
            var arc = new DxfEllipse(
                new GeoPoint3(57.137971310654, 64.034345793795, 0),
                GeoVector3.ZAxis,
                new GeoVector3(23.387409989147, 0, 0),
                0.403997326605,
                292.045768052813 * Math.PI / 180,
                212.710714819440 * Math.PI / 180
            );
            Add(document, arc);
            Add(document, Line(-6.992771641188, -11.413269541903, 33.614895856579, -10.142561084599));
            CadCommandSession session = Session(document);
            double from = arc.StartParam,
                to = arc.EndParam;

            Run(session, "GCCOINCIDENT", P(29.5541, -10.2696), P(61.8339, 54.7783));

            var moved = Entity<DxfEllipse>(document, arc.Handle);
            Near(new GeoPoint3(29.8389, -0.8181, 0), moved.Center, 1E-3);
            Near(new GeoPoint3(33.614895856579, -10.142561084599, 0), moved.StartPoint, 1E-6);
            Assert.Equal(23.387409989147, moved.MajorAxis.X, 6);
            Assert.Equal(0.403997326605, moved.RadiusRatio, 9);
            Assert.Equal(from, moved.StartParam, 6);
            Assert.Equal(to, moved.EndParam, 6);
            AssertReopens(document);
        }
    }
}
