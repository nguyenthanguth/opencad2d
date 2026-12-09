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
    /// The grips of an ellipse, a point, an xline, a ray, a 2D solid, a leader, a multileader and a wipeout, which AutoCAD 2021
    /// shows and the presenter once left out, and what dragging each does: one undo step through the grip edit, in the five
    /// modes, Esc leaving the drawing as it was.
    /// </summary>
    public class GripShapeTests
    {
        private const double Close = 1E-9;

        private static readonly GeoVector3 Up = new GeoVector3(0.0, 0.0, 1.0);

        /// <summary>The ellipse about (100, 0) with the major radius 100 along x and the minor 50, whole.</summary>
        private static DxfEllipse WholeEllipse() =>
            new DxfEllipse(new GeoPoint3(100, 0, 0), Up, new GeoVector3(100, 0, 0), 0.5, 0.0, 2.0 * Math.PI);

        private static string Add(CadDocument document, DxfEntity entity)
        {
            document.Database.ModelSpace.AppendEntity(entity);
            return entity.Handle;
        }

        private static CadCommandSession Hot(CadDocument document, string handle, int grip)
        {
            document.Selection.Set(new[] { handle });
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(handle, grip) }));
            return session;
        }

        private static GeoPoint2 GripAt(CadDocument document, string handle, int grip) =>
            CadGrips.Of(document.FindEntity(handle))[grip].Point;

        private static List<GeoPoint2> Points(CadDocument document, string handle) =>
            CadGrips.Of(document.FindEntity(handle)).Select(g => g.Point).ToList();

        /// <summary>Drags a grip with a grip edit to a point and takes the step back, checking it was one.</summary>
        private static void DragThenUndo(CadDocument document, string handle, int grip, GeoPoint2 to)
        {
            List<GeoPoint2> before = Points(document, handle);
            CadCommandSession session = Hot(document, handle, grip);
            Run(session, to);
            Assert.False(session.IsRunning);
            Assert.Equal("GRIP", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.True(!document.CanUndo || document.NextUndo.Name != "GRIP");
            List<GeoPoint2> after = Points(document, handle);
            Assert.Equal(before.Count, after.Count);

            for (int i = 0; i < before.Count; i++)
            {
                Near(before[i], after[i]);
            }
        }

        #region Ellipse

        [Fact]
        public void AnEllipseHasItsCentreAndTheEndsOfItsAxes_AndAnEllipticalArcItsTwoEndsAsWell()
        {
            CadDocument document = Blank();
            string handle = Add(document, WholeEllipse());
            var arc = new DxfEllipse(new GeoPoint3(100, 0, 0), Up, new GeoVector3(100, 0, 0), 0.5, 0.0, Math.PI / 2.0);
            string arcHandle = Add(document, arc);

            IReadOnlyList<CadGrip> grips = CadGrips.Of(document.FindEntity(handle));
            Assert.Equal(
                new[]
                {
                    CadGripKind.Center,
                    CadGripKind.Quadrant,
                    CadGripKind.Quadrant,
                    CadGripKind.Quadrant,
                    CadGripKind.Quadrant,
                },
                grips.Select(g => g.Kind)
            );
            Near(P(100, 0), grips[0].Point);
            Near(P(200, 0), grips[1].Point);
            Near(P(100, 50), grips[2].Point);
            Near(P(0, 0), grips[3].Point);
            Near(P(100, -50), grips[4].Point);

            // The arc from 0 to 90 degrees: its start (200, 0) and its end (100, 50) after the five.
            IReadOnlyList<CadGrip> arcGrips = CadGrips.Of(document.FindEntity(arcHandle));
            Assert.Equal(7, arcGrips.Count);
            Assert.Equal(CadGripKind.End, arcGrips[5].Kind);
            Assert.Equal(CadGripKind.End, arcGrips[6].Kind);
            Near(P(200, 0), arcGrips[5].Point);
            Near(P(100, 50), arcGrips[6].Point);
        }

        [Fact]
        public void TheMajorAxisGripOfAnEllipse_GivesTheMajorRadiusThePointsDistance_TheCentreStays_OneUndoStep()
        {
            CadDocument document = Blank();
            string handle = Add(document, WholeEllipse());

            Run(Hot(document, handle, 1), P(250, 0));

            DxfEllipse ellipse = Entity<DxfEllipse>(document, handle);
            Near(new GeoPoint3(100, 0, 0), ellipse.Center);
            Assert.Equal(150.0, ellipse.MajorRadius, 9);
            Assert.Equal(50.0, ellipse.MinorRadius, 9);
            Assert.Equal("GRIP", document.NextUndo.Name);

            Assert.True(document.Undo());
            Assert.Equal(100.0, Entity<DxfEllipse>(document, handle).MajorRadius, 9);
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void TheOppositeMajorGripAndTheMinorGrips_ChangeTheirOwnAxis_AndAGripPulledAcrossKeepsItsAxisWay()
        {
            CadDocument document = Blank();
            string handle = Add(document, WholeEllipse());

            // The far end of the major axis, at (0, 0), pulled to (-20, 0): the major radius 120.
            Run(Hot(document, handle, 3), P(-20, 0));
            Assert.Equal(120.0, Entity<DxfEllipse>(document, handle).MajorRadius, 9);

            // The minor axis's end at (100, 50) pulled to (100, 80): the minor radius 80, the major kept.
            Run(Hot(document, handle, 2), P(100, 80));
            DxfEllipse ellipse = Entity<DxfEllipse>(document, handle);
            Assert.Equal(120.0, ellipse.MajorRadius, 9);
            Assert.Equal(80.0, ellipse.MinorRadius, 9);

            // The major grip, now at (220, 0), pulled up to (100, 150): only the length is taken, 150, the axis staying along x.
            Run(Hot(document, handle, 1), P(100, 150));
            ellipse = Entity<DxfEllipse>(document, handle);
            Near(new GeoPoint3(150, 0, 0), new GeoPoint3(ellipse.MajorAxis.X, ellipse.MajorAxis.Y, 0.0));
            Assert.Equal(80.0, ellipse.MinorRadius, 9);
            Near(new GeoPoint3(100, 0, 0), ellipse.Center);
        }

        [Fact]
        public void AnAxisStretchedPastTheOther_TakesItsPlaceAsTheMajorAxis_AnEllipticalArcKeepingItsEnds()
        {
            CadDocument document = Blank();
            string handle = Add(document, WholeEllipse());
            var arc = new DxfEllipse(new GeoPoint3(100, 0, 0), Up, new GeoVector3(100, 0, 0), 0.5, 0.0, Math.PI / 2.0);
            string arcHandle = Add(document, arc);

            // The minor grip at (100, 50) pulled to (100, 130): 130 along y is the major axis, the old one the minor.
            Run(Hot(document, handle, 2), P(100, 130));
            DxfEllipse ellipse = Entity<DxfEllipse>(document, handle);
            Assert.Equal(130.0, ellipse.MajorRadius, 9);
            Assert.Equal(100.0, ellipse.MinorRadius, 9);
            Near(new GeoPoint3(0, 130, 0), new GeoPoint3(ellipse.MajorAxis.X, ellipse.MajorAxis.Y, 0.0));

            // The arc from 0 to 90 degrees: the same pull leaves its start at (200, 0) and its end at (100, 130).
            Run(Hot(document, arcHandle, 2), P(100, 130));
            IReadOnlyList<CadGrip> grips = CadGrips.Of(document.FindEntity(arcHandle));
            Near(P(200, 0), grips[5].Point, 1E-6);
            Near(P(100, 130), grips[6].Point, 1E-6);
        }

        [Fact]
        public void AnEndOfAnEllipticalArcDragged_TakesTheAngleOfThePoint_TheEllipseAndTheOtherEndKept()
        {
            CadDocument document = Blank();
            var arc = new DxfEllipse(new GeoPoint3(100, 0, 0), Up, new GeoVector3(100, 0, 0), 0.5, 0.0, Math.PI / 2.0);
            string handle = Add(document, arc);

            // The end at (100, 50) dragged to (150, 100): the point is at the angle atan2(100, 50) from the centre.
            Run(Hot(document, handle, 6), P(150, 100));

            DxfEllipse ellipse = Entity<DxfEllipse>(document, handle);
            Assert.Equal(Math.Atan2(100.0, 50.0), ellipse.EndAngle, 9);
            Assert.Equal(0.0, ellipse.StartAngle, 9);
            Assert.Equal(0.5, ellipse.RadiusRatio, 9);
            Near(new GeoPoint3(100, 0, 0), ellipse.Center);
        }

        #endregion

        #region Point, xline, ray

        [Fact]
        public void APointHasOneGrip_WhichMovesIt()
        {
            CadDocument document = Blank();
            string handle = Add(document, new DxfDBPoint(new GeoPoint3(5, 5, 0)));

            Assert.Single(CadGrips.Of(document.FindEntity(handle)));
            Near(P(5, 5), GripAt(document, handle, 0));

            Run(Hot(document, handle, 0), P(10, 20));
            Near(new GeoPoint3(10, 20, 0), Entity<DxfDBPoint>(document, handle).Position);
            Assert.Equal("GRIP", document.NextUndo.Name);
            Assert.True(document.Undo());
            Near(new GeoPoint3(5, 5, 0), Entity<DxfDBPoint>(document, handle).Position);
        }

        private static DxfXline Xline(double x, double y, double dx, double dy) =>
            new DxfXline { BasePoint = new GeoPoint3(x, y, 0), UnitDir = new GeoVector3(dx, dy, 0) };

        [Fact]
        public void AnXlineHasItsBasePointAndAGripEachSideAlongIt_TheBaseMovesItTheOthersTurnItAboutTheBase()
        {
            CadDocument document = Blank();
            string handle = Add(document, Xline(0, 0, 1, 0));

            IReadOnlyList<CadGrip> grips = CadGrips.Of(document.FindEntity(handle));
            Assert.Equal(3, grips.Count);
            Near(P(0, 0), grips[0].Point);
            Assert.Equal(grips[1].Point.X, -grips[2].Point.X, 9);
            Assert.True(grips[1].Point.X > 0.0);
            Assert.Equal(0.0, grips[1].Point.Y, 9);

            // The grip on the positive side dragged to (0, 50): the line stands on the y axis, its base point where it was.
            Run(Hot(document, handle, 1), P(0, 50));
            DxfXline xline = Entity<DxfXline>(document, handle);
            Near(new GeoPoint3(0, 0, 0), xline.BasePoint);
            Near(new GeoPoint3(0, 1, 0), new GeoPoint3(xline.UnitDir.X, xline.UnitDir.Y, 0));

            // The grip on the other side dragged to (30, 0): the way from the base point, turned about it, is the opposite.
            Run(Hot(document, handle, 2), P(30, 0));
            xline = Entity<DxfXline>(document, handle);
            Near(new GeoPoint3(-1, 0, 0), new GeoPoint3(xline.UnitDir.X, xline.UnitDir.Y, 0));
            Assert.Equal("GRIP", document.NextUndo.Name);

            // The base grip moves the whole line.
            Run(Hot(document, handle, 0), P(10, 10));
            xline = Entity<DxfXline>(document, handle);
            Near(new GeoPoint3(10, 10, 0), xline.BasePoint);
            Near(new GeoPoint3(-1, 0, 0), new GeoPoint3(xline.UnitDir.X, xline.UnitDir.Y, 0));
        }

        [Fact]
        public void ARayHasItsStartAndOneGripAlongIt_TheStartMovesItTheOtherTurnsIt()
        {
            CadDocument document = Blank();
            var ray = new DxfRay { BasePoint = new GeoPoint3(10, 10, 0), UnitDir = new GeoVector3(1, 0, 0) };
            string handle = Add(document, ray);

            IReadOnlyList<CadGrip> grips = CadGrips.Of(document.FindEntity(handle));
            Assert.Equal(2, grips.Count);
            Near(P(10, 10), grips[0].Point);
            Assert.True(grips[1].Point.X > 10.0);

            Run(Hot(document, handle, 1), P(10, 60));
            DxfRay turned = Entity<DxfRay>(document, handle);
            Near(new GeoPoint3(10, 10, 0), turned.BasePoint);
            Near(new GeoPoint3(0, 1, 0), new GeoPoint3(turned.UnitDir.X, turned.UnitDir.Y, 0));

            Run(Hot(document, handle, 0), P(0, 0));
            Near(new GeoPoint3(0, 0, 0), Entity<DxfRay>(document, handle).BasePoint);
        }

        [Fact]
        public void ADirectionGripDraggedOntoTheBasePoint_IsRefused_AndLeavesTheLine()
        {
            CadDocument document = Blank();
            string handle = Add(document, Xline(0, 0, 1, 0));

            CadEditResult refused = document.GripDrag(handle, 1, P(0, 0));
            Assert.False(refused.Succeeded);
            Assert.Equal("A direction needs a point apart from the base point.", refused.Message);
            DxfXline unchanged = Entity<DxfXline>(document, handle);
            Near(new GeoPoint3(1, 0, 0), new GeoPoint3(unchanged.UnitDir.X, unchanged.UnitDir.Y, 0));
            Assert.False(document.CanUndo);
        }

        #endregion

        #region 2D solid, leader, wipeout

        [Fact]
        public void ASolidHasAGripOnEachCorner_ATriangleOnItsThree_OneDraggedMovesThatCorner()
        {
            CadDocument document = Blank();
            var quad = new DxfSolid(
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(40, 0, 0),
                new GeoPoint3(0, 20, 0),
                new GeoPoint3(40, 20, 0)
            );
            string handle = Add(document, quad);
            var triangle = new DxfSolid(new GeoPoint3(0, 50, 0), new GeoPoint3(40, 50, 0), new GeoPoint3(20, 70, 0));
            string triangleHandle = Add(document, triangle);
            Assert.Equal(new[] { P(0, 0), P(40, 0), P(0, 20), P(40, 20) }, Points(document, handle).ToArray());

            Run(Hot(document, handle, 3), P(50, 30));
            Near(new GeoPoint3(50, 30, 0), Entity<DxfSolid>(document, handle).GetPointAt(3));
            Near(new GeoPoint3(0, 20, 0), Entity<DxfSolid>(document, handle).GetPointAt(2));
            Assert.Equal("GRIP", document.NextUndo.Name);

            Assert.Equal(3, CadGrips.Of(document.FindEntity(triangleHandle)).Count);

            Run(Hot(document, triangleHandle, 2), P(20, 90));
            DxfSolid moved = Entity<DxfSolid>(document, triangleHandle);
            Near(new GeoPoint3(20, 90, 0), moved.GetPointAt(2));
            Near(new GeoPoint3(20, 90, 0), moved.GetPointAt(3));
        }

        private static CadDocument LeaderDrawing(out string handle)
        {
            CadDocument document = Blank();
            Run(Session(document), "LEADER", P(0, 50), P(10, 60), P(20, 60), Enter, "Hi", Enter);
            handle = Assert.Single(All<DxfLeader>(document.ModelSpace)).Handle;
            return document;
        }

        [Fact]
        public void ALeaderHasAGripOnEachVertex_OneDraggedMovesThatVertexAlone()
        {
            CadDocument document = LeaderDrawing(out string handle);
            DxfLeader leader = Entity<DxfLeader>(document, handle);
            Assert.Equal(leader.NumVertices, CadGrips.Of(leader).Count);
            Assert.True(CadGrips.Of(leader).Count >= 2);
            Near(P(0, 50), GripAt(document, handle, 0));
            Near(P(10, 60), GripAt(document, handle, 1));

            Run(Hot(document, handle, 0), P(-5, 45));
            leader = Entity<DxfLeader>(document, handle);
            Near(new GeoPoint3(-5, 45, 0), leader.VertexAt(0));
            Near(new GeoPoint3(10, 60, 0), leader.VertexAt(1));
            Assert.Equal("GRIP", document.NextUndo.Name);
            Assert.True(document.Undo());
            Near(new GeoPoint3(0, 50, 0), Entity<DxfLeader>(document, handle).VertexAt(0));
        }

        private static DxfWipeout Wipeout()
        {
            var wipeout = new DxfWipeout();
            wipeout.SetFrom(new[] { P(0, 0), P(40, 0), P(40, 20), P(0, 20), P(0, 0) }, Up);
            return wipeout;
        }

        [Fact]
        public void AWipeoutHasAGripOnEachCornerOfItsPolygon_OneDraggedMovesThatCorner()
        {
            CadDocument document = Blank();
            string handle = Add(document, Wipeout());

            List<GeoPoint2> grips = Points(document, handle);
            Assert.Equal(4, grips.Count);
            Assert.Contains(grips, p => (p - P(0, 0)).Length < 1E-6);
            Assert.Contains(grips, p => (p - P(40, 20)).Length < 1E-6);

            int corner = grips.FindIndex(p => (p - P(40, 20)).Length < 1E-6);
            Run(Hot(document, handle, corner), P(60, 30));

            IReadOnlyList<GeoPoint3> vertices = Entity<DxfWipeout>(document, handle).GetVertices();
            Assert.Contains(vertices, p => p.DistanceTo(new GeoPoint3(60, 30, 0)) < 1E-6);
            Assert.DoesNotContain(vertices, p => p.DistanceTo(new GeoPoint3(40, 20, 0)) < 1E-6);
            Assert.Contains(vertices, p => p.DistanceTo(new GeoPoint3(0, 0, 0)) < 1E-6);
            Assert.Equal(4, Points(document, handle).Count);
            Assert.Equal("GRIP", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Contains(Entity<DxfWipeout>(document, handle).GetVertices(), p =>
                p.DistanceTo(new GeoPoint3(40, 20, 0)) < 1E-6
            );
        }

        #endregion

        [Fact]
        public void TheStartOfAnEllipticalArcStretched_TakesTheAngleOfThePoint_TheEndKept()
        {
            CadDocument document = Blank();
            var arc = new DxfEllipse(new GeoPoint3(100, 0, 0), Up, new GeoVector3(100, 0, 0), 0.5, 0.0, Math.PI / 2.0);
            string handle = Add(document, arc);

            // The start at (200, 0) stretched to (100, -50), straight below the centre: 270 degrees.
            Run(Hot(document, handle, 5), P(100, -50));

            DxfEllipse ellipse = Entity<DxfEllipse>(document, handle);
            Assert.Equal(1.5 * Math.PI, ellipse.StartAngle, 9);
            Assert.Equal(Math.PI / 2.0, ellipse.EndAngle, 9);
            Assert.Equal(0.5, ellipse.RadiusRatio, 9);
            Assert.Equal("GRIP", document.NextUndo.Name);
        }

        [Fact]
        public void AnEllipseOrAnEntityNotInThePlan_HasNoGrips()
        {
            CadDocument document = Blank();
            var tilted = new DxfWipeout();
            tilted.SetFrom(new[] { P(0, 0), P(40, 0), P(40, 20), P(0, 20), P(0, 0) }, Up);
            tilted.TransformBy(GeoTransform3.RotationX(Math.PI / 2.0));
            string wipeout = Add(document, tilted);
            Assert.Empty(CadGrips.Of(document.FindEntity(wipeout)));
            Assert.False(document.GripDrag(wipeout, 0, P(5, 5)).Succeeded);

            CadDocument leaders = LeaderDrawing(out string leader);
            Entity<DxfLeader>(leaders, leader).TransformBy(GeoTransform3.RotationX(Math.PI / 2.0));
            Assert.Empty(CadGrips.Of(leaders.FindEntity(leader)));

            CadDocument multi = MLeaderDrawing(out string mleader);
            Entity<DxfMLeader>(multi, mleader).TransformBy(GeoTransform3.RotationX(Math.PI / 2.0));
            Assert.Empty(CadGrips.Of(multi.FindEntity(mleader)));
        }

        [Fact]
        public void TheGripsOfAnXlineAndARay_StandSixtyPixelsOffTheBasePoint_WhereTheViewIsKnown()
        {
            CadDocument document = Blank();
            string xline = Add(document, Xline(0, 0, 1, 0));
            string ray = Add(
                document,
                new DxfRay { BasePoint = new GeoPoint3(10, 10, 0), UnitDir = new GeoVector3(0, 1, 0) }
            );

            // 2 drawing units to a pixel, then 0.05: 120 and 3 units off the base point; 100 with no view.
            foreach (double unit in new[] { 2.0, 0.05 })
            {
                IReadOnlyList<CadGrip> grips = CadGrips.OfAt(document.FindEntity(xline), unit);
                Assert.Equal(60.0 * unit, grips[1].Point.X, 9);
                Assert.Equal(-60.0 * unit, grips[2].Point.X, 9);
                IReadOnlyList<CadGrip> rays = CadGrips.ShownAt(document, document.FindEntity(ray), unit);
                Near(P(10, 10 + 60.0 * unit), rays[1].Point);
            }

            Assert.Equal(100.0, CadGrips.Of(document.FindEntity(xline))[1].Point.X, 9);
            Assert.Equal(100.0, CadGrips.OfAt(document.FindEntity(xline), 0.0)[1].Point.X, 9);
        }

        #region Multileader

        private static CadDocument MLeaderDrawing(out string handle)
        {
            CadDocument document = BlankWithMLeaderStyle();
            Run(Session(document), "MLD", P(0, 0), P(30, 20), "B-12");
            handle = Assert.Single(All<DxfMLeader>(document.ModelSpace)).Handle;
            return document;
        }

        [Fact]
        public void AMultileaderHasTheArrowheadTheLandingTheLandingsEndAndTheWords_EachDraggedAsAutoCadsIs()
        {
            CadDocument document = MLeaderDrawing(out string handle);
            DxfMLeader mleader = Entity<DxfMLeader>(document, handle);
            IReadOnlyList<CadGrip> grips = CadGrips.Of(mleader);

            Assert.Equal(5, grips.Count);
            Assert.Equal(CadGripKind.MLeaderTextWidth, grips[4].Kind);
            Near(P(0, 0), grips[0].Point);
            Near(P(30, 20), grips[1].Point);
            GeoPoint3 text = mleader.TextLocation;
            Near(P(text.X, text.Y), grips[3].Point);
            Assert.True(grips[2].Point.X > grips[1].Point.X);
            Assert.True(grips[2].Point.X <= grips[3].Point.X);

            // The arrowhead moves alone.
            Run(Hot(document, handle, 0), P(0, -10));
            mleader = Entity<DxfMLeader>(document, handle);
            Near(
                new GeoPoint3(0, -10, 0),
                mleader.GetFirstVertex(mleader.GetLeaderLineIndexes(mleader.GetLeaderIndexes()[0])[0])
            );
            Assert.Equal("GRIP", document.NextUndo.Name);
            Assert.True(document.Undo());

            // The words' grip moves the words and the landing, the arrowhead staying.
            DxfMLeader before = Entity<DxfMLeader>(document, handle);
            GeoPoint3 wasText = before.TextLocation;
            Run(Hot(document, handle, 3), P(grips[3].Point.X + 15, grips[3].Point.Y + 10));
            mleader = Entity<DxfMLeader>(document, handle);
            Near(new GeoPoint3(wasText.X + 15, wasText.Y + 10, wasText.Z), mleader.TextLocation, 1E-6);
            Near(
                new GeoPoint3(0, 0, 0),
                mleader.GetFirstVertex(mleader.GetLeaderLineIndexes(mleader.GetLeaderIndexes()[0])[0])
            );
            Near(P(45, 30), CadGrips.Of(mleader)[1].Point, 1E-6);
        }

        [Fact]
        public void TheLandingAndTheLandingsEndOfAMultileaderStretched_MoveAsTheLibraryMovesThem()
        {
            CadDocument document = MLeaderDrawing(out string handle);
            DxfMLeader before = Entity<DxfMLeader>(document, handle);
            IReadOnlyList<CadGrip> grips = CadGrips.Of(before);
            GeoPoint3 wasText = before.TextLocation;
            GeoPoint2 landing = grips[1].Point;
            GeoPoint2 landingEnd = grips[2].Point;

            // The landing at (30, 20) to (35, 25): the lines' ends go there; the arrowhead stays.
            Run(Hot(document, handle, 1), P(35, 25));
            IReadOnlyList<CadGrip> after = CadGrips.Of(document.FindEntity(handle));
            Near(P(0, 0), after[0].Point);
            Near(P(35, 25), after[1].Point, 1E-6);
            Assert.Equal("GRIP", document.NextUndo.Name);
            Assert.True(document.Undo());
            Near(landing, CadGrips.Of(document.FindEntity(handle))[1].Point, 1E-6);

            // The landing's end by (10, 5): the content and the landing go with it, the arrowhead staying.
            Run(Hot(document, handle, 2), P(landingEnd.X + 10, landingEnd.Y + 5));
            DxfMLeader moved = Entity<DxfMLeader>(document, handle);
            after = CadGrips.Of(moved);
            Near(P(0, 0), after[0].Point);
            Near(P(landing.X + 10, landing.Y + 5), after[1].Point, 1E-6);
            Near(P(landingEnd.X + 10, landingEnd.Y + 5), after[2].Point, 1E-6);
            Near(new GeoPoint3(wasText.X + 10, wasText.Y + 5, wasText.Z), moved.TextLocation, 1E-6);
            Assert.Equal("GRIP", document.NextUndo.Name);
        }

        #endregion

        #region The five modes and Esc

        /// <summary>One entity of each kind that gained grips, in a drawing of its own, with the grip the modes are started from.</summary>
        public static IEnumerable<object[]> Kinds()
        {
            yield return new object[] { "ellipse", 1 };
            yield return new object[] { "arc", 6 };
            yield return new object[] { "point", 0 };
            yield return new object[] { "xline", 0 };
            yield return new object[] { "ray", 0 };
            yield return new object[] { "solid", 2 };
            yield return new object[] { "wipeout", 2 };
            yield return new object[] { "leader", 1 };
            yield return new object[] { "mleader", 1 };
        }

        private static CadDocument Drawing(string kind, out string handle)
        {
            CadDocument document;

            switch (kind)
            {
                case "leader":
                    return LeaderDrawing(out handle);
                case "mleader":
                    return MLeaderDrawing(out handle);
            }

            document = Blank();

            switch (kind)
            {
                case "ellipse":
                    handle = Add(document, WholeEllipse());
                    break;
                case "arc":
                    handle = Add(
                        document,
                        new DxfEllipse(new GeoPoint3(100, 0, 0), Up, new GeoVector3(100, 0, 0), 0.5, 0.0, Math.PI / 2.0)
                    );
                    break;
                case "point":
                    handle = Add(document, new DxfDBPoint(new GeoPoint3(5, 5, 0)));
                    break;
                case "xline":
                    handle = Add(document, Xline(0, 0, 1, 0));
                    break;
                case "ray":
                    handle = Add(
                        document,
                        new DxfRay { BasePoint = new GeoPoint3(10, 10, 0), UnitDir = new GeoVector3(1, 0, 0) }
                    );
                    break;
                case "solid":
                    handle = Add(
                        document,
                        new DxfSolid(
                            new GeoPoint3(0, 0, 0),
                            new GeoPoint3(40, 0, 0),
                            new GeoPoint3(0, 20, 0),
                            new GeoPoint3(40, 20, 0)
                        )
                    );
                    break;
                default:
                    handle = Add(document, Wipeout());
                    break;
            }

            return document;
        }

        [Theory]
        [MemberData(nameof(Kinds))]
        public void MoveRotateScaleAndMirror_WorkFromTheGripsOfTheNewKinds_EachOneUndoStep(string kind, int grip)
        {
            CadDocument document = Drawing(kind, out string handle);
            List<GeoPoint2> start = Points(document, handle);
            GeoPoint2 origin = start[grip];

            // MOVE by (7, 9): every grip moves so.
            Run(Hot(document, handle, grip), "MO", P(origin.X + 7, origin.Y + 9));
            List<GeoPoint2> moved = Points(document, handle);
            Assert.Equal(start.Count, moved.Count);

            for (int i = 0; i < start.Count; i++)
            {
                Near(P(start[i].X + 7, start[i].Y + 9), moved[i], 1E-6);
            }

            // ROTATE a quarter turn about the grip: every grip turns.
            origin = moved[grip];
            Run(Hot(document, handle, grip), "RO", "90");
            List<GeoPoint2> turned = Points(document, handle);
            Assert.Equal(start.Count, turned.Count);

            for (int i = 0; i < moved.Count; i++)
            {
                double dx = moved[i].X - origin.X;
                double dy = moved[i].Y - origin.Y;
                Near(P(origin.X - dy, origin.Y + dx), turned[i], 1E-6);
            }

            // SCALE by 2 about the grip: the grip stays.
            origin = turned[grip];
            Run(Hot(document, handle, grip), "SC", "2");
            Near(origin, Points(document, handle)[grip], 1E-6);

            // MIRROR across the horizontal line through the grip: the grip stays.
            origin = Points(document, handle)[grip];
            Run(Hot(document, handle, grip), "MI", P(origin.X + 25, origin.Y));
            Assert.Contains(Points(document, handle), p => (p - origin).Length < 1E-6);

            for (int step = 0; step < 4; step++)
            {
                Assert.True(document.Undo());
            }

            for (int i = 0; i < start.Count; i++)
            {
                Near(start[i], Points(document, handle)[i], 1E-6);
            }
        }

        [Theory]
        [MemberData(nameof(Kinds))]
        public void AGripDraggedIsOneUndoStep_AndEscLeavesTheDrawingAsItWas(string kind, int grip)
        {
            CadDocument document = Drawing(kind, out string handle);
            GeoPoint2 at = GripAt(document, handle, grip);

            DragThenUndo(document, handle, grip, P(at.X + 3, at.Y + 4));

            List<GeoPoint2> before = Points(document, handle);
            string undoBefore = document.CanUndo ? document.NextUndo.Name : null;
            CadCommandSession session = Hot(document, handle, grip);
            Run(session, Esc);
            Assert.False(session.IsRunning);
            Assert.Equal(undoBefore, document.CanUndo ? document.NextUndo.Name : null);
            Assert.Equal(new[] { handle }, document.Selection.Handles);
            List<GeoPoint2> after = Points(document, handle);

            for (int i = 0; i < before.Count; i++)
            {
                Near(before[i], after[i]);
            }
        }

        #endregion
    }
}
