using System;
using GeometryHelper;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Object snap tracking while ORTHO or POLAR holds the cursor (CMD-20), with the points AutoCAD 2021 gave in acad.exe
    /// (a LINE from the base point 30,40, ORTHOMODE or POLAR on, AUTOSNAP with object snap tracking, OSMODE 1; the cursor
    /// moved and clicked in the drawing window, the end point read back; probe in .claude/scratch/cmd20). The view was
    /// 3.876 pixels to the unit, so the 10-pixel aperture is 2.58 units. The acquired point is the end (100, 100) of a line
    /// to (200, 100); a second line from (250, 150) to (250, 170) gives the second.
    /// </summary>
    public class OrthoTrackingTests
    {
        // 10 pixels at 3.876 pixels to the unit.
        private const double Aperture = 2.58;

        private static readonly GeoPoint2 Base = P(30, 40);

        private static PickIndex Index()
        {
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(
                    null,
                    null,
                    TestDrawings.Line(100, 100, 200, 100, handle: "L1"),
                    TestDrawings.Line(250, 150, 250, 170, handle: "L2")
                ),
                "ortho-tracking.dxf"
            );
            return document.GetPickIndex(document.ModelSpace);
        }

        private static ObjectSnap Snapping(PickIndex index, bool ortho, bool polar, bool second = false)
        {
            var snap = new ObjectSnap(Tight)
            {
                Modes = CadSnapModes.Endpoint,
                Tracking = true,
                Ortho = ortho,
                Polar = polar,
                PolarAngle = Math.PI / 2.0,
            };
            Assert.True(snap.Acquire(index, P(100.3, 100.2), Aperture));

            if (second)
            {
                Assert.True(snap.Acquire(index, P(250.2, 150.3), Aperture));
            }

            return snap;
        }

        private static void Snapped(CadSnapResult result, CadSnapKind kind, double x, double y)
        {
            Assert.Equal(kind, result.Kind);
            Near(P(x, y), result.Point, 1E-9);
        }

        [Fact]
        public void OrthoKeepsTheCursorOnItsAxis_AndTheTrackingLineOfAnAcquiredPointSetsWhereOnIt()
        {
            PickIndex index = Index();
            ObjectSnap snap = Snapping(index, ortho: true, polar: false);

            // AutoCAD: the cursor 0.04 off the upright line from the point acquired is held on the level axis from the
            // base, at the crossing: 100, 40 (S1, the cursor of S3), where ortho alone gives 100.043, 40.
            CadSnapResult crossing = snap.Snap(index, P(100.043, 80.2575), Aperture, Base);
            Snapped(crossing, CadSnapKind.Tracking, 100, 40);
            Assert.Equal(2, crossing.Tracks.Count);

            // The crossing is exact, not a hair off from the sine and cosine of the line's angle.
            // (Exact doubles on purpose: the exactness is what is tested.)
            Assert.Equal(100.0, crossing.Point.X);
            Assert.Equal(40.0, crossing.Point.Y);

            // 1.5 units from the line, on either side, still takes the crossing (S13, S19).
            Snapped(snap.Snap(index, P(101.5, 42), Aperture, Base), CadSnapKind.Tracking, 100, 40);
            Snapped(snap.Snap(index, P(98.5, 42), Aperture, Base), CadSnapKind.Tracking, 100, 40);

            // 3.14 units off is outside the aperture: the ortho point alone (S4).
            Snapped(snap.Snap(index, P(103.1411, 42.0627), Aperture, Base), CadSnapKind.Ortho, 103.1411, 40);

            // A line far from the cursor does not pull it (S15).
            Snapped(snap.Snap(index, P(130.2496, 60), Aperture, Base), CadSnapKind.Ortho, 130.2496, 40);
        }

        [Fact]
        public void AnObjectSnapNearTheCursorBeatsTheCrossingOfATrackingLineWithTheOrthoAxis()
        {
            PickIndex index = Index();
            ObjectSnap snap = Snapping(index, ortho: true, polar: false);

            // The end 0.36 from the cursor is taken as with ORTHO off, not the crossing 60 units away (S5, S11, S21, S22).
            Snapped(snap.Snap(index, P(100.3, 99.8), Aperture, Base), CadSnapKind.Endpoint, 100, 100);
            Snapped(snap.Snap(index, P(101.8, 100), Aperture, Base), CadSnapKind.Endpoint, 100, 100);
        }

        [Fact]
        public void UnderOrthoAnExtensionGivesItsCrossingWithTheAxis_AndPolarOnBeatsOrthoAsInAutoCAD()
        {
            PickIndex index = Index();
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(null, null, TestDrawings.Line(0, 0, 100, 0, handle: "E1")),
                "ortho-extension.dxf"
            );
            PickIndex longer = document.GetPickIndex(document.ModelSpace);
            var extension = new ObjectSnap(Tight)
            {
                Modes = CadSnapModes.Extension,
                Tracking = true,
                Ortho = true,
            };
            Assert.True(extension.Acquire(longer, P(99.7, 0.3), 1.0));

            // AutoCAD 2021 (W1): under ortho an extension gives its crossing with the axis ortho takes towards the point
            // rested on, 100, 0 from 80, 50: the upright axis, which the line y = 0 crosses at 80, 0.
            Snapped(extension.Snap(longer, P(150, 0.4), 1.0, P(80, 50)), CadSnapKind.Extension, 80, 0);

            // S7: with POLAR on as well, ortho is ignored: the tracking line alone holds the cursor.
            ObjectSnap both = Snapping(index, ortho: true, polar: true);
            Snapped(both.Snap(index, P(100.043, 80.2575), Aperture, Base), CadSnapKind.Tracking, 100, 80.2575);
        }

        [Fact]
        public void OrthoOnTheUprightAxisCrossesTheLevelTrackingLine()
        {
            PickIndex index = Index();
            ObjectSnap snap = Snapping(index, ortho: true, polar: false);

            // The level line from the point acquired, y = 100, crosses the upright axis x = 30 (S12, S14).
            Snapped(snap.Snap(index, P(32, 98), Aperture, Base), CadSnapKind.Tracking, 30, 100);
            Snapped(snap.Snap(index, P(60, 98), Aperture, Base), CadSnapKind.Tracking, 30, 100);
        }

        [Fact]
        public void ATrackingLineRunningAlongTheOrthoAxisDoesNotPullTheCursor()
        {
            PickIndex index = Index();
            ObjectSnap snap = Snapping(index, ortho: true, polar: false);

            // The upright line x = 100 is 1 unit from the cursor and parallel to the axis x = 98: ortho keeps it (S33).
            Snapped(snap.Snap(index, P(99, 80.2575), Aperture, P(98, 40)), CadSnapKind.Ortho, 98, 80.2575);

            // The same level (S34).
            Snapped(snap.Snap(index, P(60.0258, 99.5), Aperture, P(30, 98.5)), CadSnapKind.Ortho, 60.0258, 98.5);
        }

        [Fact]
        public void OrthoWinsOverTwoTrackingLinesMeetingAtTheCursor_WhichOnlyOffOrthoGiveTheirCrossing()
        {
            PickIndex index = Index();
            ObjectSnap snap = Snapping(index, ortho: true, polar: false, second: true);

            // The upright line from 100, 100 and the level one from 250, 150 cross at 100, 150. Ortho holds the cursor on
            // the upright axis x = 30, where only the level line crosses: 30, 150 (S35).
            Snapped(snap.Snap(index, P(101, 149), Aperture, Base), CadSnapKind.Tracking, 30, 150);

            snap.Ortho = false;
            Snapped(snap.Snap(index, P(101, 149), Aperture, Base), CadSnapKind.Tracking, 100, 150);
        }

        [Fact]
        public void AVeryLittleTurnedSnapKeepsTheTrackingLineTurnedToo_SoTheCrossingIsTheTrueOne()
        {
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(null, null, TestDrawings.Line(100000, 100, 100100, 100, handle: "F1")),
                "ortho-far.dxf"
            );
            PickIndex far = document.GetPickIndex(document.ModelSpace);
            // The default tolerance, whose vector tolerance 1E-5 is above the turn: the lines must not be squared.
            double turn = 5E-6;
            var snap = new ObjectSnap(Tolerance.Default)
            {
                Modes = CadSnapModes.Endpoint,
                Tracking = true,
                Ortho = true,
                SnapAngle = turn,
            };
            Assert.True(snap.Acquire(far, P(100000.3, 100.2), Aperture));

            // The axis from 0,0 along the turn meets the upright line, turned as well, 100 000 along it: a squared line
            // would have moved the point 0.5 along the axis.
            double along = 100000 * Math.Cos(turn) + 100 * Math.Sin(turn);
            CadSnapResult crossing = snap.Snap(far, P(100000.5, 50), Aperture, P(0, 0));
            Assert.Equal(CadSnapKind.Tracking, crossing.Kind);
            Near(P(along * Math.Cos(turn), along * Math.Sin(turn)), crossing.Point, 1E-7);
        }

        [Fact]
        public void WithoutOrthoOrPolarTheTrackingLineAloneHoldsTheCursor()
        {
            PickIndex index = Index();
            ObjectSnap snap = Snapping(index, ortho: false, polar: false);

            // S18.
            Snapped(snap.Snap(index, P(101.5, 42), Aperture, Base), CadSnapKind.Tracking, 100, 42);
        }

        [Fact]
        public void PolarRaysFromTheBasePointCrossTheTrackingLinesAsAutoCADs()
        {
            PickIndex index = Index();
            ObjectSnap snap = Snapping(index, ortho: false, polar: true);

            // S16: the polar ray y = 40 from the base and the upright line x = 100 cross at 100, 40.
            Snapped(snap.Snap(index, P(101.5, 42), Aperture, Base), CadSnapKind.Tracking, 100, 40);

            // S17: no polar ray near; the level tracking line alone.
            Snapped(snap.Snap(index, P(130, 98), Aperture, Base), CadSnapKind.Tracking, 130, 100);
        }
    }
}
