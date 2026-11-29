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
