using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The parked items of the review (batch P1), each settled by running AutoCAD 2021's accoreconsole with the same drawing:
    /// OFFSET Through past the end of an open curve, FILLET of a polyline whose radius uses a whole side, CHANGE with ORTHOMODE
    /// in a turned UCS, WIPEOUT Polyline of a heavy or an elevated polyline, the handle TRIM, BREAK and LENGTHEN keep, and the
    /// radius a routine gives a circle or an arc with entmod and entmake. The answer of AutoCAD is written beside each test.
    /// </summary>
    public class ParkedP1Tests
    {
        private static readonly GeoVector3 Up = new GeoVector3(0, 0, 1);

        private static CadDocument InModel(params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1027");

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(database, "parkedp1.dxf");
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfPolyline Elbow()
        {
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, P(0, 0), 0, 0, 0);
            polyline.AddVertexAt(1, P(10, 0), 0, 0, 0);
            polyline.AddVertexAt(2, P(10, 10), 0, 0, 0);
            return polyline;
        }

        private static DxfPolyline Square(double side)
        {
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, P(0, 0), 0, 0, 0);
            polyline.AddVertexAt(1, P(side, 0), 0, 0, 0);
            polyline.AddVertexAt(2, P(side, side), 0, 0, 0);
            polyline.AddVertexAt(3, P(0, side), 0, 0, 0);
            polyline.Closed = true;
            return polyline;
        }

        private static DxfPolyline2d HeavySquare(double elevation, double bulge = 0.0) =>
            new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(10, 10, 0),
                    new GeoPoint3(0, 10, 0),
                },
                elevation,
                true,
                0,
                0,
                new[] { bulge, 0.0, 0.0, 0.0 }
            );

        private static double Degrees(double degrees) => degrees * Math.PI / 180.0;

        private static GeoPoint2 Flat(GeoPoint3 point) => new GeoPoint2(point.X, point.Y);

        #region OFFSET Through past the end of an open curve

        // AutoCAD 2021 (console), arc about (0, 0) of radius 10 from 30 to 100 degrees, OFFSET Through, the arc picked at its
        // middle: a point past an end gives the radius along the radius of that end (the distance from the point to the line
        // tangent at the nearest end, on the side of it the point stands), not the distance to the circle or to the end.
        [Theory]
        [InlineData(12, -6, 7.39230)]
        [InlineData(20, -10, 12.32051)]
        [InlineData(-5, 20, 20.56440)]
        [InlineData(-20, 10, 13.32104)]
        [InlineData(20, 0, 17.32051)]
        [InlineData(5, 20, 20.61553)]
        [InlineData(8, 8, 11.31371)]
        public void OffsetThroughAPointOfAnArc_GivesTheRadiusAutoCadGives(double x, double y, double radius)
        {
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 10, Degrees(30), Degrees(100));
            CadDocument document = InModel(arc);
            string handle = arc.Handle;

            Start(document, "OFFSET", "T", P(10 * Math.Cos(1.0), 10 * Math.Sin(1.0)), P(x, y), Enter);

            DxfArc made = All<DxfArc>(document.ModelSpace).Single(a => a.Handle != handle);
            Assert.Equal(radius, made.Radius, 4);
            Assert.Equal(Degrees(30), made.StartAngle, 9);
            Assert.Equal(Degrees(100), made.EndAngle, 9);
        }

        [Theory]
        [InlineData(6, -12)]
        [InlineData(-12, -3)]
        public void OffsetThroughAPointOfAnArcWhoseRadiusWouldBeBelowNought_MakesNothing(double x, double y)
        {
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 10, Degrees(30), Degrees(100));
            CadDocument document = InModel(arc);

            Start(document, "OFFSET", "T", P(10 * Math.Cos(1.0), 10 * Math.Sin(1.0)), P(x, y), Enter);

            Assert.Single(All<DxfArc>(document.ModelSpace));
        }

        // AutoCAD 2021 (console), LWPOLYLINE (0,0) (10,0) (10,10), OFFSET Through, picked at (5, 0): past the first end the
        // distance is to the line the first segment lies on, past the last to that of the last; where the nearest point is
        // a vertex inside, or the point stands beside the polyline, the distance is the usual one.
        [Theory]
        [InlineData(12, 14, -2.0, 12.0)]
        [InlineData(-5, -3, -3.0, 13.0)]
        [InlineData(14, 14, -4.0, 14.0)]
        [InlineData(-3, -8, -8.0, 18.0)]
        [InlineData(13, -3, -4.24264, 14.24264)]
        [InlineData(12, -6, -6.32456, 16.32456)]
        [InlineData(-3, 3, 3.0, 7.0)]
        public void OffsetThroughAPointBeyondAnEndOfAPolyline_GivesTheDistanceToTheEndSegmentsLine(
            double x,
            double y,
            double lowY,
            double rightX
        )
        {
            DxfPolyline polyline = Elbow();
            CadDocument document = InModel(polyline);
            string handle = polyline.Handle;

            Start(document, "OFFSET", "T", P(5, 0), P(x, y), Enter);

            DxfPolyline made = All<DxfPolyline>(document.ModelSpace).Single(p => p.Handle != handle);
            Assert.Equal(3, made.NumberOfVertices);
            Assert.Equal(lowY, made.GetPoint2dAt(0).Y, 4);
            Assert.Equal(lowY, made.GetPoint2dAt(1).Y, 4);
            Assert.Equal(rightX, made.GetPoint2dAt(1).X, 4);
            Assert.Equal(rightX, made.GetPoint2dAt(2).X, 4);
        }

        // AutoCAD 2021 (console), the elliptical arc from (20, 0) to (0, 10) (major axis 20, ratio 0.5), OFFSET Through, picked
        // at its middle: past (20, 0), (12, -6) is 8 from the tangent x = 20, so the offset goes 8 in, ending at (0, 2).
        [Fact]
        public void OffsetThroughAPointBeyondAnEndOfAnEllipse_GivesTheDistanceToTheEndsTangent()
        {
            var ellipse = new DxfEllipse(new GeoPoint3(0, 0, 0), Up, new GeoVector3(20, 0, 0), 0.5, 0, Math.PI / 2);
            CadDocument document = InModel(ellipse);
            string handle = ellipse.Handle;

            Start(document, "OFFSET", "T", P(20 * Math.Cos(Math.PI / 4), 10 * Math.Sin(Math.PI / 4)), P(12, -6), Enter);

            DxfCurve made = All<DxfCurve>(document.ModelSpace).Single(c => c.Handle != handle);
            GeoPoint3 near = new[] { made.StartPoint, made.EndPoint }.OrderBy(p => p.Y).Last();
            Assert.Equal(0.0, near.X, 2);
            Assert.Equal(2.0, near.Y, 2);
        }

        // AutoCAD 2021 (console), the spline through (0,0) (10,5) (20,0) (control points (0,0) (3.333,2.5) (10,7.5) (16.667,2.5)
        // (20,0), the knots 0 0 0 0 11.18 22.36 22.36 22.36 22.36), OFFSET Through picked at (10,5): the point (-5,-3), past the
        // first end, gives a curve from (-0.36, 0.48) to (20.36, 0.48); (-3,3) gives (-2.52, 3.36) to (22.52, 3.36).
        [Theory]
        [InlineData(-5, -3, -0.36, 20.36, 0.48)]
        [InlineData(-3, 3, -2.52, 22.52, 3.36)]
        [InlineData(25, -3, -0.36, 20.36, 0.48)]
        public void OffsetThroughAPointBeyondAnEndOfASpline_GivesTheDistanceToTheEndsTangent(
            double x,
            double y,
            double startX,
            double endX,
            double endsY
        )
        {
            var spline = new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10.0 / 3.0, 2.5, 0),
                    new GeoPoint3(10, 7.5, 0),
                    new GeoPoint3(50.0 / 3.0, 2.5, 0),
                    new GeoPoint3(20, 0, 0),
                },
                new[] { 0.0, 0, 0, 0, 11.1803, 22.3607, 22.3607, 22.3607, 22.3607 },
                null,
                0,
                0
            );
            CadDocument document = InModel(spline);
            string handle = spline.Handle;

            Start(document, "OFFSET", "T", P(10, 5), P(x, y), Enter);

            DxfSpline made = All<DxfSpline>(document.ModelSpace).Single(s => s.Handle != handle);
            Assert.Equal(startX, made.StartPoint.X, 2);
            Assert.Equal(endsY, made.StartPoint.Y, 2);
            Assert.Equal(endX, made.EndPoint.X, 2);
            Assert.Equal(endsY, made.EndPoint.Y, 2);
        }

        // AutoCAD 2021 (console): LWPOLYLINE (0,0) (10,0) (10,10) gives the same copy with its last vertex given twice (as FILLET
        // Polyline leaves one after an arc) as without the repeat: OFFSET Through picked at (5,0) with (12,14), or OFFSET 2 with
        // the side point (12,14), gives (0,-2) (12,-2) (12,10). The way of an end whose segment has no length is that of the
        // nearest segment that has one; the first vertex given twice, with (-5,-3), gives (0,-3) (13,-3) (13,10).
        [Theory]
        [InlineData(false, false, 12, 14, 12.0, -2.0, 12.0)]
        [InlineData(false, true, 12, 14, 12.0, -2.0, 12.0)]
        [InlineData(true, false, -5, -3, 13.0, -3.0, 13.0)]
        [InlineData(true, true, -5, -3, 13.0, -3.0, 13.0)]
        public void OffsetOfAPolylineWhoseEndSegmentHasNoLength_PutsTheCopyOnThePointsSide(
            bool atStart,
            bool byDistance,
            double x,
            double y,
            double rightX,
            double lowY,
            double topX
        )
        {
            var polyline = new DxfPolyline();
            int at = 0;

            if (atStart)
            {
                polyline.AddVertexAt(at++, P(0, 0), 0, 0, 0);
            }

            polyline.AddVertexAt(at++, P(0, 0), 0, 0, 0);
            polyline.AddVertexAt(at++, P(10, 0), 0, 0, 0);
            polyline.AddVertexAt(at++, P(10, 10), 0, 0, 0);

            if (!atStart)
            {
                polyline.AddVertexAt(at, P(10, 10), 0, 0, 0);
            }

            CadDocument document = InModel(polyline);
            string handle = polyline.Handle;

            if (byDistance)
            {
                Start(document, "OFFSET", Math.Abs(lowY).ToString(), P(5, 0), P(x, y), Enter);
            }
            else
            {
                Start(document, "OFFSET", "T", P(5, 0), P(x, y), Enter);
            }

            DxfPolyline made = All<DxfPolyline>(document.ModelSpace).Single(p => p.Handle != handle);
            List<GeoPoint2> corners = Enumerable.Range(0, made.NumberOfVertices).Select(made.GetPoint2dAt).ToList();
            Near(P(0, lowY), corners[0], 1E-6);
            Assert.Contains(corners, p => (p - P(rightX, lowY)).Length < 1E-6);
            Near(P(topX, 10), corners[corners.Count - 1], 1E-6);
        }

        // AutoCAD 2021 (console): a LWPOLYLINE (0,0) (10,0) (10,0) (2,9), a vertex in the middle given twice and a sharp turn, with
        // OFFSET Through a point whose nearest place is that vertex gives the same copy as without the repeat: Through (12,1) gives
        // (0,-2.2361) (14.9794,-2.2361) (3.6713,10.4856), (13,2) (0,-3.6056) (18.029,-3.6056) (4.6948,11.3954), (14,1) (0,-4.1231)
        // (19.1815,-4.1231) (5.0816,11.7392) and (12,-2) (0,-2.8284) (16.2985,-2.8284) (4.114,10.8791). The way is that of the
        // nearest segment that has a length, not the zero derivative of the repeat.
        [Theory]
        [InlineData(12, -2, -2.8284, 16.2985, 4.114, 10.8791)]
        [InlineData(12, 1, -2.2361, 14.9794, 3.6713, 10.4856)]
        [InlineData(13, 2, -3.6056, 18.029, 4.6948, 11.3954)]
        [InlineData(14, 1, -4.1231, 19.1815, 5.0816, 11.7392)]
        public void OffsetOfAPolylineWithAMiddleVertexGivenTwice_PutsTheCopyOnThePointsSide_AsWithoutTheRepeat(
            double x,
            double y,
            double lowY,
            double rightX,
            double topX,
            double topY
        )
        {
            List<GeoPoint2> Offset(bool repeated)
            {
                var polyline = new DxfPolyline();
                int at = 0;
                polyline.AddVertexAt(at++, P(0, 0), 0, 0, 0);
                polyline.AddVertexAt(at++, P(10, 0), 0, 0, 0);

                if (repeated)
                {
                    polyline.AddVertexAt(at++, P(10, 0), 0, 0, 0);
                }

                polyline.AddVertexAt(at, P(2, 9), 0, 0, 0);
                CadDocument document = InModel(polyline);
                string handle = polyline.Handle;
                Start(document, "OFFSET", "T", P(5, 0), P(x, y), Enter);
                DxfPolyline made = All<DxfPolyline>(document.ModelSpace).Single(p => p.Handle != handle);
                return Enumerable.Range(0, made.NumberOfVertices).Select(made.GetPoint2dAt).ToList();
            }

            List<GeoPoint2> plain = Offset(false);
            List<GeoPoint2> twice = Offset(true);

            Near(plain[0], twice[0], 1E-6);
            Near(plain[plain.Count - 1], twice[twice.Count - 1], 1E-6);
            Assert.All(plain, corner => Assert.Contains(twice, p => (p - corner).Length < 1E-6));

            // AutoCAD's own corners, to its four decimals.
            Near(P(0, lowY), twice[0], 1E-3);
            Assert.Contains(twice, p => (p - P(rightX, lowY)).Length < 1E-3);
            Near(P(topX, topY), twice[twice.Count - 1], 1E-3);
        }

        #endregion

        #region FILLET of a polyline whose radius uses a whole side

        // AutoCAD 2021 (console): FILLETRAD 5, FILLET Polyline on the closed square 10 by 10 leaves eight vertices, each
        // corner's arc starting at the vertex the one before ended on: (5,0) (5,0) (10,5) (10,5) (5,10) (5,10) (0,5) (0,5),
        // the bulges 0 and tan(22.5 degrees) in turn. RECTANG with a fillet of 5 writes the same, from (0,5).
        [Fact]
        public void FilletPolylineWithTheRadiusOfHalfTheSide_KeepsTheTwoVerticesAtEachSeam_AsAutoCadDoes()
        {
            DxfPolyline square = Square(10);
            CadDocument document = InModel(square);
            string handle = square.Handle;

            Start(document, "FILLET", "R", "5", "P", new[] { handle });

            DxfPolyline made = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(8, made.NumberOfVertices);
            var seams = new[] { P(5, 0), P(10, 5), P(5, 10), P(0, 5) };

            // The ring may start at any vertex (AutoCAD's starts at the end of the first corner's arc); at each seam the
            // vertex that has no bulge comes first and the one with the arc's bulge follows it on the same point.
            for (int corner = 0; corner < 4; corner++)
            {
                int first = Enumerable
                    .Range(0, 8)
                    .Single(i =>
                        made.GetPoint2dAt(i).DistanceTo(seams[corner]) < 1E-9
                        && made.GetPoint2dAt((i + 1) % 8).DistanceTo(seams[corner]) < 1E-9
                    );
                Assert.Equal(0.0, made.GetBulgeAt(first), 9);
                Assert.Equal(Math.Tan(Math.PI / 8.0), Math.Abs(made.GetBulgeAt((first + 1) % 8)), 9);
            }
        }

        // AutoCAD 2021 (console): the open polyline (0,0) (10,0) (20,0) (20,5), FILLETRAD 5, FILLET Polyline: (0,0) (10,0)
        // (15,0) b=0.4142 (20,5) (20,5), the end vertex kept twice.
        [Fact]
        public void FilletPolylineOfAnOpenPolylineWhoseArcEndsOnTheLastVertex_KeepsTheLastVertexToo()
        {
            var open = new DxfPolyline();
            open.AddVertexAt(0, P(0, 0), 0, 0, 0);
            open.AddVertexAt(1, P(10, 0), 0, 0, 0);
            open.AddVertexAt(2, P(20, 0), 0, 0, 0);
            open.AddVertexAt(3, P(20, 5), 0, 0, 0);
            CadDocument document = InModel(open);

            Start(document, "FILLET", "R", "5", "P", new[] { open.Handle });

            DxfPolyline made = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(5, made.NumberOfVertices);
            Near(P(15, 0), made.GetPoint2dAt(2));
            Assert.Equal(Math.Tan(Math.PI / 8.0), made.GetBulgeAt(2), 9);
            Near(P(20, 5), made.GetPoint2dAt(3));
            Near(P(20, 5), made.GetPoint2dAt(4));
        }

        #endregion

        #region CHANGE with ORTHOMODE in a turned UCS

        // AutoCAD 2021 (console): LINE (0,0) (10,0), UCS Z 30, ORTHOMODE 1, CHANGE with the change point (9,-4) of the UCS: the
        // end is moved to (9,0) of the UCS, (7.794, 4.5) in the world, the line level in the UCS. With the change point (-3,2)
        // the start goes to (-3,-5) of the UCS: the other end's UCS y is held, not its world y.
        [Fact]
        public void ChangePointWithOrthomodeInATurnedUcs_SquaresTheLineToTheUcs()
        {
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            CadDocument document = InModel(line);
            document.Database.Orthomode = true;
            CadUcs ucs = CadUcs.InPlane(P(0, 0), Degrees(30));
            document.Ucs.SetCurrent(ucs);
            string handle = line.Handle;

            Start(document, "CHANGE", new[] { handle }, Enter, ucs.ToWorld(P(9, -4)));

            GeoPoint2 end = ucs.ToUcs(Flat(Entity<DxfLine>(document, handle).EndPoint));
            Assert.Equal(9.0, end.X, 9);
            Assert.Equal(0.0, end.Y, 9);
            GeoPoint2 start = ucs.ToUcs(Flat(Entity<DxfLine>(document, handle).StartPoint));
            Assert.Equal(0.0, start.X, 9);
            Assert.Equal(0.0, start.Y, 9);
        }

        [Fact]
        public void ChangePointWithOrthomodeInATurnedUcs_OnTheStart_HoldsTheOtherEndsUcsY()
        {
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            CadDocument document = InModel(line);
            document.Database.Orthomode = true;
            CadUcs ucs = CadUcs.InPlane(P(0, 0), Degrees(30));
            document.Ucs.SetCurrent(ucs);
            string handle = line.Handle;
            GeoPoint2 held = ucs.ToUcs(P(10, 0));

            Start(document, "CHANGE", new[] { handle }, Enter, ucs.ToWorld(P(-3, 2)));

            GeoPoint2 start = ucs.ToUcs(Flat(Entity<DxfLine>(document, handle).StartPoint));
            Assert.Equal(-3.0, start.X, 9);
            Assert.Equal(held.Y, start.Y, 9);
        }

        [Fact]
        public void ChangePointWithoutOrthomodeInATurnedUcs_PutsTheEndWhereThePointIs()
        {
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            CadDocument document = InModel(line);
            CadUcs ucs = CadUcs.InPlane(P(0, 0), Degrees(30));
            document.Ucs.SetCurrent(ucs);
            string handle = line.Handle;

            Start(document, "CHANGE", new[] { handle }, Enter, ucs.ToWorld(P(9, -4)));

            GeoPoint3 end = Entity<DxfLine>(document, handle).EndPoint;
            Assert.Equal(9.79423, end.X, 4);
            Assert.Equal(1.0359, end.Y, 4);
        }

        // AutoCAD 2021 (console): LINE (0,0) (10,0), ORTHOMODE 1 and SNAPANG 20, CHANGE with the change point (9,-4) moves the end
        // to (6.66162, 2.42463), along the snap's turned X axis from (0,0); with (-3,2) the start goes to (-0.8365, -3.94416),
        // along the turned X axis from (10,0). In a UCS turned 30 degrees the snap turns from the UCS: the end goes to (4.55682,
        // 5.43061) with (9,-4) of the UCS, and the start to (1.90606, 6.79162) with (-3,2).
        [Theory]
        [InlineData(0.0, 9, -4, false, 6.66162, 2.42463)]
        [InlineData(0.0, -3, 2, true, -0.8365, -3.94416)]
        [InlineData(30.0, 9, -4, false, 4.55682, 5.43061)]
        [InlineData(30.0, -3, 2, true, 1.90606, 6.79162)]
        public void ChangePointWithOrthomodeAndSnapAngle_HoldsTheLineAlongTheSnapsTurnedAxes(
            double ucsDegrees,
            double x,
            double y,
            bool moveStart,
            double movedX,
            double movedY
        )
        {
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            CadDocument document = InModel(line);
            document.Database.Orthomode = true;
            CadUcs ucs = CadUcs.InPlane(P(0, 0), Degrees(ucsDegrees));
            document.Ucs.SetCurrent(ucs);
            string handle = line.Handle;
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.Registry.AddVariable(CadSystemVariable.Angle("SNAPANG", () => Degrees(20), v => { }));

            Run(session, "CHANGE", new[] { handle }, Enter, ucs.ToWorld(P(x, y)));

            DxfLine changed = Entity<DxfLine>(document, handle);
            GeoPoint3 moved = moveStart ? changed.StartPoint : changed.EndPoint;
            Assert.Equal(movedX, moved.X, 4);
            Assert.Equal(movedY, moved.Y, 4);
        }

        // AutoCAD 2021 (console): LINE (0,0) (10,0), SNAPMODE 0, ORTHOMODE 1, SNAPSTYL 1, CHANGE with the change point (9,-4) moves
        // the end along the nearer axis of the isoplane (Left SNAPISOPAIR 0: 90 and 150 degrees; Top 1: 30 and 150; Right 2: 30
        // and 90) from (0,0), to where the line through the point along the other axis meets it: Left (9,-5.19615), Top
        // (7.9641,-4.59808), Right (0,-9.19615); with (-3,2) the start goes to (-3,7.50555), (1.76795,4.75278) and
        // (-3,-7.50555); with (3,8) to (3,4.04145), (-0.4282,6.02073) and (10,12.04145). With SNAPANG 20 the axes turn by it: the
        // end goes to (8.06149,-1.42146) on the Left plane, (10.76383,-1.89795) on the Top and (3.73824,-10.27072) on the Right.
        // Which axis is held turns at 57 degrees on the Right plane: a point 10 from (0,0) at 56 degrees gives (5.59193,3.2285), on
        // the 30 degree axis, and at 58 degrees (0,5.42099), on the upright one; at 336 degrees (0,-9.34172) and at 338 (9.27184,5.3531).
        [Theory]
        [InlineData(0, 0.0, 9, -4, false, 9.0, -5.19615)]
        [InlineData(1, 0.0, 9, -4, false, 7.9641, -4.59808)]
        [InlineData(2, 0.0, 9, -4, false, 0.0, -9.19615)]
        [InlineData(0, 0.0, -3, 2, true, -3.0, 7.50555)]
        [InlineData(1, 0.0, -3, 2, true, 1.76795, 4.75278)]
        [InlineData(2, 0.0, -3, 2, true, -3.0, -7.50555)]
        [InlineData(0, 0.0, 3, 8, true, 3.0, 4.04145)]
        [InlineData(1, 0.0, 3, 8, true, -0.4282, 6.02073)]
        [InlineData(2, 0.0, 3, 8, true, 10.0, 12.04145)]
        [InlineData(0, 20.0, 9, -4, false, 8.06149, -1.42146)]
        [InlineData(1, 20.0, 9, -4, false, 10.76383, -1.89795)]
        [InlineData(2, 20.0, 9, -4, false, 3.73824, -10.27072)]
        [InlineData(2, 0.0, 5.59193, 8.29038, false, 5.59193, 3.2285)]
        [InlineData(2, 0.0, 5.29919, 8.48048, false, 0.0, 5.42099)]
        [InlineData(2, 0.0, 9.13545, -4.06737, false, 0.0, -9.34172)]
        [InlineData(2, 0.0, 9.27184, -3.74607, false, 9.27184, 5.3531)]
        public void ChangePointWithOrthomodeInAnIsometricSnap_HoldsTheLineAlongTheIsoplanesAxes(
            int isoplane,
            double snapDegrees,
            double x,
            double y,
            bool moveStart,
            double movedX,
            double movedY
        )
        {
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            CadDocument document = InModel(line);
            document.Database.Orthomode = true;
            string handle = line.Handle;
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.Registry.AddVariable(CadSystemVariable.Angle("SNAPANG", () => Degrees(snapDegrees), v => { }));
            session.Registry.AddVariable(CadSystemVariable.Integer("SNAPSTYL", 0, 1, () => 1, v => { }));
            session.Registry.AddVariable(CadSystemVariable.Integer("SNAPISOPAIR", 0, 2, () => isoplane, v => { }));

            Run(session, "CHANGE", new[] { handle }, Enter, P(x, y));

            DxfLine changed = Entity<DxfLine>(document, handle);
            GeoPoint3 moved = moveStart ? changed.StartPoint : changed.EndPoint;

            // AutoCAD gave five decimals, so the measure is a hundredth of a thousandth.
            Assert.True(Math.Abs(movedX - moved.X) < 1E-4, "x " + moved.X);
            Assert.True(Math.Abs(movedY - moved.Y) < 1E-4, "y " + moved.Y);
        }

        #endregion

        #region WIPEOUT Polyline of a heavy or an elevated polyline

        // AutoCAD 2021 (console): WIPEOUT Polyline accepts a closed heavy POLYLINE of lines, asks "Erase polyline?" and makes
        // the wipeout of its corners; "No" keeps the polyline, "Yes" erases it.
        [Fact]
        public void WipeoutPolylineOfAClosedHeavyPolyline_MakesTheWipeoutOfItsCorners_AndKeepsItOnNo()
        {
            DxfPolyline2d heavy = HeavySquare(0.0);
            CadDocument document = InModel(heavy);
            string handle = heavy.Handle;

            CadCommandSession session = Start(document, "WIPEOUT", "P", new[] { handle });
            Assert.Equal("Erase polyline? [Yes/No] <No>:", session.PromptText);
            Run(session, "N");

            Assert.NotNull(document.FindEntity(handle));
            GeoPoint3[] corners = Assert.Single(All<DxfWipeout>(document.ModelSpace)).GetVertices().ToArray();
            Near(new GeoPoint3(0, 0, 0), corners[0]);
            Near(new GeoPoint3(10, 0, 0), corners[1]);
            Near(new GeoPoint3(10, 10, 0), corners[2]);
            Near(new GeoPoint3(0, 10, 0), corners[3]);
        }

        [Fact]
        public void WipeoutPolylineOfAClosedHeavyPolyline_ErasesItOnYes_InOneUndoStep()
        {
            DxfPolyline2d heavy = HeavySquare(0.0);
            CadDocument document = InModel(heavy);
            string handle = heavy.Handle;

            Start(document, "WIPEOUT", "P", new[] { handle }, "Y");

            Assert.Null(document.FindEntity(handle));
            Assert.Single(All<DxfWipeout>(document.ModelSpace));
            Assert.True(document.Undo());
            Assert.NotNull(document.FindEntity(handle));
            Assert.Empty(All<DxfWipeout>(document.ModelSpace));
        }

        // AutoCAD 2021 (console): a heavy POLYLINE at ELEVATION 10, and an LWPOLYLINE with elevation 10 (group 38), give a
        // wipeout whose origin is (0, 0, 10): the frame lies in the plane of the polyline.
        [Fact]
        public void WipeoutPolylineOfAnElevatedPolyline_LiesAtItsElevation()
        {
            DxfPolyline2d heavy = HeavySquare(10.0);
            CadDocument document = InModel(heavy);

            Start(document, "WIPEOUT", "P", new[] { heavy.Handle }, "N");

            Assert.Equal(10.0, Assert.Single(All<DxfWipeout>(document.ModelSpace)).GetVertices().First().Z, 9);

            DxfPolyline light = Square(10);
            light.Elevation = 10.0;
            document = InModel(light);

            Start(document, "WIPEOUT", "P", new[] { light.Handle }, "N");

            GeoPoint3[] corners = Assert.Single(All<DxfWipeout>(document.ModelSpace)).GetVertices().ToArray();
            Assert.All(corners, c => Assert.Equal(10.0, c.Z, 9));
            Near(new GeoPoint3(10, 10, 10), corners[2]);
        }

        // AutoCAD 2021 (console): a heavy polyline with an arc segment is refused with the words of a lightweight one, a 3D
        // polyline with "Invalid polyline type selected."; either ends the command.
        [Fact]
        public void WipeoutPolylineOfAHeavyPolylineOfArcs_IsRefused_AndOfA3DPolylineSaysItIsTheWrongType()
        {
            DxfPolyline2d arcs = HeavySquare(0.0, 0.5);
            DxfPolyline3d space = new DxfPolyline3d(
                DxfPoly3dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(10, 10, 5),
                    new GeoPoint3(0, 10, 5),
                },
                true
            );
            CadDocument document = InModel(arcs, space);

            CadCommandSession session = Start(document, "WIPEOUT", "P", new[] { arcs.Handle });

            Assert.Contains("The polyline must be closed and made up of only line segments.", session.History);
            Assert.False(session.IsRunning);

            session = Start(document, "WIPEOUT", "P", new[] { space.Handle });

            Assert.Contains("Invalid polyline type selected.", session.History);
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfWipeout>(document.ModelSpace));
        }

        // AutoCAD 2021 (console): WIPEOUT Polyline with a polyface mesh (PFACE, group 70 of 64) or a polygon mesh (3DMESH 2 2,
        // group 70 of 16) picked writes "Invalid polyline type selected." and ends, as it does for a 3D polyline.
        [Fact]
        public void WipeoutPolylineOfAPolyfaceOrPolygonMesh_SaysItIsTheWrongType_AndEnds()
        {
            var polyface = new DxfPolyFaceMesh();
            var polygon = new DxfPolygonMesh(
                DxfPolyMeshType.SimpleMesh,
                2,
                2,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(0, 10, 0),
                    new GeoPoint3(10, 10, 0),
                },
                false,
                false
            );
            CadDocument document = InModel(polyface, polygon);

            foreach (DxfEntity mesh in new DxfEntity[] { polyface, polygon })
            {
                CadCommandSession session = Start(document, "WIPEOUT", "P", new[] { mesh.Handle });

                Assert.Contains("Invalid polyline type selected.", session.History);
                Assert.False(session.IsRunning);
            }

            Assert.Empty(All<DxfWipeout>(document.ModelSpace));
        }

        #endregion

        #region The handle TRIM, BREAK and LENGTHEN keep

        // AutoCAD 2021 (console): TRIM and BREAK of a circle leave an ARC under the circle's handle (CIRCLE:181 became
        // ARC:181); the arc of the circle about (0, 0) of radius 10 cut at x = 5 and x = -5 and picked at (10, 0) runs from 60
        // to 300 degrees, and BREAK from (10, 0) to (0, 10) leaves 90 to 360.
        [Fact]
        public void TrimOfACircleToAnArc_KeepsTheCirclesHandle()
        {
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), Up, 10);
            CadDocument document = InModel(
                circle,
                new DxfLine(new GeoPoint3(5, -15, 0), new GeoPoint3(5, 15, 0)),
                new DxfLine(new GeoPoint3(-5, -15, 0), new GeoPoint3(-5, 15, 0))
            );
            string handle = circle.Handle;

            Start(document, "TR", P(10, 0), Enter);

            DxfArc arc = Entity<DxfArc>(document, handle);
            Assert.Equal(10.0, arc.Radius, 9);
            Assert.Equal(Degrees(60), arc.StartAngle, 6);
            Assert.Equal(Degrees(300), arc.EndAngle, 6);
            Assert.Empty(All<DxfCircle>(document.ModelSpace));
            Assert.Single(All<DxfArc>(document.ModelSpace));
            Assert.True(document.Undo());
            Assert.Equal(10.0, Entity<DxfCircle>(document, handle).Radius, 9);
        }

        [Fact]
        public void BreakOfACircleToAnArc_KeepsTheCirclesHandle()
        {
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), Up, 10);
            CadDocument document = InModel(circle);
            string handle = circle.Handle;

            Start(document, "BREAK", P(10, 0), P(0, 10));

            DxfArc arc = Entity<DxfArc>(document, handle);
            Assert.Equal(Degrees(90), arc.StartAngle, 6);
            Assert.Equal(Degrees(360), arc.EndAngle + (arc.EndAngle < arc.StartAngle ? 2 * Math.PI : 0), 6);
            Assert.Single(All<DxfArc>(document.ModelSpace));
        }

        // AutoCAD 2021 (console), heavy POLYLINE (0,0) (10,0) (10,10): TRIM at x = 5 picked at (8, 0) and BREAK from (5,0) to
        // (10,4) give new objects under new handles (POLYLINE:155 gone, 15A and 160 made), LENGTHEN Delta -3 too (172 became
        // 177) but LENGTHEN Delta 3 keeps the handle. The 3D polyline does the same; unlike an LWPOLYLINE, whose first piece
        // keeps the handle.
        [Fact]
        public void BreakAndShorteningOfAHeavyPolyline_MakeNewObjects_AsAutoCadDoes_ButLengtheningKeepsTheHandle()
        {
            DxfPolyline2d Heavy() =>
                new DxfPolyline2d(
                    DxfPoly2dType.SimplePoly,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0), new GeoPoint3(10, 10, 0) },
                    0.0,
                    false,
                    0,
                    0,
                    null
                );

            DxfPolyline2d heavy = Heavy();
            CadDocument document = InModel(heavy);
            string handle = heavy.Handle;
            Start(document, "BREAK", P(5, 0), P(10, 4));
            Assert.Null(document.FindEntity(handle));
            Assert.Equal(2, All<DxfPolyline2d>(document.ModelSpace).Count);

            heavy = Heavy();
            document = InModel(heavy);
            handle = heavy.Handle;
            Start(document, "LEN", "DE", "-3", P(10, 9), Enter);
            Assert.Null(document.FindEntity(handle));
            Assert.Single(All<DxfPolyline2d>(document.ModelSpace));

            heavy = Heavy();
            document = InModel(heavy);
            handle = heavy.Handle;
            Start(document, "LEN", "DE", "3", P(10, 9), Enter);
            Assert.NotNull(document.FindEntity(handle));
            Assert.Single(All<DxfPolyline2d>(document.ModelSpace));
        }

        [Fact]
        public void BreakAndShorteningOfA3DPolyline_MakeNewObjects_AsAutoCadDoes_ButLengtheningKeepsTheHandle()
        {
            DxfPolyline3d Spatial() =>
                new DxfPolyline3d(
                    DxfPoly3dType.SimplePoly,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0), new GeoPoint3(10, 10, 5) },
                    false
                );

            DxfPolyline3d spatial = Spatial();
            CadDocument document = InModel(spatial);
            string handle = spatial.Handle;
            Start(document, "BREAK", P(5, 0), P(10, 4));
            Assert.Null(document.FindEntity(handle));
            Assert.Equal(2, All<DxfPolyline3d>(document.ModelSpace).Count);

            spatial = Spatial();
            document = InModel(spatial);
            handle = spatial.Handle;
            Start(document, "LEN", "DE", "-3", P(10, 9), Enter);
            Assert.Null(document.FindEntity(handle));
            Assert.Single(All<DxfPolyline3d>(document.ModelSpace));

            spatial = Spatial();
            document = InModel(spatial);
            handle = spatial.Handle;
            Start(document, "LEN", "DE", "3", P(10, 9), Enter);
            Assert.NotNull(document.FindEntity(handle));
        }

        // AutoCAD 2021 (window, LENGTHEN DYnamic with the end picked): a heavy or a lightweight polyline is refused, the heavy
        // POLYLINE (0,0) (10,0) (10,10) with the bulge 1 on the second vertex and the lightweight one alike, with "Cannot
        // LENGTHEN this object by dynamic point." and the same prompt again, "Select an object to change"; the
        // presenter used to run the end on round the arc's circle ("Specify new end point:").
        [Fact]
        public void LengthenDynamicOfAHeavyPolylineWhoseEndIsAnArc_IsRefused_AsALightweightOneIs()
        {
            DxfPolyline2d heavy = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0), new GeoPoint3(10, 10, 0) },
                0.0,
                false,
                0,
                0,
                new[] { 0.0, 1.0, 0.0 }
            );
            var light = new DxfPolyline();
            light.AddVertexAt(0, P(0, 0), 0, 0, 0);
            light.AddVertexAt(1, P(10, 0), 1, 0, 0);
            light.AddVertexAt(2, P(10, 10), 0, 0, 0);
            CadDocument document = InModel(heavy);
            string before = document.Database.ToText();

            CadCommandSession session = Start(document, "LEN", "DY", P(14, 8));

            Assert.Contains("Cannot LENGTHEN this object by dynamic point.", session.History);
            Assert.StartsWith("Select an object to change", session.PromptText, StringComparison.Ordinal);
            Assert.Equal(before, document.Database.ToText());

            document = InModel(light);
            before = document.Database.ToText();
            session = Start(document, "LEN", "DY", P(14, 8));

            Assert.Contains("Cannot LENGTHEN this object by dynamic point.", session.History);
            Assert.StartsWith("Select an object to change", session.PromptText, StringComparison.Ordinal);
            Assert.Equal(before, document.Database.ToText());
        }

        private static DxfPolyline2d HeavyOpen(double[] bulges, params GeoPoint3[] vertices) =>
            new DxfPolyline2d(DxfPoly2dType.SimplePoly, vertices, 0.0, false, 0, 0, bulges);

        private static DxfPolyline LightOpen(params GeoPoint2[] vertices)
        {
            var polyline = new DxfPolyline();

            for (int i = 0; i < vertices.Length; i++)
            {
                polyline.AddVertexAt(i, vertices[i], 0, 0, 0);
            }

            return polyline;
        }

        // LENGTHEN DElta of a polyline whose end segment has no length is refused in its own words and the next object asked,
        // the lengthenings before it kept (it was DYnamic that said it before AutoCAD 2021's window showed Dynamic refused on
        // every polyline); the shapes are heavy (0,0) (10,0) (10,10) (10,10) with the bulge 1 on the second vertex, heavy (0,0)
        // (10,0) (10,0), the lightweight (0,0) (10,0) (10,10) (10,10), and the lightweight (0,0) (0,0) (10,0) picked at its
        // start; the line lengthened first keeps its end.
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void LengthenDeltaOfAPolylineWithNoLengthAtItsEnd_RefusesIt_AndKeepsTheObjectsLengthenedBefore(int kind)
        {
            var line = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0));
            DxfCurve polyline;
            GeoPoint2 pick;

            switch (kind)
            {
                case 0:
                    polyline = HeavyOpen(
                        new[] { 0.0, 1.0, 0.0, 0.0 },
                        new GeoPoint3(0, 0, 0),
                        new GeoPoint3(10, 0, 0),
                        new GeoPoint3(10, 10, 0),
                        new GeoPoint3(10, 10, 0)
                    );
                    pick = P(14, 8);
                    break;
                case 1:
                    polyline = HeavyOpen(
                        new[] { 0.0, 0.0, 0.0 },
                        new GeoPoint3(0, 0, 0),
                        new GeoPoint3(10, 0, 0),
                        new GeoPoint3(10, 0, 0)
                    );
                    pick = P(9, 0);
                    break;
                case 2:
                    polyline = LightOpen(P(0, 0), P(10, 0), P(10, 10), P(10, 10));
                    pick = P(10, 9);
                    break;
                default:
                    polyline = LightOpen(P(0, 0), P(0, 0), P(10, 0));
                    pick = P(1, 0);
                    break;
            }

            CadDocument document = InModel(line, polyline);

            CadCommandSession session = Start(document, "LEN", "DE", "5", P(9, 20), pick, Enter);

            Assert.DoesNotContain(session.History, l => l.StartsWith("*Error*", StringComparison.Ordinal));
            Assert.Contains("Cannot lengthen this object: its end segment has no length.", session.History);
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(15, 20, 0), Entity<DxfLine>(document, line.Handle).EndPoint, 1E-6);
        }

        // AutoCAD 2021 (window and console): LENGTHEN DYnamic refuses an open lightweight polyline of one segment or of three,
        // one with an arc segment, an old-style 2D polyline, a 3D polyline and a spline with "Cannot LENGTHEN this object by
        // dynamic point." and asks "Select an object to change" again; a point that hits nothing prints nothing.
        // The object stays as it was.
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        public void LengthenDynamicOfAnOpenPolylineOrSpline_IsRefused_AndAsksTheObjectAgain(int kind)
        {
            DxfCurve curve;

            switch (kind)
            {
                case 0:
                    curve = LightOpen(P(0, 0), P(100, 0));
                    break;
                case 1:
                    curve = LightOpen(P(0, 0), P(100, 0), P(100, 50));
                    break;
                case 2:
                    var arced = new DxfPolyline();
                    arced.AddVertexAt(0, P(0, 0), 0, 0, 0);
                    arced.AddVertexAt(1, P(100, 0), 0.5, 0, 0);
                    arced.AddVertexAt(2, P(100, 50), 0, 0, 0);
                    curve = arced;
                    break;
                case 3:
                    curve = HeavyOpen(
                        new[] { 0.0, 0.0, 0.0 },
                        new GeoPoint3(0, 0, 0),
                        new GeoPoint3(100, 0, 0),
                        new GeoPoint3(100, 50, 0)
                    );
                    break;
                case 4:
                    curve = new DxfPolyline3d(
                        DxfPoly3dType.SimplePoly,
                        new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 5) },
                        false
                    );
                    break;
                default:
                    curve = AnOpenSpline();
                    break;
            }

            CadDocument document = InModel(curve);
            string before = document.Database.ToText();

            CadCommandSession session = Start(document, "LEN", "DY", kind == 5 ? P(0, 0) : P(50, 0));

            Assert.Contains("Cannot LENGTHEN this object by dynamic point.", session.History);
            Assert.DoesNotContain(session.History, l => l == "Specify new end point:");
            Assert.True(session.IsRunning);
            Assert.StartsWith("Select an object to change", session.PromptText, StringComparison.Ordinal);

            // A point that hits nothing prints nothing and asks again.
            int lines = session.History.Count;
            Run(session, P(500, 500));
            Assert.StartsWith("Select an object to change", session.PromptText, StringComparison.Ordinal);
            Assert.Equal(before, document.Database.ToText());
            Assert.DoesNotContain(session.History.Skip(lines), l => l.StartsWith("Cannot", StringComparison.Ordinal));
        }

        private static DxfSpline AnOpenSpline() =>
            new DxfSpline(
                2,
                false,
                false,
                false,
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(50, 100, 0), new GeoPoint3(100, 0, 0) },
                new[] { 0.0, 0, 0, 1, 1, 1 },
                null,
                0,
                0
            );

        // AutoCAD 2021 (window): a closed polyline is refused with "Cannot LENGTHEN this object." in capitals, by DYnamic and
        // by DElta alike.
        [Theory]
        [InlineData("DY")]
        [InlineData("DE")]
        public void LengthenOfAClosedPolyline_SaysCannotLengthenThisObject_InAutoCadsCapitals(string mode)
        {
            CadDocument document = InModel(Square(100));
            string before = document.Database.ToText();

            CadCommandSession session =
                mode == "DE" ? Start(document, "LEN", "DE", "5", P(50, 0)) : Start(document, "LEN", "DY", P(50, 0));

            Assert.Contains("Cannot LENGTHEN this object.", session.History);
            Assert.DoesNotContain(session.History, l => l.StartsWith("Cannot lengthen", StringComparison.Ordinal));
            Assert.Equal(before, document.Database.ToText());
        }

        // AutoCAD 2021 (window): a circle, a whole ellipse, a ray, a construction line and a text are refused in capitals too.
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        public void LengthenOfACircleAWholeEllipseARayAConstructionLineAndAText_SaysCannotLengthenThisObject_InCapitals(
            int kind
        )
        {
            CadDocument document;
            GeoPoint2 pick = P(10, 0);

            switch (kind)
            {
                case 0:
                    document = InModel(new DxfCircle(new GeoPoint3(0, 0, 0), Up, 10));
                    break;
                case 1:
                    document = InModel(
                        new DxfEllipse(new GeoPoint3(0, 0, 0), Up, new GeoVector3(20, 0, 0), 0.5, 0, 2 * Math.PI)
                    );
                    pick = P(20, 0);
                    break;
                case 2:
                    document = InModel(
                        new DxfRay { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(1, 0, 0) }
                    );
                    break;
                case 3:
                    document = InModel(
                        new DxfXline { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(1, 0, 0) }
                    );
                    break;
                default:
                    // The text of the plan, NOTE 5 high at (0, 200).
                    document = Plan();
                    pick = P(5, 202);
                    break;
            }

            CadCommandSession session = Start(document, "LEN", "DE", "5", pick);

            Assert.Contains("Cannot LENGTHEN this object.", session.History);
            Assert.DoesNotContain(session.History, l => l.StartsWith("Cannot lengthen", StringComparison.Ordinal));
        }

        // AutoCAD 2021 (console, fit spline 179.884 long): DElta 10, Percent 150 and Total 300 would run the end on and are
        // refused with "Cannot LENGTHEN this object."; DElta -10, Percent 50 and Total 80 shorten it.
        [Fact]
        public void LengthenDeltaOfASplineThatWouldRunOn_SaysCannotLengthenThisObject_AndShorteningStillWorks()
        {
            DxfSpline spline = AnOpenSpline();
            CadDocument document = InModel(spline);
            string before = document.Database.ToText();

            CadCommandSession session = Start(document, "LEN", "DE", "10", P(0, 0));

            Assert.Contains("Cannot LENGTHEN this object.", session.History);
            Assert.DoesNotContain(session.History, l => l.StartsWith("Cannot lengthen", StringComparison.Ordinal));
            Assert.Equal(before, document.Database.ToText());

            spline = AnOpenSpline();
            document = InModel(spline);
            double length = spline.GetDistanceAtParameter(spline.EndParam);
            Start(document, "LEN", "DE", "-10", P(0, 0), Enter);

            DxfSpline shorter = All<DxfSpline>(document.ModelSpace).Single();
            Assert.Equal(length - 10, shorter.GetDistanceAtParameter(shorter.EndParam), 3);
        }

        // AutoCAD 2021 (console, the same spline): Percent 150 and Total 300 run the end on and are refused as Delta 10 is.
        [Theory]
        [InlineData("P", "150")]
        [InlineData("T", "300")]
        public void LengthenPercentOrTotalOfASplineThatWouldRunOn_SaysCannotLengthenThisObject(
            string mode,
            string value
        )
        {
            CadDocument document = InModel(AnOpenSpline());
            string before = document.Database.ToText();

            CadCommandSession session = Start(document, "LEN", mode, value, P(0, 0));

            Assert.Contains("Cannot LENGTHEN this object.", session.History);
            Assert.DoesNotContain(session.History, l => l.StartsWith("Cannot lengthen", StringComparison.Ordinal));
            Assert.Equal(before, document.Database.ToText());
        }

        // AutoCAD 2021 (console): EXTEND of a lightweight polyline (0,0) (10,0) (10,0) with an edge at x = 20 says "Object does
        // not intersect an edge." and leaves it as it is, where the same polyline without the repeat runs on to (20,0).
        [Fact]
        public void ExtendAPolylineWithNoLengthAtItsEnd_SaysItDoesNotIntersectAnEdge_AndLeavesIt()
        {
            DxfPolyline polyline = LightOpen(P(0, 0), P(10, 0), P(10, 0));
            CadDocument document = InModel(polyline, new DxfLine(new GeoPoint3(20, -10, 0), new GeoPoint3(20, 10, 0)));

            CadCommandSession session = Start(document, "EX", P(9, 0), Enter);

            Assert.DoesNotContain(session.History, l => l.StartsWith("*Error*", StringComparison.Ordinal));
            Assert.Contains("Object does not intersect an edge.", session.History);
            Assert.Equal(3, Entity<DxfPolyline>(document, polyline.Handle).NumberOfVertices);
            Near(P(10, 0), Entity<DxfPolyline>(document, polyline.Handle).GetPoint2dAt(2));
        }
        #endregion

        #region entmod and entmake of a circle or an arc with a radius below nought

        private static CadCommandSession Routine() => Session(Blank());

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        // AutoCAD 2021 (console): (entmod (subst (cons 40 -5.0) (assoc 40 e) e)) of a circle writes "Invalid circle radius
        // (-5.0000) defaulted to 1.0000." and leaves radius 1; an arc the same with "arc"; entmake of an arc of radius -5 the
        // same; a radius of nought is kept, with no message.
        [Fact]
        public void EntmodOfACircleWithANegativeRadius_SetsRadiusOneAndSaysSo()
        {
            CadCommandSession session = Routine();
            Value(session, "(entmake '((0 . \"CIRCLE\") (10 0 0 0) (40 . 5.0)))");
            Value(session, "(setq e (entget (entlast)))");

            Value(session, "(entmod (subst (cons 40 -5.0) (assoc 40 e) e))");

            Assert.Equal("1.0", Value(session, "(cdr (assoc 40 (entget (entlast))))"));
            Assert.Contains(session.History, l =>
                l.TrimEnd() == "Invalid circle radius (-5.0000) defaulted to 1.0000."
            );
        }

        [Fact]
        public void EntmodOfAnArcWithANegativeRadius_SetsRadiusOneAndSaysSo()
        {
            CadCommandSession session = Routine();
            Value(session, "(entmake '((0 . \"ARC\") (10 0 0 0) (40 . 5.0) (50 . 0.0) (51 . 1.5708)))");
            Value(session, "(setq e (entget (entlast)))");

            Value(session, "(entmod (subst (cons 40 -5.0) (assoc 40 e) e))");

            Assert.Equal("1.0", Value(session, "(cdr (assoc 40 (entget (entlast))))"));
            Assert.Contains(session.History, l => l.TrimEnd() == "Invalid arc radius (-5.0000) defaulted to 1.0000.");
        }

        [Fact]
        public void EntmakeOfAnArcWithANegativeRadius_MakesRadiusOneAndSaysSo()
        {
            CadCommandSession session = Routine();

            Value(session, "(entmake '((0 . \"ARC\") (10 0 0 0) (40 . -5.0) (50 . 0.0) (51 . 1.5708)))");

            Assert.Equal("1.0", Value(session, "(cdr (assoc 40 (entget (entlast))))"));
            Assert.Contains(session.History, l => l.TrimEnd() == "Invalid arc radius (-5.0000) defaulted to 1.0000.");
        }

        [Fact]
        public void EntmakeOfACircleWithAWholeNegativeRadius_SaysSoToFourPlaces()
        {
            CadCommandSession session = Routine();

            Value(session, "(entmake '((0 . \"CIRCLE\") (10 0 0 0) (40 . -3)))");

            Assert.Equal("1.0", Value(session, "(cdr (assoc 40 (entget (entlast))))"));
            Assert.Contains(session.History, l =>
                l.TrimEnd() == "Invalid circle radius (-3.0000) defaulted to 1.0000."
            );
        }

        [Fact]
        public void EntmodAndEntmakeWithARadiusOfNought_KeepItWithNoMessage()
        {
            CadCommandSession session = Routine();
            Value(session, "(entmake '((0 . \"CIRCLE\") (10 0 0 0) (40 . 5.0)))");
            Value(session, "(setq e (entget (entlast)))");
            int before = session.History.Count;

            Value(session, "(entmod (subst (cons 40 0.0) (assoc 40 e) e))");
            Value(session, "(entmake '((0 . \"ARC\") (10 0 0 0) (40 . 0.0) (50 . 0.0) (51 . 1.5708)))");

            Assert.Equal("0.0", Value(session, "(cdr (assoc 40 (entget (entlast))))"));
            Assert.DoesNotContain(session.History.Skip(before), l => l.Contains("defaulted"));
        }

        #endregion
    }
}
