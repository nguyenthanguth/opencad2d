using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for display geometry helpers: Clipdepth parallel-line and seam cuts, tilted XCLIP prism cuts,
    /// non-flat bulged polylines, wide polylines with inverted normal, crossing box touches, clip region flattening and
    /// multi-ring handling, and text part bounds.
    /// </summary>
    public class DisplayGeometryAuditTests
    {
        private static readonly DisplayStyle DefaultStyle = new DisplayStyle(0xFFFFFF, 0.25, null);

        private static List<DisplayItem2> DrawnOf(CadDocument document, string handle) =>
            document.GetDisplay(document.ModelSpace).Items.Where(i => i.Handle == handle && !i.IsClipFrame).ToList();

        private static CadDocument ClippedWithDepth(
            Action<DxfBlockTableRecord> fill,
            GeoTransform3 worldToClip,
            GeoPoint2 clipMin,
            GeoPoint2 clipMax,
            double? front,
            double? back,
            out string handle
        )
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "AUDIT_BLOCK" };
            database.BlockTable.Add(block);
            fill(block);
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            insert.ClipTo(new[] { clipMin, clipMax }, worldToClip);

            if (front.HasValue)
            {
                insert.SpatialFilter.FrontClip = front.Value;
            }

            if (back.HasValue)
            {
                insert.SpatialFilter.BackClip = back.Value;
            }

            handle = insert.Handle;
            return CadDocument.From(database, "audit-depth.dxf");
        }

        [Fact]
        public void Row04_LineParallelToTiltedClipPlaneOutsideFront_IsDropped()
        {
            // Clip plane normal is (1, -1, 0) / sqrt(2); every point on (0,0,0)-(100,100,0) has height 0 > Front = -10,
            // while AABB corner (0, 100, 0) has height -70.7 < Front, so CutLine receives a parallel-to-plane segment.
            double s = Math.Sqrt(0.5);
            var ucs = new CadUcs(new GeoPoint3(0, 0, 0), new GeoVector3(s, s, 0), new GeoVector3(0, 0, 1));
            GeoTransform3 worldToClip = CadXClips.WorldToClip(ucs);

            CadDocument document = ClippedWithDepth(
                block => block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0))),
                worldToClip,
                new GeoPoint2(-200, -200),
                new GeoPoint2(200, 200),
                front: -10.0,
                back: null,
                out string handle
            );

            Assert.Empty(DrawnOf(document, handle));

            // Parallel line inside the slab is kept whole.
            CadDocument kept = ClippedWithDepth(
                block => block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0))),
                worldToClip,
                new GeoPoint2(-200, -200),
                new GeoPoint2(200, 200),
                front: 10.0,
                back: -10.0,
                out string keptHandle
            );
            Assert.Single(DrawnOf(kept, keptHandle));
        }

        [Fact]
        public void Row04_LineParallelToTiltedClipPlaneOutsideBack_IsDropped()
        {
            double s = Math.Sqrt(0.5);
            var ucs = new CadUcs(new GeoPoint3(0, 0, 0), new GeoVector3(s, s, 0), new GeoVector3(0, 0, 1));
            GeoTransform3 worldToClip = CadXClips.WorldToClip(ucs);

            CadDocument document = ClippedWithDepth(
                block => block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0))),
                worldToClip,
                new GeoPoint2(-200, -200),
                new GeoPoint2(200, 200),
                front: null,
                back: 10.0,
                out string handle
            );

            Assert.Empty(DrawnOf(document, handle));
        }

        [Fact]
        public void Row05_TiltedCircleCrossingFrontPlaneAtSeam_IsCutInHalf()
        {
            // Circle radius 10 about origin tilted 45 deg about X: angle 0 is (10, 0, 0) at z = 0,
            // angle pi/2 is (0, 7.071, 7.071) at z > 0, angle pi is (-10, 0, 0) at z = 0,
            // angle 3*pi/2 is (0, -7.071, -7.071) at z < 0. Front = 0 keeps only y <= 0.
            double s = Math.Sqrt(0.5);
            var normal = new GeoVector3(0, -s, s);

            CadDocument document = ClippedWithDepth(
                block => block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), normal, 10.0)),
                GeoTransform3.Identity,
                new GeoPoint2(-50, -50),
                new GeoPoint2(50, 50),
                front: 0.0,
                back: -100.0,
                out string handle
            );

            List<DisplayItem2> drawn = DrawnOf(document, handle);
            Assert.NotEmpty(drawn);
            double maxY = drawn.Max(i => i.Bounds.MaxY);
            double minY = drawn.Min(i => i.Bounds.MinY);
            Assert.InRange(maxY, -1e-6, 1e-6);
            Assert.Equal(-10.0 * s, minY, 3);
        }

        [Fact]
        public void Row05_TiltedEllipseCrossingFrontPlaneAtSeam_IsCutInHalf()
        {
            double s = Math.Sqrt(0.5);
            var normal = new GeoVector3(0, -s, s);

            CadDocument document = ClippedWithDepth(
                block =>
                    block.AppendEntity(
                        new DxfEllipse(
                            new GeoPoint3(0, 0, 0),
                            normal,
                            new GeoVector3(10, 0, 0),
                            0.5,
                            0.0,
                            2.0 * Math.PI
                        )
                    ),
                GeoTransform3.Identity,
                new GeoPoint2(-50, -50),
                new GeoPoint2(50, 50),
                front: 0.0,
                back: -100.0,
                out string handle
            );

            List<DisplayItem2> drawn = DrawnOf(document, handle);
            Assert.NotEmpty(drawn);
            double maxY = drawn.Max(i => i.Bounds.MaxY);
            double minY = drawn.Min(i => i.Bounds.MinY);
            Assert.InRange(maxY, -1e-6, 1e-6);
            Assert.Equal(-5.0 * s, minY, 3);
        }

        [Fact]
        public void Row05_ClosedPolylineOutsideFrontTouchingAtSingleVertex_IsDropped()
        {
            // Closed polyline in XZ plane: all vertices at z >= 0, V2 touches z = 0 (at parameter 2 = midpoint of 0..4),
            // every other point is strictly above Front = 0.
            var poly = new DxfPolyline { Normal = new GeoVector3(0, 1, 0), Closed = true };
            poly.AddVertexAt(0, new GeoPoint2(0, 10), 0, 0, 0);
            poly.AddVertexAt(1, new GeoPoint2(-20, 10), 0, 0, 0);
            poly.AddVertexAt(2, new GeoPoint2(-10, 0), 0, 0, 0);
            poly.AddVertexAt(3, new GeoPoint2(-5, 20), 0, 0, 0);

            CadDocument document = ClippedWithDepth(
                block => block.AppendEntity(poly),
                GeoTransform3.Identity,
                new GeoPoint2(-50, -50),
                new GeoPoint2(50, 50),
                front: 0.0,
                back: -100.0,
                out string handle
            );

            Assert.Empty(DrawnOf(document, handle));
        }

        [Fact]
        public void Row05_OpenCurveWhoseSplitFails_IsShownWholeAsBefore()
        {
            // Open arc in XZ plane (Normal = (0, 1, 0), radius 10, angles 0..pi/2): starts at z = 0 and rises to z = 10,
            // crossing Front = 1e-9 at angle ~1e-10 (arc length 1e-9, within EqualPoint of the start) so GetSplitCurves
            // returns fewer than 2 pieces while the midpoint (z = 7.07) is above Front. This pins the behaviour as it was:
            // open curves whose split fails are shown whole, unlike closed curves touching from outside. It does not say
            // that is right; the midpoint check of closed curves could serve open ones too (parked in PROGRESS.md).
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), new GeoVector3(0, 1, 0), 10.0, 0.0, 0.5 * Math.PI);

            CadDocument document = ClippedWithDepth(
                block => block.AppendEntity(arc),
                GeoTransform3.Identity,
                new GeoPoint2(-50, -50),
                new GeoPoint2(50, 50),
                front: 1e-9,
                back: -100.0,
                out string handle
            );

            Assert.Single(DrawnOf(document, handle));
        }

        [Fact]
        public void Row06_ClosedTiltedPolylineWithVertexZeroOnPrismWall_IsCutAndDoesNotHangOnDashedLinetype()
        {
            // Tilted XCLIP prism (30 deg about X, clip y in [-40, 40]): across(y, z) = y * cos30 + z * 0.5.
            double cos30 = Math.Cos(Math.PI / 6.0);
            GeoTransform3 tilted = CadXClips.WorldToClip(
                new CadUcs(new GeoPoint3(0, 0, 0), GeoVector3.XAxis, new GeoVector3(0.0, cos30, 0.5))
            );

            // V0 on wall across = -40 (y = -46.19, z = 0)
            // V1 inside across = +10 (y = 0, z = 20)
            // V2 on wall across = -40 (y = -69.28, z = 40)
            // V3 outside across = -100 (y = -115.47, z = 0)
            // Interval [0, 2] is strictly inside; interval [2, 4] is strictly outside -> transition at param 0 and 2.
            var poly = new DxfPolyline3d(
                DxfPoly3dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(10, -40.0 / cos30, 0),
                    new GeoPoint3(20, 0, 20),
                    new GeoPoint3(30, -60.0 / cos30, 40),
                    new GeoPoint3(20, -100.0 / cos30, 0),
                },
                true
            );

            var database = new DxfDatabase("AC1027");
            var dashed = new DxfLinetypeTableRecord { Name = "DASHED", NumDashes = 2 };
            dashed.SetDashLengthAt(0, 5.0);
            dashed.SetDashLengthAt(1, -2.5);
            database.LinetypeTable.Add(dashed);
            poly.Linetype = "DASHED";

            var block = new DxfBlockTableRecord { Name = "GHP6" };
            database.BlockTable.Add(block);
            block.AppendEntity(poly);
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            insert.ClipTo(new[] { new GeoPoint2(-50, -40), new GeoPoint2(250, 40) }, tilted);
            string handle = insert.Handle;
            CadDocument document = CadDocument.From(database, "row06.dxf");

            List<DisplayItem2> drawn = DrawnOf(document, handle);
            Assert.NotEmpty(drawn);
            // Only the inside portion V0 -> V1 -> V2 (MinY = -60/cos30 = -69.282) should be kept; V3 at -115.47 is outside.
            double minY = drawn.Min(i => i.VisibleBounds.MinY);
            Assert.Equal(-60.0 / cos30, minY, 2);
        }

        [Fact]
        public void Row07_UprightBulgedPolyline_ProjectsOntoYZeroLine()
        {
            // Upright LWPOLYLINE (Normal = (0, 1, 0)): OCS (0, 0) -> WCS (0, 0, 0), OCS (-10, 0) -> WCS (10, 0, 0),
            // bulge = 1.0 arches in XZ plane to (5, 0, 5). Plan projection must stay on y = 0, not bulge to y = +-5.
            var poly = new DxfPolyline { Normal = new GeoVector3(0, 1, 0) };
            poly.AddVertexAt(0, new GeoPoint2(0, 0), 1.0, 0, 0);
            poly.AddVertexAt(1, new GeoPoint2(-10, 0), 0.0, 0, 0);

            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(poly);
            CadDocument document = CadDocument.From(database, "row07-upright.dxf");

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            Assert.NotEmpty(list.Items);
            Assert.Equal(0.0, list.Bounds.MinX, 6);
            Assert.Equal(10.0, list.Bounds.MaxX, 6);
            Assert.InRange(list.Bounds.MinY, -1e-6, 1e-6);
            Assert.InRange(list.Bounds.MaxY, -1e-6, 1e-6);
        }

        [Fact]
        public void Row07_TiltedBulgedPolylineAndHatch_ProjectTrue3DArcIntoPlan()
        {
            // 45 deg tilted plane around X: Normal = (0, -s, s). OCS +X = (1, 0, 0), OCS +Y = (0, s, s).
            // Bulge = -1.0 from (0, 0) to (10, 0) in OCS arches to OCS (5, +5) = WCS (5, 5*s, 5*s), so plan MaxY = 5*s.
            double s = Math.Sqrt(0.5);
            var normal = new GeoVector3(0, -s, s);
            var poly = new DxfPolyline { Normal = normal };
            poly.AddVertexAt(0, new GeoPoint2(0, 0), -1.0, 0, 0);
            poly.AddVertexAt(1, new GeoPoint2(10, 0), 0.0, 0, 0);

            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(poly);
            CadDocument document = CadDocument.From(database, "row07-tilted.dxf");

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            Assert.NotEmpty(list.Items);
            Assert.Equal(5.0 * s, list.Bounds.MaxY, 2);
            Assert.InRange(list.Bounds.MinY, -1e-6, 1e-6);
        }

        [Fact]
        public void Row07_FlattenChain_TiltedClosedBulgedFill_ProjectsTrue3DArc()
        {
            double s = Math.Sqrt(0.5);
            var normal = new GeoVector3(0, -s, s);
            var hatch = new DxfHatch { Normal = normal };
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(10, 0), new GeoPoint2(10, -2) },
                new[] { -1.0, 0.0, 0.0 }
            );

            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database, "row07-hatch.dxf");

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            Assert.NotEmpty(list.Items);
            Assert.Equal(5.0 * s, list.Bounds.MaxY, 2);
        }

        [Fact]
        public void Row10_SegmentThroughBoxCornersAndAlongBoxEdge_TouchesBox()
        {
            var box = new DisplayBox(2, 2, 8, 8);
            var diagonal = new DisplayPolyline2(0, 0, 10, 10, DefaultStyle, "L1", "0");
            Assert.True(diagonal.Touches(box));

            var edgeBox = new DisplayBox(2, 0, 8, 5);
            var bottomEdge = new DisplayPolyline2(0, 0, 10, 0, DefaultStyle, "L2", "0");
            Assert.True(bottomEdge.Touches(edgeBox));

            var singleCorner = new DisplayPolyline2(0, 4, 4, 0, DefaultStyle, "L3", "0");
            Assert.True(singleCorner.Touches(box));
        }

        [Fact]
        public void Row10_DisplayFill2_WithEdgeThroughBoxCorners_TouchesBox()
        {
            var box = new DisplayBox(2, 2, 8, 8);
            // Triangle (0,0)-(0,10)-(10,10): hypotenuse passes through (2,2) and (8,8), matching AutoCAD SOLID crossing.
            var upperLeft = new DisplayFill2(
                new[] { new[] { 0.0, 0.0, 0.0, 10.0, 10.0, 10.0 } },
                false,
                DefaultStyle,
                "F1",
                "0"
            );
            Assert.True(upperLeft.Touches(box));

            // Triangle (0,0)-(10,0)-(10,10): hypotenuse passes through (2,2) and (8,8).
            var lowerRight = new DisplayFill2(
                new[] { new[] { 0.0, 0.0, 10.0, 0.0, 10.0, 10.0 } },
                false,
                DefaultStyle,
                "F2",
                "0"
            );
            Assert.True(lowerRight.Touches(box));
        }

        [Fact]
        public void Row34_SmallCircularClipRegion_PreservesCircleBoundsAndMeets()
        {
            // Circle of radius 0.5 (inch layout VPCLIP)
            var circle = new DisplayClip2(new[] { 0.5, 0.0, -0.5, 0.0 }, new[] { 1.0, 1.0 });
            var region = new DisplayClipRegion(circle, null);

            Assert.Equal(-0.5, region.Bounds.MinY, 3);
            Assert.Equal(0.5, region.Bounds.MaxY, 3);
            Assert.True(region.Meets(new DisplayBox(-0.1, 0.2, 0.1, 0.4)));
        }

        [Fact]
        public void Row34_MultiRingClipRegion_RespectsIslandsHolesAndMoved()
        {
            // Two disjoint square islands: [0,0,10,10] and [20,0,30,10]
            var island2 = new DisplayClip2(new[] { 20.0, 0.0, 30.0, 0.0, 30.0, 10.0, 20.0, 10.0 }, new double[4]);
            var twoIslands = new DisplayClip2(
                new[] { 0.0, 0.0, 10.0, 0.0, 10.0, 10.0, 0.0, 10.0 },
                new double[4],
                new[] { island2 }
            );
            var region = new DisplayClipRegion(twoIslands, null);

            Assert.Equal(30.0, region.Bounds.MaxX, 9);
            Assert.True(region.Meets(new DisplayBox(22, 2, 28, 8)));

            DisplayClipRegion moved = region.Moved(5, 7);
            Assert.Equal(35.0, moved.Bounds.MaxX, 9);
            Assert.True(moved.Contains(30, 12));

            // Rectangle [0,0,100,100] with hole [20,20,80,80]: a box wholly inside the hole does not meet the region.
            var hole = new DisplayClip2(new[] { 20.0, 20.0, 80.0, 20.0, 80.0, 80.0, 20.0, 80.0 }, new double[4]);
            var withHole = new DisplayClip2(
                new[] { 0.0, 0.0, 100.0, 0.0, 100.0, 100.0, 0.0, 100.0 },
                new double[4],
                new[] { hole }
            );
            var holedRegion = new DisplayClipRegion(withHole, null);
            Assert.False(holedRegion.Meets(new DisplayBox(30, 30, 70, 70)));
        }

        [Fact]
        public void Row35_DisplayClip2Flatten_TinyOrNonPositiveTolerance_DoesNotCollapseCircle()
        {
            var hugeCircle = new DisplayClip2(new[] { 1e9, 0.0, -1e9, 0.0 }, new[] { 1.0, 1.0 });
            double[] hugeFlat = hugeCircle.Flatten(1e-8);
            Assert.True(hugeFlat.Length > 100, $"Expected fine flattening, got {hugeFlat.Length / 2} points");

            var unitCircle = new DisplayClip2(new[] { 10.0, 0.0, -10.0, 0.0 }, new[] { 1.0, 1.0 });
            Assert.True(unitCircle.Flatten(0.0).Length > 100);
            Assert.True(unitCircle.Flatten(-1.0).Length > 100);

            var farSmallCircle = new DisplayClip2(new[] { 1e6 + 0.5, 0.0, 1e6 - 0.5, 0.0 }, new[] { 1.0, 1.0 });
            Assert.True(farSmallCircle.Contains(1e6, 0.25));
        }

        [Fact]
        public void Row36_DisplayText2SetParts_IgnoresEmptyPartBounds()
        {
            var text = new DisplayText2("A", 0, 0, 5, 0, 1.0, 0, 0, DefaultStyle, "T1", "0", null, 0.0);
            var emptyPart = new DisplayFill2(Array.Empty<double[]>(), false, DefaultStyle, "T1", "0");
            var realPart = new DisplayPolyline2(10, 20, 30, 40, DefaultStyle, "T1", "0");

            text.SetParts(new DisplayItem2[] { emptyPart, realPart });

            Assert.Equal(10.0, text.Bounds.MinX, 9);
            Assert.Equal(20.0, text.Bounds.MinY, 9);
            Assert.Equal(30.0, text.Bounds.MaxX, 9);
            Assert.Equal(40.0, text.Bounds.MaxY, 9);

            var emptyOnly = new DisplayText2("B", 1, 2, 5, 0, 1.0, 0, 0, DefaultStyle, "T2", "0", null, 0.0);
            DisplayBox before = emptyOnly.Bounds;
            emptyOnly.SetParts(new DisplayItem2[] { emptyPart });
            Assert.Equal(before, emptyOnly.Bounds);
        }

        [Fact]
        public void Row76_WidePolylineWithInvertedNormal_DrawsFilledBandInWcs()
        {
            // AutoCAD 2021 measurement: LWPOLYLINE Normal=(0,0,-1), ConstantWidth=2, OCS (0,0)-(10,0)
            // renders as WCS [-10, -1, 0, 1] filled band.
            var straight = new DxfPolyline { Normal = new GeoVector3(0, 0, -1), ConstantWidth = 2.0 };
            straight.AddVertexAt(0, new GeoPoint2(0, 0), 0, 2.0, 2.0);
            straight.AddVertexAt(1, new GeoPoint2(10, 0), 0, 2.0, 2.0);

            var db1 = new DxfDatabase("AC1027");
            db1.ModelSpace.AppendEntity(straight);
            CadDocument doc1 = CadDocument.From(db1, "row76-line.dxf");
            DisplayList2 list1 = doc1.GetDisplay(doc1.ModelSpace);
            DisplayFill2 fill1 = Assert.IsType<DisplayFill2>(Assert.Single(list1.Items));
            Assert.Equal(-10.0, fill1.Bounds.MinX, 6);
            Assert.Equal(0.0, fill1.Bounds.MaxX, 6);
            Assert.Equal(-1.0, fill1.Bounds.MinY, 6);
            Assert.Equal(1.0, fill1.Bounds.MaxY, 6);

            // AutoCAD 2021 measurement: same with bulge=1.0 renders as WCS [-11, -6, 1, 0] filled band.
            var curved = new DxfPolyline { Normal = new GeoVector3(0, 0, -1), ConstantWidth = 2.0 };
            curved.AddVertexAt(0, new GeoPoint2(0, 0), 1.0, 2.0, 2.0);
            curved.AddVertexAt(1, new GeoPoint2(10, 0), 0.0, 2.0, 2.0);

            var db2 = new DxfDatabase("AC1027");
            db2.ModelSpace.AppendEntity(curved);
            CadDocument doc2 = CadDocument.From(db2, "row76-arc.dxf");
            DisplayList2 list2 = doc2.GetDisplay(doc2.ModelSpace);
            DisplayFill2 fill2 = Assert.IsType<DisplayFill2>(Assert.Single(list2.Items));
            Assert.Equal(-11.0, fill2.Bounds.MinX, 2);
            Assert.Equal(1.0, fill2.Bounds.MaxX, 2);
            Assert.Equal(-6.0, fill2.Bounds.MinY, 2);
            Assert.Equal(0.0, fill2.Bounds.MaxY, 2);
        }
    }
}
